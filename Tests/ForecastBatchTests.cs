using System.Collections.Concurrent;
using System.IO;
using Portfolio;

partial class Tests
{
    static async Task ForecastBatchTests(string path)
    {
        var assets=new[]{"ADA","BTC","ETH","SOL","XRP"};
        var local=DateTime.Now;
        var store=new Store(Path.Combine(path,"parallel-forecast"));
        var profile=new Profile{DailyEnabled=true,DailyHour=0,DailyMethod=new("Local","balanced","test"),
            Wallet=new(123,"wallet","EUR",5,assets.Select(a=>new WebHolding(a,1,1)).ToList())};
        var started=new ConcurrentQueue<(string,int)>();
        var gates=assets.ToDictionary(a=>a,_=>new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        var fourth=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task<Forecast> Predict(string asset,string quote,int h,ForecastMethod method,CancellationToken ct){
            started.Enqueue((asset,h));
            if(asset=="SOL")fourth.TrySetResult();
            await gates[asset].Task.WaitAsync(ct);
            var now=DateTimeOffset.Now.ToUnixTimeMilliseconds();
            var data=new MarketOutlook(asset+"_"+quote,h,new(1,now),now,1,1,1,1,1,2,4,8,null);
            return Forecast.Issue(data,now,method.Provider,"test",method.Recipe,method.Instruction,"MIXED");
        }
        var daily=DailyForecasts.Run(profile,store,local,Predict,limit.Token,()=>local);
        Check(started.ToArray().SequenceEqual(assets.Take(3).Select(a=>(a,1))),"three distinct assets begin before any provider response");
        gates["BTC"].SetResult();
        await fourth.Task.WaitAsync(limit.Token);
        Check(!gates["ADA"].Task.IsCompleted && !gates["ETH"].Task.IsCompleted && started.Contains(("BTC",7)) &&
            !started.Contains(("XRP",1)),"next asset starts as soon as one finishes its horizons while two others are still running");
        int otherCalls=0;
        var other=ForecastBatch.Run(new[]{1},(_,_)=>{Interlocked.Increment(ref otherCalls);return Task.FromResult(true);},limit.Token);
        Check(otherCalls==0,"manual and scheduled forecasts share the three slots");
        foreach(var gate in gates.Values)gate.TrySetResult();
        await Task.WhenAll(daily,other).WaitAsync(limit.Token);
        var saved=store.Load();
        Check(otherCalls==1 && saved.Forecasts.Count==10 && saved.Forecasts.Select(f=>(f.Snapshot.Pair,f.Snapshot.Horizon)).Distinct().Count()==10 &&
            saved.DailyAttempts.Values.All(n=>n==1),"overlapping completions persist both horizons once per asset in the encrypted store");
        using var stop=new CancellationTokenSource();
        int calls=0;
        var interrupted=ForecastBatch.Run(assets,async(_,ct)=>{
            Interlocked.Increment(ref calls);await Task.Delay(Timeout.Infinite,ct);return true;
        },stop.Token);
        stop.Cancel();
        try{await interrupted;throw new Exception("batch ignored cancellation");}catch(OperationCanceledException){}
        Check(calls==3,"cancel stops the in-flight analyses and leaves the queue untouched");
    }
}
