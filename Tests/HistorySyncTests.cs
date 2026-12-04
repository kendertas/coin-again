using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Portfolio;
partial class Tests
{
    static async Task HistorySyncTests(CoreWebView2 core,Func<string,string,Task> page)
    {
        const string history="<h1>Transaction History</h1>";
        const string head="<table><tr><th>Transaction ID</th><th>Date</th><th>Type</th><th>Amount</th><th>Total</th></tr>";
        const string row="<tr><td id='id'>1</td><td>2026-03-01</td><td>Bought Bitcoin</td><td>2 BTC</td><td>120 EUR</td></tr>";
        var archive=new WebJournal();
        int Save(WebReading reading)
        {
            int before=archive.Entries.Count;
            archive=archive.Merge(reading,"en");return archive.Entries.Count-before;
        }
        async Task<HistoryProgress> Run(Func<WebReading,int>? save=null)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            return await WebHistorySync.Run(core.ExecuteScriptAsync,()=>WebReader.IsPortal(core.Source),save??Save,_=>{},timeout.Token,20);
        }
        const string iconCard = """
            <h3>Jul 5, 2024</h3><div class="transaction">
              <svg width="20" height="20" viewBox="0 0 20 20"><title>Exchange</title><path d="M1 1L12 12"/></svg>
              <div><span>Bought ETC</span><span>Processed</span></div>
              <div><span>+2.345 ETC</span><span>+€45.67 EUR</span></div>
            </div>
            """;
        var cards=new WebJournal();
        int SaveCards(WebReading r)
        {
            int before=cards.Entries.Count;
            cards=cards.Merge(r,"en");
            return cards.Entries.Count-before;
        }
        await page("icon-history",history+iconCard);
        var iconRun=await Run(SaveCards);
        Check(iconRun is {Added:1,Pages:1} && cards.Entries is [{Deal:{Asset:"ETC",Quantity:2.345m,Cash:45.67m,When.Year:2024}}],
            "automatic reader saves the dated transaction even with a visible SVG icon: "+iconRun);
        await page("loading-history","<section>"+history+"<ul><li><button>Filter</button></li></ul></section><div id='rows'></div>");
        await core.ExecuteScriptAsync("setTimeout(()=>document.getElementById('rows').innerHTML="+System.Text.Json.JsonSerializer.Serialize(iconCard)+",100)");
        var delayed=await Run(SaveCards);
        Check(delayed is {Added:0,Pages:1} && cards.Entries.Count==1,"reads delayed cards outside the title section and deduplicates");
        string html=history+head+row+"</table><button id='next' aria-label='Next page' onclick=\"setTimeout(()=>{document.getElementById('id').textContent='2';this.hidden=true;document.getElementById('more').hidden=false},90)\">›</button>"+
            "<button id='more' hidden onclick=\"document.querySelector('tbody').insertAdjacentHTML('beforeend',document.querySelector('#id').parentElement.outerHTML.replace('>2<','>3<'));this.disabled=true\">Load more transactions</button>";
        await page("multipage",html);
        await core.ExecuteScriptAsync("window.getSelection().selectAllChildren(document.getElementById('id'))");
        var end=await Run();
        Check(end is {Key:"syncEnd",Pages:3,Added:3} && archive.Positions().Single().Cost==360,"auto saves next page, delayed replacement and cumulative load-more once · "+end);
        await page("multipage",html);end=await Run();
        Check(end.Added==0 && archive.Entries.Count==3,"automatic rerun adds no duplicates");
        await page("dashboard","<button id='accounts' onclick=\"this.outerHTML='<a href=multipage.html>Transaction History</a>'\">Accounts</button>");
        end=await Run();Check(end is {Key:"syncEnd",Pages:3,Added:0},"automatic discovery through Accounts and history links");
        await page("stuck",history+head+row+"</table><button>Next</button>");
        end=await Run();Check(end is {Key:"syncStalled",Pages:1},"unchanged next page stops with an incomplete status");
        await page("maskedhistory",history+"<p>•••• BTC</p>");
        end=await Run();Check(end is {Key:"syncUnreadable",Pages:0},"unrecognized history never reported as empty");
        await page("numbered",history+head+row.Replace(">1</td>",">2</td>")+"</table>"+"""
            <nav aria-label="Pagination">
            <button onclick="go(1)">1</button><button onclick="go(2)" aria-current="page">2</button>
            </nav><script>function go(n){document.querySelector('#id').textContent=String(n);
            document.querySelector('[aria-current]').removeAttribute('aria-current');
            document.querySelectorAll('nav button')[n-1].setAttribute('aria-current','page')}</script>
            """);
        var visited=new List<string>();
        end=await Run(r=>{visited.Add(r.Tables[0].Rows[0][0]);return 0;});
        Check(visited.SequenceEqual(new[]{"1","2"}),"starts from page one when the portal reopens on page two");
        await page("partial",history+head+row+"<tr><td>4</td><td>2026-03-01</td><td>Transfer</td><td>name@example.org</td><td>2 BTC</td></tr></table><button disabled>Next</button>");
        end=await Run();Check(end is {Key:"syncPartial",Pages:1},"skipped protected row produces partial history status");
        await page("cycle",history+head+row+"</table><button onclick=\"const td=document.querySelector('#id');td.textContent=td.textContent==='1'?'2':'1'\">Next</button>");
        end=await Run();Check(end is {Key:"syncLoop",Pages:2},"repeating pagination stops without saving a duplicate page");
        await page("pausetest",html);
        using(var stop=new CancellationTokenSource())
        {
            bool paused=false;
            try{await WebHistorySync.Run(core.ExecuteScriptAsync,()=>true,r=>{stop.Cancel();return Save(r);},_=>{},stop.Token,20);}
            catch(OperationCanceledException){paused=true;}
            Check(paused && await core.ExecuteScriptAsync("id.textContent")=="\"1\"","pause after a save prevents the next navigation");
        }
        await page("emptyhistory",history+"<p>No transactions found</p>");
        end=await Run();Check(end is {Key:"syncEmpty",Pages:0},"explicit portal empty state");
        await page("longhistory",history+head+string.Concat(Enumerable.Range(1,370).Select(n=>row.Replace("id='id'>1", $"id='r{n}'>{n}")))+"</table><button disabled>Next</button>");
        int count=0;end=await Run(r=>count=r.Count);
        Check(count==370 && end.Pages==1,"full page beyond the 350-row preview saved in one batch");
        await page("scrollhistory",history+"<div id='box' style='height:140px;overflow:auto' onscroll=\"if(this.scrollTop>100)document.querySelector('#id').textContent='9'\">"+head+row+"</table><div style='height:360px'></div></div>");
        end=await Run();Check(end.Key=="syncVisible" && archive.Entries.Any(e=>e.Reference=="9"),"scroll reveals and saves virtual history data");
        await page("loginform","<input type=password>"+html);
        string guarded=await core.ExecuteScriptAsync(WebReader.Controls("next"));
        Check(guarded.Contains("wait") && await core.ExecuteScriptAsync("id.textContent")=="\"1\"","login form cannot trigger an automatic action");
        await page("writefailure",html);
        bool failed=false;try{await Run(_=>throw new System.IO.IOException());}catch(System.IO.IOException){failed=true;}
        Check(failed && await core.ExecuteScriptAsync("id.textContent")=="\"1\"","save failure stops before the next page");

