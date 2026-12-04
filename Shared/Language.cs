using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
namespace Portfolio;
public class Languages
{
    readonly Dictionary<string,Dictionary<string,string>> packs=new(StringComparer.OrdinalIgnoreCase);
    public Languages(string? extra=null)
    {
        var a=Assembly.GetExecutingAssembly();
        foreach(var code in new[]{"en","it"})
        {
            using var stream=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n=>n.EndsWith(".Languages."+code+".json")))!;
            packs[code]=JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
        }
        if(extra!=null && Directory.Exists(extra))
            foreach(var file in Directory.EnumerateFiles(extra,"*.json"))
                try
                {
                    var code=Path.GetFileNameWithoutExtension(file);
                    _=CultureInfo.GetCultureInfo(code);
                    var custom=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(file));
                    if(custom!=null && custom.Values.All(v=>v!=null) && custom.ContainsKey("lang")) packs[code]=custom;
                }
                catch(Exception e) when (e is CultureNotFoundException or JsonException or IOException) {}
    }
    public IEnumerable<string> Codes=>packs.Keys;
    public bool HasKey(string key)=>packs["en"].ContainsKey(key);
    public string Get(string code,string key)=>packs.GetValueOrDefault(code)?.GetValueOrDefault(key)??packs["en"][key];
}

