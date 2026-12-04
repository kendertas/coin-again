namespace Portfolio;

public static class TerraAirdrop
{
    // Terra's post-attack allocation per old LUNA, with 30% at genesis and 24 monthly releases.
    const decimal PostAttackRatio=0.000015307927m;
    static DateTime Utc(int year,int month,int day)=>new(year,month,day,0,0,0,DateTimeKind.Utc);

    public static WebJournal Recognize(WebJournal book)
    {
        var migration=book.Entries.Where(e=>e.Deal is {Side:"SWAP_IN",Asset:"LUNC"} d &&
            d.When.UtcDateTime>=Utc(2022,5,27) && d.When.UtcDateTime<Utc(2022,6,2) &&
            book.Entries.Any(other=>other.Deal is {Side:"SWAP_OUT",Asset:"LUNA"} old && old.Quantity==d.Quantity &&
                Math.Abs((old.When-d.When).TotalSeconds)<=3)).ToList();
        if(migration.Count!=1)return book;
        decimal allocation=migration[0].Deal!.Quantity*PostAttackRatio;
        bool IsCredit(WebEvidence v)
        {
            int index=Array.IndexOf(v.Headers,"Transaction Kind");
            return index>=0 && index<v.Cells.Length && v.Cells[index]=="admin_wallet_credited";
        }
        var credits=book.Entries.Where(e=>e.Deal is {Asset:"LUNA2",Side:"ADJUST" or "AIRDROP"} && e.Evidence.Any(IsCredit)).ToList();
        var recognized=new HashSet<string>();
        bool Match(DateTime first,DateTime until,decimal quantity)
        {
            var matches=credits.Where(e=>e.Deal!.When.UtcDateTime>=first && e.Deal.When.UtcDateTime<until &&
                Math.Abs(e.Deal.Quantity-quantity)<0.000001m).ToList();
            if(matches.Count!=1)return false;
            recognized.Add(matches[0].Key);
            return true;
        }
        if(!Match(Utc(2022,5,28),Utc(2022,6,8),allocation*0.30m))return book;
        for(int month=0;month<24;month++)
        {
            var first=Utc(2022,12,15).AddMonths(month);
            Match(first,first.AddMonths(1),allocation*0.70m/24);
        }
        var entries=book.Entries.Select(e=>{
            if(e.Reviewed || e.Ignored || e.Conflict || e.Deal is not {Side:"ADJUST"} d || !recognized.Contains(e.Key))return e;
            var airdrop=d with{Side="AIRDROP"};
            return e with{Deal=airdrop,Signature=airdrop.Signature};
        }).ToList();
        return book with{Entries=entries};
    }
}
