using System.IO;
using System.Windows;
namespace Portfolio;
public static class Program
{
    [STAThread] public static int Main(string[] args)
    {
        bool worker=args.Contains("--daily-forecasts",StringComparer.Ordinal);
        const string workerEvent=@"Local\CoinAgainDailyYield";
        using var mutex=new Mutex(false,@"Local\CoinAgainPortfolioDesktop");
        bool acquired;
        try{acquired=mutex.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
        bool widgetOnly=args.Contains("--widget",StringComparer.Ordinal);
        const string mainSignal=@"Local\CoinAgainOpenMain", widgetSignal=@"Local\CoinAgainOpenWidget";
        if(!acquired){
            if(worker)return 0;
            for(int i=0;i<60;i++){
                if(EventWaitHandle.TryOpenExisting(widgetOnly?widgetSignal:mainSignal,out var gui)){
                    using(gui)gui.Set();return 0;
                }
                if(EventWaitHandle.TryOpenExisting(workerEvent,out var running)){using(running)running.Set();break;}
                Thread.Sleep(50);
            }
            try{acquired=mutex.WaitOne(TimeSpan.FromSeconds(30));}catch(AbandonedMutexException){acquired=true;}
            if(!acquired)return 1;
        }
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CoinAgain");
        var store=new Store(dir);
        if(worker){
            using var interrupt=new EventWaitHandle(false,EventResetMode.ManualReset,workerEvent);
            using var stop=new CancellationTokenSource();
            var listener=ThreadPool.RegisterWaitForSingleObject(interrupt,(_,_)=>stop.Cancel(),null,Timeout.Infinite,true);
            try{
                var profile=store.Load();
                if(!profile.DailyEnabled)return 0;
                using var http=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(25)};
                var feed=new Exchange(http);
                int errors=DailyForecasts.Generate(profile,store,feed,dir,stop.Token).GetAwaiter().GetResult();
                var prices=Forecast.Resolve(profile.Forecasts,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),feed.MinuteClose,stop.Token).GetAwaiter().GetResult();
                if(prices.Count>0)store.SaveForecasts(profile,profile.Forecasts.Select(f=>f.Actual==null && prices.TryGetValue((f.Snapshot.Pair,f.CloseTime),out var n)?f with{Actual=n}:f).ToList());
                return errors>0?1:0;
            }catch(OperationCanceledException) when(stop.IsCancellationRequested){return 0;}
            catch(Exception){return 1;}
            finally{listener.Unregister(null);}
        }
        using var mainRequest=new EventWaitHandle(false,EventResetMode.AutoReset,mainSignal);
        using var widgetRequest=new EventWaitHandle(false,EventResetMode.AutoReset,widgetSignal);
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/CoinAgain;component/Skin.xaml",UriKind.Relative)});
        var languages=new Languages(Path.Combine(AppContext.BaseDirectory,"Languages"));
        try {
            var main=new MainWindow(store,dir,languages,store.Load());
            app.MainWindow=main;
            RegisteredWaitHandle Listen(EventWaitHandle signal,Action open)=>ThreadPool.RegisterWaitForSingleObject(signal,
                (_,_)=>app.Dispatcher.InvokeAsync(open),null,Timeout.Infinite,false);
            void Open(Action present)
            {
                present();
                app.Dispatcher.InvokeAsync(() => { _ = main.CheckForUpdates(); });
            }
            var show=Listen(mainRequest,()=>Open(main.PresentMain));
            var widget=Listen(widgetRequest,()=>Open(main.ShowWidget));
            try{
                if(widgetOnly)Open(main.ShowWidget);else Open(main.Show);
                app.Run();
            }finally{show.Unregister(null);widget.Unregister(null);}
        }
        catch(Exception) {MessageBox.Show(languages.Get(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,"storageError"),"Coin Again");}
        return 0;
    }
}

