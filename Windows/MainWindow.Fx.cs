using System.Windows;
using System.Windows.Controls;

namespace Portfolio;

public partial class MainWindow
{
    readonly Func<Task<FxRates>> fetchFx;
    bool fetchingFx;
    internal static readonly string[] CommonCurrencies="EUR USD JPY CZK DKK GBP HUF PLN RON SEK CHF ISK NOK TRY AUD BRL CAD CNY HKD IDR ILS INR KRW MXN MYR NZD PHP SGD THB ZAR".Split();

    string Money(FxValue? value)=>value==null?"—":N(value.Day==null?value.Amount:decimal.Round(value.Amount,8))+" "+value.Currency;
    string FxDetail(FxValue? value,string from)
    {
        if(value?.Day is not {} day)return Money(value);
        return Money(value)+" · "+T("fxRate",from,value.Rate.ToString("0.############",Culture),value.Currency,day.ToString("d",Culture));
    }

    void CurrencyControls()
    {
        var line=new WrapPanel();
        var currencies=CommonCurrencies.Concat(p.Fx.Last?.PerEuro.Keys??Enumerable.Empty<string>())
            .Append(p.Fx.Import).Append(p.Fx.Display).Where(s=>s!="").Distinct().Order().ToArray();
        ComboBox Pick(string heading,string automatic,string current)
        {
            var col=new StackPanel{Margin=new(0,0,10,0)};col.Children.Add(Text(T(heading),12));
            var choices=new[]{T(automatic)}.Concat(currencies).ToArray();
            var box=new ComboBox{ItemsSource=choices,SelectedIndex=current==""?0:Array.IndexOf(choices,current),MinWidth=155};
            col.Children.Add(box);line.Children.Add(col);return box;
        }
        var import=Pick("fxImport","fxPortal",p.Fx.Import);
        var display=Pick("fxDisplay","fxImported",p.Fx.Display);
        string Selection(ComboBox box)=>box.SelectedIndex<=0?"":(string)box.SelectedItem;
        var apply=Button("fxApply",async ()=>await PrepareFx(Selection(import),Selection(display),true));
        apply.VerticalAlignment=VerticalAlignment.Bottom;line.Children.Add(apply);content.Children.Add(line);
        if(p.Fx.Last is {} last && (p.Fx.Display!="" || p.Fx.Import!=""))
            content.Children.Add(Text(T("fxPublished",last.Day.ToString("d",Culture)),12));
    }

    async Task<(bool Ready,FxRates? Rates)> PrepareFx(string import,string display,bool redraw)
    {
        if(fetchingFx)return(false,null);
        var owner=p;fetchingFx=true;FxRates? rates=null;bool failed=false;IsEnabled=false;
        try
        {
            if(import!="" || display!="" || p.ActiveJournal.Entries.Any(e=>e.Fx is {Imported:null}) || p.Wallet?.Fx is {Imported:null})
            {
                try{rates=await fetchFx();}catch(Exception){failed=true;}
            }
            if(!IsLoaded || !ReferenceEquals(p,owner))return(false,null);
            if(p.Fx.Last is {} last && rates!=null && rates.Day<last.Day){rates=null;failed=true;}
            var settings=p.Fx with{Import=import,Display=display,Last=rates??p.Fx.Last};
            if(redraw || rates!=null)store.ApplyFx(p,settings,rates);
            if(failed){Record(LogEntry.Now("ECB","fxOffline"));Save();}
            if(redraw){Draw();Say(T(failed?"fxOffline":"fxSaved"));}
            else if(failed)Say(T("fxOffline"));
            return(true,rates);
        }
        catch(Exception){Say(T("storageError"));return(false,null);}
        finally{fetchingFx=false;IsEnabled=true;}
    }
}
