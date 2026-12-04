using System.IO;
using Portfolio;

partial class Tests
{
    static void RewardTests(string path)
    {
        var reward=TradePage([],["Oct 27, 2025 · Staking Rewards · +1 CRO · €2.00 EUR"]);
        var book=new WebJournal().Merge(TradePage([],["Oct 26, 2025 · Bought CRO · +1 CRO · €10.00 EUR"]),"en").Merge(reward,"en");
        var position=book.Positions().Single();
        Check(position.RequiredSalePrice(10,false,0)==5.5m && position is {Quantity:2,Outlay:10,RewardIncome:2},"reward units participate in the sell threshold at zero cash outlay");
        var sold=book.Merge(TradePage([],["Oct 28, 2025 · Sold CRO · −2 CRO · €14.00 EUR"]),"en").Positions().Single();
        Check(sold is {Quantity:0,Cost:0,Realized:4,RewardIncome:2,Sold:14},"sale of reward units does not double count income in the cash profit");
        var unvalued=book.Merge(TradePage([],["Oct 29, 2025 · Staking Rewards · +2 CRO"]),"en").Positions().Single();
        Check(unvalued is {Quantity:4,Cost:10,UnvaluedRewards:true,Market.Quote:"EUR"},"a reward without fiat value credits units and marks the income total incomplete");
        var small=TradePage([],["Oct 29, 2025 · Staking Rewards · +0.12345678 CRO"]) with{Locale="it-IT"};
        Check(new WebJournal().Merge(small,"it").Positions("EUR").Single() is {Quantity:0.12345678m,UnvaluedRewards:true},"unvalued fractional reward retains the portal precision in an Italian session");
        foreach(var status in new[]{"Failed","Pending","Reversed","Processed · −1 CRO"})
            Check(new WebJournal().Merge(TradePage([],["Oct 27, 2025 · Staking Rewards · "+status+" · +1 CRO · €2.00 EUR"]),"en").Positions().Count==0,"no reward income for "+status);
        var old=book.Entries.Last() with{Deal=null,Signature=""};
        var store=new Store(Path.Combine(path,"old-rewards"));
        store.Save(new Profile{WebJournal=new(){Entries=[old,old with{Key="excluded",Ignored=true,Reviewed=true}]}});
        var restored=store.Load().WebJournal.Merge(reward,"en");
        Check(restored.Entries.Count==2 && restored.Positions().Single() is {Quantity:1,RewardIncome:2} &&
            restored.Entries[1] is {Ignored:true,Deal:null},"encrypted legacy archive restores reward income once and preserves exclusions");
        var it=TradePage(["Data","Tipo","Quantità","Valuta","Controvalore"],["2025-10-27","Ricompensa","0,25","CRO","0,02 EUR"]) with{Locale="it-IT"};
        Check(new WebJournal().Merge(it,"it").Positions().Single() is {Quantity:0.25m,RewardIncome:0.02m},"Italian table reward with separate asset column");
    }
}
