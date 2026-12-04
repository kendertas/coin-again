using System.Globalization;
using System.Text.Json.Serialization;

namespace Portfolio;

public sealed record Forecast(Guid Id, MarketOutlook Snapshot, long Issued, string Model,
    string Provider, string Recipe, string Instruction, string Direction, decimal? Actual=null,DateOnly? AutomaticDay=null)
{
    [JsonIgnore] public long Due=>Issued+Snapshot.Horizon*86_400_000L;
    // The first complete minute ending on or after the horizon, always UTC.
    [JsonIgnore] public long CloseTime=>(Due+59_999)/60_000*60_000;
    [JsonIgnore] public bool? Correct=>Direction=="MIXED" || Actual==null ? null :
        Direction=="UP" ? Actual>Snapshot.Bid.Bid : Actual<Snapshot.Bid.Bid;

    public static Forecast Issue(MarketOutlook data,long now,string provider,string model,string recipe,string instruction,string label)
    {
        if(label is not ("UP" or "DOWN" or "MIXED"))throw new DataException("fcInvalid");
        if(!new SpotQuote(data.Bid.Bid,data.Bid.Time,data.Pair).Fresh(now))throw new DataException("outlookQuote");
        return new(Guid.NewGuid(),data,now,model,provider,recipe,instruction,label);
    }

    public static async Task<Dictionary<(string Pair,long Close),decimal>> Resolve(IEnumerable<Forecast> history,
        long now,Func<string,long,CancellationToken,Task<decimal?>> fetch,CancellationToken cancel)
    {
        var found=new Dictionary<(string,long),decimal>();
        foreach(var key in history.Where(f=>f.Actual==null && f.CloseTime<=now)
            .Select(f=>(f.Snapshot.Pair,f.CloseTime)).Distinct())
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                if(await fetch(key.Pair,key.CloseTime,cancel) is decimal price && price>0)found[key]=price;
            }
            catch(ExchangeFailure){ /* A missing market must not block other pairs. */ }
        }
        return found;
    }
}

public static class ForecastPrompt
{
    public const string Rules="Estimate the direction of the quoted market price at the stated horizon relative to the starting bid. Reply with exactly UP, DOWN, or MIXED. Choose MIXED when evidence is weak or conflicting.";
    public static string Input(MarketOutlook d,string emphasis)
    {
        string pct(decimal n)=>n.ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"%";
        string btc=d.BitcoinWeek is {} b?pct(b):"unavailable";
        return FormattableString.Invariant($"Pair {d.Pair}. Starting bid {d.Bid.Bid}. Horizon {d.Horizon} day(s). Closed daily returns: 1d {pct(d.Day)}, 7d {pct(d.Week)}, 30d {pct(d.Month)}. BTC 7d in same quote: {btc}. Historical {d.Horizon}-day return percentiles (10, 50, 90): {pct(d.Low)}, {pct(d.Median)}, {pct(d.High)}. Analysis focus: {emphasis}");
    }
}

