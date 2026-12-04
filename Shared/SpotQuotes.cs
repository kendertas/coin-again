namespace Portfolio;

public record SpotQuote(decimal Bid,long Time,string Path,DateOnly? FxDay=null)
{
    public bool Fresh(long now)=>Time>=now-180_000 && Time<=now+30_000;
}

public sealed class SpotQuotes(Dictionary<string,Market> markets,Dictionary<string,Price> bids,FxRates? rates)
{
    public SpotQuote? Find(string asset,string currency,long now)
    {
        SpotQuote? Leg(string source,string target)
        {
            string key=source+"_"+target;
            if(!markets.TryGetValue(key,out var m) || !m.Active || m.Base!=source || m.Quote!=target ||
                !bids.TryGetValue(key,out var price) || price.Bid<=0 || price.Time<=0 || price.Time>now+30_000)return null;
            return new(price.Bid,price.Time,key);
        }
        SpotQuote? stale=null;
        foreach(var quote in new[]{currency,"USD","EUR"}.Distinct())
        {
            foreach(var bridge in new[]{"","USDT","USDC","BTC"})
            {
                if(bridge==asset || bridge==quote)continue;
                SpotQuote? result;
                try
                {
                    if(bridge=="")result=Leg(asset,quote);
                    else
                    {
                        var first=Leg(asset,bridge);var second=Leg(bridge,quote);
                        if(first==null || second==null)continue;
                        result=new(first.Bid*second.Bid,Math.Min(first.Time,second.Time),first.Path+" × "+second.Path);
                    }
                    if(result==null)continue;
                    if(quote!=currency)
                    {
                        var today=DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(now).UtcDateTime);
                        if(rates==null || rates.Day>today || today.DayNumber-rates.Day.DayNumber>7 ||
                            rates.Convert(new(quote,result.Bid),currency) is not {} fx)continue;
                        result=result with{Bid=fx.Amount,FxDay=fx.Day};
                    }
                }
                catch(OverflowException){continue;}
                if(result.Fresh(now))return result;
                if(stale==null || result.Time>stale.Time)stale=result;
            }
        }
        return stale;
    }
}

public record HoldingLine(string Asset,string Currency,decimal? Quantity,Position? Position,string Issue,bool WalletQuantity);

public static class HoldingAnalysis
{
    static HashSet<string>? Affected(WebMovement entry)
    {
        var assets=new HashSet<string>();
        if(entry.Deal is {} d)assets.Add(d.Asset);
        foreach(var evidence in entry.Evidence)
        {
            var tx=WebTransaction.Inspect(evidence);
            if(tx.Type=="txSwap" && (!WebTradeParser.IsAsset(tx.From)||!WebTradeParser.IsAsset(tx.To)))return null;
            foreach(var asset in new[]{tx.From,tx.To,tx.Asset})
                if(WebTradeParser.IsAsset(asset))assets.Add(asset);
        }
        return assets.Count>0?assets:null;
    }

    public static List<HoldingLine> Lines(List<Position> positions,WebJournal book,WebWallet? wallet,string currency)
    {
        var blocked=new HashSet<string>();bool unknown=false;
        foreach(var pending in book.Entries.Where(x=>x.Pending))
            if(Affected(pending) is {} assets)blocked.UnionWith(assets);else unknown=true;
        var holdings=(wallet?.Holdings??[]).GroupBy(h=>h.Asset).ToDictionary(g=>g.Key,g=>g.Count()==1?(decimal?)g.First().Quantity:null);
        var lines=new List<HoldingLine>();
        foreach(var p in positions)
        {
            string asset=p.Market.Base;
            bool held=holdings.TryGetValue(asset,out var q) && !book.TokenSource && positions.Count(v=>v.Market.Base==asset)==1;
            string issue=p.Issue!=""?p.Issue:unknown||blocked.Contains(asset)?"waPending":held && q!=p.Quantity?"spotMismatch":"";
            lines.Add(new(asset,p.Market.Quote,held?q:p.Quantity>=0?p.Quantity:null,p,issue,held));
        }
        var extra=holdings.Where(h=>h.Value!=0).Select(h=>h.Key).Concat(blocked).Distinct().Except(positions.Select(p=>p.Market.Base)).Order();
        foreach(var asset in extra)
        {
            bool held=holdings.TryGetValue(asset,out var q);
            lines.Add(new(asset,currency,held?q:null,null,"spotNoCost",held));
        }
        return lines;
    }
}
