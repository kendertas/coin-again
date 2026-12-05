using System.IO;
using System.Net.Http;
namespace Portfolio;

public sealed record ForecastMethod(string Provider,string Recipe,string Instruction)
{
    public static ForecastMethod Selected(Profile p,Languages lang)
    {
        string provider=p.ForecastProvider;
        if(provider is not ("Local" or "ChatGPT"))
            provider=File.Exists(Path.Combine(AppContext.BaseDirectory,"MarketAI","model.gguf"))?"Local":"ChatGPT";
        string recipe=p.ForecastRecipe is "trend" or "benchmark" or "custom"?p.ForecastRecipe:"balanced";
        return new(provider,recipe,recipe=="custom"?p.CustomForecastPrompt.Trim():lang.Get(p.Language,"fcText"+recipe));
    }
    public async Task<Forecast> Predict(MarketOutlook data,string directory,CancellationToken cancel)
    {
        if(Instruction.Length==0)throw new DataException("fcCustomHint");
        string label,model;
        if(Provider=="ChatGPT"){
            var response=await ChatGptMarket.Run("forecast",Path.Combine(AppContext.BaseDirectory,"ChatGPT"),
                Path.Combine(directory,"ChatGPT"),cancel,ForecastPrompt.Input(data,Instruction));
            model=response.Model??throw new DataException("fcCloudError");label=response.Label??"";
        }else{
            label=await LocalMarketModel.Interpret(data,Path.Combine(AppContext.BaseDirectory,"MarketAI"),cancel,Instruction);
            model="Qwen2.5-0.5B-Instruct Q4";
        }
        cancel.ThrowIfCancellationRequested();
        return Forecast.Issue(data,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),Provider,model,Recipe,Instruction,label);
    }
}

public static class DailyForecasts
{
    public static List<(string Asset,string Quote)> Assets(Profile profile)
    {
        var book=profile.ActiveJournal;
        var wallet=profile.ShowTokenCsv?null:profile.Wallet;
        string preferred=profile.Fx.Display!=""?profile.Fx.Display:profile.Fx.Import;
        string fallback=preferred!=""?preferred:wallet?.Currency??"USD";
        // Quantities do not depend on the availability of a display-currency conversion.
        var held=book.Positions(fallback).GroupBy(p=>p.Market.Base)
            .ToDictionary(g=>g.Key,g=>(Quantity:g.Sum(p=>p.Quantity),
                Quote:preferred!=""?preferred:g.Select(p=>p.Market.Quote).Order(StringComparer.Ordinal).First()));
        foreach(var group in (wallet?.Holdings??[]).GroupBy(h=>h.Asset)){
            if(group.Count()==1)held[group.Key]=(group.First().Quantity,preferred!=""?preferred:wallet!.Currency);
        }
        return held.Where(kv=>kv.Value.Quantity>0 && WebTradeParser.IsAsset(kv.Key))
            .OrderBy(kv=>kv.Key,StringComparer.Ordinal).Select(kv=>(kv.Key,kv.Value.Quote)).ToList();
    }

    public static List<(string Asset,string Quote,int Horizon)> Jobs(Profile profile,DateOnly day)
    {
        var done=profile.Forecasts.Where(f=>f.AutomaticDay==day)
            .Select(f=>(f.Snapshot.Pair.Split('_')[0],f.Snapshot.Horizon)).ToHashSet();
        return Assets(profile).SelectMany(l=>new[]{1,7}.Where(h=>!done.Contains((l.Asset,h)))
                .Select(h=>(l.Asset,l.Quote,h))).ToList();
    }

    public static async Task<int> Run(Profile p,Store store,DateTime local,
        Func<string,string,int,ForecastMethod,CancellationToken,Task<Forecast>> predict,CancellationToken cancel,
        Func<DateTime>? clock=null)
    {
        clock??=()=>DateTime.Now;
        if(!p.DailyEnabled || p.DailyMethod is not {} method || local.Hour<p.DailyHour)return 0;
        var day=DateOnly.FromDateTime(local);
        var jobs=Jobs(p,day);
        if(jobs.Count==0)return 0;
        if(p.AttemptDay!=day){p.AttemptDay=day;p.DailyAttempts=[];p.DailyRetryAfter=0;}
        if(p.DailyRetryAfter>new DateTimeOffset(local).ToUnixTimeMilliseconds())return 0;
        int failures=0;
        var stateLock=new object();
        var assets=jobs.GroupBy(j=>j.Asset).ToList();
        bool due()=>p.DailyEnabled && DateOnly.FromDateTime(clock())==day;
        await ForecastBatch.Run(assets,async(group,token)=>{
            foreach(var (asset,quote,horizon) in group){
                lock(stateLock){
                    token.ThrowIfCancellationRequested();
                    if(!due())return false;
                    string key=asset+"/"+horizon;
                    int attempts=p.DailyAttempts.GetValueOrDefault(key);
                    if(attempts>=3)continue;
                    p.DailyAttempts[key]=attempts+1;
                    store.Save(p); // Reserve the attempt before invoking the provider.
                }
                Forecast prediction;
                try{prediction=await predict(asset,quote,horizon,method,token);}
                catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                catch(Exception e){
                    string reason=e is DataException?e.Message:e is ExchangeFailure api?api.Description:e.GetType().Name;
                    lock(stateLock){
                        p.Record(LogEntry.Now("Coin Again","dailyFailure",asset,horizon.ToString(),reason));
                        failures++;
                        p.DailyRetryAfter=new DateTimeOffset(clock().AddMinutes(30)).ToUnixTimeMilliseconds();
                        store.Save(p);
                    }
                    if(reason is "fcEligibility" or "fcSignIn" or "fcLimit" or "outlookNoModel" or "fcCloudMissing")return false;
                    continue;
                }
                lock(stateLock){
                    token.ThrowIfCancellationRequested();
                    if(!due())return false;
                    store.SaveForecasts(p,[..p.Forecasts,prediction with{AutomaticDay=day}]);
                }
            }
            return true;
        },cancel);
        return failures;
    }
    public static Task<int> Generate(Profile profile,Store store,Exchange feed,string directory,CancellationToken token)=>
        Run(profile,store,DateTime.Now,async(asset,quote,horizon,method,ct)=>{
            var market=await MarketOutlook.Read(feed,asset,quote,horizon,ct);
            return await method.Predict(market,directory,ct);
        },token);
}
