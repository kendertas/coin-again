using System.IO;
using System.Net.Http;
using Portfolio;

partial class Tests
{
    static async Task OutlookTests(string[] args)
    {
        const long day=86_400_000;
        long today=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/day*day;
        var days=Enumerable.Range(0,120).Select(i=>new DailyClose(today-(120-i)*day,100m)).ToList();
        long now=today+3_600_000;
        var bid=new Price(101m,now);
        var flat=MarketOutlook.Build("BTC_USD",7,bid,days.Append(new(today,999m)).Reverse(),now);
        Check(flat is {Week:0,Month:0,Low:0,Median:0,High:0,Trials:47,Hits:47},"outlook excludes the open candle and checks only subsequent seven-day closes");
        var jumped=days.ToList();jumped[^1]=jumped[^1] with{Close=120};
        var surprise=MarketOutlook.Build("BTC_USD",1,bid,jumped,now);
        Check(surprise.Day==20 && surprise.Hits==surprise.Trials-1,"a last-day price jump misses the band fitted before it");
        Throws(()=>MarketOutlook.Build("BTC_USD",1,new(101,now-200_000),days,now),"stale quote blocks a market outlook");
        Throws(()=>MarketOutlook.Build("BTC_USD",7,bid,days.Where(d=>d.Start!=today-5*day),now),"a gap in recent daily history blocks the outlook");
        try{await LocalMarketModel.Interpret(flat,Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()),default);throw new Exception("missing model");}
        catch(DataException e){Check(e.Message=="outlookNoModel","missing local AI component is reported separately");}
        int option=Array.IndexOf(args,"--verify-local-model");
        if(option<0)return;
        var folder=Path.GetFullPath(args[option+1]);
        var live=await MarketOutlook.Read(new Exchange(new HttpClient()),"CRO","EUR",7,default);
        Check(live is {BitcoinWeek:not null,Trials:>0} && live.Low<=live.Median && live.Median<=live.High,"live CRO and Bitcoin history produce ordered scenario prices");
        var direction=await LocalMarketModel.Interpret(live,folder,default);
        Check(direction is "UP" or "DOWN" or "MIXED","Qwen CPU inference on current "+live.Pair+" candles returns "+direction);
        using var cancel=new CancellationTokenSource(30);
        try{await LocalMarketModel.Interpret(live,folder,cancel.Token);throw new Exception("cancel failed");}
        catch(OperationCanceledException){Check(true,"cancel stops native inference");}
    }
}
