using System.IO;
using System.Text.Json;
namespace Portfolio;

public record WebTable(string[] Columns,List<string[]> Rows);
public record WebReading(long At,string Kind,bool Limited,List<WebTable> Tables,string? Locale=null,bool? History=null,string? PortalCurrency=null)
{
    public int Count=>Tables.Sum(t=>t.Rows.Count);
}
public record WebResult(string Status,List<WebTable> Tables,bool Limited,string? Locale=null,bool History=false,bool Skipped=false,string? PortalCurrency=null);

public static class WebReader
{
    static string Resource(string name) {
        using var resource=typeof(WebReader).Assembly.GetManifestResourceStream("CoinAgain."+name+".js")!;
        using var reader=new StreamReader(resource);
        return reader.ReadToEnd();
    }
    static readonly string historyScope=Resource("HistoryScope");
    public static string Script {get;}=Resource("ReadWebPage").TrimEnd().Replace("/* PORTAL_CURRENCY */",Resource("DisplayCurrency")).Replace("/* HISTORY_SCOPE */",historyScope);
    static readonly string controls=Resource("HistoryControls").Replace("/* HISTORY_SCOPE */",historyScope);
    public static string WalletScript {get;}=Resource("ReadWallet").Replace("/* PORTAL_CURRENCY */",Resource("DisplayCurrency"));
    public static string Controls(string command)=>controls.Replace("__COMMAND__",JsonSerializer.Serialize(command));
    public static string AutomaticPage(int offset)=>Script[..^2]+"({auto:true,offset:"+offset.ToString(System.Globalization.CultureInfo.InvariantCulture)+"})";
    public static bool IsPortal(string? address)=>Uri.TryCreate(address,UriKind.Absolute,out var uri) &&
        uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo.Length==0 && uri.IdnHost=="web.crypto.com";
    public static bool CanNavigate(string? address)=>Uri.TryCreate(address,UriKind.Absolute,out var uri) &&
        uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo.Length==0 &&
        (uri.IdnHost=="crypto.com" || uri.IdnHost.EndsWith(".crypto.com",StringComparison.OrdinalIgnoreCase));
    public static WebResult Parse(string json)
    {
        if(json.Length>4_000_000) throw new InvalidDataException();
        var result=JsonSerializer.Deserialize<WebResult>(json,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        if(result?.Status is not ("webOrigin" or "webUnknown" or "webSelection" or "webSelected" or "webRows") ||
            result.Tables==null || result.Tables.Count>350) throw new InvalidDataException();
        int count=0;
        foreach(var table in result.Tables)
        {
            if(table==null || table.Columns==null || table.Rows==null || table.Columns.Length>15 ||
                table.Columns.Any(x=>x==null || x.Length>320)) throw new InvalidDataException();
            count+=table.Rows.Count;
            if(count>350 || table.Rows.Any(r=>r==null || r.Length is 0 or >15 || r.Any(x=>x==null || x.Length>320))) throw new InvalidDataException();
        }
        if((result.Status is "webRows" or "webSelected") != (count>0)) throw new InvalidDataException();
        return result;
    }
}
