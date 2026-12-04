namespace Portfolio;

public record DailyClose(long Start,decimal Close);
public record MarketOutlook(string Pair,int Horizon,Price Bid,long LastDay,decimal Day,decimal Week,decimal Month,
    decimal Low,decimal Median,decimal High,int Hits,int Trials,decimal? BitcoinWeek)
{
    const long DayMs=86_400_000;
    const int Window=60;

    static List<DailyClose> ClosedSessions(IEnumerable<DailyClose> candles,long now)
    {
        long today=now-now%DayMs;
        var days=new SortedDictionary<long,decimal>();
        foreach(var c in candles.Where(c=>c.Start<today))
        {
            if(c.Start%DayMs!=0 || c.Close<=0 || days.TryGetValue(c.Start,out var other) && other!=c.Close)
                throw new DataException("outlookHistory");
            days[c.Start]=c.Close;
        }
        var recent=new List<DailyClose>();
        for(long date=today-DayMs;days.TryGetValue(date,out var close);date-=DayMs)recent.Add(new(date,close));
        recent.Reverse();
        return recent;
    }

    static decimal Return(decimal end,decimal start)=>100*(end/start-1);
    public static MarketOutlook Build(string pair,int horizon,Price bid,IEnumerable<DailyClose> candles,long now,decimal? btcWeek=null)
    {
        if(horizon is not (1 or 7))throw new ArgumentOutOfRangeException(nameof(horizon));
        if(bid.Bid<=0 || !new SpotQuote(bid.Bid,bid.Time,pair).Fresh(now))throw new DataException("outlookQuote");
        var days=ClosedSessions(candles,now);
        if(days.Count<Window+2*horizon+10)throw new DataException("outlookHistory");
        var returns=days.Skip(horizon).Select((d,i)=>Return(d.Close,days[i].Close)).ToArray();
        (decimal low,decimal median,decimal high) Band(int end)
        {
            var sample=returns[(end-Window)..end];Array.Sort(sample);
            decimal Percentile(decimal p)
            {
                decimal position=(Window-1)*p;int index=(int)position;
                return sample[index]+(position-index)*(sample[index+1]-sample[index]);
            }
            return (Percentile(.1m),Percentile(.5m),Percentile(.9m));
        }
        int hits=0,trials=0;
        for(int end=Window;end+horizon-1<returns.Length;end++)
        {
            var band=Band(end);
            decimal later=returns[end+horizon-1];
            if(later>=band.low && later<=band.high)hits++;
            trials++;
        }
        var range=Band(returns.Length);decimal close=days[^1].Close;
        return new(pair,horizon,bid,days[^1].Start,Return(close,days[^2].Close),Return(close,days[^8].Close),Return(close,days[^31].Close),
            range.low,range.median,range.high,hits,trials,btcWeek);
    }

    public static async Task<MarketOutlook> Read(Exchange exchange,string asset,string preferred,int horizon,CancellationToken cancel)
    {
        var (markets,bids)=await exchange.PublicData(cancel);
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var pairs=new[]{preferred,"USD","EUR","USDT","USDC","BTC"}.Distinct().Select(q=>asset+"_"+q)
            .Where(s=>markets.TryGetValue(s,out var m) && m.Active && m.Base==asset &&
                bids.TryGetValue(s,out var b) && b.Bid>0 && new SpotQuote(b.Bid,b.Time,s).Fresh(now)).ToArray();
        if(pairs.Length==0)throw new DataException("outlookQuote");
        foreach(string pair in pairs)
        {
            var candles=await exchange.DailyCloses(pair,cancel);
            MarketOutlook result;
            try{result=Build(pair,horizon,bids[pair],candles,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());}
            catch(DataException e) when(e.Message=="outlookHistory"){continue;}
            if(asset=="BTC")return result with{BitcoinWeek=result.Week};
            // Benchmark in the same quote currency so the two returns are comparable.
            string benchmark="BTC_"+markets[pair].Quote;
            if(markets.TryGetValue(benchmark,out var btc) && btc.Active)
            {
                try
                {
                    var series=ClosedSessions(await exchange.DailyCloses(benchmark,cancel),DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if(series.Count>=8 && series[^1].Start==result.LastDay)
                        result=result with{BitcoinWeek=Return(series[^1].Close,series[^8].Close)};
                }
                catch(Exception ex) when(ex is ExchangeFailure or DataException){}
            }
            return result;
        }
        throw new DataException("outlookHistory");
    }
}
