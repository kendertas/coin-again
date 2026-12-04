using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Portfolio;
partial class Tests
{
    static FxRates Sheet(decimal usd,int day)=>new(new DateOnly(2026,12,day),new(){{"EUR",1},{"USD",usd},{"GBP",0.8m}});
    static void FxTests(string path)
    {
        var dir=Path.Combine(path,"fx");var db=new Store(dir);
        var p=new Profile{Language="en",WebEnabled=true};
        var day1=Sheet(1.2m,1);var day2=Sheet(1.5m,2);
        var page=TradePage(["Transaction ID","Date","Type","Quantity","Total"],["a","2026-03-01","Buy","2 BTC","$120.00 USD"]);
        db.ApplyFx(p,new("EUR","",day1),day1);
        db.SaveWebReading(p,page,day1);
        var wallet=new WebWallet(100,"Accounts","USD",240,[new("BTC",2,240)]);
        db.SaveWallet(p,wallet,day1);
        var e=p.WebJournal.Entries.Single();
        Check(e.Deal is {Cash:120,Quote:"USD"} && e.Fx!.Imported is {Amount:100,Currency:"EUR",Day:not null} &&
            p.Fx.ViewBook(p.WebJournal).Positions().Single().Cost==100,"USD portal original and EUR import remain independent");
        db.ApplyFx(p,new("GBP","USD",day2),day2);
        var stored=db.Load();e=stored.WebJournal.Entries.Single();
        Check(e.Fx!.Original.Amount==120 && e.Fx.Imported!.Amount==100 && e.Fx.Imported.Day==day1.Day && e.Fx.Views["USD"] is {Amount:150,Rate:1.5m} &&
            e.Fx.Views["USD"].Day==day2.Day,"current USD view saved separately from original USD and frozen EUR import");
        var shown=p.Fx.ViewWallet(p.Wallet)!;
        Check(shown is {Currency:"USD",Total:300} && shown.UnitPrice("BTC","USD")==150 && p.Wallet!.Total==240 &&
            shown.OpenCost(p.Fx.ViewBook(p.WebJournal),p.Fx.ViewBook(p.WebJournal).Positions())==150,"wallet, holdings, cost and display prices use one currency");
        Check(db.SaveWebReading(p,page,day2)==0 && p.WebJournal.Entries.Single().Fx!.Imported!.Currency=="EUR","rereading does not apply the new import preference to old transactions");
        db.ApplyFx(p,new("GBP","GBP",day2),day2);
        Check(p.WebJournal.Entries.Single().Fx!.Views.Count==2,"display currencies are saved side by side");
        db.ApplyFx(p,new("GBP","USD",day2),null);
        Check(p.Fx.ViewBook(p.WebJournal).Positions().Single().Cost==150,"cached USD amount works offline");
        var other=TradePage(["Transaction ID","Date","Type","Quantity","Total"],["b","2026-03-02","Buy","1 ETH","12 EUR"]);
        db.SaveWebReading(p,other,null);var pending=p.WebJournal.Entries.Single(x=>x.Reference=="b").Fx!;
        Check(pending.Imported==null && pending.Original.Amount==12 && p.Fx.ViewBook(p.WebJournal).Positions().Count==1,"missing rates preserve native evidence and withhold unconverted calculations");
        db.ApplyFx(p,p.Fx,day2);
        Check(p.WebJournal.Entries.Single(x=>x.Reference=="b").Fx!.Imported is {Currency:"GBP",Amount:9.6m},"retry completes pending import without a second transaction");
        var reward=TradePage([],["Oct 27, 2025 · Staking Rewards · +1 CRO · €0.02 EUR"]);
        db.SaveWebReading(p,reward,day2);
        Check(p.WebJournal.Entries.Last().Fx!.Views["USD"].Amount==0.03m && p.Fx.ViewBook(p.WebJournal).Positions().Single(v=>v.Market.Base=="CRO") is
            {RewardIncome:0.03m,Quantity:1,Bought:0,Sold:0},"reward income converted to display currency separately from cash settlement");
        var legacy=new Profile{Language="en",WebEnabled=true,WebJournal=new WebJournal().Merge(page,"en")};
        db.ApplyFx(legacy,new("GBP","EUR",day1),day1);
        Check(legacy.WebJournal.Entries.Single().Fx is {ImportCurrency:"USD",Imported.Amount:120} && legacy.Fx.ViewBook(legacy.WebJournal).Positions().Single().Cost==100,"older ledger keeps its original import currency");
        var backup=Path.Combine(dir,"account.bin.bak");var primary=Path.Combine(dir,"account.bin");
        var prev=db.Load();prev.Account="private-fixture";db.Save(prev);prev.Account="newest";db.Save(prev);
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(backup)).Contains("private-fixture"),"recovery copy is encrypted");
        File.WriteAllBytes(primary,[7,10,12]);
        var recovered=db.Load();Check(db.Recovered && recovered.Account=="private-fixture" && recovered.WebJournal.Entries.Count==1,"corrupt primary recovers previous encrypted save");
        db.Save(recovered);
        File.Delete(primary);Check(db.Load().Account=="private-fixture" && db.Recovered,"repair keeps a readable backup when primary disappears");
        db.ResetWebHistory(recovered);File.Delete(primary);
        Check(db.Load().WebJournal.Entries.Count==0,"reset history cannot reappear through automatic recovery");

        var uiProfile=new Profile{Language="en",WebEnabled=true,WebJournal=new WebJournal().Merge(page,"en"),Wallet=wallet};
        var ui=new MainWindow(new Store(Path.Combine(path,"fx-ui")),path,new Languages(),uiProfile,PublicEtc(()=>20,()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),()=>Task.FromResult(day1))
            {ShowInTaskbar=false,ShowActivated=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
        ui.Show();ui.UpdateLayout();
        try
        {
            List<string> WalletBadge(){
                var heading=Tree(ui).OfType<TextBlock>().Single(x=>x.Text=="Wallet Value");
                return ((StackPanel)heading.Parent).Children.OfType<TextBlock>().Select(t=>t.Text).ToList();
            }
            Check(WalletBadge()[1]=="240 USD" && WalletBadge()[2].Contains("Crypto.com Web") &&
                Tree(ui).OfType<Button>().Any(b=>Equals(b.Content,"Refresh balance")),"portfolio shows reported wallet balance, reading time and refresh action");
            Click(ui,"Crypto.com Web");
            var pick=Tree(ui).OfType<ComboBox>().Single(b=>Equals(b.SelectedItem,"As imported"));
            pick.SelectedItem="EUR";Click(ui,"Apply / refresh rates");
            Check(Tree(ui).OfType<TextBlock>().Any(x=>x.Text=="Wallet value · 200 EUR") && uiProfile.Wallet.Currency=="USD","display selector updates wallet while preserving the original in storage");
            uiProfile.ShowTokenCsv=true;Click(ui,"Portfolio");
            Check(WalletBadge()[1]=="200 EUR","wallet badge uses selected display currency even on CSV-only portfolio");
            uiProfile.Fx=uiProfile.Fx with{Display="JPY"};Click(ui,"Portfolio");
            Check(WalletBadge()[1]=="240 USD" && WalletBadge()[2].Contains("conversion pending"),"missing display FX shows original wallet amount and currency");
            uiProfile.Fx=new();uiProfile.Wallet=wallet with{Total=0,Holdings=[]};Click(ui,"Portfolio");
            Check(WalletBadge()[1]=="0 USD","zero observed wallet stays visible");
            uiProfile.Wallet=null;Click(ui,"Portfolio");
            Check(WalletBadge()[1]=="—" && WalletBadge()[2]=="Balance not yet read","unread wallet keeps a distinct empty state");
        }
        finally{ui.Close();}
    }
}
