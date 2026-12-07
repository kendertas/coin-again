using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Portfolio;

public partial class MainWindow : Window
{
    readonly Store store;
    readonly string directory;
    readonly Languages languages;
    readonly Exchange exchange;
    readonly Func<ForecastMethod,MarketOutlook,CancellationToken,Task<Forecast>> manualPrediction;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(30)};
    Profile p;
    string page="portfolio", wizard="", message="";
    TextBlock status=new(),wizardStatus=new();
    TextBox? logView;
    StackPanel content=new();

    public MainWindow(Store store,string directory,Languages languages,Profile profile,Exchange? exchange=null,Func<Task<FxRates>>? fetchFx=null,
        Func<ForecastMethod,MarketOutlook,CancellationToken,Task<Forecast>>? manualPrediction=null)
    {
        this.store=store; this.directory=directory; this.languages=languages; p=profile;
        this.fetchFx=fetchFx??FxRates.Latest;
        this.manualPrediction=manualPrediction??((method,data,ct)=>method.Predict(data,directory,ct));
        if(store.Recovered)message=T("fxRecovered");
        this.exchange=exchange??new(new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(25)});
        Title=$"Coin Again {AppVersion.Number}"; Width=1180; Height=790; MinWidth=780; MinHeight=555;
        MaxHeight=SystemParameters.WorkArea.Height; Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        WindowStartupLocation=WindowStartupLocation.CenterScreen; FontFamily=new FontFamily("Segoe UI"); FontSize=14;
        Background=Color("#F4F6F1");
        wizard=p.WebEnabled?"":"intro";
        Draw();
        Loaded+=(_,_)=>StartTimers();
        Closing+=(_,e)=>{if(widget!=null){e.Cancel=true;Hide();}};
        Closed+=(_,_)=>{timer.Stop();quoteTimer.Stop();spotLifetime.Cancel();paintSpot=null;};
        timer.Tick+=(_,_)=>{PaintPrices();TickForecasts();};
    }
    void TickForecasts(){_ = CheckForecasts();_ = RunDailyIfDue();}
    string T(string key,params object[] args) => args.Length==0?languages.Get(p.Language,key):string.Format(Culture,languages.Get(p.Language,key),args);
    CultureInfo Culture=>CultureInfo.GetCultureInfo(p.Language);
    string N(decimal? n)=>n?.ToString("#,0.####################",Culture)??"—";
    string Date(long ms)=>DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("g",Culture);
    static SolidColorBrush Color(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
    static TextBlock Text(string text,double size=14,string ink="#193B32",bool bold=false)=>new(){Text=text,FontSize=size,Foreground=Color(ink),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new(0,3,0,4)};
    static StackPanel Row()=>new(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    static Border Card(UIElement child,string bg="White",int padding=16)=>new(){Child=child,Background=Color(bg),CornerRadius=new(10),Padding=new(padding),Margin=new(0,4,8,7)};
    Button Button(string key,Action action,bool primary=false)
    {
        var b=new Button{Content=T(key)};
        if(primary){b.Background=Color("#174F42");b.Foreground=Color("#FFFFFF");}
        b.Click+=(_,_)=>action();return b;
    }
    void Say(string s){message=s;status.Text=s;wizardStatus.Text=s;}
    bool Save()
    {
        try{store.Save(p);return true;}catch{Say(T("storageError"));return false;}
    }
    ComboBox Select(IEnumerable<(string key,string label)> items,string value,Action<string> choose)
    {
        var box=new ComboBox{DisplayMemberPath="Value",SelectedValuePath="Key",ItemsSource=items.Select(i=>new KeyValuePair<string,string>(i.key,i.label)).ToList(),SelectedValue=value};
        box.SelectionChanged+=(_,_)=>{if(box.SelectedValue is string s) choose(s);};return box;
    }
    ComboBox LanguageSelector()=>Select(languages.Codes.Select(k=>(k,languages.Get(k,"lang"))),p.Language,k=>{p.Language=k;message="";Save();Draw();});
    void Go(string dest){page=dest;message="";Draw();}
    void Draw()
    {
        retailView=null;paintSpot=null;spotLines=[];
        if(widget!=null)Dispatcher.InvokeAsync(PaintWidget);
        logView=null;
        var root=new DockPanel();Content=root;
        var header=new DockPanel{Margin=new(26,12,23,12)};
        var right=Row();DockPanel.SetDock(right,Dock.Right);header.Children.Add(right);
        right.Children.Add(Text(wizard!=""?T("guideTitle"):"Crypto.com",14,"#CBE1D3",true));
        var title=Text("Coin Again",23,"#F5FFF2",true); header.Children.Add(title);
        var bar=new Border{Child=header,Background=Color("#143F35")}; DockPanel.SetDock(bar,Dock.Top); root.Children.Add(bar);
        if(wizard!=""){BuildWizard(root);return;}
        var navbar=new DockPanel{Margin=new(24,8,20,5)};
        var nav=new WrapPanel();
        string[] tabs=["portfolio","web","forecasts","log","settings"];
        foreach(var key in tabs)
            nav.Children.Add(Button(key,()=>Go(key),page==key));
        navbar.Children.Add(nav);DockPanel.SetDock(navbar,Dock.Top);root.Children.Add(navbar);
        status=Text(message,12,"#4C6257");
        if(page=="web" && message=="")status.Text=p.ShowTokenCsv?T("tokenSource"):p.LastWebReading==null?T("webNever"):T("webAt",Date(p.LastWebReading.At));
        status.Margin=new(26,5,24,10);DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        content=new(){Margin=new(26,6,20,10)};
        root.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        content.Children.Add(Text(T(page),31,bold:true));
        content.Children.Add(Text(T(page+"Body"),15,"#52675C"));
        switch(page){case "portfolio":RetailPortfolioPage();break;case "forecasts":ForecastPage();break;case "log":LogPage();break;case "web":WebPage();break;default:SettingsPage();break;}
    }
    void BuildWizard(DockPanel root)
    {
        var wrap=new StackPanel{MaxWidth=690,Margin=new(26,14,26,18),HorizontalAlignment=HorizontalAlignment.Center};
        root.Children.Add(new ScrollViewer{Content=wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        wrap.Children.Add(LanguageSelector());
        wrap.Children.Add(Text(T("setup"),32,bold:true));wrap.Children.Add(Text(T("setupBody"),15));
        wrap.Children.Add(Button("webAlternative",()=>{p.WebEnabled=true;if(!Save())return;wizard="";Go("web");},true));
        wrap.Children.Add(Button("offlineImport",Import));
        wizardStatus=Text(message,13,"#805622");wrap.Children.Add(wizardStatus);
    }
    static void Open(string url)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});
    string Describe(LogEntry entry)
    {
        if(entry is {Kind:"dailyFailure",Values.Length:3}){
            var reason=entry.Values[2];if(languages.HasKey(reason))reason=T(reason);
            return entry.Source+" · "+T(entry.Kind,entry.Values[0],entry.Values[1],reason);
        }
        return entry.Source+" · "+(languages.HasKey(entry.Kind)?T(entry.Kind,entry.Values):entry.Kind);
    }
    string LogText()=>p.Log.Count==0?T("logEmpty"):string.Join(Environment.NewLine,p.Log.AsEnumerable().Reverse().Select(
        entry=>DateTimeOffset.FromUnixTimeMilliseconds(entry.Time).ToLocalTime().ToString("G",Culture)+"   "+Describe(entry)));
    void Record(LogEntry entry)
    {
        p.Record(entry);
        if(logView!=null) logView.Text=LogText();
    }
    void LogPage()
    {
        logView=new TextBox{IsReadOnly=true,Text=LogText(),TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),
            FontSize=13,Height=330,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new(0,10,6,6)};
        content.Children.Add(logView);
    }
    void WebPage()
    {
        var actions=new WrapPanel();
        actions.Children.Add(Button("webOpen",ReadPortal,true));
        actions.Children.Add(Button("walletOpen",()=>OpenPortal(true)));
        actions.Children.Add(Button("offlineImport",Import));
        if(p.TokenJournal.Entries.Count>0)actions.Children.Add(Button(p.ShowTokenCsv?"showWeb":"showToken",()=>{
            p.ShowTokenCsv=!p.ShowTokenCsv;if(!Save()){p.ShowTokenCsv=!p.ShowTokenCsv;return;}message="";Draw();
        }));
        if(!p.ShowTokenCsv && (p.WebJournal.Entries.Count>0 || p.LastWebReading is {History:not false}))
            actions.Children.Add(Button("webReset",ResetHistory));
        actions.Children.Add(LanguageSelector());
        content.Children.Add(actions);
        if(p.ShowTokenCsv)content.Children.Add(Text(T("tokenSource"),15,bold:true));
        CurrencyControls();
        WebAccountingPage();
        if(p.ShowTokenCsv || p.LastWebReading is not {} snapshot)return;
        var saved=new StackPanel();PortalWindow.AddTables(saved,snapshot,k=>T(k));
        content.Children.Add(new Expander{Header=T("webAt",Date(snapshot.At))+" · "+T("webSaved",snapshot.Count),Content=saved});
    }
    void ReadPortal()=>OpenPortal(false);
    void ResetHistory()
    {
        if(MessageBox.Show(this,T("webResetConfirm",p.WebJournal.Entries.Sum(e=>(long)e.Copies)),T("webReset"),
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{store.ResetWebHistory(p);Draw();Say(T("webResetDone"));}
        catch(Exception){Say(T("storageError"));}
    }
    async void OpenPortal(bool walletOnly)
    {
        var (ready,rates)=await PrepareFx(p.Fx.Import,p.Fx.Display,false);
        if(!ready)return;
        var window=new PortalWindow(directory,k=>T(k),r=>store.SaveWebReading(p,r,rates),w=>store.SaveWallet(p,w,rates),walletOnly){Owner=this};
        window.ShowDialog();
        Draw();
        if(window.LastProblem is {} key)
        {
            Record(LogEntry.Now("Crypto.com Web",key));if(Save())Say(T(key));
        }
    }
    void GridData(string[] keys,IEnumerable<string[]> source,string empty="noRows",int height=310)
    {
        var rows=source.ToList();if(rows.Count==0){content.Children.Add(Card(Text(T(empty))));return;}
        var grid=CreateGrid(keys,height);grid.ItemsSource=rows;content.Children.Add(grid);
    }
    DataGrid CreateGrid(string[] keys,int height)
    {
        var grid=new DataGrid{IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,CanUserReorderColumns=true,CanUserSortColumns=false,
            MaxHeight=height,EnableRowVirtualization=true,Margin=new(0,6,6,8)};
        for(int i=0;i<keys.Length;i++)grid.Columns.Add(new DataGridTextColumn{Header=T(keys[i]),Binding=new Binding("["+i+"]"),Width=DataGridLength.SizeToCells,MinWidth= Math.Max(86,T(keys[i]).Length*8+23)});
        return grid;
    }
    void SettingsPage()
    {
        content.Children.Add(Button("updateCheck",()=>_ = CheckForUpdates(true)));
        content.Children.Add(Button("widgetOpen",ShowWidget));
        content.Children.Add(Button("widgetOptions",()=>WidgetOptions(this)));
        content.Children.Add(Text(T("language")));content.Children.Add(LanguageSelector());
        content.Children.Add(Button("retailSettings",()=>Go("web")));
        content.Children.Add(Button("forecasts",()=>Go("forecasts")));
    }
    async void Import()
    {
        var dlg=new OpenFileDialog{Filter="CSV (*.csv)|*.csv",Multiselect=false};if(dlg.ShowDialog(this)!=true)return;
        try
        {
            int added;
            if(TokenCsv.Recognizes(dlg.FileName))
            {
                var (ready,rates)=await PrepareFx(p.Fx.Import,p.Fx.Display,false);
                if(!ready)return;
                added=store.ImportTokenCsv(p,dlg.FileName,rates);
                wizard="";page="web";message=T("tokenImported",added,p.TokenJournal.Entries.Count);Draw();return;
            }
            Say(T("csvError"));
        }
        catch(FormatException e) when(long.TryParse(e.Message,out var line)){Say(T("tokenBadRow",line));}
        catch(Exception e){Say(e is DataException?T(e.Message):T("csvError"));}
    }
}