        WebTransaction Tx(string type,string quantity="")=>WebTransaction.Inspect(new(["Type","Amount"],[type,quantity]));
        Check(Tx("Bought Ethereum").To=="ETH" && Tx("Venduto Bitcoin").From=="BTC","asset recognized from purchase and sale descriptions alone");
        Check(Tx("Staking Reward","2 CRO") is {Type:"txReward",To:"CRO"} && Tx("Cashback","3 CRO").Type=="txCashback" &&
            Tx("Prelievo","1 BTC").From=="BTC" && Tx("Received","1 SOL").To=="SOL","rewards, cashback, withdrawals and transfers keep their type and currency");
        var pair=WebTransaction.Inspect(new(["Transaction Description"],["BTC → ETH"]));
        var signed=WebTransaction.Inspect(new(["Type","Debit","Credit","Fee"],["Swap","−1 BTC","+20 ETH","1 CRO"]));
        Check(pair is {Type:"txSwap",From:"BTC",To:"ETH"} && signed.From=="BTC" && signed.To=="ETH","conversions retain both legs and ignore fees");
        var fiat=new WebEvidence(["Date","Description","Currency","Amount","To Currency","To Amount"],["2026-01-03","EUR → BTC","EUR","-100","BTC","2"]);
        Check(WebTradeParser.Read(fiat,CultureInfo.InvariantCulture,0).Deal is {Side:"BUY",Quantity:2,Asset:"BTC",Quote:"EUR",Cash:100},"explicit sent and received currencies feed the financial ledger");
        var noPrice=new WebEvidence(["Type","Amount"],["Bought Bitcoin","1 BTC"]);
        Check(WebTransaction.Inspect(noPrice).To=="BTC" && WebTradeParser.Read(noPrice,CultureInfo.InvariantCulture,0).Deal==null,"trade identity remains visible when fiat settlement is unknown");
    }
}
