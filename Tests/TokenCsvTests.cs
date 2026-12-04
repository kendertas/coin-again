using System.Globalization;
using System.IO;
using Microsoft.VisualBasic.FileIO;
using Portfolio;

partial class Tests
{
    static void TokenCsvTests(string folder,string? real)
    {
        const string header="Timestamp (UTC),Transaction Description,Currency,Amount,To Currency,To Amount,Native Currency,Native Amount,Native Amount (in USD),Transaction Kind,Transaction Hash";
        string[] lines=[
            "2024-07-01 01:00:00,Bought ETC,EUR,-10,ETC,2,EUR,10,11,viban_purchase,",
            "2024-07-02 01:00:00,Mystery Box Rewards,CRO,1,,,EUR,0.1,0.11,rewards_platform_deposit_credited,",
            "2024-07-03 01:00:00,Convert Dust,ETC,-1,,,EUR,6,6,dust_conversion_debited,",
            "2024-07-03 01:00:01,Convert Dust,CRO,\"3,5\",,,EUR,5.9,6,dust_conversion_credited,",
            "2024-07-04 01:00:00,DPoS staking payment,CRO,-2,,,EUR,3,3,finance.dpos.staking.crypto_wallet,",
            "2024-07-05 01:00:00,Sold CRO,CRO,-1.5,EUR,3,EUR,3,3,crypto_viban_exchange,"];
        var path=Path.Combine(folder,"retail.csv");File.WriteAllLines(path,[header,..lines]);
        var store=new Store(Path.Combine(folder,"csv-profile"));
        var profile=new Profile{WebJournal=new WebJournal().Merge(TradePage([],["Jul 1, 2024 · Bought ETC · +2 ETC · €10 EUR"]),"en")};
        Check(TokenCsv.Recognizes(path) && store.ImportTokenCsv(profile,path,null)==6 && profile.ShowTokenCsv,"retail CSV routed to its own portfolio");
        var positions=profile.ActiveJournal.Positions();
        Check(positions.Single(p=>p.Market.Base=="ETC") is {Quantity:1,Cost:5,Bought:10,Sold:0} &&
            positions.Single(p=>p.Market.Base=="CRO") is {Quantity:3,RewardIncome:0.1m,Bought:0,Sold:3,Issue:""} &&
            profile.WebJournal.Positions().Single().Quantity==2,"dust moves cost and units, lockup is neutral and the web copy stays separate");
        File.WriteAllLines(path,[header,..lines.Reverse()]);
        var reopened=store.Load();
        Check(store.ImportTokenCsv(reopened,path,null)==0 && reopened.ActiveJournal.Entries.Count==6,"reordered CSV adds zero duplicates after encrypted reload");
        File.WriteAllLines(path,[header,lines[0],lines[0]]);
        Check(store.ImportTokenCsv(reopened,path,null)==1 && store.ImportTokenCsv(reopened,path,null)==0,"repeated identical rows keep multiplicity across overlapping exports");
        File.WriteAllLines(path,[header,lines[1],lines[2].Replace(",-1,",",bad,")]);
        try{store.ImportTokenCsv(reopened,path,null);throw new Exception("malformed file accepted");}
        catch(FormatException){Check(store.Load().TokenJournal.Entries.Count==7,"malformed file leaves the saved archive intact");}
        File.WriteAllLines(path,[header,lines[0],lines[1].Replace("CRO,1","DOT,1"),lines[2],lines[2].Replace("ETC,-1","DOT,-1"),lines[3]]);
        var multi=TokenCsv.Import(path,new()).Positions();
        Check(multi.Single(p=>p.Market.Base=="CRO") is {Quantity:3.5m,Cost:5,Issue:""} &&
            multi.Single(p=>p.Market.Base=="ETC") is {Quantity:1,Cost:5},"two source debits carry combined basis into one credit");
        File.WriteAllLines(path,[header,lines[3]]);
        Check(TokenCsv.Import(path,new()).Positions().Single() is {Quantity:3.5m,Issue:"tokenBasis"},"orphan conversion leg keeps quantity and flags unknown basis");
        string[] terra=[
            "2022-05-20 12:00:00,Bought LUNA,EUR,-10,LUNA,100000,EUR,10,11,viban_purchase,",
            "2022-05-29 12:00:00,Balance Conversion,LUNA,-100000,,,EUR,10,11,crypto_wallet_swap_debited,",
            "2022-05-29 12:00:00,Balance Conversion,LUNC,100000,,,EUR,10,11,crypto_wallet_swap_credited,",
            "2022-06-01 10:00:00,Adjustment (Credit),LUNA2,0.459238,,,EUR,3,3,admin_wallet_credited,",
            "2023-01-05 10:00:00,Adjustment (Credit),LUNA2,0.044648,,,EUR,1,1,admin_wallet_credited,",
            "2023-01-05 10:01:00,Convert Dust,LUNA2,-0.044648,,,EUR,1,1,dust_conversion_debited,",
            "2023-01-05 10:01:00,Convert Dust,CRO,2,,,EUR,1,1,dust_conversion_credited,"];
        File.WriteAllLines(path,[header,..terra]);
        var verified=TokenCsv.Import(path,new());
        var classic=verified.Positions().Single(p=>p.Market.Base=="LUNC");
        var cro=verified.Positions().Single(p=>p.Market.Base=="CRO");
        Check(verified.Entries.Count(e=>e.Deal?.Side=="AIRDROP")==2 && classic.Cost==10 && cro is {Quantity:2,Cost:0,Issue:""},
            "legacy LUNA cost stays on LUNC and dust carries zero airdrop cost to CRO");
        File.WriteAllLines(path,[header,terra[3].Replace("2022-06-01","2025-06-01")]);
        Check(TokenCsv.Import(path,verified).Entries.Last().Deal?.Side=="ADJUST","other LUNA2 adjustments remain unclassified");
        if(real==null)return;
        var liveStore=new Store(Path.Combine(folder,"csv-verification"));var trial=new Profile();
        int added=liveStore.ImportTokenCsv(trial,real,null);
        var balances=new Dictionary<string,decimal>();int rows=0;
        decimal Num(string s)=>decimal.Parse(s.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        using var csv=new TextFieldParser(real);csv.SetDelimiters(",");var h=csv.ReadFields()!;
        while(!csv.EndOfData)
        {
            var row=csv.ReadFields()!;rows++;string Field(string name)=>row[Array.IndexOf(h,name)];
            var kind=Field("Transaction Kind");
            if(kind is "finance.dpos.staking.crypto_wallet" or "finance.dpos.unstaking.crypto_wallet" or "finance.airdrop_arena.deposit.crypto_wallet" or
                "finance.airdrop_arena.withdrawal.crypto_wallet" or "crypto_earn_program_created" or "crypto_earn_program_withdrawn" or
                "supercharger_deposit" or "supercharger_withdrawal")continue;
            void Accumulate(string coin,string amount){if(coin!="" && !WebTradeParser.IsFiat(coin))balances[coin]=balances.GetValueOrDefault(coin)+Num(amount);}
            Accumulate(Field("Currency"),Field("Amount"));Accumulate(Field("To Currency"),Field("To Amount"));
        }
        var actual=liveStore.Load().TokenJournal;
        var totals=actual.Positions().ToDictionary(p=>p.Market.Base,p=>p.Quantity);
        Check(added==rows && actual.Entries.All(e=>!e.Pending) && totals.Count==balances.Count &&
            balances.All(k=>totals.GetValueOrDefault(k.Key)==k.Value),"all "+rows+" supplied rows classified and quantities reconciled for "+balances.Count+" assets");
        Check(liveStore.ImportTokenCsv(trial,real,null)==0,"supplied export reimports without duplicates");
        trial.Fx=trial.Fx with{Display="GBP"};
        var jobs=DailyForecasts.Jobs(trial,DateOnly.FromDateTime(DateTime.Today));
        Check(jobs.Count==2*balances.Count(k=>k.Value>0) && balances.Where(k=>k.Value>0).All(k=>jobs.Any(j=>j.Asset==k.Key && j.Horizon==1) && jobs.Any(j=>j.Asset==k.Key && j.Horizon==7)),
            "daily queue matches every positive CSV balance twice even when the display FX rate is unavailable");
    }
}
