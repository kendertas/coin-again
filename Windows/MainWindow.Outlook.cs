using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Portfolio;

public partial class MainWindow
{
    void OpenOutlook(IEnumerable<(string Asset,string Quote)> holdings,string? startAsset=null,int startDays=1)
    {
        var choices=holdings.Distinct().OrderBy(x=>x.Asset).ThenBy(x=>x.Quote).ToList();
        var window=new Window{Owner=this,Title=T("outlookTitle"),Width=780,Height=720,MinWidth=480,MinHeight=400,
            MaxHeight=SystemParameters.WorkArea.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel{Margin=new(20)};
        window.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(Text(T("outlookTitle"),24,bold:true));
        panel.Children.Add(Text(T("outlookIntro"),14));
        var controls=new WrapPanel{Margin=new(0,8,0,8)};
        ComboBox Pick(string title,string[] items)
        {
            var col=new StackPanel{Margin=new(0,0,12,0)};
            col.Children.Add(Text(T(title),13));
            var box=new ComboBox{ItemsSource=items,SelectedIndex=0,MinWidth=125};
            col.Children.Add(box);controls.Children.Add(col);return box;
        }
        var coin=Pick("asset",choices.Select(x=>x.Asset+" / "+x.Quote).Append(T("fcAllAssets",choices.Count)).ToArray());
        coin.IsEnabled=choices.Count>0;
        coin.SelectedIndex=startAsset=="*"?choices.Count:Math.Max(0,choices.FindIndex(c=>c.Asset==startAsset));
        var horizon=Pick("outlookHorizon",[T("outlookDay"),T("outlookWeek")]);
        horizon.SelectedIndex=startDays==7?1:0;
        var provider=Pick("fcProvider",[T("fcLocal"),"ChatGPT"]);
        var local=Path.Combine(AppContext.BaseDirectory,"MarketAI");
        var cloud=Path.Combine(AppContext.BaseDirectory,"ChatGPT");
        var credentials=Path.Combine(directory,"ChatGPT");
        provider.SelectedIndex=p.ForecastProvider=="ChatGPT" || p.ForecastProvider=="" && !File.Exists(Path.Combine(local,"model.gguf"))?1:0;
        string[] recipes=["balanced","trend","benchmark","custom"];
        var recipe=Pick("fcPrompt",recipes.Select(r=>T("fc"+r)).ToArray());
        recipe.SelectedIndex=Math.Max(0,Array.IndexOf(recipes,p.ForecastRecipe));
        panel.Children.Add(controls);
        var account=new StackPanel();
        panel.Children.Add(account);account.Children.Add(Text(T("fcPrivacy"),13));
        var connection=Text("",13);account.Children.Add(connection);
        var accountActions=new WrapPanel();account.Children.Add(accountActions);
        var connect=new Button{Content=T("fcConnect")};accountActions.Children.Add(connect);
        var disconnect=new Button{Content=T("fcDisconnect")};accountActions.Children.Add(disconnect);
        accountActions.Children.Add(Button("fcUsage",()=>Open("https://chatgpt.com/settings/usage")));
        var focus=Text("",14);panel.Children.Add(focus);
        var savedPrompts=new ComboBox{ItemsSource=p.SavedForecastPrompts,MaxWidth=550,HorizontalAlignment=HorizontalAlignment.Left};
        panel.Children.Add(savedPrompts);
        var custom=new TextBox{Text=p.CustomForecastPrompt,MaxLength=600,MinHeight=48,TextWrapping=TextWrapping.Wrap,
            AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Children.Add(custom);
        string Recipe()=>recipes[recipe.SelectedIndex];
        string Instruction()=>Recipe()=="custom"?custom.Text.Trim():T("fcText"+Recipe());
        bool Preferences()
        {
            p.ForecastProvider=provider.SelectedIndex==0?"Local":"ChatGPT";p.ForecastRecipe=Recipe();p.CustomForecastPrompt=custom.Text;
            if(Recipe()=="custom" && Instruction().Length>0 && !p.SavedForecastPrompts.Contains(Instruction()))
                savedPrompts.ItemsSource=p.SavedForecastPrompts=[..p.SavedForecastPrompts,Instruction()];
            savedPrompts.Visibility=Recipe()=="custom" && p.SavedForecastPrompts.Count>0?Visibility.Visible:Visibility.Collapsed;
            return Save();
        }
        var actions=Row();panel.Children.Add(actions);
        var status=Text("",14);panel.Children.Add(status);
        var results=new StackPanel();panel.Children.Add(results);
        var analyze=new Button{Content=T("outlookRun"),IsEnabled=choices.Count>0};actions.Children.Add(analyze);
        var stop=new Button{Content=T("outlookStop"),IsEnabled=false};actions.Children.Add(stop);
        actions.Children.Add(Button("fcSavePrompt",()=>status.Text=T(Preferences()?"saved":"storageError")));
        CancellationTokenSource? active=null;
        using var lifetime=new CancellationTokenSource();
        stop.Click+=(_,_)=>active?.Cancel();
        window.Closed+=(_,_)=>{active?.Cancel();lifetime.Cancel();};
        void Clear(){results.Children.Clear();status.Text="";}
        void Controls(bool running)
        {
            controls.IsEnabled=actions.Children[2].IsEnabled=savedPrompts.IsEnabled=custom.IsEnabled=accountActions.IsEnabled=!running;
            analyze.IsEnabled=!running && choices.Count>0;
            stop.IsEnabled=running;
        }
        bool accountChecked=false;
        int revision=0;
        async Task Account(string action)
        {
            if(action!="status" && active!=null)return;
            int current=++revision;
            using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            if(action!="status"){active=request;Controls(true);connection.Text=T("fcConnecting");}
            try{
                var session=await ChatGptMarket.Run(action,cloud,credentials,request.Token);
                if(current!=revision || request.IsCancellationRequested)return;
                accountChecked=true;
                connection.Text=T(session.Sharing?"fcConnected":session.Connected?"fcEligibility":"fcSignIn");
                disconnect.IsEnabled=session.Connected || session.Sharing;
                if(action=="connect" && session.Sharing && !Preferences())status.Text=T("storageError");
            }
            catch(OperationCanceledException){}
            catch(DataException e){if(current==revision && window.IsVisible)connection.Text=T(e.Message);}
            catch(Exception){if(current==revision && window.IsVisible)connection.Text=T("fcCloudError");}
            finally{if(action!="status"){active=null;if(window.IsVisible)Controls(false);}}
        }
        void Options()
        {
            bool remote=provider.SelectedIndex==1;
            account.Visibility=remote?Visibility.Visible:Visibility.Collapsed;
            focus.Text=Recipe()=="custom"?T("fcCustomHint"):Instruction();
            custom.Visibility=Recipe()=="custom"?Visibility.Visible:Visibility.Collapsed;
            savedPrompts.Visibility=Recipe()=="custom" && p.SavedForecastPrompts.Count>0?Visibility.Visible:Visibility.Collapsed;
            if(remote && window.IsLoaded && !accountChecked)_=Account("status");
        }
        connect.Click+=async (_,_)=>await Account("connect");
        savedPrompts.SelectionChanged+=(_,_)=>{if(savedPrompts.SelectedItem is string s)custom.Text=s;};
        disconnect.Click+=async (_,_)=>await Account("disconnect");
        provider.SelectionChanged+=(_,_)=>{Clear();Options();};recipe.SelectionChanged+=(_,_)=>{Clear();Options();};
        Options();window.Loaded+=(_,_)=>Options();
        coin.SelectionChanged+=(_,_)=>Clear();horizon.SelectionChanged+=(_,_)=>Clear();
        analyze.Click+=async (_,_)=>{
            if(active!=null || choices.Count==0)return;
            string instruction=Instruction();
            if(instruction.Length==0){status.Text=T("fcCustomHint");return;}
            if(!Preferences()){status.Text=T("storageError");return;}
            using var request=new CancellationTokenSource();
            active=request;
            Clear();Controls(true);
            bool batch=coin.SelectedIndex==choices.Count;
            var selected=batch?choices:[choices[coin.SelectedIndex]];
            bool remote=provider.SelectedIndex==1;
            var method=new ForecastMethod(remote?"ChatGPT":"Local",Recipe(),instruction);
            int days=horizon.SelectedIndex==0?1:7,saved=0,finished=0;
            var running=new HashSet<string>();
            void Progress()=>status.Text=T("fcBatchRunning",finished,selected.Count,string.Join(", ",running));
            try
            {
                await ForecastBatch.Run(selected,async(holding,token)=>{
                    var (asset,preferred)=holding;
                    running.Add(asset);
                    bool dataShown=false;
                    try{
                        if(batch)Progress();else status.Text=T("outlookFetching");
                        var d=await MarketOutlook.Read(exchange,asset,preferred,days,token);
                        token.ThrowIfCancellationRequested();
                        if(!batch)ShowScenario(d);
                        dataShown=true;
                        if(!batch)status.Text=T(remote?"fcThinking":"outlookThinking");
                        var forecast=await manualPrediction(method,d,token);
                        token.ThrowIfCancellationRequested();
                        try{store.SaveForecasts(p,[..p.Forecasts,forecast]);}
                        catch{throw new DataException("storageError");}
                        saved++;
                        if(page=="portfolio")paintSpot?.Invoke();
                        string period=T(days==1?"outlookDay":"outlookWeek");
                        results.Children.Add(Card(Text(forecast.Snapshot.Pair+" · "+T("outlookInterpretation",T("outlook"+forecast.Direction),period),17,bold:true)));
                        if(!batch)status.Text=T("fcSaved",Date(forecast.CloseTime),forecast.Model);
                    }
                    catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                    catch(Exception ex){
                        string key=ex is DataException?ex.Message:dataShown?(remote?"fcCloudError":"outlookModelError"):"outlookUnavailable";
                        string reason=T(key);
                        results.Children.Add(Text(asset+" · "+reason,14,"#873E30"));
                        if(!batch || key is "storageError" or "fcSignIn" or "fcEligibility" or "fcLimit" or "fcNoModels" or "fcCloudMissing" or "outlookNoModel")return false;
                    }
                    finally{
                        running.Remove(asset);finished++;
                        if(batch && window.IsVisible)Progress();
                    }
                    return true;
                },request.Token);
                if(batch)status.Text=T("fcBatchDone",saved,selected.Count);
                else if(saved==0)status.Text="";
            }
            catch(OperationCanceledException){if(window.IsVisible)status.Text=T("outlookCancelled")+" "+T("fcBatchDone",saved,selected.Count);}
            finally{active=null;if(window.IsVisible)Controls(false);}
        };
        void ShowScenario(MarketOutlook d)
        {
                string unit=d.Pair.Split('_')[1];
                string pct(decimal n)=>n.ToString("+0.00;-0.00;0.00",Culture)+"%";
                string amount(decimal n)=>n.ToString("G8",Culture)+" "+unit;
                string projected(decimal n)=>amount(d.Bid.Bid*(1+n/100))+" ("+pct(n)+")";
                results.Children.Add(Text(T("outlookMarket",d.Pair,amount(d.Bid.Bid),DateTimeOffset.FromUnixTimeMilliseconds(d.Bid.Time).ToLocalTime().ToString("G",Culture)),16,bold:true));
                results.Children.Add(Text(T("outlookReturns",DateTimeOffset.FromUnixTimeMilliseconds(d.LastDay).UtcDateTime.ToString("d",Culture),
                    pct(d.Day),pct(d.Week),pct(d.Month),d.BitcoinWeek is {} btc?pct(btc):"—"),14));
                string period=T(d.Horizon==1?"outlookDay":"outlookWeek");
                results.Children.Add(Text(T("outlookPrices",period),18,bold:true));
                results.Children.Add(Text(T("outlookBand",projected(d.Low),projected(d.Median),projected(d.High)),15));
                results.Children.Add(Text(T("outlookMethod",d.Hits,d.Trials),13));
        }
        if(startAsset!=null && choices.Count>0){
            void Begin(object? sender,EventArgs e){
                window.ContentRendered-=Begin;analyze.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }
            window.ContentRendered+=Begin;
        }
        window.ShowDialog();
    }
}
