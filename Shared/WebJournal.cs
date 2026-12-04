using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Portfolio;

public record WebDeal(DateTimeOffset When,bool Timed,string Side,string Asset,string Quote,decimal Quantity,decimal Cash)
{
    [JsonIgnore] public bool IsReward=>Side is "REWARD" or "AIRDROP";
    [JsonIgnore] public string Pair=>Asset+"/"+Quote;
    [JsonIgnore] public string Signature=>FormattableString.Invariant($"{When.UtcTicks}|{Timed}|{Side}|{Asset}|{Quote}|{Quantity:G29}|{Cash:G29}");
}

public record WebEvidence(string[] Headers,string[] Cells,string? Locale=null,string? PortalCurrency=null)
{
    [JsonIgnore] public string Display=>string.Join(" · ",Cells.Select((s,i)=>i<Headers.Length && Headers[i].Length>0?Headers[i]+" = "+s:s));
    [JsonIgnore] public string Fingerprint=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001F",
        Cells.Select((s,i)=>Clean(i<Headers.Length?Headers[i]:"")+"="+Clean(s)).Order(StringComparer.Ordinal)))));
    static string Clean(string s)=>Regex.Replace(s.Trim(),@"\s+"," ").ToUpperInvariant();
}

public record WebMoment(DateTimeOffset When,bool Timed);
public record WebMovement(string Key,string Reference,WebDeal? Deal,List<WebEvidence> Evidence,string Signature,
                          bool Reviewed=false,bool Ignored=false,bool Conflict=false,int Copies=1,WebMoment? Observed=null)
{
    [JsonIgnore] public bool Pending=>!Ignored && (Deal==null || Conflict);
    public FxAmounts? Fx {get;init;}
    public WebMoment? DateShown(CultureInfo culture)=>Deal is {} d?new(d.When,d.Timed):
        Observed??Evidence.Select(e=>WebTradeParser.Moment(e,culture,null)).FirstOrDefault(m=>m!=null);
}
public record WebJournal
{
    public bool TokenSource {get;init;}
    public List<WebMovement> Entries {get;init;}=[];
    public decimal? Goal {get;init;}
    public bool? Lifetime {get;init;}
    public decimal ExitFee {get;init;}
    public Dictionary<string,decimal> Marks {get;init;}=new();
    public Dictionary<string,FxAmounts> MarkFx {get;init;}=new();
    public static bool LooksLikeHistory(WebReading reading)=>reading.Tables.Any(table=>
        table.Columns.Any(WebTradeParser.IsHistoryHeader) || table.Rows.Any(row=>WebTradeParser.IsMovement(string.Join(" ",row))));

    public WebJournal Merge(WebReading reading,string fallbackLanguage)
    {
        if(reading.History==false || (reading.History==null && !LooksLikeHistory(reading)))return this;
        var list=Entries.ToList();
        var refs=new Dictionary<string,int>(StringComparer.Ordinal);
        var matches=new Dictionary<string,List<int>>(StringComparer.Ordinal);
        void Index(string identity,int index)
        {
            if(identity=="")return;
            if(!matches.TryGetValue(identity,out var indices))matches[identity]=indices=[];
            if(!indices.Contains(index))indices.Add(index);
        }
        for(int i=0;i<list.Count;i++)
        {
            var entry=list[i];
            if(entry.Reference!="")refs[entry.Reference]=i;
            foreach(var evidence in entry.Evidence)Index(evidence.Fingerprint,i);
            Index(entry.Signature,i);
            if(entry.Reviewed && entry.Deal!=null)Index(entry.Deal.Signature,i);
        }
        var claimed=new HashSet<int>();
        var culture=WebTradeParser.PageCulture(reading.Locale,fallbackLanguage);
        foreach(var table in reading.Tables)
        {
            if(reading.History!=true && !table.Columns.Any(WebTradeParser.IsHistoryHeader) &&
                !table.Rows.Any(row=>WebTradeParser.IsMovement(string.Join(" ",row))))continue;
            foreach(var cells in table.Rows)
            {
                var evidence=new WebEvidence(table.Columns,cells,reading.Locale,reading.PortalCurrency);
                var (reference,deal)=WebTradeParser.Read(evidence,culture,reading.At);
                var moment=deal==null?WebTradeParser.Moment(evidence,culture,reading.At):new WebMoment(deal.When,deal.Timed);
                string signature=deal?.Signature??"", raw=evidence.Fingerprint;
                int index=-1;
                if(reference!="" && refs.TryGetValue(reference,out var indexed))index=indexed;
                else
                {
                    foreach(var key in new[]{signature,raw})
                    {
                        if(!matches.TryGetValue(key,out var candidates))continue;
                        index=candidates.FirstOrDefault(i=>!claimed.Contains(i) && (reference=="" || list[i].Reference=="") &&
                            (moment==null || list[i].Observed==null || list[i].Observed!.When.Date==moment.When.Date) &&
                            (key!=raw || signature=="" || list[i].Signature=="" || list[i].Signature==signature),-1);
                        if(index>=0)break;
                    }
                }
                if(index<0)
                {
                    index=list.Count;
                    list.Add(new(Guid.NewGuid().ToString("N"),reference,deal,[evidence],signature,Observed:moment));
                }
                else
                {
                    var existing=list[index];
                    if(moment!=null && (existing.Observed==null || moment.Timed && !existing.Observed.Timed))
                        existing=existing with{Observed=moment};
                    if(reference!="" && existing.Reference=="")existing=existing with{Reference=reference};
                    if(!existing.Evidence.Any(e=>e.Fingerprint==raw))
                    {
                        bool incompatible=deal!=null && existing.Signature!="" && existing.Signature!=signature ||
                            (existing.Deal!=null && WebTradeParser.IsNonFinal(evidence));
                        existing=existing with{Evidence=[..existing.Evidence,evidence],Conflict=existing.Conflict||incompatible,
                            Ignored=incompatible?false:existing.Ignored};
                    }
                    if(deal!=null && existing.Signature=="")
                        existing=existing with{Signature=signature,Deal=existing.Reviewed?existing.Deal:deal};
                    list[index]=existing;
                }
                if(reference!="")refs[reference]=index;
                Index(signature,index);Index(raw,index);claimed.Add(index);
            }
        }
        return this with{Entries=list};
    }

