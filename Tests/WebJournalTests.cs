using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Portfolio;
partial class Tests
{
    static WebReading TradePage(string[] headers,params string[][] rows)=>new(1780000000000,"webRows",false,[new(headers,rows.ToList())],"it-IT",true);
    static void JournalTests(string path)
    {
        string[] h=["ID transazione","Data","Tipo","Quantità","Importo pagato"];
        string[] noId=h.Skip(1).ToArray();
        string[] a=["a","2026-01-02 12:00","Acquisto","10 BTC","100 EUR"];
        string[] b=["b","2026-01-03 12:00","Vendita","10 BTC","150 EUR"];
        string[] c=["c","2026-01-04 12:00","Acquisto","10 BTC","150 EUR"];
        var j=new WebJournal().Merge(TradePage(h,b,c),"it").Merge(TradePage(h,a,b),"it").Merge(TradePage(h,b,c),"it");
        var pos=j.Positions().Single();
        Check(j.Entries.Count==3 && pos.Cost==150 && pos.Realized==50 && pos.Outlay==100 && pos.Quantity==10,"Web overlaps, rereads and reverse pagination");
        Check(pos.RequiredSalePrice(10,false,0)==16.5m && pos.RequiredSalePrice(10,true,0)==11 && pos.RequiredSalePrice(10,true,0.2m)==13.75m,"Web remaining position, full cycle and exit fee");
        Check(pos.Quantity*16*(1-.01m)-pos.Cost==8.4m,"Web unrealized profit with estimated exit fee");
        var distinct=new WebJournal().Merge(TradePage(h,a,a,["d",..a.Skip(1)]),"it");
        Check(distinct.Entries.Count==2,"two identical fills with distinct references kept; repeated reference ignored");
        var anonymous=new WebJournal().Merge(TradePage(noId,a[1..],a[1..]),"it").Merge(TradePage(noId,a[1..]),"it");
        Check(anonymous.Entries.Count==2 && anonymous.Positions().Single().Quantity==20,"ID-less multiplicity on overlapping pages");
        var ids=anonymous.Merge(TradePage(h,a,["d",..a.Skip(1)]),"it");
        Check(ids.Entries.Count==2 && ids.Entries.All(x=>x.Reference!="") && ids.Merge(TradePage(noId,a[1..],a[1..]),"it").Entries.Count==2,"later references enrich anonymous trades");
        var simple=new WebJournal().Merge(TradePage(noId,a[1..]),"it");
        var translated=new WebReading(1780000000000,"webRows",false,[new(["Date","Type","Quantity","Total"],[["2026-01-02 12:00","Buy","10.0000 BTC","€100.00"]])],"en-GB",true);
        Check(simple.Merge(translated,"en").Entries.Count==1,"economic match across languages and numeric formatting");
        var duplicate=j.Merge(TradePage(h,["a",a[1],a[2],a[3],"101 EUR"]),"it");
        var bad=duplicate.Entries.Single(x=>x.Reference=="a");
        Check(bad.Conflict && bad.Pending && bad.Evidence.Count==2,"conflicting transaction reference kept for manual review");
        var fixedEntry=bad with{Conflict=false,Reviewed=true,Deal=bad.Deal! with{Cash=101}};
        var repaired=duplicate with{Entries=duplicate.Entries.Select(x=>x.Key==bad.Key?fixedEntry:x).ToList()};
        Check(repaired.Merge(TradePage(h,a),"it").Entries.Single(x=>x.Key==bad.Key).Deal!.Cash==101,"review survives old page reread");
        var rejected=j.Merge(TradePage([..h,"Status"],[..a,"Cancelled"]),"it");
        Check(rejected.Entries.Single(x=>x.Reference=="a").Pending,"cancellation conflicts with previously completed reference");
        var amounts=new WebJournal().Merge(TradePage(["Date","Type","Amount","Subtotal","Fee"],["2026-01-02","Buy","2 BTC","1.000,00 EUR","2,50 EUR"]),"it");
        Check(amounts.Positions().Single().Cost==1002.5m,"gross cash and separate fee");
        var net=new WebJournal().Merge(TradePage(["Date","Type","Amount","Net total","Fee"],["2026-01-02","Buy","2 BTC","1.002,50 EUR","2,50 EUR"]),"it");
        Check(net.Positions().Single().Cost==1002.5m,"net settlement avoids counting fee twice");
        var estimated=new WebJournal().Merge(TradePage(["Date","Type","Quantity (BTC)","Price (EUR)"],["2026-01-02","Buy","0,25","40.000,00"]),"it");
        Check(estimated.Positions().Single().Cost==10000,"explicit unit price and currency-bearing headers");
        var ambiguity=new WebJournal().Merge(TradePage(["Date","Type","Quantity","Total","Fee"],["2026-01-02","Buy","2 BTC","100 EUR","1 CRO"]),"it");
        Check(ambiguity.Entries.Single().Pending && ambiguity.Positions().Count==0,"ambiguous third-asset fee withheld");
        var other=new WebJournal().Merge(TradePage(["Date","Type","Amount"],["2026-01-02","Deposit","2 BTC"]),"it");
        Check(other.Entries.Single().Pending && other.Positions().Count==0,"unsupported movements preserved for review");
        var withUsd=j.Merge(TradePage(h,["u",a[1],a[2],"3 ETH","100 USD"]),"it");
        Check(withUsd.Positions().Count==2 && withUsd.Positions().Select(x=>x.Market.Quote).Distinct().Count()==2,"distinct currencies keep separate totals");
        var oversold=new WebJournal().Merge(TradePage(h,b),"it");
        Check(oversold.Positions().Single().Issue=="gap" && oversold.Positions()[0].RequiredSalePrice(10,true,0)==null,"missing acquisition suppresses target");
        var noTime=new WebJournal().Merge(TradePage(h,["a","2026-01-02","Buy","10 BTC","100 EUR"],["b","2026-01-02","Sell","5 BTC","100 EUR"]),"it");
        Check(noTime.Positions().Single().Issue=="waOrder","mixed sides on a day without order flagged");
        var cards=TradePage([],["Acquisto Bitcoin · 2026-02-01 · 09:30 · 0,02 BTC · 1.200,00 EUR"]);
        Check(new WebJournal().Merge(cards,"it").Entries.Single().Deal is {Quantity:.02m,Cash:1200m,Timed:true},"Italian trade card with separate time and amounts");
        var relative=TradePage([],["Oggi · 09:30 · Acquisto · 1 BTC · 100 EUR"]);
        var rel=new WebJournal().Merge(relative,"it").Merge(relative with{At=relative.At+86400000},"it");
        Check(rel.Entries.Count==2,"relative dates resolved at reading time");
        var balance=TradePage(["Asset","Balance"],["Bitcoin","1 BTC"]) with{History=false};
        Check(j.Merge(balance,"it").Entries.Count==3,"balance page never becomes a transaction");
        var db=new Store(Path.Combine(path,"journal"));
        db.Save(new Profile{LastWebReading=TradePage(h,a) with{History=null,Locale=null},Language="it"});
        var migrated=db.Load();Check(migrated.WebIndexed && migrated.WebJournal.Entries.Count==1,"legacy reading indexed on load");
        db.Save(migrated);Check(db.Load().WebJournal.Merge(TradePage(h,a),"it").Entries.Count==1,"encrypted history survives restart and reread");
        db.SaveWebReading(migrated,TradePage(h,b,c));db.SaveWebReading(migrated,balance);
        Check(db.Load().LastWebReading!.Tables.Single().Columns[0]=="Asset" && db.Load().WebJournal.Positions().Single().Realized==50,"balance capture retains saved trade history");
        var collision=Path.Combine(path,"file-not-directory");File.WriteAllText(collision,"test");
        int before=migrated.WebJournal.Entries.Count;
        try{new Store(collision).SaveWebReading(migrated,TradePage(h,["other",..a[1..]]));throw new Exception("save should fail");}
        catch(IOException){Check(migrated.WebJournal.Entries.Count==before && migrated.LastWebReading==balance,"failed save rolls back archive, log and last reading");}
    }

