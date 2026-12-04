using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Portfolio;

public partial class MainWindow
{
    string webMarket="";
    sealed record RetailView(WebJournal Book,WebWallet? Wallet,List<HoldingLine> Lines,decimal Goal,bool Lifetime);
    RetailView? retailView;
    RetailView RetailData()
    {
        if(retailView!=null)return retailView;
        var book=p.ActiveJournal;
        var projection=p.Fx.ViewBook(book);
        var wallet=p.Fx.ViewWallet(p.Wallet);
        string fallback=p.Fx.Display!=""?p.Fx.Display:p.Fx.Import!=""?p.Fx.Import:p.Wallet?.Currency??"USD";
        var lines=HoldingAnalysis.Lines(projection.Positions(fallback),projection,p.ShowTokenCsv?null:p.Wallet,wallet?.Currency??fallback);
        decimal goal=book.Goal??p.Goal;
        bool lifetime=book.Lifetime??p.Lifetime;
        return retailView=new(book,wallet,lines,goal,lifetime);
    }
    void RetailPortfolioPage()
    {
        var (book,wallet,lines,goal,lifetime)=RetailData();
        var badges=PortfolioBadges(wallet);
        content.Children.Add(Text(p.ShowTokenCsv?T("tokenSource"):"Crypto.com Web",14));
        content.Children.Add(Text(T(lifetime?"cycleCaption":"openCaption",N(goal))+"   ·   "+T("waExitFee")+" "+N(book.ExitFee)+"%",14));
        var actions=Row();
        actions.Children.Add(Button("retailSettings",()=>Go("web")));
        actions.Children.Add(Button("widgetOpen",ShowWidget));content.Children.Add(actions);
        SpotPanel(lines,goal,lifetime,book.ExitFee,book,wallet,badges);
    }
    bool SaveJournal(WebJournal book)
    {
        var old=p.ActiveJournal;
        p.ActiveJournal=p.Fx.CaptureBook(book,p.Language,null);
        if(!Save()){p.ActiveJournal=old;return false;}
        Draw();return true;
    }

