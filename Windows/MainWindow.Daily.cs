using System.Windows;
using System.Windows.Controls;

namespace Portfolio;

public partial class MainWindow
{
    DateTime nextDaily;
    CancellationTokenSource? activeDaily;
    async Task RunDailyIfDue()
    {
        if(wizard!="" || activeDaily!=null || !p.DailyEnabled || DateTime.Now<nextDaily || spotLifetime.IsCancellationRequested)return;
        nextDaily=DateTime.Now.AddMinutes(2);
        using var run=CancellationTokenSource.CreateLinkedTokenSource(spotLifetime.Token);
        activeDaily=run;
        int previous=p.Forecasts.Count,logCount=p.Log.Count;
        try{await DailyForecasts.Generate(p,store,exchange,directory,run.Token);}
        catch(OperationCanceledException) when(run.IsCancellationRequested){}
        catch(Exception){Say(T("storageError"));}
        finally{
            activeDaily=null;
            if(IsLoaded && !spotLifetime.IsCancellationRequested && page=="portfolio" && p.Forecasts.Count!=previous)paintSpot?.Invoke();
            if(IsLoaded && !spotLifetime.IsCancellationRequested && (page=="forecasts" && p.Forecasts.Count!=previous || page=="log" && logCount!=p.Log.Count))Draw();
        }
    }

    void DailyControls()
    {
        var box=new StackPanel();
        box.Children.Add(Text(T("dailyTitle"),18,bold:true));
        box.Children.Add(Text(T("dailyHelp"),13));
        var selected=ForecastMethod.Selected(p,languages);
        string Name(ForecastMethod method)=>method.Provider=="Local"?T("fcLocal"):"ChatGPT";
        if(p.DailyEnabled && p.DailyMethod is {} active){
            int count=p.Forecasts.Count(f=>f.AutomaticDay==DateOnly.FromDateTime(DateTime.Today));
            box.Children.Add(Text(T("dailyActive",p.DailyHour.ToString("00"),Name(active),T("fc"+active.Recipe),count),14,bold:true));
        }
        else box.Children.Add(Text(T("dailyOff"),14));
        box.Children.Add(Text(T("dailySelected",Name(selected),selected.Instruction),13));
        var row=new WrapPanel();
        row.Children.Add(Text(T("dailyHour"),14));
        var hour=new ComboBox{ItemsSource=Enumerable.Range(0,24).Select(h=>h.ToString("00")+":00"),SelectedIndex=Math.Clamp(p.DailyHour,0,23),MinWidth=80};
        row.Children.Add(hour);
        row.Children.Add(Button("dailyMethod",()=>{OpenOutlook(DailyForecasts.Assets(p));Draw();}));
        void Apply(bool enabled){
            var method=ForecastMethod.Selected(p,languages);
            if(enabled && method.Instruction.Length==0){Say(T("fcCustomHint"));return;}
            var old=p.Copy();var next=p.Copy();
            next.DailyEnabled=enabled;next.DailyHour=hour.SelectedIndex;next.DailyMethod=method;
            if(enabled && (old.DailyMethod!=method || !old.DailyEnabled)){
                next.DailyRetryAfter=0;next.DailyAttempts=[];
            }
            try{
                DailyTask.Configure(DailyTask.Name,Environment.ProcessPath!,next.DailyHour,enabled);
                try{store.Save(next);}
                catch{
                    DailyTask.Configure(DailyTask.Name,Environment.ProcessPath!,old.DailyHour,old.DailyEnabled);
                    throw;
                }
            }catch(Exception e){Say(T("dailyConfigError",e.GetBaseException().Message));return;}
            activeDaily?.Cancel();
            p.DailyEnabled=enabled;p.DailyHour=next.DailyHour;p.DailyMethod=method;
            p.DailyRetryAfter=next.DailyRetryAfter;p.DailyAttempts=next.DailyAttempts;
            nextDaily=DateTime.MinValue;Draw();if(enabled)_=RunDailyIfDue();
        }
        row.Children.Add(Button(p.DailyEnabled?"dailyUpdate":"dailyEnable",()=>Apply(true),true));
        if(p.DailyEnabled)row.Children.Add(Button("dailyDisable",()=>Apply(false)));
        box.Children.Add(row);content.Children.Add(Card(box));
    }
}
