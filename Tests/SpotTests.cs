using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Portfolio;
partial class Tests
{
    static Exchange PublicEtc(Func<decimal> bid,Func<long> stamp,Func<bool>? includeCro=null)=>new(new HttpClient(new Handler(req=>{
        if(req.Method!=HttpMethod.Get || req.RequestUri!.AbsolutePath.Contains("private"))throw new Exception("unexpected authenticated request");
        if(req.RequestUri!.AbsolutePath.EndsWith("/get-candlestick"))
        {
            long today=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/86_400_000*86_400_000;
            return Task.FromResult(Reply(new{data=Enumerable.Range(1,120).Select(i=>new{t=today-i*86_400_000L,c="18.40"})}));
        }
        string[] assets=includeCro?.Invoke()==true?["ETC","CRO"]:["ETC"];
        return Task.FromResult(req.RequestUri!.Segments[^1]=="get-instruments"?
            Reply(new{data=assets.Select(a=>new{symbol=a+"_EUR",inst_type="CCY_PAIR",base_ccy=a,quote_ccy="EUR",price_tick_size="0.001",tradable=true})}):
            Reply(new{data=assets.Select(a=>new{i=a+"_EUR",b=a=="CRO"?1:bid(),t=stamp()})}));
    })));
    static void SpotTests(string path,Languages language)
    {
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var markets=new Dictionary<string,Market>{{"ETC_USD",new("ETC","USD",0.001m,true)},{"ALT_USDT",new("ALT","USDT",0.001m,true)}};
        var bids=new Dictionary<string,Price>{{"ETC_USD",new(24,now)},{"ALT_USDT",new(10,now)}};
        var rates=new FxRates(DateOnly.FromDateTime(DateTime.UtcNow),new(){{"EUR",1},{"USD",1.2m}});
        var feed=new SpotQuotes(markets,bids,rates);
        Check(feed.Find("ETC","EUR",now) is {Bid:20,FxDay:not null} && feed.Find("ETC","USD",now) is {Bid:24,FxDay:null},"public bid converted using dated ECB rate");
        Check(feed.Find("ALT","USD",now)==null,"no dollar peg assumed for stablecoins");
        markets["USDT_USD"]=new("USDT","USD",0.0001m,true);bids["USDT_USD"]=new(0.98m,now-2000);
        Check(feed.Find("ALT","EUR",now) is {} alt && alt.Bid==9.8m/1.2m && alt.Time==now-2000,"cross-market bid uses real bridge and oldest timestamp");
        markets["ETC_EUR"]=new("ETC","EUR",0.001m,true);bids["ETC_EUR"]=new(15,now-600000);
        Check(feed.Find("ETC","EUR",now)?.Bid==20,"fresh cross-currency bid preferred over stale direct bid");
        bids["ETC_EUR"]=new(21,now);
        Check(feed.Find("ETC","EUR",now)?.Bid==21 && feed.Find("ETC","EUR",now+600000)?.Fresh(now+600000)==false,"direct fresh quote preferred and expires");

        var reading=TradePage([],["Jul 5, 2024 · Bought ETC · Processed · +2.345 ETC · +€45.67 EUR"]);
        var book=new WebJournal().Merge(reading,"it");
        var deal=book.Entries.Single().Deal!;
        Check(deal is {Quantity:2.345m,Cash:45.67m,Asset:"ETC",Quote:"EUR",Side:"BUY",When.Day:5,When.Month:7},"annotated ETC card parsed with English amounts in an Italian session");
        var sale=TradePage([],["Jul 6, 2024 · Sold ETC · Processed · −1.000 ETC · +€24.00 EUR"]);
        var partial=book.Merge(sale,"it").Positions().Single();
        Check(partial.Quantity==1.345m && partial.Sold==24 && Math.Abs(partial.Cost-(45.67m-45.67m/2.345m))<0.000000000001m &&
            partial.RequiredSalePrice(10,false,0.01m)==(partial.Cost*1.1m)/(1.345m*0.99m),"partial ETC sale reduces units and applies the exit fee to the remaining target");
        var old=deal with{Quantity=2345};var original=book.Entries.Single();
        var bad=book with{Entries=[original with{Deal=old,Signature=old.Signature}]};
        Check(bad.RepairCardQuantities("it").Merge(reading,"it").Entries is [{Deal.Quantity:2.345m}] &&
            (bad with{Entries=[bad.Entries[0] with{Reviewed=true}]}).RepairCardQuantities("it").Entries.Single().Deal!.Quantity==2345,"legacy quantity repaired idempotently and manual edits respected");
        book=book.Merge(TradePage([],["Jul 7, 2024 · Staking Rewards · Processed · +1 CRO · €0.02 EUR"]),"it");
        var lines=HoldingAnalysis.Lines(book.Positions(),book,null,"EUR");
        Check(lines.Single(l=>l.Asset=="ETC").Issue=="" && lines.Single(l=>l.Asset=="CRO") is {Issue:"",Quantity:1,Position.Cost:0},"a CRO reward has zero cash cost and leaves the ETC sell threshold available");
        var unclear=book.Merge(TradePage([],["Jul 7, 2024 · Transfer · Processed"]),"it");
        Check(HoldingAnalysis.Lines(unclear.Positions(),unclear,null,"EUR").Single(l=>l.Asset=="ETC").Issue=="waPending","unidentified asset in history keeps sale comparison on hold");
        var wallet=new WebWallet(now,"Wallet","EUR",90,[new("ETC",2,40),new("ETH",0.1m,50)]);
        lines=HoldingAnalysis.Lines(book.Positions(),book,wallet,"EUR");
        Check(lines.Single(l=>l.Asset=="ETC") is {Issue:"spotMismatch",Quantity:2} && lines.Single(l=>l.Asset=="ETH") is {Issue:"spotNoCost",Quantity:0.1m},"wallet-only holdings priced and mismatched inventory disables sell signal");

        var profile=new Profile{Language="en",WebEnabled=true,Goal=10,WebJournal=book};
        decimal live=22;long at=now;
        bool includeCro=false;
        var db=new Store(Path.Combine(path,"spot-ui"));
        var ui=new MainWindow(db,path,language,profile,PublicEtc(()=>live,()=>at,()=>includeCro),()=>Task.FromResult(rates),
            (method,data,ct)=>Task.FromResult(Forecast.Issue(data,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),method.Provider,"test",method.Recipe,method.Instruction,"UP")))
            {ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        string T(string k)=>language.Get("en",k);
        string[] Row()=>Tree(ui).OfType<DataGrid>().Single(g=>g.Columns.Any(c=>Equals(c.Header,T("target")))).Items.Cast<object>()
            .Select(item=>item is MainWindow.PortfolioQuoteRow r?r.Values:(string[])item).Single(r=>r[0]=="ETC/EUR");
        try
        {
            ui.Show();ui.UpdateLayout();ui.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Check(Tree(ui).OfType<Button>().First().Content.Equals(T("portfolio")) && Tree(ui).OfType<TextBlock>().Any(x=>x.Text==T("badgeSale")),"first tab opens on portfolio with three summary badges");
            Click(ui,T("web"));
            Check(Row()[6]==T("spotMet") && Row()[3]=="51.59" && decimal.Parse(Row()[5],System.Globalization.CultureInfo.InvariantCulture)>21.4m,"automatic bid shows total holding value and reached target in the Web UI");
            live=20;Click(ui,T("spotRefresh"));Check(Row()[6]==T("spotBelow"),"profit below target updates the holding row");
            Click(ui,T("portfolio"));Check(Row()[0]=="ETC/EUR" && Tree(ui).OfType<TextBlock>().Any(x=>x.Text==T("badgeSpend")),"portfolio values the active retail ledger without exchange fills");
            var portfolioGrid=Tree(ui).OfType<DataGrid>().Single();
            Check(portfolioGrid.Columns.Where(c=>c.CanUserSort).Select(c=>c.Header)
                .SequenceEqual(new[]{"pair","qty","spotPrice","waUnrealized"}.Select(T)),
                "portfolio enables sorting on the four holding columns");
            void SortQuantity(){
                ui.UpdateLayout();
                var presenter=Tree(portfolioGrid).OfType<DataGridColumnHeadersPresenter>().Single();
                var column=portfolioGrid.Columns.Single(c=>Equals(c.Header,T("qty")));
                var peer=new DataGridColumnHeaderItemAutomationPeer(column.Header,column,new DataGridColumnHeadersPresenterAutomationPeer(presenter));
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                ui.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            SortQuantity();
            Check(((MainWindow.PortfolioQuoteRow)portfolioGrid.Items[0])[0]=="CRO/EUR","quantity header sorts ascending");
            SortQuantity();
            live=10;Click(ui,T("spotRefresh"));Check(Row()[6]==T("spotLoss") && Row()[5].StartsWith("-"),"retail sale below cost is marked as a loss");
            Check(((MainWindow.PortfolioQuoteRow)portfolioGrid.Items[0])[0]=="ETC/EUR","descending portfolio sort survives a price refresh");
            var intervalButton=Tree(ui).OfType<Button>().Single(b=>Equals(b.Content,T("quoteApply")));
            ((Panel)intervalButton.Parent).Children.OfType<TextBox>().Single().Text="5";
            Click(ui,T("quoteApply"));Check(new Store(Path.Combine(path,"spot-ui")).Load().QuoteIntervalSeconds==5,"custom quote interval survives reopening");
            live=22;
            var frame=new System.Windows.Threading.DispatcherFrame();
            var deadline=DateTime.UtcNow.AddSeconds(12);
            var poll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            poll.Tick+=(_,_)=>{if(Row()[6]==T("spotMet") || DateTime.UtcNow>=deadline)frame.Continue=false;};
            poll.Start();try{System.Windows.Threading.Dispatcher.PushFrame(frame);}finally{poll.Stop();}
            Check(Row()[6]==T("spotMet"),"five-second polling updates the sell signal without pressing refresh");
            var outlookPoll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            bool submitted=false,shown=false;
            var end=DateTime.UtcNow.AddSeconds(12);
            outlookPoll.Tick+=(_,_)=>{
                if(ui.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.Title==T("outlookTitle")) is not {} dialog)return;
                if(!submitted){
                    submitted=true;
                    var picks=Tree(dialog).OfType<ComboBox>().ToList();
                    picks[0].SelectedItem="ETC / EUR";picks[1].SelectedIndex=1;Click(dialog,T("outlookRun"));
                }
                shown=Tree(dialog).OfType<TextBlock>().Any(x=>x.Text.Contains("ETC_EUR")) &&
                    Tree(dialog).OfType<TextBlock>().Any(x=>x.Text.Contains("Median scenario"));
                if(shown || DateTime.UtcNow>=end)dialog.Close();
            };
            outlookPoll.Start();try{Click(ui,T("outlookTitle"));}finally{outlookPoll.Stop();}
            Check(shown,"portfolio outlook dialog fetches and displays seven-day price scenarios on demand");
            Check(db.Load().Forecasts is [{Snapshot.Pair:"ETC_EUR",Snapshot.Horizon:7}],"single-asset action saves only the chosen crypto and horizon");
            Check(Tree(ui).OfType<DataGrid>().Single().Items.Cast<MainWindow.PortfolioQuoteRow>().Single(r=>r.Values[0]=="ETC/EUR").Week.Direction=="UP",
                "newly saved manual result appears on the open portfolio");
            void RunAll(bool listCro)
            {
                includeCro=listCro;Click(ui,T("forecasts"));
                var selection=Tree(ui).OfType<ComboBox>().Single(b=>b.Items.Cast<object>().Any(o=>o is KeyValuePair<string,string>{Key:"*"}));
                selection.SelectedValue="*";
                bool finished=false;
                var until=DateTime.UtcNow.AddSeconds(12);
                var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(60)};
                timer.Tick+=(_,_)=>{
                    if(ui.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.Title==T("outlookTitle")) is not {} dialog)return;
                    string report=string.Format(T("fcBatchDone"),listCro?2:1,2);
                    finished=Tree(dialog).OfType<TextBlock>().Any(x=>x.Text==report);
                    if(finished || DateTime.UtcNow>=until)dialog.Close();
                };
                timer.Start();try{Click(ui,T("fcGenerate"));}finally{timer.Stop();}
                Check(finished && db.Load().Forecasts.TakeLast(listCro?2:1).All(f=>f.Snapshot.Horizon==1 && f.AutomaticDay==null),"batch saves manual forecasts and reports completed count, both assets available: "+listCro);
            }
            RunAll(false);RunAll(true);
            Check(db.Load().Forecasts.Select(f=>f.Snapshot.Pair).Order().SequenceEqual(["CRO_EUR","ETC_EUR","ETC_EUR","ETC_EUR"]),"batch continues after a missing quote and saves one row per available crypto");
            Click(ui,T("portfolio"));Click(ui,T("spotRefresh"));
            TextBlock BadgeValue(string key){
                var label=Tree(ui).OfType<TextBlock>().Single(t=>t.Text==T(key));
                return Tree(label.Parent).OfType<TextBlock>().ElementAt(1);
            }
            string Badge(string key)=>BadgeValue(key).Text;
            string SaleInk()=>BadgeValue("badgeSale").Foreground.ToString();
            Check(Badge("badgeQuoted")=="52.59 EUR" && Badge("badgeSpend")=="45.67 EUR" && Badge("badgeSale")=="+6.92 EUR","overall sell estimate shows only gain relative to net spend");
            profile.ActiveJournal=profile.ActiveJournal with{ExitFee=1};Click(ui,T("portfolio"));
            Check(Badge("badgeSale")=="+6.39 EUR" && SaleInk()=="#FF9AF1AE","positive result after selling fees appears in green · "+Badge("badgeSale")+" · "+SaleInk());
            live=10;Click(ui,T("spotRefresh"));
            Check(Badge("badgeSale")=="-21.46 EUR" && SaleInk()=="#FFFFACA8","negative result after fees appears in red");
            live=(45.67m/.99m-1)/2.345m;Click(ui,T("spotRefresh"));
            Check(Badge("badgeSale")=="0 EUR" && SaleInk()=="#FFFFFFFF","break-even displays a single neutral zero");
            at=now-600000;Click(ui,T("spotRefresh"));Check(Row()[6]==T("spotOld"),"expired quote cannot generate a sell signal");
            Check(Badge("badgeSale")=="— EUR" && Badge("badgeSpend")=="45.67 EUR","stale quotes withhold the liquidation estimate while keeping recorded spend");
            var market=new MarketOutlook("ETC_EUR",1,new(20,now),now,1,2,3,-4,1,8,2,10,2);
            var forecast=Forecast.Issue(market,now,"Local","Qwen","custom","fixture focus","UP");
            profile.Forecasts=[forecast with{Actual=21},forecast with{Id=Guid.NewGuid(),Direction="MIXED"},forecast with{Id=Guid.NewGuid(),Model="other"}];
            Click(ui,T("forecasts"));ui.UpdateLayout();
            Check(Tree(ui).OfType<DataGrid>().Single().Items.Count==3 && Tree(ui).OfType<TextBlock>().Any(x=>x.Text.Contains("1 of 1")),"forecast screen shows score, historical rows and abstentions");
            Tree(ui).OfType<ComboBox>().Single(b=>b.Items.Cast<object>().Any(o=>o is KeyValuePair<string,string>{Key:"other"})).SelectedValue="other";
            ui.UpdateLayout();Check(Tree(ui).OfType<DataGrid>().Single().Items.Count==1 && Tree(ui).OfType<TextBlock>().Any(x=>x.Text.Contains("0 of 0")),"model filter recalculates the score using only matching forecasts");
        }
        finally{ui.Close();}
    }
}