    void WebAccountingPage()
    {
        var book=p.ActiveJournal;
        var projection=p.Fx.ViewBook(book);
        string fallbackCurrency=p.Fx.Display!=""?p.Fx.Display:p.Fx.Import!=""?p.Fx.Import:p.Wallet?.Currency??"USD";
        var positions=projection.Positions(fallbackCurrency);
        int pending=projection.Entries.Count(e=>e.Pending);
        var shownWallet=p.Fx.ViewWallet(p.Wallet);
        int missing=book.Entries.Count(e=>e.Fx!=null && e.Fx.Show(p.Fx.Display)==null);
        if(missing>0 || p.Wallet!=null && shownWallet==null)
            content.Children.Add(Text(T("fxPending",missing),14,"#7F462C",true));
        content.Children.Add(Text(T("waPerformance"),21,bold:true));
        if(shownWallet is {} wallet)
        {
            var summary=new StackPanel();
            summary.Children.Add(Text(T("walletValue",N(wallet.Total),wallet.Currency),19,bold:true));
            summary.Children.Add(Text(T("walletDate",wallet.Label,Date(wallet.At)),13));
            if(wallet.Fx is {} f && (f.ImportCurrency!=f.Original.Currency || p.Fx.Display!=""))
            {
                summary.Children.Add(Text(T("fxWalletBasis",Money(f.Original),FxDetail(f.Imported,f.Original.Currency)),13));
                if(f.Show(p.Fx.Display) is {} shown && shown.Currency!=f.ImportCurrency)
                    summary.Children.Add(Text(FxDetail(shown,f.ImportCurrency),13));
            }
            if(wallet.OpenCost(projection,positions) is {} cost)
                summary.Children.Add(Text(T("walletVsCost",N(wallet.Total-cost),wallet.Currency),14));
            var compare=new WrapPanel();
            compare.Children.Add(Text(T("walletCapital",wallet.Currency),13));
            var capital=new TextBox{Width=110,Margin=new(6,0,6,0)};
            compare.Children.Add(capital);
            var result=Text("",14);
            compare.Children.Add(Button("walletCompare",()=>{
                if(!WebTradeParser.NumberValue(capital.Text,Culture,out var net)){result.Text=T("walletInvalid");return;}
                result.Text=T("walletDifference",N(wallet.Total-net),wallet.Currency);
            }));
            summary.Children.Add(compare);summary.Children.Add(result);
            content.Children.Add(Card(summary));
        }
        else if(p.Wallet is {} rawWallet)content.Children.Add(Text(T("fxWalletRaw",N(rawWallet.Total),rawWallet.Currency),13));
        else content.Children.Add(Text(T("walletMissing"),13));
        content.Children.Add(Text(T("waCoverage"),13));
        if(pending>0)content.Children.Add(Card(Text(T("waPendingNotice",pending),14,"#7F462C",true),"#F8ECDC"));
        decimal goal=book.Goal??p.Goal;
        bool lifetime=book.Lifetime??p.Lifetime;
        var parameters=new WrapPanel();
        TextBox Input(string title,string value)
        {
            var col=new StackPanel{Margin=new(0,0,12,0)};
            col.Children.Add(Text(T(title),12));var input=new TextBox{Text=value,Width=110};col.Children.Add(input);parameters.Children.Add(col);return input;
        }
        var target=Input("goal",N(goal));var fee=Input("waExitFee",N(book.ExitFee));
        var mode=new StackPanel{Margin=new(0,0,8,0)};mode.Children.Add(Text(T("mode"),12));
        var choices=new ComboBox{ItemsSource=new[]{T("openMode"),T("cycleMode")},SelectedIndex=lifetime?1:0};
        mode.Children.Add(choices);parameters.Children.Add(mode);content.Children.Add(parameters);
        var apply=Button("waApply",()=>{
            if(!WebTradeParser.NumberValue(target.Text,Culture,out var g)||g<0||g>1_000_000 ||
               !WebTradeParser.NumberValue(fee.Text,Culture,out var f)||f<0||f>=100){Say(T("waInvalidParams"));return;}
            SaveJournal(book with{Goal=g,Lifetime=choices.SelectedIndex==1,ExitFee=f});
        });apply.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(apply);

        if(positions.Count>0)
        {
            var totals=positions.GroupBy(v=>v.Market.Quote).Select(g=>new[]{g.Key,N(g.Sum(v=>v.Bought)),N(g.Sum(v=>v.Sold)),
                g.Any(v=>v.UnvaluedRewards)?T("waRewardUnvalued"):N(g.Sum(v=>v.RewardIncome)),N(g.Sum(v=>v.Outlay)),
                pending==0 && g.All(v=>v.Issue=="")?N(g.Sum(v=>v.Realized)):"—"});
            GridData(["quote","grossBuy","grossSell","waRewardIncome","net","realized"],totals,height:160);
        }
        var targetCurrency=p.Fx.Display!=""?p.Fx.Display:shownWallet?.Currency??(p.Fx.Import!=""?p.Fx.Import:p.Wallet?.Currency??positions.FirstOrDefault()?.Market.Quote??"USD");
        var lines=HoldingAnalysis.Lines(positions,projection,p.Wallet,targetCurrency);
        SpotPanel(lines,goal,lifetime,book.ExitFee,book,shownWallet);
        if(positions.Count>0)
        {
            var markets=positions.Select(x=>x.Pair).ToArray();
            if(!markets.Contains(webMarket))webMarket=markets[0];
            var mark=new TextBox{Width=115,Text=book.Marks.TryGetValue(webMarket,out var current)?N(current):""};
            var scenario=Text("",13);
            void ShowScenario()
            {
                scenario.Text="";
                var line=lines.First(l=>l.Position?.Pair==webMarket);
                if(line.Issue!="" || line.Position is not {Quantity:>0} pos || WebFx.Mark(book,pos) is not {} price)return;
                try
                {
                    var targetPrice=pos.RequiredSalePrice(goal,lifetime,book.ExitFee/100);
                    decimal profit=pos.Quantity*price*(1-book.ExitFee/100)-pos.Cost;
                    if(targetPrice!=null)scenario.Text=T("spotScenario",N(price),pos.Market.Quote,
                        N(profit),T(price>=targetPrice?"spotMet":profit<0?"spotLoss":profit==0?"spotBreakEven":"spotBelow"));
                }
                catch(OverflowException){scenario.Text=T("waRange");}
            }
            var priceBar=new WrapPanel();
            priceBar.Children.Add(Text(T("waMark")+"  ",13));
            priceBar.Children.Add(Select(markets.Select(k=>(k,k)),webMarket,k=>{webMarket=k;mark.Text=book.Marks.TryGetValue(k,out var value)?N(value):"";ShowScenario();}));
            priceBar.Children.Add(mark);priceBar.Children.Add(Button("waSetPrice",()=>{
                var marks=new Dictionary<string,decimal>(book.Marks);
                if(string.IsNullOrWhiteSpace(mark.Text))marks.Remove(webMarket);
                else if(WebTradeParser.NumberValue(mark.Text,Culture,out var price) && price>0)marks[webMarket]=price;
                else{Say(T("waInvalidPrice"));return;}
                SaveJournal(book with{Marks=marks});
            }));content.Children.Add(priceBar);content.Children.Add(scenario);ShowScenario();
        }
        content.Children.Add(Text(T("waArchive",book.Entries.Sum(x=>(long)x.Copies)),20,bold:true));
        if(book.Entries.Count==0){content.Children.Add(Text(T("waFirst"),14));return;}
        content.Children.Add(Text(T("waDedupHelp"),13));
        var moments=book.Entries.ToDictionary(x=>x.Key,x=>x.DateShown(Culture));
        var movements=book.Entries.OrderByDescending(x=>x.Pending).ThenByDescending(x=>moments[x.Key]?.When).ToList();
        var rows=movements.Select(x=>{
            var tx=WebTransaction.Inspect(x.Evidence.Last());
            string type=x.Deal==null?tx.Type:x.Deal.Side=="AIRDROP"?"terraIncome":x.Deal.IsReward?"txReward":x.Deal.Side=="BUY"?"buy":"sell";
            string sent=x.Deal is {} d?(d.IsReward?"":d.Side=="BUY"?d.Quote:d.Asset):tx.From;
            string received=x.Deal is {} r?(r.Side=="SELL"?r.Quote:r.Asset):tx.To;
            if(book.TokenSource && x.Deal is {} token && token.Side is "LOCK" or "UNLOCK" or "SWAP_OUT" or "SWAP_IN" or "ADJUST")
            {
                type=token.Side switch{"LOCK"=>"txStake","UNLOCK"=>"txUnstake","ADJUST"=>"tokenAdjustment",_=>"txSwap"};
                bool outgoing=token.Side is "LOCK" or "SWAP_OUT";
                sent=outgoing?token.Asset:"";received=outgoing?"":token.Asset;
            }
            var raw=x.Fx?.Original??WebFx.Source(x,p.Language);
            var imported=x.Fx==null?raw:x.Fx.Imported;
            var shown=x.Fx==null?raw:x.Fx.Show(p.Fx.Display);
            return new[]{T(x.Ignored?"waExcluded":x.Conflict?"conflictShort":x.Fx!=null && shown==null?"fxWaiting":x.Pending?"waPending":"waRecorded"),
            moments[x.Key] is {} at?(at.Timed?at.When.ToLocalTime().ToString("G",Culture):at.When.ToString("d",Culture)):"—",T(type),
            sent==""?"—":sent,received==""?"—":received,x.Deal?.Asset??(tx.Asset==""?"—":tx.Asset),N(x.Deal?.Quantity),
            Money(raw),FxDetail(imported,raw?.Currency??""),shown?.Currency==imported?.Currency?Money(shown):FxDetail(shown,imported?.Currency??""),
            x.Copies.ToString(Culture),x.Reference==""?"—":x.Reference,
            x.Evidence[0].Display};}).ToList();
        GridData(["status","opDate","txType","txFrom","txTo","asset","qty","fxOriginalValue","fxImportedValue","fxShownValue","waCopies","waReference","webDetail"],rows,height:280);
        var grid=(DataGrid)content.Children[^1];
        void Edit()
        {
            if(grid.SelectedItem is not string[] row){Say(T("waChooseRow"));return;}
            var item=movements[rows.IndexOf(row)];
            if(book.TokenSource && item.Deal is {Side: not ("BUY" or "SELL" or "REWARD")}){Say(T("tokenFixed"));return;}
            var edited=EditWebEntry(item);
            if(edited!=null)SaveJournal(book with{Entries=book.Entries.Select(e=>e.Key==edited.Key?edited:e).ToList()});
        }
        grid.MouseDoubleClick+=(_,_)=>Edit();
        var edit=Button("waEdit",Edit);edit.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(edit);
    }