    static void JournalUi(string path,Languages language)
    {
        string T(string k)=>language.Get("en",k);
        var db=new Store(Path.Combine(path,"journal-ui"));
        var page=TradePage(["Date","Type","Quantity","Total"],["2026-01-01","Buy","10 BTC","100 EUR"]);
        var profile=new Profile{WebEnabled=true,Language="en",WebJournal=new WebJournal().Merge(page,"en")};
        var win=new MainWindow(db,path,language,profile,PublicEtc(()=>20,()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())){ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        win.Show();Click(win,T("web"));
        var grids=Tree(win).OfType<DataGrid>().ToList();
        var positions=grids.Single(g=>g.Columns.Any(c=>Equals(c.Header,T("target"))));
        Check(((string[])positions.Items[0])[5]=="11","Web portfolio displays minimum target");
        var controls=Tree(win).OfType<TextBox>().Where(f=>!f.IsReadOnly).ToList();
        controls[0].Text="20";controls[1].Text="1";Click(win,T("waApply"));
        Check(db.Load().WebJournal is {Goal:20m,ExitFee:1m},"Web-only preferences saved");
        var archive=Tree(win).OfType<DataGrid>().Single(g=>g.Columns.Any(c=>Equals(c.Header,T("waCopies"))));
        archive.SelectedIndex=0;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
        timer.Tick+=(_,_)=>{
            if(win.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.Title==T("waEdit")) is not {} dialog)return;
            timer.Stop();dialog.UpdateLayout();
            var editFields=Tree(dialog).OfType<TextBox>().Where(f=>!f.IsReadOnly).ToArray();
            editFields[^2].Text="125";
            Tree(dialog).OfType<Button>().Single(b=>Equals(b.Content,T("save"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(dialog.IsVisible)dialog.Close();
        };
        timer.Start();Click(win,T("waEdit"));timer.Stop();
        var changed=db.Load();
        Check(changed.WebJournal.Entries.Single().Reviewed && changed.WebJournal.Positions().Single().Cost==125 &&
            db.SaveWebReading(changed,page)==0 && changed.WebJournal.Positions().Single().Cost==125,"manual review persists and reread preserves corrected cash");
        win.Close();
    }
}

