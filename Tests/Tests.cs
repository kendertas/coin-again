using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using Portfolio;
partial class Tests
{
    static int passed;
    static void Check(bool value,string name){if(!value)throw new Exception(name);passed++;Console.WriteLine("PASS "+name);}
    static void Throws(Action action,string name){try{action();}catch(DataException){Check(true,name);return;}throw new Exception(name);}
    static Fill F(string id,string side,decimal qty,decimal price,decimal fee=0,string asset="USD")=>new(id,long.Parse(id),"X_USD",side,qty,price,fee,asset);
    static Snapshot S(decimal balance,params Fill[] fills)=>new(){Markets=new(){["X_USD"]=new("X","USD",0.01m,true)},Balances=new(){["X"]=balance},Fills=fills.ToList()};
    static Position Pos(Snapshot s)=>Ledger.Build(s).Single();
    [STAThread] static void Main(string[] args)
    {
        var path=Path.Combine(Path.GetTempPath(),"CoinAgainTests-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
        try{
            var s=S(10,F("1","BUY",10,10),F("2","SELL",10,15),F("3","BUY",10,15));var p=Pos(s);
            Check(p.Outlay==100 && p.Peak==100 && p.Bought==250 && p.Sold==150,"reinvestment cash flows");
            Check(p.Cost==150 && p.Realized==50 && p.Quantity==10,"reinvestment cost and realized gain");
            Check(p.Target(10,false,0)==16.5m && p.Target(10,true,0)==11,"position and lifecycle targets");
            Check(p.Target(10,true,.001m)==11.02m,"target rounded up to tick after taker fee");
            var loss=Pos(S(5,F("1","BUY",10,10),F("2","SELL",5,8)));
            Check(loss.Realized==-10 && loss.Cost==50 && loss.Target(10,true,0)==14,"prior loss and partial sell");
            var fees=Pos(S(8.9m,F("1","BUY",10,2,-1,"X"),F("2","SELL",0.1m,3,-.03m)));
            Check(fees.Issue=="" && fees.Quantity==8.9m && fees.Sold==.27m && fees.Bought==20,"base acquisition fee and quote sale fee");
            var rebate=Pos(S(1,F("1","BUY",1,100,2)));Check(rebate.Cost==98 && rebate.Peak==98,"positive fee rebate");
            var sold=Pos(S(0,F("1","BUY",10,10,-1),F("2","SELL",9,20,-1,"X")));
            Check(sold.Quantity==0 && sold.Cost==0 && sold.Realized==79 && sold.Target(1,false,0)==null,"base fee on sale closes position");
            Check(Pos(S(2,F("1","BUY",1,10))).Issue=="mismatch","untracked deposit suppresses target");
            Check(Pos(S(0,F("1","SELL",1,10))).Issue=="gap","unmatched sell");
            Check(Pos(S(1,F("1","BUY",1,10,-.1m,"CRO"))).Issue=="thirdFee","third asset fee cannot imply exact basis");
            s.Markets["X_BTC"]=new("X","BTC",.0001m,true);s.Fills.Add(new("4",4,"X_BTC","BUY",1,.2m,0,"BTC"));
            Check(Ledger.Build(s).All(v=>v.Issue=="mixed"),"multi-quote holdings flagged");
            Check(p.Target(10,false,null)==null && p.Target(10,false,1)==null,"unknown or unusable fee");
            var doubleBuy=F("1","BUY",1,2);
            Check(Ledger.Merge([doubleBuy],[doubleBuy]).Count==1,"overlap deduplication");
            Throws(()=>Ledger.Merge([doubleBuy],[doubleBuy with{Price=3}]),"conflicting duplicate rejected");
            Throws(()=>Ledger.Merge([],[doubleBuy with{Side="OTHER"}]),"unrecognized side rejected");
            var csv=Path.Combine(path,"fills.csv");
            File.WriteAllText(csv,Csv.Header+"\r\n123,1000000000,X_USD,BUY,1.5,50,-0.01,USD\r\n");
            Check(Csv.Read(csv).Single().Qty==1.5m,"CSV schema and invariant decimals");
            File.WriteAllText(csv,"unexpected\n");Throws(()=>Csv.Read(csv),"invalid CSV schema rejected");
            UpdateTests(path).GetAwaiter().GetResult();
            DailyTests(path,args).GetAwaiter().GetResult();
            Task.Run(()=>ForecastBatchTests(path)).GetAwaiter().GetResult();
            if(args.Contains("--public"))
            {
                var markets=new Exchange(new HttpClient()).PublicData().GetAwaiter().GetResult();
                Check(markets.Item1["BTC_USD"].Tick>0&&markets.Item2["BTC_USD"].Bid>0,"live public instruments and bids");
                var rate=FxRates.Latest().GetAwaiter().GetResult();
                Check(rate.PerEuro["USD"]>0 && rate.PerEuro["EUR"]==1,"official live ECB reference rates");
                var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var liveEtc=new SpotQuotes(markets.Item1,markets.Item2,rate).Find("ETC","EUR",now);
                Check(liveEtc is {Bid:>0} && liveEtc.Fresh(now),"live ETC public bid available in EUR without credentials");
            }
            TranslationTests(path);
            JournalTests(path);
            OutlookTests(args).GetAwaiter().GetResult();
            ForecastTests(path,args).GetAwaiter().GetResult();
            int csvArg=Array.IndexOf(args,"--verify-token-csv");
            TokenCsvTests(path,csvArg>=0?args[csvArg+1]:null);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/CoinAgain;component/Skin.xaml",UriKind.Relative)});
            FxTests(path);
            UiTests(path);
            Console.WriteLine(passed+" checks passed");
        }
        finally{Directory.Delete(path,true);}
    }
    sealed class Handler(Func<HttpRequestMessage,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)=>send(req);}
    static HttpResponseMessage Reply(object data)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=0,result=data}),Encoding.UTF8,"application/json")};
    static void TranslationTests(string path)
    {
        var a=typeof(Languages).Assembly;
        var packs=new List<Dictionary<string,string>>();
        foreach(var code in new[]{"en","it"})
        {
            using var stream=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n=>n.EndsWith(".Languages."+code+".json")))!;
            packs.Add(JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!);
        }
        Check(packs[0].Keys.ToHashSet().SetEquals(packs[1].Keys),"equal translation keys");
        Check(packs[0].Keys.All(k=>System.Text.CompositeFormat.Parse(packs[0][k]).MinimumArgumentCount==System.Text.CompositeFormat.Parse(packs[1][k]).MinimumArgumentCount),"equal translation placeholders");
        var folder=Path.Combine(path,"languages");Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"fr.json"),"""{"lang":"Français","history":"Historique"}""");
        var languages=new Languages(folder);
        Check(languages.Get("fr","history")=="Historique" && languages.Get("fr","balances")=="Balances","external language pack and English fallback");
    }
    static IEnumerable<DependencyObject> Tree(DependencyObject root)
    {yield return root;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)foreach(var n in Tree(VisualTreeHelper.GetChild(root,i)))yield return n;}
    static void Click(Window win,string label)
    {
        win.UpdateLayout();
        var button=Tree(win).OfType<Button>().Single(b=>Equals(b.Content,label));
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        win.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);win.UpdateLayout();
    }
    static void UiTests(string path)
    {
        var lang=new Languages();var store=new Store(Path.Combine(path,"ui"));
        foreach(var code in new[]{"it","en"}){
            string T(string k)=>lang.Get(code,k);
            var win=new MainWindow(store,path,lang,new(){Language=code}){ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
            Check(win.Title=="Coin Again "+AppVersion.Number,"application version visible in title");
            win.Show();Click(win,T("webAlternative"));Click(win,T("forecasts"));
            Check(Tree(win).OfType<Button>().Any(b=>Equals(b.Content,T("dailyEnable"))) && !Tree(win).OfType<PasswordBox>().Any(),code+" retail onboarding and daily forecast preferences");
            win.Close();
        }
        SpotTests(path,lang);
        PortfolioForecastTests(path,lang);
        WidgetTests(path,lang);
        JournalUi(path,lang);
        RunBrowserTests(path,lang);
        Application.Current.Shutdown();
    }
}