    WebMovement? EditWebEntry(WebMovement item)
    {
        var dialog=new Window{Owner=this,Title=T("waEdit"),Width=690,Height=690,MaxHeight=SystemParameters.WorkArea.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new DockPanel{Margin=new(16)};dialog.Content=layout;
        var buttons=Row();DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);
        var pane=new StackPanel();layout.Children.Add(new ScrollViewer{Content=pane,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        pane.Children.Add(Text(T("waSource"),16,bold:true));
        pane.Children.Add(new TextBox{Text=string.Join(Environment.NewLine,item.Evidence.Select(e=>e.Display)),TextWrapping=TextWrapping.Wrap,IsReadOnly=true,MaxHeight=115,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        pane.Children.Add(Text(T("waEditHelp"),13));
        pane.Children.Add(Text(T("waRewardHelp"),13));
        var d=item.Deal;
        var tx=WebTransaction.Inspect(item.Evidence.Last());
        TextBox Field(string label,string value)
        {pane.Children.Add(Text(T(label),12));var input=new TextBox{Text=value};pane.Children.Add(input);return input;}
        var date=Field("waDate",item.DateShown(Culture) is {} at?at.When.ToString(at.Timed?"yyyy-MM-dd HH:mm:ss.fffffff zzz":"yyyy-MM-dd",CultureInfo.InvariantCulture):"");
        pane.Children.Add(Text(T("side"),12));var side=new ComboBox{ItemsSource=new[]{T("buy"),T("sell"),T("txReward")},SelectedIndex=(d?.Side??tx.Type) switch{"BUY" or "buy"=>0,"SELL" or "sell"=>1,"REWARD" or "txReward"=>2,_=>-1}};pane.Children.Add(side);
        var asset=Field("asset",d?.Asset??tx.Asset);var qty=Field("waNetQty",d==null?"":N(d.Quantity));
        var fiat=Field("quote",d?.Quote??(WebTradeParser.IsFiat(tx.From)?tx.From:WebTradeParser.IsFiat(tx.To)?tx.To:""));var cash=Field("waCash",d==null||d.Quote==""?"":N(d.Cash));
        var copies=Field("waCopies",item.Copies.ToString(Culture));copies.IsEnabled=item.Reference=="";
        var error=Text("",13,"#973B27");pane.Children.Add(error);WebMovement? result=null;
        buttons.Children.Add(Button("save",()=>{
            var a=asset.Text.Trim().ToUpperInvariant();var q=fiat.Text.Trim().ToUpperInvariant();
            bool reward=side.SelectedIndex==2;
            bool unvalued=reward && q=="" && string.IsNullOrWhiteSpace(cash.Text);
            decimal total=0;
            if(!WebTradeParser.DateValue(date.Text,Culture,out var at,out var timed)||!WebTradeParser.IsAsset(a)||(!unvalued && !WebTradeParser.IsFiat(q))||
                !WebTradeParser.NumberValue(qty.Text,Culture,out var quantity)||quantity<=0||
                (!unvalued && (!WebTradeParser.NumberValue(cash.Text,Culture,out total)||total<0||(!reward && total==0)))||side.SelectedIndex<0||
                !int.TryParse(copies.Text,out var count)||count<1||count>10000){error.Text=T("waInvalidDeal");return;}
            var value=new WebDeal(at,timed,reward?"REWARD":side.SelectedIndex==0?"BUY":"SELL",a,q,quantity,total);
            result=item with{Deal=value,Reviewed=true,Conflict=false,Ignored=false,Copies=count};
            dialog.DialogResult=true;
        },true));
        buttons.Children.Add(Button("waExclude",()=>{result=item with{Reviewed=true,Ignored=true,Conflict=false};dialog.DialogResult=true;}));
        buttons.Children.Add(Button("back",()=>dialog.DialogResult=false));
        return dialog.ShowDialog()==true?result:null;
    }
}
