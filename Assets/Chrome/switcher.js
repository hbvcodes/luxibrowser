'use strict';
(() => {
  const popup = document.createElement('dialog');
  popup.id = 'tab-switcher';
  popup.setAttribute('aria-label', 'Switch tabs');
  popup.innerHTML = `
    <header><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="10" r="7"/><path d="m15 15 6 6"/></svg>
      <input id="switcher-query" aria-label="Search tabs" role="combobox" aria-expanded="true" aria-controls="switcher-results" aria-autocomplete="list" autocomplete="off" spellcheck="false" placeholder="Search tabs across workspaces">
      <button aria-label="Dismiss tab switcher">Esc</button>
    </header>
    <div id="switcher-count" role="status"></div>
    <div id="switcher-results" role="listbox" aria-label="Open tabs"></div>
    <footer><span>↑ ↓ Move</span><span>Enter Switch</span><span>Shift + Del Close tab</span></footer>`;
  document.body.append(popup);
  const input = byId('switcher-query'), list = byId('switcher-results');
  let items = [], matches = [], position = 0;

  function select(index) {
    if (!matches.length) { input.removeAttribute('aria-activedescendant'); return; }
    const previous = list.children[position];
    previous?.setAttribute('aria-selected', 'false');
    position = (index + matches.length) % matches.length;
    const row = list.children[position];
    row.setAttribute('aria-selected', 'true');
    input.setAttribute('aria-activedescendant', row.id);
    row.scrollIntoView({block:'nearest'});
  }

  function render(reset) {
    const selected = reset ? null : matches[position]?.id;
    const terms = input.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
    matches = items.filter(item => {
      const haystack = [item.title,item.address,item.workspace,item.group].join(' ').toLowerCase();
      return terms.every(word=>haystack.includes(word));
    });
    const count = matches.length;
    byId('switcher-count').textContent = count ? (terms.length ? 'Matches' : 'Recently used') + ' · ' + count : 'No matching tabs';
    const rows = matches.map(item => {
      const row = document.createElement('div');
      row.id = 'switcher-' + item.id;
      row.setAttribute('role','option');
      row.setAttribute('aria-selected','false');
      row.innerHTML = '<span class="sw-mark"></span><div><strong></strong><small></small></div><span class="sw-label"></span>';
      row.querySelector('.sw-mark').textContent = Array.from(item.title)[0]?.toUpperCase() || 'L';
      row.querySelector('strong').textContent = item.title;
      row.querySelector('small').textContent = [item.workspace, item.group, item.address].filter(Boolean).join('  ·  ');
      row.querySelector('.sw-label').textContent = item.pinned ? 'Pinned' : item.downloading ? 'Downloading' : item.current ? 'Current' : '';
      row.onclick = () => send('switcher-select',item.id);
      if (!item.pinned && !item.downloading) {
        const close = document.createElement('button');
        close.textContent = '×';
        close.type = 'button';
        close.tabIndex = -1;
        close.title = 'Close tab';
        close.setAttribute('aria-label','Close '+item.title);
        close.onmousedown = e => e.preventDefault();
        close.onclick = e => { e.stopPropagation(); send('switcher-close',item.id); input.focus(); };
        row.append(close);
      }
      return row;
    });
    list.replaceChildren(...rows);
    const previous = matches.findIndex(item=>item.id===selected);
    select(reset ? 0 : previous>=0 ? previous : Math.min(position,count-1));
  }
  function dismiss(notify) {
    if (!popup.open) return;
    popup.close();
    list.replaceChildren();
    input.value = '';
    items = matches = [];
    position = 0;
    if (notify) send('switcher-dismiss');
    scheduleLayout();
  }
  input.oninput = () => render(true);
  input.onkeydown = e => {
    if (e.isComposing) return;
    const item = matches[position];
    if (e.key==='ArrowDown') select(position+1);
    else if (e.key==='ArrowUp') select(position-1);
    else if (e.key==='Enter' && item) send('switcher-select',item.id);
    else if (e.key==='Delete' && e.shiftKey && item) {
      if (!item.pinned && !item.downloading && !e.repeat) send('switcher-close',item.id);
    } else return;
    e.preventDefault();
  };
  popup.oncancel = e => { e.preventDefault(); dismiss(true); };
  popup.querySelector('header button').onclick = () => dismiss(true);
  popup.onclick = e => {
    if (e.target!==popup) return;
    const b = popup.getBoundingClientRect();
    if (e.clientX<b.left || e.clientX>b.right || e.clientY<b.top || e.clientY>b.bottom) dismiss(true);
  };
  host.addEventListener('message',({data})=>{
    if (data.type==='switcher-show') {
      closeMenus();
      hidePanel();
      popup.showModal();
      input.focus();
      scheduleLayout();
    } else if (popup.open && data.type==='switcher-data') {
      items = data.items;
      render(false);
      if (document.activeElement!==input && !popup.contains(document.activeElement)) input.focus();
    } else if (data.type==='switcher-hide' || data.type==='prompt') dismiss(data.type==='prompt');
  });
  globalThis.luxiSwitcher = { isOpen:()=>popup.open };
})();
