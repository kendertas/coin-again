using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Portfolio;

internal sealed class Engine(string directory, Store store, Profile p)
{
    static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    static void Write(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Wire));
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    static readonly Languages Languages = new();
    readonly Exchange feed = new(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) });
    SpotQuotes? quotes;
    readonly QuoteChanges changes=new();
    FxRates? rates;
    DateTimeOffset lastRates;
    string T(string key) => Languages.HasKey(key) ? Languages.Get(p.Language, key) : key;

    public static async Task<int> Main(string[] args)
    {
        // Check independently of the wallet session so downloads never block portfolio commands.
        if(args is ["--download-update", var folder])
        {
            try { Console.WriteLine(await AppUpdates.Download(folder, CancellationToken.None)); return 0; }
            catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
        if(args.Length != 1) return 2;
        Console.InputEncoding = new UTF8Encoding(false);
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            Directory.CreateDirectory(args[0]);
            using var guard = new FileStream(Path.Combine(args[0], ".engine.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            ArchiveProtection.Unlock(await Console.In.ReadLineAsync() ?? "");
            var store = new Store(args[0]);
            var engine = new Engine(args[0], store, store.Load());
            Write(new { ok = true, recovered = store.Recovered });
            while(await Console.In.ReadLineAsync() is {} line)
            {
                try
                {
                    using var command = JsonDocument.Parse(line);
                    var data = await engine.Handle(command.RootElement);
                    Write(new {ok=true, data});
                }
                catch(Exception e)
                {
                    string detail = e is ExchangeFailure api ? api.Description : e.Message;
                    engine.RecordError(detail);
                    Write(new {ok=false, error=detail});
                }
            }
            return 0;
        }
        catch(Exception e) { Write(new {ok=false, error=e.Message}); return 1; }
    }

    void RecordError(string error)
    {
        p.Record(LogEntry.Now("Coin Again", "linuxError", error));
        try { store.Save(p); } catch(IOException) { }
    }

    async Task<FxRates?> Rates()
    {
        if(rates != null && DateTimeOffset.UtcNow-lastRates < TimeSpan.FromMinutes(15)) return rates;
        rates = await FxRates.Latest();
        lastRates = DateTimeOffset.UtcNow;
        return rates;
    }
    async Task<FxRates?> ImportRates() => p.Fx.Import == "" && p.Fx.Display == "" ? null : await Rates();

    object PortfolioState()
    {
        var book = p.Fx.ViewBook(p.ActiveJournal);
        var wallet = p.Fx.ViewWallet(p.Wallet);
        var displayedWallet = wallet ?? p.Wallet;
        string fallback = p.Fx.Display != "" ? p.Fx.Display : p.Fx.Import != "" ? p.Fx.Import : p.Wallet?.Currency ?? "USD";
        var lines = HoldingAnalysis.Lines(book.Positions(fallback),book,p.ShowTokenCsv ? null : p.Wallet,wallet?.Currency ?? fallback);
        var latest = p.Forecasts.GroupBy(f => (f.Snapshot.Pair.Split('_')[0],f.Snapshot.Horizon))
            .ToDictionary(g=>g.Key,g=>g.MaxBy(f=>f.Issued)!);
        object? Badge(string asset,int horizon) => latest.TryGetValue((asset,horizon),out var f) ? new {f.Direction,f.Issued} : null;
        var rows = lines.OrderBy(l=>l.Quantity==0).Select(l=>{
            var pos = l.Position;
            var bid = quotes?.Find(l.Asset,l.Currency,Now);
            bool fresh = bid?.Fresh(Now)==true;
            decimal? value = fresh ? bid!.Bid*l.Quantity : null;
            decimal? net = value*(1-book.ExitFee/100);
            decimal? target = l.Issue=="" ? pos?.RequiredSalePrice(book.Goal??p.Goal,book.Lifetime??p.Lifetime,book.ExitFee/100) : null;
            string state=l.Issue!=""?l.Issue:l.Quantity==0?"closed":!fresh?"spotMissing":target==null?"waPending":bid!.Bid>=target?"spotMet":net<pos?.Cost?"spotLoss":net==pos?.Cost?"spotBreakEven":"spotBelow";
            return new {l.Asset,l.Currency,l.Quantity,change=changes.Observe(l.Asset,l.Currency,bid,Now),price=fresh?bid!.Bid:(decimal?)null,value,
                cost=l.Issue==""?pos?.Cost:null,target,gain=l.Issue==""?net-pos?.Cost:null,state,
                spend=pos?.Outlay,valid=l.Issue=="" && pos!=null && l.Quantity!=null,
                day=Badge(l.Asset,1),week=Badge(l.Asset,7)};
        }).ToList();
        var totals = rows.GroupBy(r=>r.Currency).Select(g=>{
            var open=g.Where(r=>r.Quantity!=0).ToList();
            int priced=open.Count(r=>r.value!=null);
            decimal? value=priced==0?null:open.Sum(r=>r.value);
            decimal? spend=g.Any(r=>r.spend!=null)?g.Sum(r=>r.spend):null;
            decimal? gain=g.All(r=>r.valid) && priced==open.Count && !book.Entries.Any(e=>e.Pending) ?
                (value??0)*(1-book.ExitFee/100)-spend:null;
            return new {currency=g.Key,value,spend,gain,priced,count=open.Count};
        });
        return new {version=AppVersion.Number,rows,totals,p.Widget,wallet=displayedWallet==null?null:new {displayedWallet.Total,displayedWallet.Currency,displayedWallet.At},
            assets=DailyForecasts.Assets(p).Select(x=>x.Asset), p.Language,p.QuoteIntervalSeconds,p.ShowTokenCsv,
            goal=book.Goal??p.Goal,book.ExitFee,lifetime=book.Lifetime??p.Lifetime,p.Fx.Import,p.Fx.Display,forecastProvider=ForecastMethod.Selected(p,Languages).Provider,p.ForecastRecipe,p.CustomForecastPrompt,p.SavedForecastPrompts,
            p.DailyEnabled,p.DailyHour, entries=book.Entries.Count,pending=book.Entries.Count(e=>e.Pending)};
    }

    async Task<object?> Handle(JsonElement q)
    {
        string S(string key)=>q.GetProperty(key).GetString()??"";
        switch(S("action"))
        {
            case "widgetSettings":
                var prefs=q.Deserialize<WidgetPreferences>(Wire)??throw new DataException("widgetSaveFailed");
                if(prefs.VisibleRows is <1 or >20 || prefs.Opacity is <30 or >100 || prefs.HiddenAssets==null || prefs.HiddenFields==null)throw new DataException("widgetSaveFailed");
                var updated=p.Copy();updated.Widget=prefs;store.Save(updated);p=updated;return null;
            case "state": return PortfolioState();
            case "quotes":
                try {
                    var (markets,bids)=await feed.PublicData();
                    try { await Rates(); } catch(HttpRequestException) {} catch(TaskCanceledException) {}
                    quotes=new(markets,bids,rates);
                } catch { quotes=null;throw; }
                return PortfolioState();
            case "import":
                return store.ImportTokenCsv(p,S("path"),await ImportRates());
            case "source":
                var source=p.Copy();source.ShowTokenCsv=q.GetProperty("csv").GetBoolean();store.Save(source);p=source;return null;
            case "reset":
                if(p.ShowTokenCsv){var cleared=p.Copy();cleared.TokenJournal=new(){TokenSource=true};store.Save(cleared,true);p=cleared;}
                else store.ResetWebHistory(p);
                return null;
            case "history":
                return p.ActiveJournal.Entries.OrderByDescending(e=>e.Deal?.When??e.Observed?.When).Select(e=>new {
                    date=(e.Deal?.When??e.Observed?.When)?.ToString(e.Deal?.Timed==false?"yyyy-MM-dd":"u"),
                    kind=e.Deal?.Side,asset=e.Deal?.Asset,qty=e.Deal?.Quantity*e.Copies,cash=e.Deal?.Cash*e.Copies,currency=e.Deal?.Quote,
                    e.Pending,original=e.Fx?.Original,imported=e.Fx?.Imported,shown=e.Fx?.Show(p.Fx.Display),description=string.Join(" · ",e.Evidence.FirstOrDefault()?.Cells??[])});
            case "settings":
                string language=S("language"),import=S("import"),display=S("display"),provider=S("provider"),recipe=S("recipe"),prompt=S("prompt");
                int interval=q.GetProperty("interval").GetInt32(),hour=q.GetProperty("hour").GetInt32();
                decimal goal=q.GetProperty("goal").GetDecimal(),fee=q.GetProperty("fee").GetDecimal();
                if(language is not ("en" or "it") || interval is <5 or >3600 || hour is <0 or >23 ||
                    goal<0 || fee is <0 or >=100 || (import!=""&&!WebTradeParser.IsFiat(import)) || (display!=""&&!WebTradeParser.IsFiat(display)) ||
                    provider is not ("ChatGPT" or "Local") || recipe is not ("balanced" or "trend" or "benchmark" or "custom") ||
                    prompt.Length>600 || (recipe=="custom" && prompt.Trim()=="")) throw new DataException("settingsInvalid");
                var next=p.Copy();
                next.Language=language;next.QuoteIntervalSeconds=interval;next.Goal=goal;next.Lifetime=q.GetProperty("lifetime").GetBoolean();
                next.ActiveJournal=next.ActiveJournal with {ExitFee=fee,Goal=goal,Lifetime=next.Lifetime};
                next.ForecastProvider=provider;next.ForecastRecipe=recipe;next.CustomForecastPrompt=prompt;
                if(recipe=="custom" && !next.SavedForecastPrompts.Contains(prompt))next.SavedForecastPrompts=[..next.SavedForecastPrompts,prompt];
                next.DailyEnabled=q.GetProperty("daily").GetBoolean();next.DailyHour=hour;
                next.DailyMethod=ForecastMethod.Selected(next,Languages);
                if(import!=p.Fx.Import || display!=p.Fx.Display)
                    store.ApplyFx(next,new(import,display),import=="" && display=="" ? null : await Rates());
                else store.Save(next);
                p=next;return null;
            case "portal":
                var fx=await ImportRates();
                async Task<string> Evaluate(string script){
                    Write(new {evaluate=script});
                    using var result=JsonDocument.Parse(await Console.In.ReadLineAsync()??throw new EndOfStreamException());
                    if(result.RootElement.GetProperty("closed").GetBoolean()) throw new DataException("outlookCancelled");
                    return result.RootElement.GetProperty("result").GetRawText();
                }
                if(q.TryGetProperty("walletOnly",out var flag) && flag.GetBoolean()){
                    Write(new {progress="walletWait"});
                    (string,string,int)? last=null;int misses=0;
                    while(true){
                        var wallet=WebWallet.Parse(await Evaluate(WebReader.WalletScript),Now);
                        if(wallet!=null){
                            var scope=(wallet.Label,wallet.Currency,wallet.Holdings.Count);
                            if(last==scope){store.SaveWallet(p,wallet,fx);return new {key="badgeWallet",pages=0,added=0};}
                            last=scope;
                        }else{
                            last=null;
                            if(++misses%12==0)await Evaluate(WebReader.Controls("walletAccounts"));
                        }
                        await Task.Delay(750);
                    }
                }
                var end=await WebHistorySync.Run(Evaluate,()=>true,
                    reading=>{var n=store.SaveWebReading(p,reading,fx);if(p.ShowTokenCsv){var web=p.Copy();web.ShowTokenCsv=false;store.Save(web);p=web;}return n;},
                    progress=>Write(new {progress=progress.Key}),CancellationToken.None,
                    saveWallet:w=>store.SaveWallet(p,w,fx));
                return new {end.Key,end.Pages,end.Added};
            case "connect": case "disconnect":
                return await ChatGptMarket.Run(S("action"),Path.Combine(AppContext.BaseDirectory,"ChatGPT"),Path.Combine(directory,"ChatGPT"),default);
            case "forecast":
                var selected=S("asset");
                int count=0;var failures=new List<string>();
                var manualMethod=ForecastMethod.Selected(p,Languages);
                var holdings=DailyForecasts.Assets(p).Where(x=>selected==""||x.Asset==selected).ToList();
                var resultLock=new object();
                await ForecastBatch.Run(holdings,async(holding,token)=>{
                    var (asset,quote)=holding;
                    foreach(int h in new[]{1,7}){
                        Forecast forecast;
                        try{
                            var snapshot=await MarketOutlook.Read(feed,asset,quote,h,token);
                            forecast=await manualMethod.Predict(snapshot,directory,token);
                        }catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                        catch(Exception e){
                            lock(resultLock)failures.Add($"{asset} ({h}): {T(e.Message)}");
                            if(e.Message is "fcSignIn" or "fcEligibility" or "fcLimit" or "fcNoModels" or "fcCloudMissing" or "outlookNoModel")return false;
                            continue;
                        }
                        lock(resultLock){
                            token.ThrowIfCancellationRequested();
                            store.SaveForecasts(p,[..p.Forecasts,forecast]);count++;
                        }
                    }
                    return true;
                },default);
                return new {count,failures};
            case "daily": return await DailyForecasts.Generate(p,store,feed,directory,default);
            case "resolve":
                var actual=await Forecast.Resolve(p.Forecasts,Now,feed.MinuteClose,default);
                if(actual.Count>0)store.SaveForecasts(p,p.Forecasts.Select(f=>f.Actual==null && actual.TryGetValue((f.Snapshot.Pair,f.CloseTime),out var v)?f with {Actual=v}:f).ToList());
                return actual.Count;
            case "forecasts":
                return p.Forecasts.OrderByDescending(f=>f.Issued).Select(f=>new {f.Issued,f.Snapshot.Pair,f.Snapshot.Horizon,
                    f.Direction,f.Model,start=f.Snapshot.Bid.Bid,f.Actual,f.Correct});
            case "log": return p.Log.AsEnumerable().Reverse();
            default: throw new InvalidDataException("Unknown command");
        }
    }
}
