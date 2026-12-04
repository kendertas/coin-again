namespace Portfolio;

public static class TokenPositions
{
    public static List<Position> Build(WebJournal book,string fallback)
    {
        var rows=book.Entries.Where(e=>!e.Ignored && !e.Pending).OrderBy(e=>e.Deal!.When).ToList();
        var quotes=rows.Select(e=>e.Deal!).Where(d=>d.Quote!="").ToLookup(d=>d.Asset,d=>d.Quote);
        var positions=new Dictionary<string,Position>();
        Position Account(WebDeal d)
        {
            string quote=d.Quote;
            if(quote==""){var known=quotes[d.Asset].Distinct().Take(2).ToArray();quote=known.Length==1?known[0]:fallback;}
            string pair=d.Asset+"/"+quote;
            if(!positions.TryGetValue(pair,out var p))positions[pair]=p=new(pair,new(d.Asset,quote,0,true));
            return p;
        }
        bool IsConversion(WebMovement e)=>e.Deal!.Side is "SWAP_IN" or "SWAP_OUT";
        // A batch can have several debits. Require a single credit and the same conversion family.
        var starts=new Dictionary<string,List<WebMovement>>();
        foreach(var family in rows.Where(IsConversion).GroupBy(e=>e.Evidence[0].Cells[9].StartsWith("dust_",StringComparison.Ordinal)))
        {
            List<WebMovement>? batch=null;
            foreach(var e in family)
            {
                if(batch==null || e.Deal!.When-batch[0].Deal!.When>TimeSpan.FromSeconds(3))
                {batch=[];starts[e.Key]=batch;}
                batch.Add(e);
            }
        }
        void Convert(List<WebMovement> batch)
        {
            var credits=batch.Where(e=>e.Deal!.Side=="SWAP_IN").ToList();
            var debits=batch.Where(e=>e.Deal!.Side=="SWAP_OUT").ToList();
            bool known=credits.Count==1 && debits.Count>0 && batch.Select(e=>Account(e.Deal!).Market.Quote).Distinct().Count()==1;
            decimal basis=0;
            foreach(var e in debits)
            {
                var d=e.Deal!;var p=Account(d);
                decimal quantity=d.Quantity*e.Copies;
                bool enough=p.Quantity>=quantity && p.Quantity>0;
                decimal removed=enough?(quantity==p.Quantity?p.Cost:p.Cost*(quantity/p.Quantity)):p.Cost;
                if(!enough || p.Issue!="")known=false;
                p.Quantity-=quantity;p.Cost-=removed;p.ConvertedBasis-=removed;basis+=removed;
            }
            foreach(var e in credits)
            {
                var d=e.Deal!;var p=Account(d);p.Quantity+=d.Quantity*e.Copies;
                if(known){p.Cost+=basis;p.ConvertedBasis+=basis;p.Peak=Math.Max(p.Peak,p.Outlay+p.ConvertedBasis);}
            }
            if(!known)foreach(var e in batch)Account(e.Deal!).Issue="tokenBasis";
        }
        foreach(var e in rows)
        {
            var d=e.Deal!;
            if(IsConversion(e)){if(starts.TryGetValue(e.Key,out var batch))Convert(batch);continue;}
            if(d.Side is "LOCK" or "UNLOCK")continue;
            var p=Account(d);
            decimal qty=d.Quantity*e.Copies,value=d.Cash*e.Copies;
            switch(d.Side)
            {
                case "REWARD":case "AIRDROP":
                    p.Quantity+=qty;p.RewardIncome+=value;p.UnvaluedRewards|=d.Quote=="";
                    break;
                case "ADJUST":
                    p.Quantity+=qty;p.Issue="tokenBasis";
                    break;
                case "BUY":case "SELL":
                    p.Add(new(e.Key,0,p.Pair,d.Side,qty,0,0,p.Market.Quote),value);
                    break;
            }
        }
        foreach(var group in positions.Values.GroupBy(p=>p.Market.Base).Where(g=>g.Count()>1))
            foreach(var p in group)p.Issue="mixed";
        return positions.Values.OrderBy(p=>p.Pair,StringComparer.Ordinal).ToList();
    }
}
