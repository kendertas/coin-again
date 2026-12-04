using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Portfolio;

public record HistoryControls(string State,string Action,string Marker);
public record HistoryProgress(string Key,int Pages,int Added);

public static class WebHistorySync
{
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    public static async Task<HistoryProgress> Run(Func<string,Task<string>> execute,Func<bool> onPortal,
        Func<WebReading,int> save,Action<HistoryProgress> report,CancellationToken cancel,int delayMs=650,Action<WebWallet>? saveWallet=null)
    {
        int pages=0,added=0,unchanged=0,unreadable=0,quiet=0;
        string previous="",candidate="",attempted="",awaiting="";
        bool entered=false,first=true,skipped=false;
        string? rewindMarker=null;int rewinds=0;
        var seen=new HashSet<string>();
        var routes=new HashSet<string>();
        var walletAttempts=0;
        bool walletRead=false;
        HistoryProgress State(string key)=>new(key,pages,added);
        async Task<HistoryControls?> Probe(string command)
        {
            cancel.ThrowIfCancellationRequested();
            if(!onPortal())return null;
            var raw=await execute(WebReader.Controls(command));
            cancel.ThrowIfCancellationRequested();
            return JsonSerializer.Deserialize<HistoryControls>(raw,Json);
        }
        async Task<(WebReading?,string)> Snapshot()
        {
            var tables=new List<WebTable>();
            string? locale=null,portalCurrency=null;
            int offset=0;
            while(true)
            {
                cancel.ThrowIfCancellationRequested();
                if(!onPortal())return(null,"");
                var json=await execute(WebReader.AutomaticPage(offset));
                if(json=="null")return(null,"");
                var chunk=WebReader.Parse(json);
                if(!chunk.History || chunk.Status!="webRows")return(null,"");
                skipped|=chunk.Skipped;
                locale=chunk.Locale;portalCurrency=chunk.PortalCurrency;tables.AddRange(chunk.Tables);
                if(!chunk.Limited)break;
                offset+=chunk.Tables.Sum(t=>t.Rows.Count);
                if(offset>100_000)throw new InvalidDataException();
            }
            var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(tables)));
            return(new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),"webRows",false,tables,locale,true,portalCurrency),hash);
        }
        report(State("syncWait"));
        while(true)
        {
            await Task.Delay(delayMs,cancel);
            var view=await Probe("");
            if(view==null || view.State is "wait" or "outside")
            {
                if(entered && ++unreadable>=12)return State("syncInterrupted");
                if(!entered && !walletRead && view?.State=="outside" && saveWallet!=null)
                {
                    var wallet=WebWallet.Parse(await execute(WebReader.WalletScript),DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    cancel.ThrowIfCancellationRequested();
                    if(wallet!=null && onPortal()){saveWallet(wallet);walletRead=true;}
                    else if(view.Action=="openHistory")
                    {
                        if(++walletAttempts<5)continue;
                        if(routes.Add("balanceAccounts") && (await Probe("balanceAccounts"))?.Action=="balanceAccounts")
                        {walletAttempts=0;continue;}
                    }
                }
                if(!entered && view?.Action is "openAccounts" or "openHistory" && routes.Add(view.Action))
                    await Probe(view.Action);
                candidate="";
                continue;
            }
            if(view.State=="busy"){if(++unreadable>=45)return State("syncStalled");candidate="";continue;}
            if(first)
            {
                if(rewindMarker!=null && view.Marker==rewindMarker && ++unreadable<12)continue;
                if(rewindMarker!=null && view.Marker!="" && view.Marker==rewindMarker)return State("syncFirst");
                var beginning=await Probe("first");
                if(beginning?.State=="notFirst" || rewinds>1000)return State("syncFirst");
                if(beginning?.Action=="first"){rewindMarker=view.Marker;rewinds++;unreadable=0;continue;}
                first=false;
            }
            if(view.State=="empty")
            {
                if(++quiet<4)continue;
                return State(pages==0?"syncEmpty":"syncVisible");
            }
            if(!entered)report(State("syncReading"));
            entered=true;
            var (snapshot,hash)=await Snapshot();
            var after=await Probe("");
            if(snapshot==null || after!=view)
            {
                candidate="";quiet=0;
                if(++unreadable>=32)return State("syncUnreadable");
                continue;
            }
            unreadable=0;
            string identity=hash+"|"+view.Marker;
            if(candidate!=identity){candidate=identity;quiet=0;continue;}
            if(awaiting is "next" or "more")
            {
                if(hash==attempted){if(++unchanged>=30)return State("syncStalled");continue;}
                awaiting="";unchanged=0;
            }
            if(previous!=identity)
            {
                if(!seen.Add(identity))return State("syncLoop");
                cancel.ThrowIfCancellationRequested();
                added+=save(snapshot);pages++;previous=identity;
                report(State("syncProgress"));
            }
            if(view.Action is "next" or "more" or "scroll")
            {
                var clicked=await Probe(view.Action);
                if(clicked!=view){candidate="";continue;}
                if(view.Action!="scroll"){awaiting=view.Action;attempted=hash;}
                else if(++unchanged>2000)return State("syncStalled");
                quiet=0;candidate="";
                continue;
            }
            if(++quiet<4)continue;
            if(skipped)return State("syncPartial");
            return State(view.Action switch {"end"=>"syncEnd","unknownPager"=>"syncPager",_=>"syncVisible"});
        }
    }
}
