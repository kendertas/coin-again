using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Portfolio;
partial class Tests
{
    static void RunBrowserTests(string path,Languages language)
    {
        var frame=new DispatcherFrame();
        Exception? error=null;
        async void Run()
        {
            try
            {
                await BrowserTests(path,language);
                if(Environment.GetCommandLineArgs().Contains("--portal-check"))await PublicPortal(path,language);
            }
            catch(Exception e){error=e;}
            finally{frame.Continue=false;}
        }
        Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
        Dispatcher.PushFrame(frame);
        if(error!=null)throw new Exception("web tests",error);
    }
    static async Task PublicPortal(string path,Languages language)
    {
        var window=new PortalWindow(path,k=>language.Get("en",k)){ShowInTaskbar=false,ShowActivated=false,
            Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        window.Show();
        TaskCompletionSource exited=new();
        try
        {
            var view=Tree(window).OfType<WebView2>().Single();
            var end=DateTime.UtcNow.AddSeconds(25);
            while(view.CoreWebView2==null && DateTime.UtcNow<end)await Task.Delay(150);
            var core=view.CoreWebView2??throw new Exception("WebView2 startup: "+window.LastProblem);
            core.Environment.BrowserProcessExited+=(_,_)=>exited.TrySetResult();
            string state="pending";
            while(DateTime.UtcNow<end && state=="pending")
            {
                await Task.Delay(350);
                string script="(()=>{const t=document.body?.innerText??''; if(/access denied|you have been blocked|attention required|checking your browser|verify you are human/i.test(t))return 'site challenge';if(/log in|login|sign in|accedi|email address|e-mail/i.test(t))return 'sign-in offered';return 'pending';})()";
                state=JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(script))??"pending";
            }
            Console.WriteLine("PUBLIC PORTAL: "+new Uri(core.Source).Host+" / "+state+" / "+window.LastProblem);
        }
        finally{window.Close();await exited.Task.WaitAsync(TimeSpan.FromSeconds(15));}
    }
    static async Task BrowserTests(string path,Languages language)
    {
        string T(string k)=>language.Get("en",k);
        Check(WebReader.IsPortal("https://web.crypto.com/accounts") &&
            !WebReader.IsPortal("https://web.crypto.com.other.example/accounts") &&
            !WebReader.IsPortal("https://web.crypto.com:8443") && !WebReader.CanNavigate("http://accounts.crypto.com/") &&
            WebReader.CanNavigate("https://accounts.crypto.com/login"),"portal and sign-in origins");
        var db=new Store(Path.Combine(path,"web-profile"));var profile=new Profile{Language="en"};
        var entry=new MainWindow(db,path,language,profile){ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        entry.Show();Click(entry,T("webAlternative"));
        Check(db.Load().WebEnabled && Tree(entry).OfType<Button>().Any(b=>Equals(b.Content,T("webOpen"))),"first-run Web option works without Exchange keys");entry.Close();

        var web=new WebView2();
        var window=new Window{Content=web,Width=700,Height=480,ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        window.Show();var runtime=await CoreWebView2Environment.CreateAsync(null,Path.Combine(path,"test-runtime"));
        var exited=new TaskCompletionSource();runtime.BrowserProcessExited+=(_,_)=>exited.TrySetResult();
        try
        {
            await web.EnsureCoreWebView2Async(runtime);
            var core=web.CoreWebView2;
            var fixture=Path.Combine(path,"html");Directory.CreateDirectory(fixture);
            core.SetVirtualHostNameToFolderMapping("web.crypto.com",fixture,CoreWebView2HostResourceAccessKind.DenyCors);
            core.SetVirtualHostNameToFolderMapping("accounts.crypto.com",fixture,CoreWebView2HostResourceAccessKind.DenyCors);
            async Task Page(string name,string html,string host="web.crypto.com")
            {
                File.WriteAllText(Path.Combine(fixture,name+".html"),"<!doctype html><meta charset=utf-8><main>"+html+"</main>");
                var ready=new TaskCompletionSource<bool>();
                void OnReady(object? s,CoreWebView2NavigationCompletedEventArgs e)=>ready.TrySetResult(e.IsSuccess);
                core.NavigationCompleted+=OnReady;
                try{core.Navigate("https://"+host+"/"+name+".html");if(!await ready.Task.WaitAsync(TimeSpan.FromSeconds(15)))throw new Exception("fixture navigation");}
                finally{core.NavigationCompleted-=OnReady;}
            }
            async Task<WebResult> Read()=>WebReader.Parse(await core.ExecuteScriptAsync(WebReader.Script));
            string table="<h1>Accounts</h1><table><tr><th>Asset</th><th>Balance</th></tr><tr><td>Bitcoin</td><td>0.02 BTC</td></tr><tr style='display:none'><td>Hidden</td><td>10 ETH</td></tr></table>";
            await Page("assets",table);
            var result=await Read();Check(result.Status=="webRows" && result.Tables.Single().Columns[1]=="Balance" && result.Tables[0].Rows.Single()[1]=="0.02 BTC","actual WebView2 reads visible table cells");
            profile.LastWebReading=new(123,"webRows",false,result.Tables);db.Save(profile);
            var saved=db.Load();Check(saved.LastWebReading?.Count==1 && saved.Data.Fills.Count==0 && saved.Data.Balances.Count==0,"web data encrypted and isolated from Exchange ledger");
            await Page("history","<h1>Cronologia transazioni</h1><ul><li>Acquisto Bitcoin<br>0,02 BTC<br>1.200,00 EUR</li></ul>");
            Check((await Read()).Tables.Single().Rows.Single()[0].Contains("1.200,00 EUR"),"Italian transaction list keeps displayed amount");
            await core.ExecuteScriptAsync("window.getSelection().selectAllChildren(document.querySelector('li'))");
            Check((await Read()).Status=="webSelected","user-selected financial text fallback");
            string txn="<h1>Transaction History</h1><table><thead><tr><th>Transaction ID</th><th>Date</th><th>Type</th><th>Quantity</th><th>Total</th></tr></thead><tbody><tr><td>read-1</td><td>2026-03-01 09:00</td><td>Buy</td><td>2 BTC</td><td>100 EUR</td></tr></tbody></table>";
            await Page("transaction-table",txn);
            WebReading SnapshotOf(WebResult r)=>new(1780000000000,r.Status,r.Limited,r.Tables,r.Locale,r.History);
            var full=SnapshotOf(await Read());
            Check(full.History==true && db.SaveWebReading(saved,full)==1 && db.Load().WebJournal.Positions().Single().Cost==100,"WebView2 history through encrypted save and accounting");
            await core.ExecuteScriptAsync("window.getSelection().selectAllChildren(document.querySelector('tbody'))");
            var selected=SnapshotOf(await Read());
            Check(selected.Tables.Single().Columns[0]=="Transaction ID" && db.SaveWebReading(saved,selected)==0,"manual selection preserves identity across capture modes");
            await Page("daily","<h1>Transaction History</h1><h3>2026-03-03</h3><ul><li>09:45<br>Bought Bitcoin<br>1 BTC<br>75 EUR</li></ul>");
            var grouped=SnapshotOf(await Read());
            Check(db.SaveWebReading(saved,grouped)==1 && saved.WebJournal.Positions().Single().Cost==175,"date-grouped cards feed the same Web portfolio");
            await Page("masked","<h1>Crypto Wallet</h1><p>***** BTC</p>");
            Check((await Read()).Status=="webUnknown","masked wallet is not reported as zero");
            await Page("form",table+"<input type=password>");
            Check((await Read()).Status=="webOrigin","login form cannot be read");
            await Page("login",table,"accounts.crypto.com");
            Check((await Read()).Status=="webOrigin","authentication origin cannot be read");
            var list=string.Concat(Enumerable.Repeat("<tr><td>BTC</td><td>1 BTC</td></tr>",360));
            await Page("many","<h1>Accounts</h1><table><tr><th>Asset</th><th>Amount</th></tr>"+list+"</table>");
            var cap=await Read();Check(cap.Limited && cap.Tables[0].Rows.Count==350,"large captures report truncation");
            await HistorySyncTests(core,(name,html)=>Page(name,html));
            await WalletTests(core,(name,html)=>Page(name,html),path);
        }
        finally
        {
            web.Dispose();window.Close();await exited.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
    }
}

