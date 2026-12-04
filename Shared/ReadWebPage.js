((options = {}) => {
    const fail = status => ({status, tables: [], limited: false});
    if (window !== window.top || location.origin !== "https://web.crypto.com") return fail("webOrigin");
    const visible = el => el && el.checkVisibility({opacityProperty: true, visibilityProperty: true}) &&
        el.getClientRects().length > 0 && !el.closest('[hidden],[aria-hidden="true"]');
    const blockedPath = /(?:^|\/)(?:log-?in|sign-?in|sign-?up|auth|verify|verification|settings|profile|security|api-keys?|checkout|withdraw|transfer|payment)(?:\/|$)/i;
    if (blockedPath.test(location.pathname) || [...document.querySelectorAll('input[type=password],input[autocomplete=one-time-code],input[autocomplete=current-password]')].some(visible))
        return fail("webOrigin");

    let panel = [...document.querySelectorAll('dialog,[role=dialog]')].filter(visible).at(-1) ||
        [...document.querySelectorAll('main,[role=main]')].find(visible) || document.body;
    if (!panel) return fail("webUnknown");
    const text = el => (el.innerText || '').trim();
    const headings = [...panel.querySelectorAll('h1,h2,h3,[role=heading]')].filter(visible).map(text);
    const historyTitle = /^(?:transaction history|transactions|cronologia (?:delle )?(?:operazioni|transazioni)|storico (?:delle )?(?:operazioni|transazioni)|transazioni)$/i;
    const heading = [...panel.querySelectorAll('h1,h2,h3,[role=heading],[role=tab][aria-selected=true],p,strong,span,div')].find(el=>
        visible(el) && (el.matches('h1,h2,h3,[role=heading],[role=tab][aria-selected=true]') || (!el.childElementCount && !el.closest('a,button,nav,[role=button],[role=tab]'))) && historyTitle.test(text(el)));
    const history = !!heading || /(?:^|\/)(?:transaction[-_]?history|transactions|transazioni)(?:\/|$)/i.test(location.pathname);
    if(options.auto && !history)return fail("webUnknown");
    /* HISTORY_SCOPE */
    if(options.auto)panel=historyScope(panel,heading);
    /* PORTAL_CURRENCY */
    const locale = document.documentElement.lang || navigator.language;
    const account = /\b(accounts?|wallet|portfolio|holdings|balances?|transaction history|transactions|cronologia|transazioni|portafoglio|saldi|conto|conti)\b/i;
    const scoped = account.test(location.pathname.replace(/[-_/]/g, " ")) || headings.some(h=>account.test(h)) ||
        [...panel.querySelectorAll('label,strong,p,span,div')].some(el=>el.childElementCount===0 &&
            /^(accounts|crypto wallet|token wallet|transaction history|cronologia (delle )?transazioni|saldo totale|total balance)$/i.test(el.textContent.trim()) && visible(el));
    if (!history && !scoped) return fail("webUnknown");

    const protectedText = /@|(?:\b(?:password|passphrase|one.time|verification code|codice di verifica|secret key|API key|seed phrase|IBAN)\b)|\b0x[a-f0-9]{32,}\b/i;
    const money = /(?:[€$£]\s*[-+\d]|\b(?:[A-Z]{2,9})\s+[-+]?[\d][\d.,]*\b|[-+]?\d[\d.,\s]*\s*(?:[€$£]|\b[A-Z][A-Z0-9]{1,9}\b))/;
    const numeric = /[-+]?\d/;
    const financeHead = /\b(asset|coin|token|currency|balance|value|amount|quantity|price|transaction|type|date|total|valuta|saldo|valore|importo|quantità|prezzo|transazione|tipo|data|totale)\b/i;
    const trade = /\b(bought|sold|buy|sell|purchase|sale|swap|converted|conversion|cashback|rewards?|staking|transfer|received|sent|deposit|withdrawal|acquisto|vendita|comprato|acquistato|venduto|deposito|prelievo|scambio|conversione|ricompens[ae]|trasferimento|ricevuto|inviato)\b/i;
    const dated = /\b(?:19|20)\d{2}\b|\b(?:today|yesterday|oggi|ieri)\b/i;
    const dayLabel = /^(?:(?:mon|tue|wed|thu|fri|sat|sun)\w*,?\s+)?(?:[a-zà-ÿ]{3,12}\.?\s+\d{1,2},?\s+(?:19|20)\d\d|\d{1,2}\s+[a-zà-ÿ]{3,12}\.?,?\s+(?:19|20)\d\d|\d{4}[-/]\d\d?[-/]\d\d?|\d\d?[-/.]\d\d?[-/.]\d{4}|today|yesterday|oggi|ieri)$/i;
    const clockText=/^\d{1,2}:\d\d(?::\d\d)?(?:\s*[ap]m)?$/i;
    const dateBefore=new WeakMap();
    function groupDay(row) {
        for(let branch=row;branch && branch!==panel;branch=branch.parentElement){
            if(dateBefore.has(branch)){
                const day=dateBefore.get(branch);if(day)return day;continue;
            }
            let found="";
            for(let sibling=branch.previousElementSibling;sibling;sibling=sibling.previousElementSibling){
                if(!visible(sibling))continue;
                const day=text(sibling).trim();
                if(dayLabel.test(day)){found=day;break;}
                if(sibling.matches('section,aside,nav,table,[role=tabpanel]'))break;
                if(dateBefore.has(sibling)){found=dateBefore.get(sibling);break;}
            }
            dateBefore.set(branch,found);if(found)return found;
        }
        return "";
    }
    function rowStamp(el,parts){
        if(!history)return [];
        const extra=[];
        for(const node of [el,...el.querySelectorAll('time[datetime],[title],[aria-label]')]){
            if(!visible(node))continue;
            for(const attr of ['datetime','title','aria-label']){
                const value=(node.getAttribute(attr)?.trim() || "").replace(/^(?:date (?:and|&) time|data e ora|time|ora)\s*:\s*/i,"");
                if(/^\d{4}-\d\d-\d\d[T ]\d\d:\d\d(?::\d\d(?:\.\d+)?)?(?:Z|[+-]\d\d:\d\d)?$/.test(value))
                    return [value];
                const stamp=value.match(/^(.+?)(?:,?\s+(?:at\s+|alle\s+)?)(\d{1,2}:\d\d(?::\d\d)?(?:\s*[ap]m)?)$/i);
                if(stamp && dayLabel.test(stamp[1]))return [stamp[1]+" "+stamp[2]];
                if(clockText.test(value) || dayLabel.test(value))extra.push(value);
            }
        }
        if(![...parts,...extra].some(x=>dayLabel.test(x)||dated.test(x)&&/\d:\d/.test(x))){
            const day=groupDay(el);
            if(day)extra.unshift(day);
        }
        return [...new Set(extra)].filter(s=>!parts.includes(s));
    }
    function rowText(el) {
        let parts=text(el).split(/\s*\n\s*/).filter(Boolean);
        if(history && trade.test(text(el))){
            // Some portal cards put amount and fiat value in adjacent inline spans.
            const leaves=[...el.querySelectorAll('*')].filter(n=>n instanceof HTMLElement && !n.childElementCount && visible(n)).map(text).filter(Boolean);
            const compact=a=>a.join('').replace(/\s/g,'');
            const amountLine=/^[+−-]?(?:[€$£]\s*)?\d[\d.,\s]*\s+[A-Z][A-Z0-9]{0,11}$/;
            if(compact(leaves)===compact(parts) && leaves.filter(s=>amountLine.test(s)).length>parts.filter(s=>amountLine.test(s)).length)
                parts=leaves;
        }
        parts.unshift(...rowStamp(el,parts));
        const joined=parts.join(" · ");
        return joined;
    }
    const keep = s => s.length>0 && s.length<=320 && !protectedText.test(s);
    const maxRows = 350;
    let count = 0, skip = options.offset || 0, limited = false, matched=false, skipped=false;
    const tables = [];
    function add(columns, rows) {
        if (rows.length === 0) return;
        matched=true;
        if(skip){const n=Math.min(skip,rows.length);skip-=n;rows=rows.slice(n);}
        const room = maxRows-count;
        if (rows.length>room) limited = true;
        const kept = rows.slice(0,room);
        if (kept.length) { tables.push({columns, rows:kept}); count+=kept.length; }
    }

    // Selected text is an explicit fallback for virtualized or card-based layouts.
    const selection = window.getSelection();
    if (!options.auto && selection && !selection.isCollapsed && panel.contains(selection.anchorNode) && panel.contains(selection.focusNode)) {
        const selected = selection.toString().trim();
        if (selected.length>20000 || protectedText.test(selected) || !money.test(selected)) return fail("webSelection");
        const lines=selected.split(/\r?\n/).map(x=>x.trim()).filter(Boolean);
        if (!lines.every(keep)) return fail("webSelection");
        const selectedRows=[...panel.querySelectorAll("tr,[role=row],li,[role=listitem]")].filter(el=>visible(el) && selection.containsNode(el,true));
        const selectedTable=selectedRows[0]?.closest('table,[role=table],[role=grid]');
        if(selectedTable && selectedRows.every(el=>el.closest('table,[role=table],[role=grid]')===selectedTable)){
            const headers=[...selectedTable.querySelectorAll('thead th,[role=columnheader]')].filter(visible).map(text);
            const rows=selectedRows.map(el=>[...el.querySelectorAll('td,[role=cell],[role=gridcell]')].filter(visible).map(text));
            if(headers.length<=15) add(headers,rows.filter(r=>r.length>0 && r.length<=15 && r.some(s=>numeric.test(s)) && r.every(s=>!s||keep(s))));
        }
        if(!tables.length){
            if(selectedRows.length && selectedRows.every(el=>keep(text(el).replace(/\s+/g," "))))
                add([],selectedRows.map(el=>[rowText(el)]).filter(row=>keep(row[0])));
            else {
                // Keep one selected trade together when its amount and date occupy separate lines.
                const starts=lines.map((s,i)=>trade.test(s)?i:-1).filter(i=>i>=0);
                if(starts.length===1 && keep(lines.join(" · ")))add([],[[lines.join(" · ")]]);
                else add([],lines.map(x=>[x]));
            }
        }
        return {status:"webSelected",tables,limited,history,locale,skipped,portalCurrency:portalCurrency()};
    }

    for (const table of panel.querySelectorAll('table,[role=table],[role=grid]')) {
        if (!visible(table)) continue;
        const rows = [...table.querySelectorAll('tr,[role=row]')].filter(x=>visible(x) && x.closest('table,[role=table],[role=grid]')===table);
        let columns = [], values = [], day="", datedRows=false;
        for (const row of rows) {
            const cells = [...row.querySelectorAll('td,th,[role=cell],[role=gridcell],[role=columnheader],[role=rowheader]')].filter(visible);
            const strings=cells.map(cell=>{
                const value=text(cell);
                if(!history || !value || cell.matches('th,[role=columnheader]'))return value;
                const symbols=[...new Set([...cell.querySelectorAll('img[alt]')].filter(visible).map(img=>img.alt.trim()).filter(s=>/^[A-Z][A-Z0-9]{1,9}$/.test(s)))];
                return symbols.length===1 && /^[+−\-]?[\d.,\s]+$/.test(value) ? value+' '+symbols[0] : value;
            });
            if (!cells.length)continue;
            if (cells.length>15 || strings.some(s=>s && !keep(s))){
                if(history && !cells.every(c=>c.matches('th,[role=columnheader]')))skipped=true;
                continue;
            }
            if(history && strings.length===1 && dayLabel.test(strings[0])){day=strings[0];continue;}
            if (cells.every(c=>c.matches('th,[role=columnheader]'))) {columns=strings; continue;}
            if (numeric.test(strings.join(" ")) || (history && trade.test(strings.join(" ")))) {
                const stamp=rowStamp(row,strings);
                if(day && !strings.concat(stamp).some(x=>dated.test(x)))stamp.unshift(day);
                if(stamp.length && strings.length<15){
                    while(strings.length<columns.length)strings.push("");
                    strings.push(stamp.join(" · "));datedRows=true;
                }
                values.push(strings);
            }
        }
        if(datedRows && columns.length && columns.length<15)columns.push("Date and time");
        if (columns.some(x=>financeHead.test(x)) || values.some(row=>money.test(row.join(" ")))) add(columns,values);
    }
    if (!matched) {
        const entries=[...panel.querySelectorAll('li,[role=listitem],article,[role=row],button,div')].filter(el=>{
            if (el.closest('nav,header,footer,form,table,[role=table],[role=grid]') || !visible(el)) return false;
            const s=text(el);
            return keep(s) && money.test(s) && (trade.test(s) || s.includes("\n"));
        });
        // Prefer the smallest row with a label and quantity, avoiding whole-page summaries.
        const candidates=new Set(entries), parents=new Set();
        for(const el of entries)
            for(let parent=el.parentElement;parent && panel.contains(parent);parent=parent.parentElement)
                if(candidates.has(parent)) parents.add(parent);
        const identified=entries.filter(el=>el.matches('li,[role=listitem],article,[role=row]'));
        // Generic card layouts often use nested divs for the amounts and a sibling for the type.
        const labeled=entries.filter(el=>trade.test(text(el)) && !identified.some(row=>row.contains(el)||el.contains(row)));
        identified.push(...labeled.filter(el=>!labeled.some(child=>el!==child && el.contains(child))));
        const smallest=entries.filter(el=>!parents.has(el) && !identified.some(row=>row.contains(el)||el.contains(row)));
        add([],[...identified.filter(el=>!identified.some(row=>row!==el && el.contains(row))),...smallest].map(el=>[rowText(el)]).filter(row=>keep(row[0])));
    }
    if(tables.length) return {status:"webRows",tables,limited,history,locale,skipped,portalCurrency:portalCurrency()};
    return fail("webUnknown");
})()
