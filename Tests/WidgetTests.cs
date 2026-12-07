using System.IO;
using System.Windows;
using System.Windows.Controls;
using Portfolio;

partial class Tests
{
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SendMessageW")]
    static extern IntPtr WidgetMessage(IntPtr window,int message,IntPtr parameter,IntPtr coordinates);

    static void WidgetTests(string path, Languages languages)
    {
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var changes=new QuoteChanges();
        decimal? Sample(decimal price,long at,string route="A_EUR")=>changes.Observe("A","EUR",new(price,at,route),now);
        Check(Sample(20,now-2000)==null && Sample(22,now-1000)==10 && Sample(22,now-1000)==10 &&
            Sample(11,now)==-50 && Sample(1,now,"A_USD")==null,"widget quote change uses two fresh comparable observations");
        Check(changes.Observe("A","USD",new(9,now,"A_USD"),now)==null && Sample(12,now-400000)==null,
            "widget change isolates currencies and suppresses stale observations");
        var store=new Store(Path.Combine(path,"widget"));
        var profile=new Profile{Language="en",WebEnabled=true,Wallet=new(now,"wallet","EUR",42,[new("ETC",2,40),new("CRO",2,2),..Enumerable.Range(1,7).Select(i=>new WebHolding("TEST"+i,1,0))]),
            Widget=new(){Opacity=71,HiddenAssets=["CRO"],HiddenFields=["qty"]}};
        store.Save(profile);
        decimal bid=20;
        var main=new MainWindow(store,path,languages,store.Load(),PublicEtc(()=>bid,()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),()=>true))
            {ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000,Top=-8000};
        main.Show();
        Click(main,languages.Get("en","widgetOpen"));
        var widget=Application.Current.Windows.Cast<Window>().Single(w=>w.Title.StartsWith("Coin Again ·"));
        try{
            widget.UpdateLayout();
            string FirstMarket(){
                var viewer=Tree(widget).OfType<ScrollViewer>().Single();
                var first=((StackPanel)viewer.Content).Children[0];
                return Tree(first).OfType<TextBlock>().First().Text;
            }
            Check(FirstMarket()=="ETC/EUR","widget initially sorts by market A-Z");
            Click(widget,languages.Get("en","qty"));
            Check(FirstMarket()=="TEST1/EUR","quantity sort puts the smaller holding first and breaks ties by market");
            Click(widget,languages.Get("en","qty")+" ↑");
            Check(FirstMarket()=="ETC/EUR","clicking the same widget sort reverses the order");
            Click(widget,languages.Get("en","pair"));
            var labels=Tree(widget).OfType<TextBlock>().Select(x=>x.Text).ToList();
            Check(widget.Opacity==0.71 && labels.Contains("ETC/EUR") && !labels.Contains("CRO/EUR") &&
                labels.Contains("42 EUR"),"widget obeys saved filters while reporting full wallet balance");
            Check(new[]{"badgeQuoted","badgeSpend","badgeSale","forecastBadgeDay","forecastBadgeWeek","waUnrealized"}.All(k=>labels.Contains(languages.Get("en",k))),
                "widget shows portfolio metrics, both forecasts and potential profit");
            var list=Tree(widget).OfType<ScrollViewer>().Single();
            var cards=(StackPanel)list.Content;
            var firstFive=cards.Children.Cast<UIElement>().Take(5).Sum(x=>x.DesiredSize.Height);
            Check(Math.Abs(list.ViewportHeight-firstFive)<2 && list.ScrollableHeight>0,"widget viewport initially fits five market cards");
            var listLabels=Tree(list).OfType<TextBlock>().ToArray();
            Check(!listLabels.Any(x=>x.Text==languages.Get("en","qty")),"hidden quantity stays out of the market cards");
            Check(listLabels.Any(x=>x.Text=="20 EUR" && Equals(x.ToolTip,languages.Get("en","spotPrice"))) &&
                !listLabels.Any(x=>x.Text==languages.Get("en","badgeWallet")) && !Tree(list).OfType<Button>().Any(),
                "current price is in the market list while badges and buttons remain outside");
            var grip=Tree(widget).OfType<System.Windows.Controls.Primitives.ResizeGrip>().Single();
            Check(widget.ResizeMode==ResizeMode.CanResize && System.Windows.Shell.WindowChrome.GetResizeGripDirection(grip)==System.Windows.Shell.ResizeGripDirection.BottomRight,
                "widget corner uses the native two-axis resize handle");
            var corner=grip.PointToScreen(new Point(grip.ActualWidth/2,grip.ActualHeight/2));
            int screenPoint=((int)corner.X & 0xffff) | ((int)corner.Y << 16);
            var handle=new System.Windows.Interop.WindowInteropHelper(widget).Handle;
            Check(WidgetMessage(handle,0x0084,IntPtr.Zero,screenPoint)==17,
                "Windows hit-testing identifies the visible grip as the bottom-right resize corner");
            var font=listLabels.First(t=>t.Text=="ETC/EUR").FontSize;
            widget.SizeToContent=SizeToContent.Manual;widget.Width=325;widget.Height=widget.ActualHeight+60;
            widget.UpdateLayout();
            Check(Math.Abs(widget.ActualWidth-325)<2 && Tree(widget).OfType<TextBlock>().First(t=>t.Text=="ETC/EUR").FontSize==font &&
                list.ViewportHeight>0 && list.VerticalScrollBarVisibility!=ScrollBarVisibility.Disabled,
                "drag-sized layout retains text size and keeps the market list scrollable");
            list.ScrollToEnd();widget.UpdateLayout();
            Check(list.VerticalOffset>0,"additional markets are reachable by scrolling");
            widget.Dispatcher.BeginInvoke(new Action(()=>{
                var options=Application.Current.Windows.Cast<Window>().Single(w=>w.Title==languages.Get("en","widgetOptions"));
                options.UpdateLayout();
                Tree(options).OfType<Slider>().Single().Value=83;
                Tree(options).OfType<ComboBox>().Single().SelectedItem=2;
                Tree(options).OfType<CheckBox>().Single(c=>Equals(c.Content,languages.Get("en","spotPrice"))).IsChecked=false;
                Tree(options).OfType<CheckBox>().Single(c=>Equals(c.Content,"CRO")).IsChecked=true;
                Click(options,languages.Get("en","widgetSave"));
            }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Click(widget,"⚙");
            widget.UpdateLayout();
            Check(widget.Opacity==0.83 && store.Load().Widget.ShowsAsset("CRO") && Tree(widget).OfType<TextBlock>().Any(x=>x.Text=="CRO/EUR"),
                "widget settings apply and persist without reimporting");
            list=Tree(widget).OfType<ScrollViewer>().Single();
            Check(store.Load().Widget.VisibleRows==2 && list.ViewportHeight<firstFive &&
                !Tree(list).OfType<TextBlock>().Any(x=>Equals(x.ToolTip,languages.Get("en","spotPrice"))) &&
                Tree(list).OfType<TextBlock>().Any(x=>x.Text.StartsWith("Δ ")),
                "list height and price visibility persist independently of percentage change");
            var interval=Tree(main).OfType<TextBox>().Single(b=>b.Text=="60");
            interval.Text="5";
            Click(main,languages.Get("en","quoteApply"));
            string cadence=string.Format(languages.Get("en","widgetQuoteInterval"),5);
            Check(Tree(widget).OfType<TextBlock>().Any(x=>x.Text.StartsWith(cadence)),"widget immediately shows a changed app interval");
            Click(main,languages.Get("en","settings"));
            bid=30;
            main.Close();
            var until=System.Diagnostics.Stopwatch.StartNew();
            bool Updated(){
                widget.UpdateLayout();
                return Tree(widget).OfType<TextBlock>().Any(x=>x.Text=="62 EUR");
            }
            while(!Updated() && until.Elapsed<TimeSpan.FromSeconds(9)){
                main.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Thread.Sleep(40);
            }
            Check(Updated(),"five-second quote timer updates the widget with the main window hidden on Settings");
            Check(!main.IsVisible && widget.IsVisible,"widget survives closing the main portfolio");
            Click(widget,"↗");
            Check(main.IsVisible && Tree(main).OfType<DataGrid>().Any(),"widget opens the existing portfolio window");
        }finally{widget.Close();main.Close();}
    }
}
