using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Portfolio;

public class Exchange(HttpClient http, Func<int,Task>? wait = null)
{
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly Uri Root=new("https://api.crypto.com/exchange/v1/");
    readonly Func<int,Task> delay=wait ?? (ms=>Task.Delay(ms));
    static string ServerMessage(JsonElement root)
    {
        if(!root.TryGetProperty("message",out var field) || field.ValueKind!=JsonValueKind.String) return "";
        var value=field.GetString()??"";
        // Some gateway errors echo the original request. Keep the codes but discard that text.
        if(value.IndexOfAny(['{','}','[','<','>'])>=0) return "";
        if(Regex.IsMatch(value,@"(?i)\b(api[_ -]?key|secret|sig(?:nature)?|authorization|token)\b\s*[""']?\s*[:=]")) return "";
        value=Regex.Replace(value,@"[\p{C}\s]+"," ").Trim();
        return value.Length<=200?value:value[..200]+"…";
    }
    async Task<T> Call<T>(string method,Func<JsonElement,T> parse,CancellationToken cancel=default)
    {
        for (int attempt=0;;attempt++)
        {
            cancel.ThrowIfCancellationRequested();
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(Root,method));
            int? status=null;
            try
            {
                using var response=await http.SendAsync(request,cancel);
                cancel.ThrowIfCancellationRequested();
                status=(int)response.StatusCode;
                string detail="HTTP "+status;
                int? code=null;
                try
                {
                    using var doc=JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
                    var root=doc.RootElement;
                    if(root.ValueKind==JsonValueKind.Object)
                    {
                        if(root.TryGetProperty("code",out var field) && int.TryParse(field.ToString(),out var n))
                        {code=n;detail+=" · API "+n.ToString(Inv);}
                        if(response.IsSuccessStatusCode && code==0) return parse(root.GetProperty("result"));
                        string reason=ServerMessage(root);
                        if(reason.Length>0) detail+=" · "+reason;
                        if(response.IsSuccessStatusCode && code==null) detail+=" · Invalid API response";
                    }
                    else if(response.IsSuccessStatusCode) detail+=" · Invalid API response";
                }
                catch(JsonException) { if(response.IsSuccessStatusCode) detail+=" · Invalid JSON"; }
                if((status==429 || status>=500 || code==42901) && attempt<3)
                {
                    await delay(Math.Max(1100*(1<<attempt),(int)Math.Min(30000,response.Headers.RetryAfter?.Delta?.TotalMilliseconds??0))).WaitAsync(cancel);
                    continue;
                }
                throw new ExchangeFailure(method,detail);
            }
            catch(OperationCanceledException) when(!cancel.IsCancellationRequested){throw new ExchangeFailure(method,"Timeout");}
            catch(HttpRequestException e){throw new ExchangeFailure(method,e.HttpRequestError.ToString());}
            catch(Exception e) when(e is KeyNotFoundException or InvalidOperationException or FormatException or OverflowException or System.IO.IOException)
            {throw new ExchangeFailure(method,(status.HasValue?"HTTP "+status+" · ":"")+e.GetType().Name);}
        }
    }
    static string Str(JsonElement e,string k)=>e.GetProperty(k).ToString();
    static decimal D(JsonElement e,string k)=>decimal.Parse(Str(e,k),NumberStyles.Float,Inv);
    static long L(JsonElement e,string k)=>long.Parse(Str(e,k),Inv);
    public Task<List<DailyClose>> DailyCloses(string pair,CancellationToken cancel)
    {
        string path="public/get-candlestick?instrument_name="+Uri.EscapeDataString(pair)+"&timeframe=1D&count=130";
        return Call(path,result=>result.GetProperty("data").EnumerateArray()
            .Select(c=>new DailyClose(L(c,"t"),D(c,"c"))).ToList(),cancel:cancel);
    }
    public Task<decimal?> MinuteClose(string pair,long closeTime,CancellationToken cancel)
    {
        long start=closeTime-60_000;
        string path=FormattableString.Invariant($"public/get-candlestick?instrument_name={Uri.EscapeDataString(pair)}&timeframe=1m&start_ts={start}&end_ts={closeTime-1}&count=1");
        return Call<decimal?>(path,result=>{
            if(result.TryGetProperty("instrument_name",out var symbol) && symbol.GetString()!=pair)return null;
            var prices=result.GetProperty("data").EnumerateArray().Where(c=>L(c,"t")==start)
                .Select(c=>D(c,"c")).Distinct().ToList();
            return prices.Count==1 && prices[0]>0?prices[0]:null;
        },cancel:cancel);
    }
    public async Task<(Dictionary<string,Market>,Dictionary<string,Price>)> PublicData(CancellationToken cancel=default)
    {
        var catalog=Call("public/get-instruments",ReadMarkets,cancel:cancel); var tickers=Call("public/get-tickers",ReadPrices,cancel:cancel);
        await Task.WhenAll(catalog,tickers);
        return (catalog.Result,tickers.Result);
    }
    static Dictionary<string,Market> ReadMarkets(JsonElement catalog)
    {
        var markets=new Dictionary<string,Market>();
        foreach(var m in catalog.GetProperty("data").EnumerateArray())
            if(Str(m,"inst_type")=="CCY_PAIR") markets[Str(m,"symbol")]=new(Str(m,"base_ccy"),Str(m,"quote_ccy"),D(m,"price_tick_size"),m.GetProperty("tradable").GetBoolean());
        return markets;
    }
    static Dictionary<string,Price> ReadPrices(JsonElement tickers)
    {
        var prices=new Dictionary<string,Price>();
        foreach(var t in tickers.GetProperty("data").EnumerateArray())
            if(t.TryGetProperty("b",out var bid) && decimal.TryParse(bid.ToString(),NumberStyles.Float,Inv,out var n) && n>0)
                prices[Str(t,"i")]=new(n,L(t,"t"));
        return prices;
    }
}

