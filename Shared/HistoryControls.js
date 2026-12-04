(command => {
    const visible = e => e && e.getClientRects().length && e.checkVisibility({opacityProperty:true,visibilityProperty:true}) && !e.closest('[hidden],[aria-hidden=true]');
    const clean = s => (s || '').replace(/\s+/g,' ').trim().toLowerCase();
    const label = e => clean(e.getAttribute('aria-label')) || clean(e.innerText) || clean(e.getAttribute('title')) || clean(e.closest('li[title]')?.title);
    const controls = 'a[href],button,[role=button],[role=link],[role=tab],input[type=button]';
    const result = (state,action='',marker='') => ({state,action,marker});
    if (location.origin !== 'https://web.crypto.com' || window !== top ||
        /(?:^|\/)(?:log-?in|sign-?in|sign-?up|auth|verify|verification|settings|profile|security|api-keys?|checkout|withdraw|transfer|payment)(?:\/|$)/i.test(location.pathname) ||
        [...document.querySelectorAll('input[type=password],input[autocomplete=one-time-code],input[autocomplete=current-password],input[type=email]')].some(visible)) return result('wait');
    const main = [...document.querySelectorAll('dialog,[role=dialog]')].filter(visible).at(-1) ||
        [...document.querySelectorAll('main,[role=main]')].find(visible) || document.body;
    if (!main) return result('wait');
    const historyLabel = /^(?:transaction history|transactions|cronologia (?:delle )?(?:operazioni|transazioni)|storico (?:delle )?(?:operazioni|transazioni)|transazioni)$/;
    const history = /(?:^|\/)(?:transaction[-_]?history|transactions|transazioni)(?:\/|$)/i.test(location.pathname) ||
        [...main.querySelectorAll('h1,h2,h3,[role=heading],[role=tab][aria-selected=true]')].some(e=>visible(e)&&historyLabel.test(label(e))) ||
        [...main.querySelectorAll('div,span,p,strong')].some(e=>!e.childElementCount && !e.closest(controls+',nav') && visible(e) && historyLabel.test(label(e)));
    const safe = e => {
        if (!e || !visible(e) || e.closest('form,[inert]') || e.matches(':disabled,[disabled],[aria-disabled=true]') || e.closest('[aria-disabled=true]')) return false;
        const href=e.closest('a')?.getAttribute('href');
        if (href) {
            let url; try {url=new URL(href,location.href);} catch {return false;}
            if(url.origin!==location.origin || url.username || url.password || /(?:^|\/)(?:buy|sell|trade|swap|orders?|withdraw|transfer|payment|confirm|checkout)(?:\/|$)/i.test(url.pathname))return false;
        }
        return true;
    };
    const act = (state,action,element,marker='') => {
        if(command===action && safe(element)) element.click();
        return result(state,action,marker);
    };
    if(command==='walletAccounts' || command==='balanceAccounts'){
        const links=[...document.querySelectorAll(controls)].filter(safe);
        const wallet=links.find(e=>/^(crypto wallet|token wallet|portafoglio crypto)$/i.test(label(e)));
        const account=links.find(e=>/^(accounts|conti)$/.test(label(e)));
        const target=command==='walletAccounts'?(wallet||account):account;
        if(target)return act('outside',command,target);
        return result('outside');
    }
    if (!history) {
        const links=[...document.querySelectorAll(controls)].filter(safe);
        const hist=links.find(e=>historyLabel.test(label(e)));
        if(hist)return act('outside','openHistory',hist);
        const accounts=links.find(e=>/^(accounts|conti)$/.test(label(e)));
        if(accounts)return act('outside','openAccounts',accounts);
        return result('outside');
    }
    const headings=[...main.querySelectorAll('h1,h2,h3,[role=heading]')].filter(e=>visible(e)&&historyLabel.test(label(e)));
    // A history section on a dashboard can have its own pager and neighbouring wallet widgets.
    /* HISTORY_SCOPE */
    const scope=historyScope(main,headings[0]);
    const items=[...scope.querySelectorAll(controls)].filter(e=>visible(e)&&!e.closest('tr,li[role=listitem],form,header'));
    const pagers=[...scope.querySelectorAll('nav,[role=navigation],[class*="pagin" i],[aria-label*="pagin" i]')].filter(e=>visible(e)&&
        (/pagin|pages/i.test(e.className+' '+e.getAttribute('aria-label')) || e.querySelector('[aria-current=page]')));
    const pager=pagers.find(e=>items.some(i=>e.contains(i)));
    const current=(pager || scope).querySelector('[aria-current=page],[data-state=active][aria-label*="page" i]');
    const marker=current ? label(current) : '';
    const pageNo=e=>{const m=label(e).match(/^(?:(?:go to |vai (?:alla |a )?)?(?:page|pagina)\s*)?(\d+)$/); return m?Number(m[1]):0;};
    const pgItems=pager?items.filter(e=>pager.contains(e)):items;
    if(command==='first'){
        const previous=pgItems.find(e=>/^(?:go to )?(?:previous(?: page)?|prev|pagina precedente|precedente|‹)$/.test(label(e)) && safe(e));
        if((current && pageNo(current)>1) || previous){
            const first=pgItems.find(e=>safe(e) && (pageNo(e)===1 || /^(first page|prima pagina)$/.test(label(e))));
            if(first || previous)return act('history','first',first || previous,marker);
            return result('notFirst');
        }
    }
    const next=pgItems.find(e=>e.rel==='next' || /^(?:(?:go to |vai alla )?(?:next(?: page)?|pagina (?:successiva|seguente))|successiva|avanti|›|»|→)$/.test(label(e)));
    const more=items.find(e=>/^(?:load more|show more|view more|carica (?:altre|altri|di più)|mostra (?:altre|altri|di più))(?: transactions| transazioni| operazioni)?$/.test(label(e)));
    const numbered=current && pgItems.find(e=>pageNo(e)===pageNo(current)+1);
    const forward=[next,numbered,more].find(safe);
    const busy=[...scope.querySelectorAll('[aria-busy=true],[role=progressbar]')].some(visible);
    if(busy)return result('busy');
    // Scroll a history list a viewport at a time so virtual rows can be saved before disappearing.
    const row=scope.querySelector('tbody tr,[role=row],li,[role=listitem],article');
    let scroller=row?.parentElement;
    while(scroller && scroller!==document.body && !(scroller.scrollHeight>scroller.clientHeight+3 &&
        /auto|scroll/.test(getComputedStyle(scroller).overflowY))) scroller=scroller.parentElement;
    if(!scroller || scroller===document.body)scroller=(!forward && !next && !more)?document.scrollingElement:null;
    if(scroller && scroller.clientHeight && scroller.scrollTop+scroller.clientHeight<scroller.scrollHeight-3){
        if(command==='scroll')scroller.scrollTop+=Math.max(1,Math.floor(scroller.clientHeight*.8));
        return result('history','scroll',marker);
    }
    if(forward)return act('history',forward===more?'more':'next',forward,marker);
    if(next||more)return result('history',(next?.matches(':disabled,[disabled],[aria-disabled=true]') || more?.matches(':disabled,[disabled],[aria-disabled=true]'))?'end':'unknownPager',marker);
    const empty=[...scope.querySelectorAll('h2,h3,p,div,span,td')].some(e=>!e.childElementCount && visible(e) &&
        /^(?:no transactions(?: yet| found)?|no transaction history|nessuna (?:transazione|operazione)(?: trovata| disponibile)?)[.!]?$/.test(label(e)));
    return result(empty?'empty':'history',pager&&!current?'unknownPager':'visible',marker);
})(__COMMAND__)
