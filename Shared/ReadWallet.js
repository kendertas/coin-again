(() => {
    if(window!==top || location.origin!=="https://web.crypto.com")return null;
    const visible=e=>e && e.getClientRects().length && e.checkVisibility({visibilityProperty:true,opacityProperty:true}) && !e.closest('[hidden],[aria-hidden=true]');
    if(/(?:^|\/)(?:log-?in|sign-?in|sign-?up|auth|verify|settings|profile|security|checkout|withdraw|transfer|payment|transactions|transaction[-_]?history)(?:\/|$)/i.test(location.pathname) ||
        [...document.querySelectorAll('input[type=password],input[type=email],input[autocomplete=one-time-code],dialog,[role=dialog]')].some(visible))return null;
    const scope=[...document.querySelectorAll('main,[role=main]')].find(visible)||document.body;
    if(!scope)return null;
    const clean=e=>e.innerText.trim().replace(/\s+/g,' ');
    const labels=/^(?:total (?:balance|wallet value|portfolio value|account value|asset value|assets)|wallet (?:balance|value)|portfolio (?:balance|value)|(?:estimated|est\.) (?:total )?(?:balance|value)|saldo (?:totale(?: stimato)?|del (?:wallet|portafoglio))|valore (?:totale(?: stimato)?|del (?:wallet|portafoglio))|patrimonio totale)$/i;
    const wallet=/^(?:crypto wallet|token wallet|portafoglio (?:di )?criptovalute|portafoglio crypto)$/i;
    const context=/^(?:accounts|conti|home|portfolio|portafoglio|wallet|overview|panoramica|dashboard|my wallet|il mio portafoglio)$/i;
    const nodes=[...scope.querySelectorAll('h1,h2,h3,h4,label,p,span,div,strong,dt,legend,[role=heading]')].filter(e=>
        !e.closest('tr,nav,form,aside') && e.textContent.trim().length<80 && visible(e));
    const headings=nodes.filter(e=>e.matches('h1,h2,h3,h4,[role=heading]')).map(clean);
    if(headings.some(s=>/^(?:transaction history|transactions|transazioni|cronologia|storico transazioni)$/i.test(s)))return null;
    const number='[\\d]+(?:[.,\\s]\\d+)*';
    /* PORTAL_CURRENCY */
    const currency='(?:[A-Z]{3}|[€£$])';
    const fiat=new RegExp('^(?:[≈~]\\s*)?(?:'+currency+'\\s*'+number+'(?:\\s*[A-Z]{3})?|'+number+'\\s*'+currency+')$');
    const primary=[...scope.querySelectorAll('h1,[role=heading][aria-level="1"]')].find(visible);
    const title=primary?clean(primary):'';
    const pageWallet=wallet.test(title);
    const explicit=nodes.filter(e=>labels.test(clean(e)));
    const candidates=explicit.length?explicit:nodes.filter(e=>wallet.test(clean(e)));
    for(const node of candidates){
        const label=clean(node);
        if(!labels.test(label) && !wallet.test(label))continue;
        if(!wallet.test(label) && !pageWallet && !headings.some(h=>context.test(h)) &&
            !/^(?:\/|.*\/(?:accounts?|wallet|portfolio|home)\/?)$/i.test(location.pathname) && !/wallet|portfolio|portafoglio/i.test(label))continue;
        // Look only in the summary card that pairs this label with its amount.
        for(let card=node.parentElement,depth=0;card && depth<4;card=card.parentElement,depth++){
            if(card.querySelector('[aria-busy=true],[role=progressbar]'))break;
            const lines=card.innerText.split(/\n/).map(s=>s.trim()).filter(Boolean);
            const i=lines.findIndex(s=>s.toLowerCase()===label.toLowerCase());
            if(i<0)continue;
            const amounts=lines.slice(i+1,i+4);
            let amount=amounts[0]||'';
            if(/^[€£$]$/.test(amount) && amounts[1]){
                amount+=' '+amounts[1];
                if(/^[A-Z]{3}$/.test(amounts[2]||''))amount+=' '+amounts[2];
            }else if((/^[\d.,\s]+$/.test(amount)||/^[€£$]/.test(amount)) && /^[A-Z]{3}$/.test(amounts[1]||''))amount+=' '+amounts[1];
            if(!fiat.test(amount))continue;
            const holdings=[];
            for(const table of scope.querySelectorAll('table,[role=table],[role=grid]')){
                if(!visible(table))continue;
                const cols=[...table.querySelectorAll('th,[role=columnheader]')].map(e=>clean(e).toLowerCase());
                const col=re=>cols.findIndex(c=>re.test(c));
                const a=col(/^(asset|currency|coin|token|crypto|moneta|valuta|criptovaluta)$/);
                const q=col(/^(quantity|holdings|amount|balance|quantità|saldo)$/);
                const v=col(/^(fiat value|market value|current value|value|valore|controvalore|valore attuale)$/);
                if(a<0||q<0||v<0)continue;
                for(const row of table.querySelectorAll('tr,[role=row]')){
                    const cells=[...row.querySelectorAll('td,[role=cell],[role=gridcell]')];
                    if(!visible(row)||!cells[a]||!cells[q]||!cells[v])continue;
                    const entry=[clean(cells[a]),clean(cells[q]),clean(cells[v])];
                    if(entry.every(s=>s.length<=60 && !s.includes('@')) && holdings.length<1000)holdings.push(entry);
                }
            }
            const source=(pageWallet || context.test(title)) && title!==label?title+' · '+label:label;
            return {label:source,amount,locale:document.documentElement.lang||navigator.language,holdings,portalCurrency:portalCurrency()};
        }
    }
    return null;
})()
