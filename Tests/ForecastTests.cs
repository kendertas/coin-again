using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Portfolio;

partial class Tests
{
    static async Task ForecastTests(string path,string[] args)
    {
        const long issued=1_780_000_019_550;
        var snap=new MarketOutlook("CRO_USD",1,new(10,issued),issued,1,2,3,-4,1,9,3,7,2);
        var up=Forecast.Issue(snap,issued,"ChatGPT","test-model","custom","Watch Bitcoin","UP");
        var down=Forecast.Issue(snap with{Horizon=7},issued,"Local","Qwen","trend","Trend","DOWN");
        var mixed=Forecast.Issue(snap,issued,"Local","Qwen","trend","Trend","MIXED");
        Check(up.CloseTime>=up.Due && up.CloseTime-up.Due<60_000 && up.CloseTime%60_000==0 &&
            down.Due-up.Due==6*86_400_000L,"deadline is rounded up to first completed minute at 1 or 7 days");
        Check((up with{Actual=11}).Correct==true && (down with{Actual=9}).Correct==true &&
            (up with{Actual=10}).Correct==false && (down with{Actual=12}).Correct==false &&
            (mixed with{Actual=11}).Correct==null && up.Correct==null,"accuracy counts hits, misses and flat prices and excludes pending calls and abstentions");
        Throws(()=>Forecast.Issue(snap,issued+400_000,"Local","Qwen","trend","","UP"),"expired baseline cannot enter a forecast");
        Throws(()=>Forecast.Issue(snap,issued,"Local","Qwen","trend","","xyz"),"unstructured answer cannot enter the score");
        int requests=0;
        var exchange=new Exchange(new HttpClient(new Handler(req=>{
            requests++;var query=req.RequestUri!.Query;
            Check(query.Contains("instrument_name=CRO_USD") && query.Contains("start_ts="+(up.CloseTime-60_000)) &&
                query.Contains("end_ts="+(up.CloseTime-1)) && query.Contains("timeframe=1m"),"maturity lookup requests exact historic minute and pair");
            return Task.FromResult(Reply(new{instrument_name="CRO_USD",data=new[]{new{t=up.CloseTime-60_000,c="11.53"}}}));
        })));
        var early=await Forecast.Resolve([up],up.CloseTime-1,exchange.MinuteClose,default);
        var close=await Forecast.Resolve([up,mixed,down],up.CloseTime+1,exchange.MinuteClose,default);
        Check(early.Count==0 && requests==1 && close[(snap.Pair,up.CloseTime)]==11.53m,"late verification groups duplicate market observations and ignores unexpired horizons");
        var wrong=new Exchange(new HttpClient(new Handler(_=>Task.FromResult(Reply(new{data=new[]{new{t=up.CloseTime,c="12"}}})))));
        Check(await wrong.MinuteClose(snap.Pair,up.CloseTime,default)==null,"a newer candle is never substituted for an unavailable close");
        Check((await Forecast.Resolve([up with{Actual=11.53m}],down.CloseTime,exchange.MinuteClose,default)).Count==0 && requests==1,"verified forecasts are immutable on repeat checks");
        var store=new Store(Path.Combine(path,"forecast-profile"));var profile=new Profile{WebEnabled=true};
        store.SaveForecasts(profile,[up,down,mixed]);var reopened=store.Load();
        Check(reopened.Forecasts.SequenceEqual(profile.Forecasts),"forecast inputs, prompts, model IDs and dates survive encrypted restart");
        if(args.Contains("--public")){
            long minute=DateTimeOffset.UtcNow.AddDays(-7).ToUnixTimeMilliseconds()/60_000*60_000;
            Check(await new Exchange(new HttpClient()).MinuteClose("BTC_USD",minute,default)>0,"live lookup retrieves exact historic close seven days later");
        }
        int cloud=Array.IndexOf(args,"--verify-chatgpt");
        if(cloud<0)return;
        var module=Path.GetFullPath(args[cloud+1]);var storage=Path.Combine(path,"chat-session");
        Check(!(await ChatGptMarket.Run("status",module,storage,default)).Sharing,"packaged official SDK runs without preinstalled Node or local AI");
        try{await ChatGptMarket.Run("forecast",module,storage,default,"test");throw new Exception("signed out");}
        catch(DataException e){Check(e.Message=="fcSignIn","no cloud request can be sent while signed out");}
        // This synthetic SDK migration fixture never invokes the network.
        var fixture=new{version=2,profiles=new[]{new{id="test",label="Test",status="connected",clientId="unit_test",version=1,
            savedAt=DateTimeOffset.UtcNow,scopes=new[]{"chatgpt.tokens.use.direct"},credentials=new{accessToken="fixture-local-only",expiresAt=issued+1_000_000_000_000L}}},
            activeProfileId="test",pendingRegistrations=Array.Empty<object>()};
        var authFile=Path.Combine(storage,"chatgpt-auth.json");File.WriteAllText(authFile,JsonSerializer.Serialize(fixture));
        Check((await ChatGptMarket.Run("status",module,storage,default)).Sharing && !File.ReadAllText(authFile).Contains("fixture-local-only") &&
            (await ChatGptMarket.Run("status",module,storage,default)).Sharing,"SDK can encrypt, reload and identify a token-sharing profile via Windows DPAPI");
        var info=new System.Diagnostics.ProcessStartInfo(Path.Combine(module,"node.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
        info.ArgumentList.Add("--require");info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"CloudFixture.cjs"));
        info.ArgumentList.Add(Path.Combine(module,"bridge.cjs"));
        using var proc=System.Diagnostics.Process.Start(info)!;
        await proc.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{directory=storage,action="forecast",input=ForecastPrompt.Input(snap,"fixture focus"),rules=ForecastPrompt.Rules}));
        var output=proc.StandardOutput.ReadToEndAsync();await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(25));
        var result=JsonDocument.Parse(await output).RootElement;
        Check(result.TryGetProperty("label",out var label) && label.GetString()=="DOWN" && result.GetProperty("model").GetString()=="fixture-model","packaged SDK discovers a model and reads a completed simulated Responses stream with the selected prompt");
    }
}