    public WebJournal RepairCardQuantities(string language)
    {
        List<WebMovement>? fixedEntries=null;
        for(int i=0;i<Entries.Count;i++)
        {
            var e=Entries[i];
            if(e.Reviewed || e.Conflict || e.Ignored || e.Evidence.Count!=1 || e.Deal is not {} old)continue;
            var card=e.Evidence[0];
            if(card.Headers.Length!=0 || !Regex.IsMatch(string.Join(" ",card.Cells),@"\b(?:19|20)\d{2}\b"))continue;
            var parsed=WebTradeParser.Read(card,WebTradeParser.PageCulture(card.Locale,language),old.When.ToUnixTimeMilliseconds()).Deal;
            if(parsed!=null && parsed.Quantity!=old.Quantity && parsed with{Quantity=old.Quantity}==old)
            {
                fixedEntries??=Entries.ToList();
                fixedEntries[i]=e with{Deal=parsed,Signature=parsed.Signature};
            }
        }
        return fixedEntries==null?this:this with{Entries=fixedEntries};
    }

    public WebJournal RestoreRewardIncome(string language)
    {
        List<WebMovement>? updated=null;
        for(int i=0;i<Entries.Count;i++)
        {
            var entry=Entries[i];
            if(entry.Deal!=null || entry.Reviewed || entry.Ignored || entry.Conflict || entry.Evidence.Count==0 ||
                entry.Evidence.Any(e=>WebTransaction.Inspect(e).Type!="txReward"))continue;
            var parsed=entry.Evidence.Select(e=>WebTradeParser.Read(e,WebTradeParser.PageCulture(e.Locale,language),null,entry.Observed).Deal).Distinct().ToList();
            if(parsed is not [{IsReward:true} reward])continue;
            updated??=Entries.ToList();
            updated[i]=entry with{Deal=reward,Signature=reward.Signature};
        }
        return updated==null?this:this with{Entries=updated};
    }

    public List<Position> Positions(string fallbackCurrency="USD")
    {
        if(TokenSource)return TokenPositions.Build(this,fallbackCurrency);
        var recorded=Entries.Where(e=>!e.Ignored && !e.Pending).ToList();
        var knownQuotes=recorded.Select(e=>e.Deal!).Where(d=>d.Quote!="").ToLookup(d=>d.Asset,d=>d.Quote);
        string Quote(WebDeal d)
        {
            if(d.Quote!="")return d.Quote;
            var known=knownQuotes[d.Asset].Distinct().Take(2).ToArray();
            return known.Length==1?known[0]:fallbackCurrency;
        }
        var groups=recorded.GroupBy(e=>e.Deal!.Asset+"/"+Quote(e.Deal)).ToList();
        var mixed=groups.GroupBy(g=>g.First().Deal!.Asset).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        var positions=new List<Position>();
        foreach(var group in groups.OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            var first=group.First().Deal!;
            var pos=new Position(group.Key,new Market(first.Asset,Quote(first),0,true));
            var days=group.GroupBy(e=>e.Deal!.When.LocalDateTime.Date);
            bool BothDirections(IEnumerable<WebMovement> trades)=>trades.Any(e=>e.Deal!.Side=="SELL") && trades.Any(e=>e.Deal!.Side!="SELL");
            bool orderUnknown=days.Any(day=>day.Any(e=>!e.Deal!.Timed) && BothDirections(day))
                || group.GroupBy(e=>e.Deal!.When).Any(BothDirections);
            foreach(var entry in group.OrderBy(e=>e.Deal!.When))
            {
                var d=entry.Deal!;
                if(d.IsReward)
                {
                    pos.Quantity+=d.Quantity*entry.Copies;
                    pos.RewardIncome+=d.Cash*entry.Copies;
                    if(d.Quote=="")pos.UnvaluedRewards=true;
                    continue;
                }
                pos.Add(new(entry.Key,0,group.Key,d.Side,d.Quantity*entry.Copies,0,0,d.Quote),d.Cash*entry.Copies);
            }
            if(orderUnknown)pos.Issue="waOrder";
            if(mixed.Contains(first.Asset))pos.Issue="mixed";
            positions.Add(pos);
        }
        return positions;
    }
}
