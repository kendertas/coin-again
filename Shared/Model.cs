using System.Globalization;
namespace Portfolio;

public record Fill(string Id, long Ns, string Pair, string Side, decimal Qty, decimal Price, decimal Fee, string FeeAsset, bool Isolated = false);
public record Market(string Base, string Quote, decimal Tick, bool Active);
public record Price(decimal Bid, long Time);
public class Snapshot
{
    public Dictionary<string, Market> Markets { get; set; } = new();
    public Dictionary<string, Price> Prices { get; set; } = new();
    public Dictionary<string, decimal> Balances { get; set; } = new();
    public Dictionary<string, decimal> Rates { get; set; } = new();
    public List<Fill> Fills { get; set; } = new();
    public long ThroughMs { get; set; }
    public long SinceMs { get; set; }
}
public class Profile
{
    public List<Forecast> Forecasts {get;set;}=[];
    public string ForecastProvider {get;set;}="";
    public string ForecastRecipe {get;set;}="balanced";
    public string CustomForecastPrompt {get;set;}="";
    public List<string> SavedForecastPrompts {get;set;}=[];
    public bool DailyEnabled {get;set;}
    public int DailyHour {get;set;}=9;
    public ForecastMethod? DailyMethod {get;set;}
    public long DailyRetryAfter {get;set;}
    public DateOnly AttemptDay {get;set;}
    public Dictionary<string,int> DailyAttempts {get;set;}=[];
    public WidgetPreferences Widget {get;set;}=new();
    public Profile Copy()=> (Profile)MemberwiseClone();
    public string Language { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it" ? "it" : "en";
    public string Account { get; set; } = "";
    public decimal Goal { get; set; } = 10;
    public int QuoteIntervalSeconds {get;set;}=60;
    public bool Lifetime { get; set; }
    public bool Confirmed { get; set; }
    public Snapshot Data { get; set; } = new();
    public bool WebEnabled { get; set; }
    public WebReading? LastWebReading { get; set; }
    public WebJournal WebJournal { get; set; }=new();
    public WebJournal TokenJournal {get;set;}=new(){TokenSource=true};
    public bool ShowTokenCsv {get;set;}
    [System.Text.Json.Serialization.JsonIgnore]
    public WebJournal ActiveJournal {get=>ShowTokenCsv?TokenJournal:WebJournal;set{if(ShowTokenCsv)TokenJournal=value;else WebJournal=value;}}
    public WebWallet? Wallet {get;set;}
    public WebFx Fx {get;set;}=new();
    public bool WebIndexed { get; set; }
    public List<LogEntry> Log { get; set; } = new();
    public void Record(LogEntry entry)
    {
        Log.Add(entry);
        if(Log.Count>200) Log.RemoveRange(0,Log.Count-200);
    }
}
public sealed class Position(string pair, Market market)
{
    public string Pair { get; } = pair;
    public Market Market { get; } = market;
    public decimal Bought, Sold, Cost, Quantity, Realized, Peak;
    public decimal RewardIncome;
    public decimal ConvertedBasis;
    public bool UnvaluedRewards;
    public string Issue = "";
    public decimal Outlay => Bought - Sold;
    public decimal? Target(decimal percent, bool lifetime, decimal? rate)
    {
        var raw=RequiredSalePrice(percent,lifetime,rate);
        if(raw==null || Market.Tick<=0)return null;
        return decimal.Ceiling(raw.Value / Market.Tick) * Market.Tick;
    }
    public decimal? RequiredSalePrice(decimal percent,bool lifetime,decimal? rate)
    {
        if (Issue != "" || Quantity <= 0 || rate is null or < 0 or >= 1) return null;
        var required = lifetime ? Outlay + ConvertedBasis + Peak * percent / 100 : Cost * (1 + percent / 100);
        return Math.Max(0, required) / (Quantity * (1 - rate.Value));
    }
    public void Add(Fill f,decimal? exactGross=null)
    {
        decimal baseFee = f.FeeAsset == Market.Base ? f.Fee : 0;
        decimal quoteFee = f.FeeAsset == Market.Quote ? f.Fee : 0;
        if (f.Fee != 0 && baseFee == 0 && quoteFee == 0) Issue = "thirdFee";
        decimal gross = exactGross ?? f.Qty * f.Price;
        if (f.Side == "BUY")
        {
            Bought += gross - quoteFee;
            Cost += gross - quoteFee;
            Quantity += f.Qty + baseFee;
            Peak = Math.Max(Peak, Outlay+ConvertedBasis);
        }
        else
        {
            decimal removed = f.Qty - baseFee;
            decimal proceeds = gross + quoteFee;
            Sold += proceeds;
            if (removed > Quantity || Quantity <= 0) Issue = "gap";
            decimal basis = Quantity > 0 ? (removed >= Quantity ? Cost : Cost * (removed / Quantity)) : 0;
            Quantity -= removed;
            Realized += proceeds - basis;
            Cost -= basis;
        }
    }
}
public static class Ledger
{
    public static List<Position> Build(Snapshot s,bool localHistory=false)
    {
        var positions = new Dictionary<string,Position>();
        var unknown = new HashSet<string>();
        var quoteUses = new HashSet<string>();
        var feeUses = new HashSet<string>();
        foreach (var f in s.Fills.OrderBy(f=>f.Ns).ThenBy(f=>f.Id.Length).ThenBy(f=>f.Id,StringComparer.Ordinal))
        {
            if (!s.Markets.TryGetValue(f.Pair,out var m))
            {
                var parts=f.Pair.Split('_');
                if(localHistory && !f.Isolated && parts.Length==2 && parts.All(v=>v.Length>0 && v.All(char.IsAsciiLetterOrDigit)))
                    m=new(parts[0],parts[1],0,false);
                else
                {
                    if(parts.Length>1)foreach(var asset in parts)unknown.Add(asset);
                    continue;
                }
            }
            if (f.Isolated) { unknown.Add(m.Base); continue; }
            quoteUses.Add(m.Quote);
            if (f.Fee != 0 && f.FeeAsset != m.Base && f.FeeAsset != m.Quote) feeUses.Add(f.FeeAsset);
            if (!positions.TryGetValue(f.Pair,out var p)) positions[f.Pair] = p = new(f.Pair,m);
            p.Add(f);
        }
        foreach (var byAsset in positions.Values.GroupBy(p=>p.Market.Base))
        {
            bool mixed = byAsset.Count() > 1 || quoteUses.Contains(byAsset.Key) || feeUses.Contains(byAsset.Key);
            var held = s.Balances.GetValueOrDefault(byAsset.Key);
            foreach (var p in byAsset)
            {
                if (p.Issue != "") continue;
                if (mixed || unknown.Contains(byAsset.Key)) p.Issue = "mixed";
                else if (!localHistory && p.Quantity != held) p.Issue = "mismatch";
            }
        }
        return positions.Values.OrderBy(p=>p.Pair,StringComparer.Ordinal).ToList();
    }
    public static List<Fill> Merge(IEnumerable<Fill> first, IEnumerable<Fill> next)
    {
        var map = new Dictionary<(string,string),Fill>();
        foreach (var f in first.Concat(next))
        {
            if (f.Qty <= 0 || f.Price <= 0 || f.Side is not ("BUY" or "SELL") || string.IsNullOrWhiteSpace(f.Id) || f.Ns <= 0)
                throw new DataException("badData");
            var key = (f.Pair,f.Id);
            if (map.TryGetValue(key,out var old) && old != f) throw new DataException("conflict");
            map[key]=f;
        }
        return map.Values.OrderBy(f=>f.Ns).ToList();
    }
}
public sealed class DataException(string reason) : Exception(reason);

