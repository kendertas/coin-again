using System.Windows.Controls;

namespace Portfolio;

public partial class MainWindow
{
    bool checkingForecasts;
    DateTimeOffset nextForecastCheck;
    string forecastAsset="",forecastHorizon="",forecastModel="",forecastPrompt="";
    string manualAsset="";
    int manualDays=1;

    async Task CheckForecasts(bool manual=false)
    {
        if(checkingForecasts || wizard!="" || spotLifetime.IsCancellationRequested)return;
        var now=DateTimeOffset.UtcNow;
        if(!manual && now<nextForecastCheck)return;
        var profile=p;
        var due=profile.Forecasts.Where(f=>f.Actual==null && f.CloseTime<=now.ToUnixTimeMilliseconds()).ToList();
        if(due.Count==0){if(manual)Say(T("fcUpToDate"));return;}
        checkingForecasts=true;nextForecastCheck=now.AddMinutes(2);
        try
        {
            var prices=await Forecast.Resolve(due,now.ToUnixTimeMilliseconds(),async (pair,end,ct)=>{
                var price=await exchange.MinuteClose(pair,end,ct);
                await Task.Delay(100,ct);
                return price;
            },spotLifetime.Token);
            if(profile!=p || spotLifetime.IsCancellationRequested)return;
            var merged=p.Forecasts.Select(f=>f.Actual==null && prices.TryGetValue((f.Snapshot.Pair,f.CloseTime),out var n)
                ?f with{Actual=n}:f).ToList();
            if(prices.Count>0)store.SaveForecasts(p,merged);
            if(page=="forecasts")Draw();
            if(manual)Say(T(merged.Any(f=>f.Actual==null && f.CloseTime<=now.ToUnixTimeMilliseconds())?"fcMissingMinute":"fcUpToDate"));
        }
        catch(OperationCanceledException) when(spotLifetime.IsCancellationRequested){}
        catch(Exception){Say(T("fcCheckError"));}
        finally{checkingForecasts=false;}
    }

    void ForecastPage()
    {
        var holdings=DailyForecasts.Assets(p);
        if(manualAsset!="*" && !holdings.Any(h=>h.Asset==manualAsset))manualAsset=holdings.FirstOrDefault().Asset??"";
        var actions=new WrapPanel();
        void Field(string key,Control picker){
            var group=new StackPanel();group.Children.Add(Text(T(key),12));group.Children.Add(picker);actions.Children.Add(group);
        }
        Field("asset",Select(holdings.Select(h=>(h.Asset,h.Asset+" / "+h.Quote)).Append(("*",T("fcAllAssets",holdings.Count))),
            manualAsset,s=>manualAsset=s));
        Field("outlookHorizon",Select([("1",T("outlookDay")),("7",T("outlookWeek"))],manualDays.ToString(),s=>manualDays=s=="7"?7:1));
        var run=Button("fcGenerate",()=>{OpenOutlook(holdings,manualAsset,manualDays);Draw();},true);
        run.VerticalAlignment=System.Windows.VerticalAlignment.Bottom;run.IsEnabled=holdings.Count>0;
        actions.Children.Add(run);content.Children.Add(actions);
        var method=ForecastMethod.Selected(p,languages);
        content.Children.Add(Text(T("fcManualMethod",method.Provider=="ChatGPT"?"ChatGPT":T("fcLocal"),T("fc"+method.Recipe)),13));
        if(holdings.Count==0)content.Children.Add(Text(T("fcNoAssets"),13));
        DailyControls();
        var all=p.Forecasts;
        var filters=new WrapPanel();
        void Filter(string key,IEnumerable<(string,string)> options,string selected,Action<string> change)
        {
            var items=options.Distinct().OrderBy(x=>x.Item2).Prepend(("",T("fcAll"))).ToList();
            var group=new StackPanel{Margin=new(0,4,10,5)};
            group.Children.Add(Text(T(key),12));group.Children.Add(Select(items,items.Any(i=>i.Item1==selected)?selected:"",s=>{change(s);Draw();}));
            filters.Children.Add(group);
        }
        string Asset(Forecast f)=>f.Snapshot.Pair.Split('_')[0];
        string Period(Forecast f)=>T(f.Snapshot.Horizon==1?"outlookDay":"outlookWeek");
        if(!all.Any(f=>Asset(f)==forecastAsset))forecastAsset="";
        if(!all.Any(f=>f.Model==forecastModel))forecastModel="";
        if(!all.Any(f=>f.Instruction==forecastPrompt))forecastPrompt="";
        Filter("asset",all.Select(f=>(Asset(f),Asset(f))),forecastAsset,s=>forecastAsset=s);
        Filter("outlookHorizon",[("1",T("outlookDay")),("7",T("outlookWeek"))],forecastHorizon,s=>forecastHorizon=s);
        Filter("fcModel",all.Select(f=>(f.Model,f.Model)),forecastModel,s=>forecastModel=s);
        Filter("fcPrompt",all.Select(f=>(f.Instruction,T("fc"+f.Recipe)+" · "+(f.Instruction.Length>38?f.Instruction[..38]+"…":f.Instruction))),forecastPrompt,s=>forecastPrompt=s);
        content.Children.Add(filters);content.Children.Add(Button("fcCheck",()=>_ = CheckForecasts(true)));
        var rows=all.Where(f=>(forecastAsset=="" || Asset(f)==forecastAsset) && (forecastModel=="" || f.Model==forecastModel) &&
            (forecastPrompt=="" || f.Instruction==forecastPrompt) && (forecastHorizon=="" || f.Snapshot.Horizon.ToString()==forecastHorizon))
            .OrderByDescending(f=>f.Issued).ToList();
        int judged=rows.Count(f=>f.Correct.HasValue),hits=rows.Count(f=>f.Correct==true);
        content.Children.Add(Card(Text(T("fcScore",hits,judged,judged==0?"—":((decimal)hits/judged).ToString("P1",Culture),
            rows.Count(f=>f.Direction=="MIXED"),rows.Count(f=>f.Actual==null && f.Direction!="MIXED")),17,bold:true)));
        var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string Outcome(Forecast f)=>f.Actual==null?T(f.CloseTime<=now?"fcWaitingData":"fcPending"):
            T(f.Correct==null?"fcAbstain":f.Correct.Value?"fcHit":"fcMiss");
        GridData(["pair","outlookHorizon","fcIssued","fcDue","fcDirection","fcStart","fcFinal","status","fcModel","fcPrompt","dailyOrigin"],
            rows.Select(f=>new[]{f.Snapshot.Pair,Period(f),Date(f.Issued),Date(f.CloseTime),T("outlook"+f.Direction),
            N(f.Snapshot.Bid.Bid),N(f.Actual),Outcome(f),f.Provider+" · "+f.Model,f.Instruction,T(f.AutomaticDay.HasValue?"dailyAuto":"dailyManual")}),"fcEmpty",460);
    }
}

