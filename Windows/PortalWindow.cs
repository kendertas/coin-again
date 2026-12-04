using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
namespace Portfolio;

public sealed class PortalWindow:Window
{
    readonly WebView2 browser=new();
    readonly DockPanel root=new(){Margin=new(12)};
    readonly TextBlock site=new(){Margin=new(4),FontWeight=FontWeights.SemiBold};
    readonly TextBlock notice=new(){Margin=new(4,5,4,8),TextWrapping=TextWrapping.Wrap};
    readonly Button read=new(){IsEnabled=false};
    readonly Func<string,string> t;
    readonly Func<WebReading,int>? savePage;
    readonly Action<WebWallet>? saveWallet;
    readonly bool walletOnly;
    readonly Button automatic=new();
    CancellationTokenSource? sync;
    bool closed,reading;
    int navigation;
    public WebReading? Reading {get;private set;}
    public string? LastProblem {get;private set;}

    public PortalWindow(string directory,Func<string,string> translate,Func<WebReading,int>? savePage=null,Action<WebWallet>? saveWallet=null,bool walletOnly=false)
    {
        t=translate;this.savePage=savePage;this.saveWallet=saveWallet;this.walletOnly=walletOnly;Title="Coin Again · Crypto.com Web";Width=1040;Height=740;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Content=root;
        var toolbar=new DockPanel();DockPanel.SetDock(toolbar,Dock.Top);root.Children.Add(toolbar);
        read.Content=t("webRead");read.Click+=async (_,_)=>await Capture();
        automatic.Content=t("syncPause");automatic.IsEnabled=false;
        automatic.Click+=async (_,_)=>{if(sync!=null)sync.Cancel();else await Synchronize();};
        if(savePage!=null && !walletOnly){DockPanel.SetDock(automatic,Dock.Right);toolbar.Children.Add(automatic);}
        if(!walletOnly){DockPanel.SetDock(read,Dock.Right);toolbar.Children.Add(read);}toolbar.Children.Add(site);
        notice.Text=t("webInstructions");DockPanel.SetDock(notice,Dock.Top);root.Children.Add(notice);
        root.Children.Add(browser);
        Loaded+=async (_,_)=>await Start(directory);
        Closed+=(_,_)=>{closed=true;sync?.Cancel();browser.Dispose();};
    }
    void Problem(string key)
    {
        LastProblem=key;notice.Text=t(key);
    }
    async Task Start(string directory)
    {
        try
        {
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(directory,"WebBrowser"));
            if(closed)return;
            await browser.EnsureCoreWebView2Async(env);
            if(closed)return;
            var core=browser.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=false;
            core.NavigationStarting+=(_,e)=>{
                if(!WebReader.CanNavigate(e.Uri)){e.Cancel=true;Problem("webExternal");return;}
                navigation++;read.IsEnabled=false;
                site.Text=new Uri(e.Uri).GetLeftPart(UriPartial.Authority);
                if(sync==null)notice.Text=t("webInstructions");
            };
            core.NavigationCompleted+=(_,e)=>{
                read.IsEnabled=sync==null && e.IsSuccess && WebReader.IsPortal(core.Source);
                if(!e.IsSuccess && e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)Problem("webNavigation");
            };
            core.SourceChanged+=(_,_)=>{
                navigation++;
                if(Uri.TryCreate(core.Source,UriKind.Absolute,out var uri) && uri.Scheme=="https")
                    site.Text=uri.GetLeftPart(UriPartial.Authority);
                if(!WebReader.IsPortal(core.Source))read.IsEnabled=false;
            };
            core.NewWindowRequested+=(_,e)=>{
                e.Handled=true;
                if(WebReader.CanNavigate(e.Uri)) core.Navigate(e.Uri);else Problem("webExternal");
            };
            core.Navigate("https://web.crypto.com/");
            if(walletOnly)await CaptureWallet();
            else if(savePage!=null)await Synchronize();
        }
        catch(WebView2RuntimeNotFoundException){if(!closed)Problem("webRuntime");}
        catch(Exception){if(!closed)Problem("webNavigation");}
    }
    async Task CaptureWallet()
    {
        if(saveWallet==null || browser.CoreWebView2 is not {} core)return;
        using var session=new CancellationTokenSource();sync=session;
        var routes=new HashSet<string>();
        string route="";int attempts=0;string? last=null;
        notice.Text=t("walletWait");
        try
        {
            while(!session.IsCancellationRequested)
            {
                await Task.Delay(750,session.Token);
                if(!WebReader.IsPortal(core.Source))continue;
                int start=navigation;
                string json=await core.ExecuteScriptAsync(WebReader.WalletScript);
                if(closed || start!=navigation || !WebReader.IsPortal(core.Source))continue;
                var wallet=WebWallet.Parse(json,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if(wallet!=null){
                    string scope=core.Source+"|"+wallet.Label+"|"+wallet.Currency+"|"+wallet.Holdings.Count;
                    if(last==scope){saveWallet(wallet);LastProblem=null;Close();return;}
                    last=scope;continue;
                }
                last=null;
                if(core.Source!=route){route=core.Source;attempts=0;}
                if(++attempts>=5 && routes.Add(route))await core.ExecuteScriptAsync(WebReader.Controls("walletAccounts"));
            }
        }
        catch(OperationCanceledException) when(closed){}
        catch(Exception ex){if(!closed)Problem(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException?"storageError":"webReadError");}
        finally{sync=null;}
    }
    async Task Synchronize()
    {
        if(sync!=null || reading || savePage==null || browser.CoreWebView2 is not {} core)return;
        using var session=new CancellationTokenSource();sync=session;
        automatic.IsEnabled=true;automatic.Content=t("syncPause");read.IsEnabled=false;
        int pages=0,added=0;
        void Status(HistoryProgress progress)
        {
            pages=progress.Pages;added=progress.Added;
            notice.Text=t(progress.Key)+"  "+string.Format(t("syncCounts"),pages,added);
        }
        try
        {
            LastProblem=null;
            async Task<string> Execute(string script)
            {
                session.Token.ThrowIfCancellationRequested();
                int start=navigation;
                var json=await core.ExecuteScriptAsync(script);
                session.Token.ThrowIfCancellationRequested();
                return start==navigation && WebReader.IsPortal(core.Source)?json:"null";
            }
            var end=await WebHistorySync.Run(Execute,()=>!closed && WebReader.IsPortal(core.Source),savePage,Status,session.Token,saveWallet:saveWallet);
            Status(end);
            if(end.Key is not ("syncVisible" or "syncEnd" or "syncEmpty"))LastProblem=end.Key;
        }
        catch(OperationCanceledException){if(!closed)Status(new("syncPaused",pages,added));}
        catch(Exception ex){if(!closed)Problem(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException?"storageError":"webReadError");}
        finally
        {
            sync=null;
            if(!closed){automatic.Content=t("syncStart");read.IsEnabled=WebReader.IsPortal(core.Source);}
        }
    }
    async Task Capture()
    {
        if(reading||sync!=null||browser.CoreWebView2==null)return;
        var core=browser.CoreWebView2;
        if(!WebReader.IsPortal(core.Source)){Problem("webOrigin");return;}
        int start=navigation;reading=true;read.IsEnabled=false;automatic.IsEnabled=false;
        try
        {
            var json=await core.ExecuteScriptAsync(WebReader.Script);
            if(closed)return;
            if(start!=navigation||!WebReader.IsPortal(core.Source)){Problem("webChanged");return;}
            var result=WebReader.Parse(json);
            if(result.Tables.Count==0){Problem(result.Status);return;}
            var capture=new WebReading(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),result.Status,result.Limited,result.Tables,result.Locale,result.History,result.PortalCurrency);
            var preview=new Window{Owner=this,Title=t("webPreview"),Width=800,Height=510,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var layout=new DockPanel{Margin=new(14)};preview.Content=layout;
            var actions=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(actions,Dock.Bottom);layout.Children.Add(actions);
            var accept=new Button{Content=t("webKeep")};accept.Click+=(_,_)=>preview.DialogResult=true;actions.Children.Add(accept);
            var cancel=new Button{Content=t("back"),IsCancel=true};actions.Children.Add(cancel);
            var heading=new TextBlock{Text=t("webPreviewInfo"),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,10)};
            DockPanel.SetDock(heading,Dock.Top);layout.Children.Add(heading);
            var history=new CheckBox{Content=t("waHistoryPage"),IsChecked=capture.History==true || WebJournal.LooksLikeHistory(capture),Margin=new(0,0,0,8)};
            DockPanel.SetDock(history,Dock.Top);layout.Children.Add(history);
            var tables=new StackPanel();AddTables(tables,capture,t);
            layout.Children.Add(new ScrollViewer{Content=tables,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            if(preview.ShowDialog()==true)
            {
                Reading=capture with {History=history.IsChecked==true};
                LastProblem=null;
                if(savePage==null)DialogResult=true;else notice.Text=string.Format(t("syncManual"),savePage(Reading));
            }
        }
        catch(Exception ex){if(!closed)Problem(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException?"storageError":"webReadError");}
        finally{reading=false;if(!closed){read.IsEnabled=WebReader.IsPortal(core.Source);automatic.IsEnabled=true;}}
    }

    public static void AddTables(StackPanel panel,WebReading reading,Func<string,string> t)
    {
        if(reading.Limited)panel.Children.Add(new TextBlock{Text=t("webLimit"),TextWrapping=TextWrapping.Wrap});
        foreach(var table in reading.Tables)
        {
            var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,
                CanUserSortColumns=false,MaxHeight=390,Margin=new(0,4,4,10),ItemsSource=table.Rows};
            var count=Math.Max(table.Columns.Length,table.Rows.Max(r=>r.Length));
            for(int i=0;i<count;i++)
            {
                string header=i<table.Columns.Length ? table.Columns[i] : count==1?t("webDetail"):"#"+(i+1);
                grid.Columns.Add(new DataGridTextColumn{Header=header,Binding=new Binding("["+i+"]"){FallbackValue=""},
                    Width=DataGridLength.Auto,MinWidth=70});
            }
            panel.Children.Add(grid);
        }
    }
}
