using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Portfolio;

partial class Tests
{
    static void PortfolioForecastTests(string path,Languages language)
    {
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var snapshot=new MarketOutlook("ETC_EUR",1,new(20,now),now,1,1,1,0,1,2,4,8,null);
        var first=Forecast.Issue(snapshot,now,"Local","Qwen","balanced","test","UP");
        var day=first with{Id=Guid.NewGuid(),Issued=now-60_000,Direction="DOWN",Snapshot=snapshot with{Pair="ETC_USD"},AutomaticDay=DateOnly.FromDateTime(DateTime.Today)};
        var week=first with{Issued=now-3_600_000,Snapshot=snapshot with{Horizon=7},Direction="MIXED"};
        var cro=first with{Snapshot=snapshot with{Pair="CRO_EUR"},Issued=now-120_000};
        foreach(var code in new[]{"it","en"}){
            var profile=new Profile{Language=code,WebEnabled=true,Wallet=new(now,"wallet","EUR",42,[new("ETC",2,40),new("CRO",2,2)]),
                Forecasts=[day,cro,week,first with{Issued=day.Issued-300_000}]};
            var db=new Store(Path.Combine(path,"forecast-badges-"+code));
            db.Save(profile);
            var reopened=db.Load();
            var ui=new MainWindow(db,path,language,reopened,PublicEtc(()=>20,()=>now,()=>true))
                {ShowActivated=false,ShowInTaskbar=false,Left=-8000,Top=-8000,WindowStartupLocation=WindowStartupLocation.Manual};
            try{
                ui.Show();ui.UpdateLayout();ui.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var grid=Tree(ui).OfType<DataGrid>().Single();
                string T(string k)=>language.Get(code,k);
                string Stamp(long ms)=>DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("g",CultureInfo.GetCultureInfo(code));
                TextBlock[] Cell(string asset,int column){
                    var item=grid.Items.Cast<MainWindow.PortfolioQuoteRow>().Single(r=>r.Values[0]==asset+"/EUR");
                    grid.UpdateLayout();
                    return Tree(grid.Columns[column].GetCellContent(item)).OfType<TextBlock>().Where(b=>b.IsVisible).ToArray();
                }
                Check(grid.Columns[1].DisplayIndex==1 && grid.Columns[2].DisplayIndex==2 && Equals(grid.Columns[1].Header,T("forecastBadgeDay")) &&
                    Equals(grid.Columns[2].Header,T("forecastBadgeWeek")),code+" forecast columns immediately follow the crypto");
                var daily=Cell("ETC",1);var weekly=Cell("ETC",2);
                Check(daily.Select(b=>b.Text).SequenceEqual([T("forecastBadgeDOWN"),Stamp(day.Issued)]) &&
                    weekly.Select(b=>b.Text).SequenceEqual([T("forecastBadgeMIXED"),Stamp(week.Issued)]),code+" latest issued forecast per asset and horizon appears with the local issue date even across quote currencies");
                var up=Cell("CRO",1)[0];
                Check(up.Text==T("forecastBadgeUP") && daily[0].Foreground.ToString()!=up.Foreground.ToString() &&
                    weekly[0].Foreground.ToString()!=daily[0].Foreground.ToString() && Cell("CRO",2).Single().Text==T("forecastBadgeNone"),code+" bullish, bearish, uncertain and absent forecasts have distinct visible states");
                Check(Cell("ETC",0).Single().Text=="ETC/EUR",code+" quote row retains its original price table bindings");
            }finally{ui.Close();}
        }
    }
}
