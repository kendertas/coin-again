function portalCurrency() {
    const found=new Set();
    const label=/\b(?:display currency|preferred currency|currency display|valuta (?:di visualizzazione|preferita))\b/i;
    for(const node of document.querySelectorAll('select,[role=combobox],button,[aria-label],[data-testid*="currency" i]')){
        if(!visible(node))continue;
        const caption=[node.getAttribute('aria-label'),node.getAttribute('title'),node.getAttribute('data-testid')?.replace(/[-_]/g,' '),
            ...(node.labels?[...node.labels].map(l=>l.innerText):[])].filter(Boolean).join(' ');
        const content=node.tagName==='SELECT'?(node.selectedOptions[0]?.innerText||''):node.innerText?.trim()||'';
        if(content.length>80 || !label.test(caption+' '+content))continue;
        for(const code of ((caption+' '+content).match(/\b(?:EUR|USD|GBP|CAD|AUD|NZD|HKD|SGD|CHF|JPY)\b/g)||[]))found.add(code);
    }
    return found.size===1?[...found][0]:null;
}
