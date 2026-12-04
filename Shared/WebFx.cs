using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Portfolio;

public record FxRates(DateOnly Day,Dictionary<string,decimal> PerEuro)
{
    public const string Feed="https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml";
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=128_000};
    public static async Task<FxRates> Latest()=>Parse(await Client.GetStringAsync(Feed));
    public static FxRates Parse(string xml)
    {
        using var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=128_000});
        XNamespace ns="http://www.ecb.int/vocabulary/2002-08-01/eurofxref";
        var sheet=XDocument.Load(reader).Descendants(ns+"Cube").SingleOrDefault(e=>e.Attribute("time")!=null);
        if(sheet==null || !DateOnly.TryParseExact((string?)sheet.Attribute("time"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day))
            throw new InvalidDataException("ECB date");
        var rates=new Dictionary<string,decimal>{{"EUR",1}};
        foreach(var item in sheet.Elements(ns+"Cube"))
        {
            var code=(string?)item.Attribute("currency")??"";
            if(!Regex.IsMatch(code,"^[A-Z]{3}$") || !decimal.TryParse((string?)item.Attribute("rate"),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var rate) ||
                rate<=0 || !rates.TryAdd(code,rate))throw new InvalidDataException("ECB rate");
        }
        if(!rates.ContainsKey("USD"))throw new InvalidDataException("ECB USD");
        return new(day,rates);
    }
    public FxValue? Convert(FxValue from,string to)
    {
        if(from.Currency==to)return from;
        if(!PerEuro.TryGetValue(from.Currency,out var a)||!PerEuro.TryGetValue(to,out var b))return null;
        try{return new(to,from.Amount*b/a,b/a,Day);}catch(OverflowException){return null;}
    }
}

public record FxValue(string Currency,decimal Amount,decimal Rate=1,DateOnly? Day=null);
public record FxAmounts(FxValue Original,string ImportCurrency,FxValue? Imported,Dictionary<string,FxValue> Views)
{
    public FxValue? Show(string display)=>display=="" || Imported?.Currency==display?Imported:Views.GetValueOrDefault(display);

    public static FxAmounts Capture(FxAmounts? prior,FxValue original,string import,string display,FxRates? rates)
    {
        var entry=prior?.Original==original?prior:new FxAmounts(original,prior?.ImportCurrency??(import==""?original.Currency:import),null,new());
        // A manual correction of the amount keeps the exchange rates already assigned to that trade.
        if(prior!=null && prior.Original.Currency==original.Currency && prior.Original.Amount!=original.Amount && prior.Imported is {} oldBasis)
        {
            var corrected=oldBasis with{Amount=original.Amount*oldBasis.Rate};
            entry=entry with{Imported=corrected,Views=prior.Views.ToDictionary(k=>k.Key,k=>k.Value with{Amount=corrected.Amount*k.Value.Rate})};
        }
        if(entry.Imported==null)
        {
            var saved=original.Currency==entry.ImportCurrency?original:rates?.Convert(original,entry.ImportCurrency);
            if(saved!=null)entry=entry with{Imported=saved};
        }
        if(entry.Imported is {} basis && display!="" && display!=basis.Currency && rates?.Convert(basis,display) is {} view &&
            entry.Views.GetValueOrDefault(display)!=view)
            entry=entry with{Views=new(entry.Views){[display]=view}};
        return entry;
    }
}

public record WebFx(string Import="",string Display="",FxRates? Last=null)
{
    public static FxValue? Source(WebMovement movement,string language)
    {
        if(movement.Deal is {} d)return d.Quote==""?null:new(d.Quote,d.Cash);
        // A displayed fiat estimate (for example a staking reward) is separate from trade proceeds.
        var evidence=movement.Evidence.Last();
        var culture=WebTradeParser.PageCulture(evidence.Locale,language);
        var found=new HashSet<FxValue>();
        for(int i=0;i<evidence.Cells.Length;i++)
        {
            if(i<evidence.Headers.Length && Regex.IsMatch(evidence.Headers[i],"fee|commission|price|prezzo|rate|saldo|balance",RegexOptions.IgnoreCase))continue;
            foreach(var s in Regex.Split(evidence.Cells[i],@"\r?\n|\s*·\s*"))
                if(WebWallet.Fiat(s,culture,true,evidence.PortalCurrency) is {} money)found.Add(new(money.Currency,money.Amount));
        }
        return found.Count==1?found.Single():null;
    }
    public WebJournal CaptureBook(WebJournal book,string language,FxRates? rates,HashSet<string>? previous=null)
    {
        var entries=book.Entries.Select(e=>{
            if(Source(e,language) is not {} original)return e.Fx==null?e:e with{Fx=null};
            bool fresh=previous!=null && !previous.Contains(e.Key);
            return e with{Fx=FxAmounts.Capture(e.Fx,original,fresh?Import:"",Display,rates)};
        }).ToList();
        var marks=new Dictionary<string,FxAmounts>();
        foreach(var (pair,price) in book.Marks)
        {
            var parts=pair.Split('/');
            if(parts.Length==2)marks[pair]=FxAmounts.Capture(book.MarkFx.GetValueOrDefault(pair),new(parts[1],price),"",Display==""?Import:Display,rates);
        }
        return book with{Entries=entries,MarkFx=marks};
    }
    public static decimal? Mark(WebJournal book,Position pos)
    {
        if(book.Marks.TryGetValue(pos.Pair,out var direct))return direct;
        var values=book.MarkFx.Where(kv=>kv.Key.StartsWith(pos.Market.Base+"/",StringComparison.Ordinal))
            .Select(kv=>kv.Value.Show(pos.Market.Quote)).Where(v=>v!=null).ToArray();
        return values.Length==1?values[0]!.Amount:null;
    }
    public WebWallet CaptureWallet(WebWallet wallet,FxRates? rates,bool fresh)
    {
        FxAmounts Save(FxAmounts? old,decimal n)=>FxAmounts.Capture(old,new(wallet.Currency,n),fresh?Import:"",Display,rates);
        return wallet with{Fx=Save(wallet.Fx,wallet.Total),Holdings=wallet.Holdings.Select(h=>h with{Fx=Save(h.Fx,h.Value)}).ToList()};
    }
    public WebJournal ViewBook(WebJournal book)
    {
        return book with{Entries=book.Entries.Select(e=>{
            if(e.Deal is not {} d)return e;
            var value=e.Fx?.Show(Display);
            if(value==null && e.Fx==null && (Display=="" || Display==d.Quote))return e;
            if(d.Side is not ("BUY" or "SELL") && value==null)return e with{Deal=d with{Quote="",Cash=0}};
            return e with{Deal=value==null?null:d with{Quote=value.Currency,Cash=value.Amount}};
        }).ToList()};
    }
    public WebWallet? ViewWallet(WebWallet? w)
    {
        if(w==null)return null;
        if(w.Fx==null)return Display=="" || Display==w.Currency?w:null;
        if(w.Fx.Show(Display) is not {} v)return null;
        var holdings=new List<WebHolding>();
        foreach(var h in w.Holdings)
            if(h.Fx?.Show(Display) is {} amount && amount.Currency==v.Currency)
                holdings.Add(h with{Value=amount.Amount});
        return w with{Currency=v.Currency,Total=v.Amount,Holdings=holdings};
    }
}
