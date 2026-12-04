using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Portfolio;

public partial class MainWindow
{
    readonly CancellationTokenSource spotLifetime=new();
    SpotQuotes? spotQuotes;
    FxRates? spotFx;
    DateTimeOffset spotFxRead,lastSpot;
    List<HoldingLine> spotLines=[];
    Action? paintSpot;
    bool spotBusy,spotFailed;
    string lastUniverse="";
    readonly DispatcherTimer quoteTimer=new();
    int QuoteInterval=>Math.Clamp(p.QuoteIntervalSeconds,5,3600);
    void StartQuoteTimer()
    {
        quoteTimer.Interval=TimeSpan.FromSeconds(QuoteInterval);
        quoteTimer.Tick+=async (_,_)=>await RefreshSpot(true);
        quoteTimer.Start();
    }

    async Task RefreshSpot(bool force=false)
    {
        if(!IsLoaded || paintSpot==null || spotBusy || spotLifetime.IsCancellationRequested)return;
        var active=spotLines.Where(l=>l.Quantity!=0).ToArray();
        if(active.Length==0)return;
        var universe=string.Join("|",active.Select(l=>l.Asset+"/"+l.Currency).Order());
        if(!force && universe==lastUniverse && DateTimeOffset.UtcNow-lastSpot<TimeSpan.FromSeconds(QuoteInterval))
        {paintSpot();return;}
        spotBusy=true;lastUniverse=universe;lastSpot=DateTimeOffset.UtcNow;paintSpot();
        try
        {
            var (markets,bids)=await exchange.PublicData(spotLifetime.Token);
            var direct=new SpotQuotes(markets,bids,null);
            FxRates? rates=null;
            if(active.Any(l=>direct.Find(l.Asset,l.Currency,lastSpot.ToUnixTimeMilliseconds())?.Fresh(lastSpot.ToUnixTimeMilliseconds())!=true &&
                new[]{"USD","EUR"}.Any(f=>f!=l.Currency && direct.Find(l.Asset,f,lastSpot.ToUnixTimeMilliseconds())!=null)))
            {
                if(spotFx!=null && DateTimeOffset.UtcNow-spotFxRead<TimeSpan.FromMinutes(15))rates=spotFx;
                else
                {
                    try{rates=await fetchFx();spotFx=rates;spotFxRead=DateTimeOffset.UtcNow;}
                    catch(Exception){rates=null;}
                }
            }
            spotQuotes=new(markets,bids,rates);spotFailed=false;
        }
        catch(Exception){spotFailed=true;}
        finally
        {
            spotBusy=false;
            if(!spotLifetime.IsCancellationRequested)paintSpot?.Invoke();
        }
    }

    sealed record BadgeFields(TextBlock Quoted,TextBlock Coverage,TextBlock Spent,StackPanel Results);
    public sealed record ForecastBadge(string Direction,string Label,string Issued,string Detail);
    public sealed record PortfolioQuoteRow(string[] Values,ForecastBadge Day,ForecastBadge Week)
    {
        public string this[int column]=>Values[column];
    }
    BadgeFields PortfolioBadges(WebWallet? displayedWallet)
    {
        var strip=new System.Windows.Controls.Primitives.UniformGrid{Columns=4,Margin=new(0,5,0,8)};
        void Badge(string label,string help,params UIElement[] fields)
        {
            var body=new StackPanel();
            body.Children.Add(Text(T(label),14,"#D6E8DD",true));
            foreach(var field in fields)body.Children.Add(field);
            var card=Card(body,"#204B40",14);card.ToolTip=T(help);
            strip.Children.Add(card);
        }
        var quoted=Text("—",22,"#FFFFFF",true);var coverage=Text("",12,"#D6E8DD");
        var spent=Text("—",22,"#FFFFFF",true);var results=new StackPanel();
        results.Children.Add(Text("—",22,"#FFFFFF",true));
        Badge("badgeQuoted","badgeQuotedHelp",quoted,coverage);
        var wallet=displayedWallet??p.Wallet;
        string amount=wallet==null?"—":N(wallet.Total)+" "+wallet.Currency;
        string read=wallet==null?T("badgeWalletMissing"):T("badgeWalletRead",Date(wallet.At));
        if(wallet!=null && displayedWallet==null)read+=Environment.NewLine+T("badgeWalletOriginal");
        var refresh=Button("badgeWalletRefresh",()=>OpenPortal(true));
        refresh.HorizontalAlignment=HorizontalAlignment.Left;
        Badge("badgeWallet","badgeWalletHelp",Text(amount,22,"#FFFFFF",true),Text(read,12,"#D6E8DD"),refresh);
        Badge("badgeSpend","badgeSpendHelp",spent);
        Badge("badgeSale","badgeSaleHelp",results);content.Children.Add(strip);
        return new(quoted,coverage,spent,results);
    }

