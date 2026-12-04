using System.Globalization;
using System.Text.RegularExpressions;
namespace Portfolio;

public static class WebTradeParser
{
    static readonly HashSet<string> Fiat=new("EUR USD GBP CHF AUD CAD JPY SGD NZD HKD PLN NOK SEK DKK HUF CZK RON BRL MXN TRY ZAR KRW AED ARS TWD ISK CNY IDR ILS INR MYR PHP THB".Split());
    static readonly Regex Buy=new(@"\b(buy|bought|purchase[d]?|acquisto|acquistat[oa]|comprat[oa])\b",RegexOptions.IgnoreCase);
    static readonly Regex Sell=new(@"\b(sell|sold|sale|vendita|vendut[oa])\b",RegexOptions.IgnoreCase);
    static readonly Regex Other=new(@"\b(swap|deposit|withdrawal|transfer|rewards?|cashback|deposito|prelievo|trasferimento|ricompens[ae]|scambio|convert(?:ed)?|conversione)\b",RegexOptions.IgnoreCase);
    static readonly Regex NonFinal=new(@"\b(pending|processing|failed|cancelled|canceled|declined|refunded|reversed|annullat[oa]|rifiutat[oa]|in attesa|in elaborazione|fallit[oa]|stornat[oa]|rimborsat[oa])\b",RegexOptions.IgnoreCase);
    const string Number=@"[-+−]?(?:\d+(?:[.,]\d+)*|\d{1,3}(?:[ \u00a0\u202f]\d{3})+(?:[.,]\d+)?)";
    static readonly Regex Money=new(@"^(?:(?<ccy>[A-Z][A-Z0-9]{1,10}|€|£)\s*(?<n>"+Number+@")|(?<n>"+Number+@")\s*(?<ccy>[A-Z][A-Z0-9]{1,10}|€|£))$");
    public static bool IsMovement(string value)=>Buy.IsMatch(value)||Sell.IsMatch(value)||Other.IsMatch(value);
    public static bool IsNonFinal(WebEvidence e)=>NonFinal.IsMatch(string.Join(" ",e.Cells));
    public static bool IsHistoryHeader(string h)=>Normal(h) is "transaction id" or "id transazione" or "trade id" or "transaction type" or "tipo transazione" or "transaction description";
    public static CultureInfo PageCulture(string? locale,string fallback)
    {
        try{return CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(locale)?fallback:locale);}
        catch(CultureNotFoundException){return CultureInfo.InvariantCulture;}
    }
    static string Normal(string text)=>Regex.Replace(text.Trim().ToLowerInvariant(),@"\s+"," ");
    public static bool IsFiat(string s)=>Fiat.Contains(s);
    public static bool IsAsset(string s)=>Regex.IsMatch(s,@"^[A-Z0-9]{1,12}$")&&s.Any(char.IsAsciiLetter)&&!IsFiat(s);
    public static bool NumberValue(string input,CultureInfo culture,out decimal result)
    {
        result=0;
        var s=input.Trim().Replace('−','-');
        var nf=culture.NumberFormat;
        string group=Regex.Escape(nf.NumberGroupSeparator),point=Regex.Escape(nf.NumberDecimalSeparator);
        if(!Regex.IsMatch(s,@"^[+-]?(?:\d+|\d{1,3}(?:"+group+@"\d{3})+)(?:"+point+@"\d+)?$"))return false;
        return decimal.TryParse(s,NumberStyles.Number,culture,out result) && Math.Abs(result)<=1_000_000_000_000_000_000m;
    }
    static (string Currency,decimal Value)? ParseAmount(string text,string unit,CultureInfo culture,string? portalCurrency)
    {
        if(WebWallet.Fiat(text,culture,true,unit==""?portalCurrency:unit) is {} fiat && (unit=="" || unit==fiat.Currency))
            return (fiat.Currency,Math.Abs(fiat.Amount));
        if(text.Contains('$') && unit is "USD" or "AUD" or "CAD" or "NZD" or "SGD" or "HKD")text=text.Replace("$",unit+" ");
        var match=Money.Match(text.Trim());
        if(match.Success)
        {
            string c=match.Groups["ccy"].Value;
            if(c=="€")c="EUR";if(c=="£")c="GBP";
            if(unit!="" && c!=unit)return null;
            return NumberValue(match.Groups["n"].Value,culture,out var n)?(c,Math.Abs(n)):null;
        }
        return unit!="" && NumberValue(text,culture,out var num)?(unit,Math.Abs(num)):null;
    }
    public static bool DateValue(string text,CultureInfo culture,out DateTimeOffset when,out bool timed)
    {
        timed=Regex.IsMatch(text,@"\b\d{1,2}:\d{2}\b|T\d{2}:\d{2}");
        when=default;
        if(!Regex.IsMatch(text,@"\b(?:19|20)\d{2}\b|^\d{4}-\d{2}-\d{2}T"))return false;
        var ambiguous=Regex.Match(text,@"^\s*(\d{1,2})/(\d{1,2})/\d{4}");
        if(culture.Name=="en" && ambiguous.Success && int.Parse(ambiguous.Groups[1].Value)<=12 &&
            int.Parse(ambiguous.Groups[2].Value)<=12 && ambiguous.Groups[1].Value!=ambiguous.Groups[2].Value)return false;
        const DateTimeStyles styles=DateTimeStyles.AllowWhiteSpaces|DateTimeStyles.AssumeLocal;
        if(DateTimeOffset.TryParse(text,culture,styles,out when))return true;
        return Regex.IsMatch(text,@"\b\p{L}{3,}\b") &&
            (DateTimeOffset.TryParse(text,CultureInfo.GetCultureInfo("en-US"),styles,out when) ||
             DateTimeOffset.TryParse(text,CultureInfo.GetCultureInfo("it-IT"),styles,out when));
    }
    public static WebMoment? Moment(WebEvidence e,CultureInfo culture,long? readAt)
    {
        var parts=e.Cells.SelectMany(c=>Regex.Split(c,@"\s*·\s*|\r?\n|\t")).Select(s=>s.Trim()).ToArray();
        string? clock=parts.FirstOrDefault(x=>Regex.IsMatch(x,@"^\d{1,2}:\d{2}(?::\d{2})?(?:\s*[ap]m)?$",RegexOptions.IgnoreCase));
        WebMoment? day=null;
        foreach(var part in parts)
        {
            string value=Regex.Replace(part,@"^(?:date (?:and|&) time|data e ora|date|data)\s*:\s*","",RegexOptions.IgnoreCase);
            value=Regex.Replace(value,@"\s+(?:at|alle)\s+(?=\d{1,2}:\d{2})"," ",RegexOptions.IgnoreCase);
            if(Regex.IsMatch(value,@"^\d+$"))continue;
            var relative=Regex.Match(value,@"^(today|yesterday|oggi|ieri)(?:[\s,]+(\d{1,2}:\d{2}(?::\d{2})?(?:\s*[ap]m)?))?$",RegexOptions.IgnoreCase);
            if(relative.Success && readAt.HasValue)
            {
                var previous=Normal(relative.Groups[1].Value) is "yesterday" or "ieri";
                value=DateTimeOffset.FromUnixTimeMilliseconds(readAt.Value).LocalDateTime.Date.AddDays(previous?-1:0)
                    .ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+" "+relative.Groups[2].Value;
            }
            if(!DateValue(value,culture,out var when,out var timed))continue;
            if(timed)return new(when,true);
            if(clock!=null && DateValue(value.Trim()+" "+clock,culture,out var exact,out _))day??=new(exact,true);
            else day??=new(when,false);
        }
        return day;
    }
    public static (string Reference, WebDeal? Deal) Read(WebEvidence e,CultureInfo culture,long? readAt,WebMoment? observed=null)
    {
        (string Currency,decimal Value)? Amount(string text,string unit,CultureInfo format)=>ParseAmount(text,unit,format,e.PortalCurrency);
        var columns=e.Headers.Select(Normal).ToArray();
        string Field(params string[] labels)
        {
            int i=Array.FindIndex(columns,h=>labels.Contains(h));
            if(i>=0 && i<e.Cells.Length)return e.Cells[i].Trim();
            for(int j=0;j<Math.Min(columns.Length,e.Cells.Length);j++)
            {
                var match=Regex.Match(columns[j],@"^(.+?)\s*\(([a-z0-9]{2,10})\)$");
                if(match.Success && labels.Contains(match.Groups[1].Value.Trim()) && NumberValue(e.Cells[j],culture,out _))
                    return e.Cells[j].Trim()+" "+match.Groups[2].Value.ToUpperInvariant();
            }
            return "";
        }
        var reference=Field("transaction id","trade id","id transazione","id operazione","reference id","id","transaction reference");
        if(reference is "-" or "—" or "N/A")reference="";
        var parts=e.Cells.SelectMany(c=>Regex.Split(c,@"\s*·\s*|\r?\n|\t")).Select(s=>s.Trim()).Where(s=>s!="").ToArray();
        // The portal can format a whole card in English even under an Italian browser locale.
        // Use the unambiguous fiat amount to interpret a quantity such as "+2.345 ETC".
        var amountCulture=culture;
        if(e.Headers.Length==0)
        {
            var fiatFormats=parts.Select(s=>WebWallet.Fiat(s,culture,true,e.PortalCurrency))
                .Where(x=>x.HasValue).Select(x=>x!.Value.Format).Distinct().ToList();
            if(fiatFormats.Count==1)amountCulture=fiatFormats[0];
        }
        var raw=string.Join(" ",parts);
        if(reference=="")reference=Regex.Match(raw,@"(?:transaction id|trade id|id transazione|id operazione)\s*[:#]\s*([a-z0-9_-]+)",RegexOptions.IgnoreCase).Groups[1].Value;
        var identification=WebTransaction.Inspect(e);
        bool buy=identification.Type=="buy",sell=identification.Type=="sell",reward=identification.Type=="txReward";
        if((!buy && !sell && !reward) || NonFinal.IsMatch(raw))return(reference,null);
        if((Moment(e,culture,readAt)??observed) is not {} moment)return(reference,null);
        var (when,timed)=moment;
        var side=buy?"BUY":"SELL";
        string asset=buy||reward?identification.To:identification.From;
        if(!IsAsset(asset))asset="";
        string quote=Field("quote currency","fiat currency","native currency","valuta fiat","valuta di quotazione").ToUpperInvariant();
        if(quote==""){var leg=buy?identification.From:identification.To;if(IsFiat(leg))quote=leg;}
        string cashNet=Field("net total","total incl. fees","total including fees","totale incluse commissioni","totale netto","amount paid","amount received","importo pagato","importo ricevuto");
        string cashGross=Field("gross total","subtotal","subtotale","totale lordo");
        string cashField=cashNet!=""?cashNet:cashGross!=""?cashGross:Field("total","totale","cash amount","fiat amount","controvalore","importo fiat");
        if(reward && cashField=="")cashField=Field("native amount","fiat value","valore fiat");
        string qtyField=Field("quantity","qty","quantità","quantita","crypto amount","quantità crypto","amount","importo");
        if(!reward && identification.From!="" && identification.To!="")
        {
            string fromAmount=Field("from amount","source amount","importo di origine");
            string toAmount=Field("to amount","destination amount","importo di destinazione");
            if(fromAmount=="")fromAmount=Field("amount","importo");
            if(fromAmount!="" && toAmount!="")
            {
                qtyField=buy?toAmount:fromAmount;
                if(cashField=="")cashField=buy?fromAmount:toAmount;
            }
        }
        if(reward && qtyField=="")qtyField=Field("to amount","importo di destinazione");
        var units=Amount(qtyField,asset,culture);
        var cash=Amount(cashField,quote,culture);
        var feeText=Field("fee","fees","commission","commissione","commissioni");
        bool hasFee=feeText!="" && feeText!="—" && feeText!="-";
        // Card/list layouts often show one crypto amount and one settlement amount.
        if((units==null || cash==null) && !hasFee)
        {
            var alternate=CultureInfo.GetCultureInfo(amountCulture.NumberFormat.NumberDecimalSeparator=="."?"it-IT":"en-US");
            var amounts=parts.Select(x=>Amount(x,"",amountCulture)??(reward?Amount(x,"",alternate):null)).Where(a=>a.HasValue).Select(a=>a!.Value).ToList();
            var cryptos=amounts.Where(a=>IsAsset(a.Currency)).ToList();
            var fiats=amounts.Where(a=>IsFiat(a.Currency)).ToList();
            if(units==null && cryptos.Count==1)units=cryptos[0];
            if(cash==null && fiats.Count==1 && !columns.Any(h=>Regex.IsMatch(h,@"price|prezzo|estimated|stimat|market value|valore (attuale|corrente)|current value|balance|saldo")))cash=fiats[0];
        }
        if(cash==null && cashField=="" && units is {} knownQty && Amount(Field("unit price","price","prezzo","prezzo unitario"),quote,culture) is {} unitPrice)
        {
            try{cash=(unitPrice.Currency,checked(knownQty.Value*unitPrice.Value));cashGross="calculated";}
            catch(OverflowException){return(reference,null);}
        }
        if(units is not {} u || (asset!="" && u.Currency!=asset) || !IsAsset(u.Currency) || u.Value<=0)return(reference,null);
        if(reward)
        {
            if(parts.Any(s=>Regex.IsMatch(s,@"(?:^|\s|[€£$])[-−]\s*\d|\b(?:reversal|clawback|storno)\b",RegexOptions.IgnoreCase)) ||
                hasFee && !(NumberValue(feeText,culture,out var feeValue)&&feeValue==0))return(reference,null);
            if(cash is {} value && (!IsFiat(value.Currency) || quote!="" && value.Currency!=quote))return(reference,null);
            return(reference,new(when,timed,"REWARD",u.Currency,cash?.Currency??"",u.Value,cash?.Value??0));
        }
        if(cash is not {} c || (quote!="" && c.Currency!=quote) || !IsFiat(c.Currency) || c.Value<=0 || c.Value>1_000_000_000_000_000_000m)return(reference,null);
        decimal quantity=u.Value,total=c.Value;
        if(hasFee && !(NumberValue(feeText,culture,out var zero)&&zero==0))
        {
            string feeUnit=Field("fee currency","valuta commissione").ToUpperInvariant();
            var fee=Amount(feeText,feeUnit,culture);
            if(fee is not {} f)return(reference,null);
            if(f.Value>0)
            {
                if(f.Currency==c.Currency && cashNet!=""){ /* already included */ }
                else if(f.Currency==c.Currency && cashGross!="")total+=buy?f.Value:-f.Value;
                else if(f.Currency==u.Currency && (cashGross!="" || cashNet!=""))quantity+=buy?-f.Value:f.Value;
                else return(reference,null);
            }
        }
        if(columns.Length==0 && Regex.IsMatch(raw,@"\b(fee|commissione|prezzo|price|rate)\b",RegexOptions.IgnoreCase))return(reference,null);
        return total>0 && quantity>0?(reference,new WebDeal(when,timed,side,u.Currency,c.Currency,quantity,total)):(reference,null);
    }
}
