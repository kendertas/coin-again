using System.Text.RegularExpressions;

namespace Portfolio;

public record WebTransaction(string Type,string From="",string To="",string Asset="")
{
    static readonly Dictionary<string,string> Names=new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bitcoin"]="BTC",["Ethereum"]="ETH",["Cronos"]="CRO",["Solana"]="SOL",
        ["Dogecoin"]="DOGE",["Cardano"]="ADA",["Litecoin"]="LTC",["Polkadot"]="DOT",
        ["Shiba Inu"]="SHIB",["Bitcoin Cash"]="BCH",["Chainlink"]="LINK",
        ["Avalanche"]="AVAX",["Ripple"]="XRP",["US Dollar"]="USD",["Euro"]="EUR",
        ["Pound Sterling"]="GBP",["Tether"]="USDT",["USD Coin"]="USDC"
    };
    static readonly HashSet<string> Words=new("BUY SELL SOLD SWAP FIAT CRYPTO CARD VISA ATM APP NET TOTAL FEE FEES ID UTC GMT AM PM FROM TO WITH FOR THE AND".Split());
    public static string Currency(string value)
    {
        var s=value.Trim();
        if(s=="€")return "EUR";
        if(s=="£")return "GBP";
        if(Names.TryGetValue(s,out var name))return name;
        var suffix=Regex.Match(s,@"\(([A-Z0-9]{1,12})\)$");
        if(suffix.Success)s=suffix.Groups[1].Value;
        return (WebTradeParser.IsFiat(s)||WebTradeParser.IsAsset(s))&&!Words.Contains(s)?s:"";
    }
    static string Named(string text)
    {
        var literal=Currency(text);
        if(literal!="")return literal;
        foreach(var name in Names.Keys.OrderByDescending(x=>x.Length))
            if(Regex.IsMatch(text,@"^"+Regex.Escape(name)+@"(?:\b|$)",RegexOptions.IgnoreCase))return Names[name];
        return Currency(Regex.Match(text,@"^([A-Z0-9]{1,12})\b").Groups[1].Value);
    }
    public static WebTransaction Inspect(WebEvidence e)
    {
        string Field(params string[] labels)
        {
            for(int i=0;i<Math.Min(e.Headers.Length,e.Cells.Length);i++)
                if(labels.Contains(e.Headers[i].Trim(),StringComparer.OrdinalIgnoreCase))return e.Cells[i].Trim();
            return "";
        }
        var original=Field("transaction type","tipo transazione","type","tipo","transaction kind","kind","side");
        var description=Field("transaction description","description","descrizione","transaction","transazione");
        string label=(original+" "+description).Trim();
        if(label=="")label=string.Join(" · ",e.Cells);
        label=label.Replace('_',' ');
        bool Has(string pattern)=>Regex.IsMatch(label,@"\b(?:"+pattern+@")\b",RegexOptions.IgnoreCase);
        var type=Has("cashback|cash back")?"txCashback":
            Has("reward[s]?|ricompens[ae]|interest|interessi|rebate|bonus")?"txReward":
            Has("unstak(?:e|ing)|unstaked|unlocked|sblocco")?"txUnstake":
            Has("stak(?:e|ed|ing)|earn lockup|lockup")?"txStake":
            Has("withdraw(?:al|n)?|prelievo|prelevato")?"txWithdraw":
            Has("deposit(?:ed)?|deposito|versamento")?"txDeposit":
            Has("transfer(?:red)?|trasferimento|sent|received|ricevut[oa]|inviat[oa]")?"txTransfer":
            Has("card payment|card purchase|pagamento carta")?"txCard":
            Has("bought|buy|purchase[d]?|acquisto|acquistat[oa]|comprat[oa]|fiat to crypto")?"buy":
            Has("sold|sell|sale|vendita|vendut[oa]|crypto to fiat")?"sell":
            Has("swap(?:ped)?|exchang(?:e|ed)|convert(?:ed)?|conversion[e]?|scambio|convertit[oa]|crypto to crypto")?"txSwap":"txUnknown";
        var from=Currency(Field("from currency","source currency","valuta di origine","from asset","from","da"));
        var to=Currency(Field("to currency","destination currency","valuta di destinazione","to asset","to","a"));
        var asset=Currency(Field("asset","symbol","token symbol","asset name","coin name","token","coin","crypto","criptovaluta","currency","valuta"));
        if(from=="" && to!="" && asset!="")from=asset;
        foreach(var segment in Regex.Split(description==""?label:description,@"\r?\n|\s*·\s*"))
        {
            var composition=Regex.Split(segment,@"\s*(?:→|->|=>|>)\s*|\s+(?:to|in|a)\s+",RegexOptions.IgnoreCase);
            if(composition.Length!=2)continue;
            var left=Regex.Replace(composition[0],@"^.*(?:^|\b)(?:converted|convertito|swap|scambio|from|da)\s+","",RegexOptions.IgnoreCase);
            var leftAsset=Named(left.Trim());var rightAsset=Named(composition[1].Trim());
            if(leftAsset!="" && rightAsset!=""){if(from=="")from=leftAsset;if(to=="")to=rightAsset;break;}
        }
        if(from!="" && to!="" && type is "txUnknown" or "txSwap" or "buy" or "sell")
            type=WebTradeParser.IsFiat(from)&&WebTradeParser.IsAsset(to)?"buy":
                WebTradeParser.IsAsset(from)&&WebTradeParser.IsFiat(to)?"sell":
                WebTradeParser.IsAsset(from)&&WebTradeParser.IsAsset(to)?"txSwap":type;
        var cryptos=new HashSet<string>();
        var debit=new HashSet<string>();var credit=new HashSet<string>();
        for(int i=0;i<e.Cells.Length;i++)
        {
            string header=i<e.Headers.Length?e.Headers[i]:"";
            if(Regex.IsMatch(header,"fee|commission|price|prezzo|balance|saldo|reference|(^| )id($| )",RegexOptions.IgnoreCase))continue;
            foreach(var part in Regex.Split(e.Cells[i],@"\r?\n|\s*·\s*"))
            {
                var m=Regex.Match(part.Trim(),@"^(?:[+−\-]?\s*[\d.,\s]+\s*([A-Z][A-Z0-9]{0,11})|([A-Z][A-Z0-9]{0,11})\s*[+−\-]?[\d.,\s]+)$");
                var code=Currency(m.Groups[1].Value+m.Groups[2].Value);
                if(code!="" && WebTradeParser.IsAsset(code))
                {
                    cryptos.Add(code);
                    if(Regex.IsMatch(part,@"[-−]\s*\d"))debit.Add(code);
                    if(Regex.IsMatch(part,@"\+\s*\d"))credit.Add(code);
                }
            }
        }
        if(type=="txSwap" && debit.Count==1 && credit.Count==1 && debit.Single()!=credit.Single())
        {if(from=="")from=debit.Single();if(to=="")to=credit.Single();}
        if(asset=="" && type!="txUnknown")
        {
            var m=Regex.Match(label,@"\b(?:bought|sold|buy|sell|purchase(?:d)?|sale|acquisto|vendita|acquistat[oa]|vendut[oa]|deposited|withdrawn|sent|received|deposito|prelievo|inviat[oa]|ricevut[oa])\s+(?:(?:of|di)\s+)?(.+)",RegexOptions.IgnoreCase);
            asset=Named(m.Groups[1].Value.Trim());
        }
        if(asset=="" && cryptos.Count==1)asset=cryptos.Single();
        if(WebTradeParser.IsFiat(asset) && type is "buy" or "sell")asset="";
        if(type=="buy" && to=="")to=asset;
        if(type=="sell" && from=="")from=asset;
        if(type is "txReward" or "txCashback" or "txDeposit" && to=="")to=asset;
        if(type=="txWithdraw" && from=="")from=asset;
        if(type=="txTransfer" && Has("received|ricevut[oa]") && to=="")to=asset;
        if(type=="txTransfer" && Has("sent|inviat[oa]") && from=="")from=asset;
        if(WebTradeParser.IsFiat(asset))asset="";
        if(type is "buy" or "sell")asset=type=="buy"?to:from;
        return new(type,from,to,asset);
    }
}
