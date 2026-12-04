// The heading and filters sometimes occupy a separate section above the list.
function historyScope(main, heading) {
    const section = heading?.closest('section,[role=tabpanel]');
    if (!section) return main;
    if (section.querySelector('tbody td,[role=cell],[role=gridcell]')) return section;
    const amount = /[+−-]?\d[\d.,]*\s+[A-Z][A-Z0-9]{0,11}\b/;
    return amount.test(section.innerText || '') ? section : main;
}
