using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;

namespace Portfolio;

public partial class MainWindow
{
    static readonly string[] widgetBadges=["badgeQuoted","badgeWallet","badgeSpend","badgeSale"];
    static readonly string[] widgetFields=["widgetMarket","forecastBadgeDay","forecastBadgeWeek","qty","spotPrice","widgetChange","waUnrealized"];
    const string panelInk="#F3F1F8",mutedInk="#BDBACB", greenInk="#9AE5B1",redInk="#FFAAA8";
    Window? widget;
    ScrollViewer? widgetScroll;
    HoldingsSort widgetSort = new("pair");
    bool startedTimers;
    TextBlock? widgetQuoteStatus;
    void UpdateWidgetQuoteStatus()
    {
        if(widgetQuoteStatus==null)return;
        var parts=new List<string>{T("widgetQuoteInterval",QuoteInterval)};
        if(lastSpotSuccess!=default)parts.Add(T("quoteTime",lastSpotSuccess.ToString("T",Culture)));
        if(spotBusy)parts.Add(T("spotLoading"));
        else if(spotFailed)parts.Add(T("spotFailed"));
        widgetQuoteStatus.Text=string.Join(" · ",parts);
    }

    void PaintPrices(){paintSpot?.Invoke();PaintWidget();}

    internal void PresentMain()
    {
        if(!IsEnabled)return; // A modal importer or settings window already owns input.
        ShowInTaskbar=true;ShowActivated=true;Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
    }
    void FromWidget(Action action)
    {
        if(!IsEnabled)return;
        PresentMain();action();
    }
    internal void ShowWidget()
    {
        if(widget!=null){widget.Activate();return;}
        widgetSort = new("pair");
        var work=SystemParameters.WorkArea;
        widget=new Window{Title="Coin Again · "+T("portfolio"),WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.CanResize,MinWidth=Math.Min(300,work.Width),
            AllowsTransparency=true,Background=Brushes.Transparent,SizeToContent=SizeToContent.Height,ShowInTaskbar=false,
            Width=Math.Min(495,work.Width),MaxHeight=Math.Max(1,work.Height-12),WindowStartupLocation=WindowStartupLocation.Manual,
            Left=Math.Max(work.Left,work.Right-509),Top=work.Top+12,UseLayoutRounding=true,FontFamily=new("Segoe UI")};
        WindowChrome.SetWindowChrome(widget,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new(6),
            GlassFrameThickness=new(0),CornerRadius=new(0),UseAeroCaptionButtons=false});
        widget.Closed+=(_,_)=>{widget=null;widgetScroll=null;widgetQuoteStatus=null;if(!IsVisible)Close();};
        PaintWidget();widget.Show();StartTimers();_ = RefreshSpot();
    }
    void StartTimers()
    {
        if(startedTimers)return;startedTimers=true;timer.Start();StartQuoteTimer();TickForecasts();
    }
    static TextBlock Caption(string s,double size=12,string ink=panelInk,bool bold=false)=>new(){Text=s,
        Foreground=Color(ink),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    static Border Tile(UIElement child)=>new(){Child=child,Background=Color("#272632"),CornerRadius=new(8),Padding=new(9,6,9,7),Margin=new(2)};
    Button WidgetButton(string key,Action action,string? symbol=null)
    {
        var b=new Button{Content=symbol??T(key),ToolTip=T(key),FontSize=symbol==null?12:16,Padding=new(7,4,7,4),
            Foreground=Color(panelInk),Background=Color("#363442"),Margin=new(2)};
        AutomationProperties.SetName(b,T(key));b.Click+=(_,_)=>action();return b;
    }
    sealed class MarketScroll(StackPanel rows,int limit):ScrollViewer
    {
        protected override Size MeasureOverride(Size constraint)
        {
            var size=base.MeasureOverride(constraint);
            if(rows.Children.Count<=limit || Window.GetWindow(this)?.SizeToContent==SizeToContent.Manual)return size;
            double height=rows.Children.Cast<UIElement>().Take(limit).Sum(row=>row.DesiredSize.Height);
            return base.MeasureOverride(new Size(constraint.Width,Math.Min(constraint.Height,height)));
        }
    }
    void PaintWidget()
    {
        if(widget==null)return;
        var prefs=p.Widget;
        var (book,wallet,lines,goal,lifetime)=RetailData();
        var report=ComputeSpot(lines,goal,lifetime,book.ExitFee,book,wallet,true);
        widget.Opacity=Math.Clamp(prefs.Opacity,30,100)/100d;
        double offset=widgetScroll?.VerticalOffset??0;
        var root=new DockPanel();
        var header=new DockPanel{LastChildFill=true,Margin=new(2,0,2,6),Background=Brushes.Transparent};
        var tools=Row();
        tools.Children.Add(WidgetButton("widgetPortfolio",()=>FromWidget(()=>Go("portfolio")),"↗"));
        tools.Children.Add(WidgetButton("widgetOptions",()=>WidgetOptions(widget!),"⚙"));
        tools.Children.Add(WidgetButton("widgetClose",()=>widget?.Close(),"×"));
        DockPanel.SetDock(tools,Dock.Right);header.Children.Add(tools);
        var name=Row();
        name.Children.Add(new Border{Background=Color("#B6A2FF"),CornerRadius=new(6),Padding=new(5,1,5,1),Child=Caption("↗",17,"#28213D",true)});
        var brand=Caption("Coin Again",18,panelInk,true);brand.Margin=new(8,0,0,0);name.Children.Add(brand);header.Children.Add(name);
        name.Background=Brushes.Transparent;name.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)widget?.DragMove();};
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new DockPanel{Margin=new(0,5,0,0)};
        var grip=new ResizeGrip{Width=22,Height=22,VerticalAlignment=VerticalAlignment.Bottom,
            Cursor=Cursors.SizeNWSE,ToolTip=T("widgetResize"),Background=Color("#363442")};
        AutomationProperties.SetName(grip,T("widgetResize"));
        WindowChrome.SetResizeGripDirection(grip,ResizeGripDirection.BottomRight);
        DockPanel.SetDock(grip,Dock.Right);footer.Children.Add(grip);
        var buttons=new WrapPanel();footer.Children.Add(buttons);
        buttons.Children.Add(WidgetButton("widgetWallet",()=>FromWidget(()=>{Go("portfolio");OpenPortal(true);})));
        buttons.Children.Add(WidgetButton("widgetImport",()=>FromWidget(()=>{Go("web");Import();})));
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        widgetQuoteStatus=Caption("",11,mutedInk);
        widgetQuoteStatus.Margin=new(2,5,2,0);
        UpdateWidgetQuoteStatus();
        DockPanel.SetDock(widgetQuoteStatus,Dock.Bottom);root.Children.Add(widgetQuoteStatus);
        var body=new StackPanel();
        var badges=new UniformGrid{Columns=2};
        foreach(var key in widgetBadges.Where(prefs.Shows)){
            var stack=new StackPanel();stack.Children.Add(Caption(T(key),11,mutedInk));
            var w=wallet??p.Wallet;
            if(key=="badgeSale" && report.Gains.Count>0){
                foreach(var g in report.Gains)stack.Children.Add(Caption(g.Text,17,g.Ink,true));
            }else{
                string value=key switch{"badgeQuoted"=>report.Quoted,"badgeSpend"=>report.Spent,"badgeWallet" when w!=null=>N(w.Total)+" "+w.Currency,_=>"—"};
                stack.Children.Add(Caption(string.IsNullOrEmpty(value)?"—":value,17,panelInk,true));
            }
            if(key=="badgeQuoted" && report.Coverage!="")stack.Children.Add(Caption(report.Coverage,10,mutedInk));
            if(key=="badgeWallet" && w!=null)stack.Children.Add(Caption(Date(w.At),10,mutedInk));
            badges.Children.Add(Tile(stack));
        }
        if(badges.Children.Count>0){DockPanel.SetDock(badges,Dock.Top);root.Children.Add(badges);}
        if(prefs.Shows("widgetMarket")){
            var sortButtons = new WrapPanel();
            foreach(var field in holdingSortFields){
                string key = field == "waUnrealized" ? "potentialProfit" : field;
                var button = WidgetButton(key, () => {
                    widgetSort.Select(field);
                    PaintWidget();
                    widgetScroll?.ScrollToTop();
                });
                string arrow = widgetSort.Field == field ? (widgetSort.Descending ? " ↓" : " ↑") : "";
                button.Content = T(key) + arrow;
                button.ToolTip = T("sortBy", T(key));
                AutomationProperties.SetName(button, button.ToolTip + arrow);
                sortButtons.Children.Add(button);
            }
            DockPanel.SetDock(sortButtons,Dock.Top);root.Children.Add(sortButtons);
            int visible=0;
            var visibleRows = report.Holdings.Where(r=>r.Open && prefs.ShowsAsset(r[0].Split('/')[0]));
            foreach(var r in widgetSort.Order(visibleRows, widget: true)){
                var section=new StackPanel();var top=new WrapPanel();
                var market=Caption(r[0],14,panelInk,true);market.Margin=new(0,0,6,0);top.Children.Add(market);
                if(prefs.Shows("spotPrice")){
                    var price=Caption(r.CurrentBid is {} bid?bid.ToString("G10",Culture)+" "+r[0].Split('/')[1]:"—",13,panelInk,true);
                    price.Margin=new(6,0,9,0);price.ToolTip=T("spotPrice");
                    AutomationProperties.SetName(price,T("spotPrice"));top.Children.Add(price);
                }
                if(prefs.Shows("widgetChange")){
                    string delta=r.Change is {} n?n.ToString("+0.##;-0.##;0",Culture)+"%":"—";
                    var d=Caption("Δ "+delta,12,r.Change>0?greenInk:r.Change<0?redInk:mutedInk,true);
                    d.ToolTip=T("widgetChangeHelp");top.Children.Add(d);
                }
                section.Children.Add(top);
                var details=new DockPanel();
                var fields=new WrapPanel();
                void Field(string key,string value,string ink,string? tip=null){
                    if(!prefs.Shows(key))return;
                    var cell=new StackPanel{Margin=new(0,3,0,0),ToolTip=tip};
                    var label=Caption(T(key),10,mutedInk);
                    var amount=Caption(value,12,ink,true);
                    cell.Children.Add(label);
                    cell.Children.Add(amount);
                    if(key=="waUnrealized"){
                        label.TextAlignment=amount.TextAlignment=TextAlignment.Right;
                        DockPanel.SetDock(cell,Dock.Right);
                        details.Children.Add(cell);
                    }else{
                        cell.Margin=new(0,3,14,0);
                        fields.Children.Add(cell);
                    }
                }
                void Forecast(string key,ForecastBadge f)=>Field(key,f.Direction==""?"—":f.Label,f.Direction switch{"UP"=>greenInk,"DOWN"=>redInk,"MIXED"=>"#E8D59D",_=>mutedInk},f.Issued+" "+f.Detail);
                Forecast("forecastBadgeDay",r.Day);Forecast("forecastBadgeWeek",r.Week);
                Field("qty",r[1],panelInk);
                Field("waUnrealized",r.Gain==null?"—":r[5]+" "+r[0].Split('/')[1],r.Gain>0?greenInk:r.Gain<0?redInk:panelInk,r[8]);
                details.Children.Add(fields);
                section.Children.Add(details);body.Children.Add(Tile(section));visible++;
            }
            if(visible==0)body.Children.Add(Caption(T("widgetEmpty"),12,mutedInk));
        }
        int limit=Math.Clamp(prefs.VisibleRows,1,20);
        widgetScroll=new MarketScroll(body,limit){Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=body.Children.Count>limit?ScrollBarVisibility.Visible:ScrollBarVisibility.Auto};
        root.Children.Add(widgetScroll);
        widget.Content=new Border{Child=root,Background=Color("#191A22"),BorderBrush=Color("#4A4659"),BorderThickness=new(1),CornerRadius=new(13),Padding=new(12)};
        widgetScroll.ScrollToVerticalOffset(offset);
    }

    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run", runName="CoinAgainWidget";
    static bool WidgetAtLogin(){using var k=Registry.CurrentUser.OpenSubKey(runKey);return k?.GetValue(runName) is string;}
    static void SetWidgetAtLogin(bool on){
        using var k=Registry.CurrentUser.CreateSubKey(runKey);
        if(on)k.SetValue(runName,"\""+Environment.ProcessPath+"\" --widget");
        else k.DeleteValue(runName,false);
    }
    void WidgetOptions(Window owner)
    {
        var cfg=p.Widget;
        var dialog=new Window{Title=T("widgetOptions"),Owner=owner,Width=400,Height=Math.Min(570,SystemParameters.WorkArea.Height),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Color("#F4F6F1")};
        var panel=new StackPanel();var root=new DockPanel{Margin=new(16)};
        CheckBox Check(string key,bool value){var c=new CheckBox{Content=key,IsChecked=value,Margin=new(0,4,0,4)};panel.Children.Add(c);return c;}
        bool startup;
        try{startup=WidgetAtLogin();}catch(Exception){MessageBox.Show(owner,T("widgetSaveFailed"));return;}
        var start=Check(T("widgetStartup"),startup);
        start.Template=(ControlTemplate)FindResource("WidgetSwitch");
        var amount=Text("");panel.Children.Add(amount);
        var slider=new Slider{Minimum=30,Maximum=100,Value=Math.Clamp(cfg.Opacity,30,100),TickFrequency=1,IsSnapToTickEnabled=true};
        void Label()=>amount.Text=T("widgetOpacity")+" · "+slider.Value.ToString("0")+"%";
        slider.ValueChanged+=(_,_)=>Label();Label();panel.Children.Add(slider);
        panel.Children.Add(Text(T("widgetRows")));
        var rowCount=new ComboBox{ItemsSource=Enumerable.Range(1,20).ToArray(),SelectedItem=Math.Clamp(cfg.VisibleRows,1,20)};
        AutomationProperties.SetName(rowCount,T("widgetRows"));panel.Children.Add(rowCount);
        panel.Children.Add(Text(T("widgetContent"),16,bold:true));
        var fieldChecks=widgetBadges.Concat(widgetFields).ToDictionary(k=>k,k=>Check(T(k),cfg.Shows(k)));
        panel.Children.Add(Text(T("widgetAssets"),16,bold:true));
        var assets=RetailData().Lines.Where(l=>l.Quantity!=0).Select(l=>l.Asset).Distinct().Order().ToDictionary(a=>a,a=>Check(a,cfg.ShowsAsset(a)));
        var save=Button("widgetSave",()=>{
            bool enable=start.IsChecked==true;
            var next=new WidgetPreferences{Opacity=(int)slider.Value,VisibleRows=(int)rowCount.SelectedItem,HiddenFields=fieldChecks.Where(x=>x.Value.IsChecked!=true).Select(x=>x.Key).ToList(),
                HiddenAssets=cfg.HiddenAssets.Except(assets.Keys).Concat(assets.Where(x=>x.Value.IsChecked!=true).Select(x=>x.Key)).ToList()};
            try{
                if(enable!=startup)SetWidgetAtLogin(enable);
                try{var copy=p.Copy();copy.Widget=next;store.Save(copy);}
                catch{if(enable!=startup)SetWidgetAtLogin(startup);throw;}
                if(widget!=null && next.VisibleRows!=cfg.VisibleRows)widget.SizeToContent=SizeToContent.Height;
                p.Widget=next;dialog.Close();PaintWidget();
            }catch(Exception){MessageBox.Show(dialog,T("widgetSaveFailed"));}
        },true);
        DockPanel.SetDock(save,Dock.Bottom);root.Children.Add(save);
        root.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=root;dialog.ShowDialog();
    }
}
