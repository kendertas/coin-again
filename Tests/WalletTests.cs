using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Portfolio;
partial class Tests
{
    static async Task WalletTests(CoreWebView2 core,Func<string,string,Task> page,string path)
    {
        const string reward="<div class='row'><div>Staking Rewards</div><div>Processed</div><div>+0.12345678 CRO</div><div>€0.02 EUR</div></div>";
        await page("grouped-rewards","<h1>Transactions</h1><div><div><span>Oct 27, 2025</span></div>"+
            "<div>"+reward+"</div><div>Oct 28, 2025</div><div>"+reward.Replace("Processed","Processed <time title='Date and time: Oct 28, 2025 at 17:26'>✓</time>")+"</div></div>");
        var result=WebReader.Parse(await core.ExecuteScriptAsync(WebReader.AutomaticPage(0)));
        var reading=new WebReading(1780000000000,result.Status,false,result.Tables,"en",true);
        var book=new WebJournal().Merge(reading,"it");
        var dates=book.Entries.Select(e=>e.DateShown(CultureInfo.InvariantCulture)).OrderBy(v=>v?.When).ToList();
        Check(dates.Count==2 && dates[0] is {Timed:false,When.Day:27,When.Month:10,When.Year:2025} && dates[1] is {Timed:true,When.Day:28,When.Hour:17,When.Minute:26},"screenshot-style staking cards keep separate group dates and the precise available time");
        Check(book.Entries.All(e=>e.Deal is {Side:"REWARD",Asset:"CRO"}) && book.Merge(reading,"it").Positions().Single() is
            {Quantity:0.24691356m,RewardIncome:0.04m,Bought:0,Cost:0,Sold:0},"staking rewards credit crypto and reported income once across repeated reads");
        RewardTests(path);
        var old=new WebMovement("old","",null,[new([],["27 ottobre 2025 · Staking Rewards · +1 CRO"])],"");
        Check(old.DateShown(CultureInfo.GetCultureInfo("en")) is {Timed:false,When.Day:27},"older evidence recovers an absolute date without a completed trade");
        Check(WebWallet.Parse(await core.ExecuteScriptAsync(WebReader.WalletScript),0)==null,"historical reward value cannot become the wallet balance");
        await page("etc-card","<h1>Transactions</h1><h3>Jul 5, 2024</h3><div class='row'><div><span>Bought ETC</span><span>Processed</span></div><div><span>+2.345 ETC</span><span>+€45.67 EUR</span></div></div>");
        result=WebReader.Parse(await core.ExecuteScriptAsync(WebReader.AutomaticPage(0)));
        var screenshot=reading with{Tables=result.Tables,Locale="it-IT"};
        Check(new WebJournal().Merge(screenshot,"it").Entries is [{Deal:{Asset:"ETC",Quantity:2.345m,Cash:45.67m,When.Day:5}}],"two-column retail screenshot captured from inline spans through WebView2");

        const string total="<h1>Accounts</h1><section><div>Total Balance</div><div>€240.00 EUR</div></section>";
        const string holdings="<table><tr><th>Asset</th><th>Quantity</th><th>Value</th></tr><tr><td>Bitcoin</td><td>2 BTC</td><td>€240.00 EUR</td></tr></table>";
        await page("wallet-data",total+holdings);
        async Task<WebWallet?> Read()=>WebWallet.Parse(await core.ExecuteScriptAsync(WebReader.WalletScript),1780000000000);
        var wallet=(await Read())!;
        Check(wallet is {Total:240,Currency:"EUR"} && wallet.UnitPrice("BTC","EUR")==120 && wallet.UnitPrice("BTC","USD")==null,"wallet total and unit value read in their reported currency");
        var trade=TradePage(["Transaction ID","Date","Type","Quantity","Total"],["a","2025-10-25","Buy","2 BTC","200 EUR"]);
        var db=new Store(Path.Combine(path,"reset-wallet"));var profile=new Profile{Language="it",WebEnabled=true,Goal=17,Account="original"};
        db.SaveWebReading(profile,trade);db.SaveWallet(profile,wallet);
        Check(wallet.OpenCost(profile.WebJournal,profile.WebJournal.Positions())==200 &&
              (wallet with{Total=245}).OpenCost(profile.WebJournal,profile.WebJournal.Positions())==null,"portfolio cost comparison requires full value and matching holdings");
        var ui=new MainWindow(db,path,new Languages(),profile,PublicEtc(()=>20,()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())){ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        ui.Show();Click(ui,"Crypto.com Web");
        try
        {
            var texts=Tree(ui).OfType<TextBlock>().Select(t=>t.Text).ToList();
            Check(texts.Contains("Valore wallet · 240 EUR") && texts.Contains("Valore attuale meno costo delle posizioni aperte: 40 EUR"),"wallet summary and reconciled result shown in app");
            var compare=Tree(ui).OfType<Button>().Single(b=>Equals(b.Content,"Confronta"));
            ((WrapPanel)compare.Parent).Children.OfType<TextBox>().Single().Text="190";
            Click(ui,"Confronta");
            Check(Tree(ui).OfType<TextBlock>().Any(t=>t.Text.EndsWith("50 EUR")) && Tree(ui).OfType<Button>().Any(b=>Equals(b.Content,"Azzera storico Web")),"wallet capital comparison and Web reset available in the Web tab");
        }finally{ui.Close();}
        db.ResetWebHistory(profile);var fresh=db.Load();
        Check(fresh is {LastWebReading:null,WebIndexed:true,Goal:17,Account:"original",Wallet.Total:240} && fresh.WebJournal.Entries.Count==0 &&
            db.SaveWebReading(fresh,trade)==1,"confirmed reset persists, keeps wallet and settings, and supports a clean reread");
        var bad=new Store(Path.Combine(path,"not-a-directory"));File.WriteAllText(Path.Combine(path,"not-a-directory"),"test");
        bool rolled=false;try{bad.ResetWebHistory(fresh);}catch(IOException){rolled=fresh.WebJournal.Entries.Count==1 && fresh.LastWebReading==trade;}
        Check(rolled,"failed reset keeps the original in-memory history");

        await page("wallet-masked",total.Replace("€240.00 EUR","•••• EUR")+holdings);
        Check(await Read()==null,"masked wallet cannot be inferred from its asset rows");
        await page("wallet-zero",total.Replace("€240.00 EUR","€0.00 EUR"));
        Check((await Read())?.Total==0,"explicit zero wallet is a valid observation");
        await page("wallet-dollar",total.Replace("€240.00 EUR","$240.00")+"<button aria-label='Display currency'>CAD</button>");
        Check((await Read()) is {Total:240,Currency:"CAD"},"a dollar sign uses the display currency explicitly selected in the portal");
        await page("wallet-ambiguous",total.Replace("€240.00 EUR","$240.00"));
        Check(await Read()==null,"ambiguous dollar sign does not silently become USD");
        await page("wallet-auth",total+"<input type=password>");
        Check(await Read()==null,"wallet capture skips sign-in forms");
        await page("wallet-it","<h1>Conti</h1><section><p>Saldo totale</p><p>€1.234,56 EUR</p></section><script>document.documentElement.lang='it-IT'</script>");
        Check((await Read())?.Total==1234.56m,"Italian currency grouping and decimal separator");
        await page("wallet-locale",total+holdings.Replace("2 BTC","2.345 BTC")+"<script>document.documentElement.lang='it-IT'</script>");
        Check((await Read())?.Holdings.Single().Quantity==2.345m,"wallet quantities follow the numeric format confirmed by the total");
        await page("wallet-auto",total+holdings+"<a href='multipage.html'>Transaction History</a>");
        WebWallet? automatic=null;using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var end=await WebHistorySync.Run(core.ExecuteScriptAsync,()=>true,_=>0,_=>{},timeout.Token,20,w=>automatic=w);
        Check(automatic?.Total==240 && end.Key=="syncEnd","normal history sync picks up the wallet before moving into transactions");
    }
}
