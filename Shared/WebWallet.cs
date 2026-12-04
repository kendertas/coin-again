using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Portfolio;

public record WebHolding(string Asset,decimal Quantity,decimal Value)
{
    public FxAmounts? Fx {get;init;}
}
public record WebWallet(long At,string Label,string Currency,decimal Total,List<WebHolding> Holdings)
{
    public FxAmounts? Fx {get;init;}
    public decimal? OpenCost(WebJournal book,List<Position> positions)
    {
        if(book.Entries.Any(e=>e.Pending) || positions.Any(p=>p.Issue!=""))return null;
        var open=positions.Where(p=>p.Quantity>0).ToList();
        if(open.Count==0 || open.Count!=Holdings.Count)return null;
        if(Holdings.Sum(h=>h.Value)!=Total &&
            (Fx==null || Holdings.Any(h=>h.Fx==null) || Holdings.Sum(h=>h.Fx!.Original.Amount)!=Fx.Original.Amount))return null;
        foreach(var p in open)
            if(p.Market.Quote!=Currency || Holdings.Count(h=>h.Asset==p.Market.Base && h.Quantity==p.Quantity)!=1)return null;
        return open.Sum(p=>p.Cost);
    }
    public decimal? UnitPrice(string asset,string quote)
    {
        if(quote!=Currency)return null;
        var rows=Holdings.Where(x=>x.Asset==asset).ToArray();
        if(rows.Length!=1 || rows[0].Quantity<=0 || rows[0].Value<=0)return null;
        try{return rows[0].Value/rows[0].Quantity;}catch(OverflowException){return null;}
    }
    sealed record Raw(string Label,string Amount,string? Locale,string[][] Holdings,string? PortalCurrency);
    static bool DisplayNumber(string value,CultureInfo culture,out decimal n)
    {
        if(WebTradeParser.NumberValue(value,culture,out n))return true;
        // A portal can render English decimals under an Italian browser language.
        // Try the alternate convention only when the advertised locale rejected the value.
        var alternate=culture.NumberFormat.NumberDecimalSeparator=="."?"it-IT":"en-US";
        return WebTradeParser.NumberValue(value,CultureInfo.GetCultureInfo(alternate),out n);
    }
    public static (string Currency,decimal Amount,CultureInfo Format)? Fiat(string input,CultureInfo culture,bool signed=false,string? dollarCurrency=null)
    {
        input=input.Trim();int sign=1;
        if(signed)
        {
            var prefix=Regex.Match(input,@"^(?<currency>[€£$]|[A-Z]{3})?\s*(?<sign>[+\-−])\s*");
            if(prefix.Success)
            {
                sign=prefix.Groups["sign"].Value=="+"?1:-1;
                input=prefix.Groups["currency"].Value+input[prefix.Length..];
            }
        }
        var match=Regex.Match(input.Trim(),@"^[≈~]?\s*(?<prefix>[A-Z]{3}|[$€£])?\s*(?<value>\d[\d.,\s]*?)\s*(?<suffix>[A-Z]{3}|[$€£])?$");
        if(!match.Success)return null;
        string Code(string x)=>x switch{"€"=>"EUR","£"=>"GBP",_=>x};
        var a=Code(match.Groups["prefix"].Value);var b=Code(match.Groups["suffix"].Value);
        var code=b!=""?b:a;
        if(code=="$" && dollarCurrency is "USD" or "AUD" or "CAD" or "NZD" or "SGD" or "HKD")code=dollarCurrency;
        if(!WebTradeParser.IsFiat(code) || (a=="$" && code is not ("USD" or "AUD" or "CAD" or "NZD" or "SGD" or "HKD")) ||
            (a!="" && b!="" && a!="$" && a!=b))return null;
        var digits=match.Groups["value"].Value;
        if(WebTradeParser.NumberValue(digits,culture,out var n))return(code,n*sign,culture);
        var alternate=CultureInfo.GetCultureInfo(culture.NumberFormat.NumberDecimalSeparator=="."?"it-IT":"en-US");
        return WebTradeParser.NumberValue(digits,alternate,out n)?(code,n*sign,alternate):null;
    }
    public static WebWallet? Parse(string json,long at)
    {
        if(json.Length>250_000)return null;
        var raw=JsonSerializer.Deserialize<Raw>(json,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        if(raw?.Label is not {Length:>0 and <=100} || raw.Amount==null || raw.Holdings==null)return null;
        var culture=WebTradeParser.PageCulture(raw.Locale,"en");
        if(Fiat(raw.Amount,culture,dollarCurrency:raw.PortalCurrency) is not {} total)return null;
        culture=total.Format;
        var holdings=new List<WebHolding>();
        foreach(var row in raw.Holdings)
        {
            if(row is not {Length:3} || row.Any(string.IsNullOrWhiteSpace) || Fiat(row[2],culture,dollarCurrency:total.Currency) is not {} v || v.Currency!=total.Currency)continue;
            var asset=WebTransaction.Currency(row[0]);
            var qty=Regex.Match(row[1],@"^(?<value>\d[\d.,\s]*?)\s*(?<asset>[A-Z][A-Z0-9]{0,11})?$");
            var symbol=qty.Groups["asset"].Value;
            if(asset=="" && symbol!="" && row[0].Split(' ').Contains(symbol))asset=symbol;
            if(!qty.Success || !WebTradeParser.IsAsset(asset) || symbol!="" && symbol!=asset ||
                !DisplayNumber(qty.Groups["value"].Value,culture,out var q))continue;
            holdings.Add(new(asset,q,v.Amount));
        }
        return new(at,raw.Label,total.Currency,total.Amount,holdings);
    }
}
