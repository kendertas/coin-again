namespace Portfolio;

public sealed class WidgetPreferences
{
    public int VisibleRows {get;set;}=5;
    public int Opacity {get;set;}=96;
    public List<string> HiddenFields {get;set;}=[];
    public List<string> HiddenAssets {get;set;}=[];
    public bool Shows(string field)=>!HiddenFields.Contains(field);
    public bool ShowsAsset(string asset)=>!HiddenAssets.Contains(asset,StringComparer.OrdinalIgnoreCase);
}

// Compare successive fresh quotes for the same market and route. Repainting never advances the baseline.
public sealed class QuoteChanges
{
    sealed record Sample(SpotQuote Quote,decimal? Change);
    readonly Dictionary<(string,string),Sample> samples=new();
    public decimal? Observe(string asset,string currency,SpotQuote? quote,long now)
    {
        if(quote==null || quote.Bid<=0 || !quote.Fresh(now))return null;
        var key=(asset,currency);
        decimal? change=null;
        if(samples.TryGetValue(key,out var old) && old.Quote.Path==quote.Path && old.Quote.FxDay==quote.FxDay){
            if(quote.Time<old.Quote.Time)return null;
            if(quote.Time==old.Quote.Time && quote.Bid==old.Quote.Bid)return old.Change;
            try{change=(quote.Bid/old.Quote.Bid-1)*100;}catch(OverflowException){}
        }
        samples[key]=new(quote,change);
        return change;
    }
}