    void SpotPanel(List<HoldingLine> lines,decimal goal,bool lifetime,decimal fee,WebJournal book,WebWallet? wallet,BadgeFields? badges=null)
    {
        bool portfolio=badges!=null;
        if(lines.Count==0)return;
        spotLines=lines;
        content.Children.Add(Text(T("currentQuotes"),21,bold:true));
        var tools=Row();
        var refresh=Button("spotRefresh",()=>_ = RefreshSpot(true));
        var note=Text("",12);tools.Children.Add(refresh);
        tools.Children.Add(Button("outlookTitle",()=>OpenOutlook(DailyForecasts.Assets(p))));
        tools.Children.Add(Text(T("quoteInterval"),13));
        var seconds=new TextBox{Width=62,Text=QuoteInterval.ToString(),Margin=new(6,0,6,0)};
        tools.Children.Add(seconds);
        tools.Children.Add(Button("quoteApply",()=>{
            if(!int.TryParse(seconds.Text,out int n) || n is <5 or >3600){Say(T("quoteRange"));return;}
            int old=p.QuoteIntervalSeconds;p.QuoteIntervalSeconds=n;
            if(!Save()){p.QuoteIntervalSeconds=old;return;}
            quoteTimer.Interval=TimeSpan.FromSeconds(n);Say(T("quoteSaved",n));
        }));
        tools.Children.Add(note);content.Children.Add(tools);
        content.Children.Add(Text(T("spotHelp"),13));
        List<Forecast>? indexedHistory=null;
        var latest=new Dictionary<(string Asset,int Horizon),ForecastBadge>();
        var missing=new ForecastBadge("",T("forecastBadgeNone"),"","");
        System.Collections.IEnumerable Rows()
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var rows=new List<string[]>();
            var portfolioRows=new List<PortfolioQuoteRow>();
            if(portfolio && !ReferenceEquals(indexedHistory,p.Forecasts)){
                latest.Clear();
                var newest=new Dictionary<(string,int),Forecast>();
                foreach(var f in p.Forecasts){
                    var key=(f.Snapshot.Pair.Split('_')[0],f.Snapshot.Horizon);
                    if(!newest.TryGetValue(key,out var previous) || f.Issued>=previous.Issued)newest[key]=f;
                }
                foreach(var (key,f) in newest)
                    latest[key]=new(f.Direction,T("forecastBadge"+f.Direction),Date(f.Issued),f.Snapshot.Pair+" · "+f.Model);
                indexedHistory=p.Forecasts;
            }
            var totals=new SortedDictionary<string,(decimal Value,int Priced,int Open,decimal Spent,bool HasSpend,bool Incomplete)>();
            foreach(var l in lines.OrderBy(l=>portfolio && l.Quantity==0))
            {
                var pos=l.Position;
                var quote=l.Quantity!=0?spotQuotes?.Find(l.Asset,l.Currency,now):null;
                bool fresh=quote!=null && !spotFailed && quote.Fresh(now);
                decimal? manual=pos==null?null:WebFx.Mark(book,pos);
                decimal? snapshot=wallet?.UnitPrice(l.Asset,l.Currency);
                decimal? price=quote?.Bid??manual??snapshot;
                string source=quote!=null?"Crypto.com Exchange · "+quote.Path+" · "+Date(quote.Time):
                    manual!=null?T("walletManual"):snapshot!=null?T("walletObserved")+" · "+Date(wallet!.At):"—";
                if(quote?.FxDay is {} day)source+=" · "+T("spotFx",day.ToString("d",Culture));
                if(quote!=null && !fresh)source+=" · "+T("spotOld");
                string state=l.Issue;
                decimal? exit=null,floating=null,value=null;
                try
                {
                    value=l.Quantity*price;
                    if(state=="" && pos!=null)
                    {
                        exit=pos.RequiredSalePrice(goal,lifetime,fee/100);
                        if(exit is >0)
                        {
                            int digits=Math.Clamp(8-(int)Math.Floor(Math.Log10((double)exit.Value)),2,28);
                            exit=decimal.Round(exit.Value,digits,MidpointRounding.ToPositiveInfinity);
                        }
                        if(pos.Quantity>0 && value!=null)floating=value*(1-fee/100)-pos.Cost;
                        state=pos.Quantity==0?"closed":!fresh?(quote!=null?"spotOld":"spotMissing"):
                            exit==null?"waPending":quote!.Bid>=exit?"spotMet":floating<0?"spotLoss":floating==0?"spotBreakEven":"spotBelow";
                    }
                }
                catch(OverflowException){state="waRange";exit=null;floating=null;value=null;}
                bool valid=l.Issue=="" && state!="waRange";
                if(portfolio)
                {
                    var total=totals.GetValueOrDefault(l.Currency);
                    total.Spent+=pos?.Outlay??0;
                    total.HasSpend|=pos!=null;
                    if(l.Quantity!=0){total.Open++;if(fresh && value!=null){total.Priced++;total.Value+=value.Value;}}
                    total.Incomplete|=!valid || pos==null || l.Quantity==null;
                    totals[l.Currency]=total;
                }
                if(portfolio)
                {
                    string cash(decimal? n)=>n?.ToString("#,0.########",Culture)??"—";
                    portfolioRows.Add(new([l.Asset+"/"+l.Currency,N(l.Quantity),price?.ToString("G10",Culture)??"—",cash(value),cash(valid?pos?.Cost:null),
                        cash(valid?floating:null),T(state),N(exit),source],
                        latest.GetValueOrDefault((l.Asset,1),missing),latest.GetValueOrDefault((l.Asset,7),missing)));
                    continue;
                }
                rows.Add([l.Asset+"/"+l.Currency,N(l.Quantity),price?.ToString("G10",Culture)??"—",value?.ToString("#,0.########",Culture)??"—",
                    valid && pos is {Quantity:>0}?(pos.Cost/pos.Quantity).ToString("G10",Culture):"—",N(exit),T(state),
                    floating?.ToString("#,0.########",Culture)??"—",source,N(pos?.Outlay),N(valid?pos?.Cost:null),N(valid?pos?.Realized:null),
                    T(l.WalletQuantity?"spotWalletQty":l.Quantity!=null?"spotHistoryQty":"waPending")]);
            }
            if(badges!=null){
                var quoted=new List<string>();var coverage=new List<string>();var spend=new List<string>();
                badges.Results.Children.Clear();
                foreach(var (currency,t) in totals){
                    string cash(decimal? amount)=>(amount is {} n?N(decimal.Round(n,2)):"—")+" "+currency;
                    decimal? proceeds=t.Priced==t.Open?t.Value*(1-fee/100):null;
                    quoted.Add(cash(t.Priced>0 || t.Open==0?t.Value:null));
                    coverage.Add(T("badgeCoverage",t.Priced,t.Open)+(totals.Count>1?" · "+currency:""));
                    spend.Add(cash(t.HasSpend?t.Spent:null));
                    decimal? gain=!t.Incomplete && t.HasSpend && proceeds is {} net?decimal.Round(net-t.Spent,2):null;
                    string sign=gain>0?Culture.NumberFormat.PositiveSign:"";
                    string ink=gain switch { >0=>"#9AF1AE", <0=>"#FFACA8", _=>"#FFFFFF" };
                    badges.Results.Children.Add(Text(sign+cash(gain),22,ink,true));
                }
                badges.Quoted.Text=string.Join(Environment.NewLine,quoted);badges.Coverage.Text=string.Join(Environment.NewLine,coverage);
                badges.Spent.Text=string.Join(Environment.NewLine,spend);
            }
            return portfolio?portfolioRows:rows;
        }
        string[] columns=portfolio?["pair","qty","spotPrice","spotValue","cost","waUnrealized","status","target","walletPriceSource"]:
            ["pair","qty","spotPrice","spotValue","costPer","target","status","waUnrealized","walletPriceSource","net","cost","realized","spotQtySource"];
        var grid=CreateGrid(columns,portfolio?450:320);
        if(portfolio){
            grid.RowHeight=56;
            void ForecastColumn(int index,string heading,string template)=>grid.Columns.Insert(index,new DataGridTemplateColumn{
                Header=T(heading),CellTemplate=(DataTemplate)FindResource(template),MinWidth=145,Width=DataGridLength.SizeToCells});
            ForecastColumn(1,"forecastBadgeDay","DayForecastCell");
            ForecastColumn(2,"forecastBadgeWeek","WeekForecastCell");
        }
        grid.ItemsSource=Rows();content.Children.Add(grid);
        paintSpot=()=>{
            refresh.IsEnabled=!spotBusy && lines.Any(l=>l.Quantity!=0);
            note.Text=spotBusy?T("spotLoading"):spotFailed?T("spotFailed"):spotQuotes==null?"":T("quoteTime",lastSpot.ToLocalTime().ToString("T",Culture));
            grid.ItemsSource=Rows();
        };
        Dispatcher.InvokeAsync(()=>_ = RefreshSpot());
    }
}
