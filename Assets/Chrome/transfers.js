'use strict';
(() => {
  const get = id => document.getElementById(id);
  const list = get('downloads-list'), clear = get('downloads-clear'), empty = get('downloads-empty');
  const make = (tag, cls, label = '') => {
    const node = document.createElement(tag);
    node.className = cls;
    node.textContent = label;
    return node;
  };
  const tools = make('div', 'transfer-tools');
  const field = make('input','transfer-search');
  field.type = 'search';
  field.placeholder = 'Search downloads';
  field.setAttribute('aria-label',field.placeholder);
  const summary = make('p','transfer-summary');
  const filters = make('div','transfer-filters');
  tools.append(field, filters, summary);
  empty.before(tools);
  const missing = new Set();
  let items = [], filter = 'All', limit = 60, last = '';
  const category = item => item.running ? 'Active' : item.complete ? 'Completed' : 'Interrupted';
  const size = bytes => {
    if (!bytes) return '0 B';
    const i = Math.min(4,Math.max(0,Math.floor(Math.log2(bytes)/10)));
    return (bytes/1024**i).toLocaleString(undefined,{maximumFractionDigits:1}) + ' ' + ['B','KB','MB','GB','TB'][i];
  };
  function control(label, action) {
    const node = make('button','store-button',label);
    node.type = 'button';
    node.onclick = action;
    return node;
  }
  for (const key of ['All','Active','Completed','Interrupted']) {
    const node = control(key,()=>{ filter = key; limit = 60; draw(); });
    filters.append(node);
  }
  field.oninput = () => { limit = 60; draw(); };
  function draw() {
    const query = field.value.trim().toLocaleLowerCase();
    const matches = items.filter(item => (filter === 'All' || category(item) === filter)
      && item.file.toLocaleLowerCase().includes(query));
    for (const node of filters.children) node.setAttribute('aria-pressed',String(node.textContent === filter));
    summary.textContent = matches.length.toLocaleString() + (matches.length === 1 ? ' file' : ' files') +
      '  ·  ' + size(matches.reduce((n,i)=>n+Math.max(0,i.bytes),0)) + ' received';
    empty.classList.toggle('hidden',!!matches.length);
    empty.textContent = items.length ? 'No downloads match this view.' : 'No downloads yet.';
    clear.disabled = !items.some(item=>!item.running);
    const focusId = list.contains(document.activeElement) ? document.activeElement.id : '';
    const fragment = document.createDocumentFragment();
    for (const item of matches.slice(0,limit)) {
      const row = make('li','transfer-card');
      const ext = item.file.match(/\.([a-z0-9]{1,5})$/i)?.[1]?.toUpperCase() || 'FILE';
      const details = make('div','transfer-details');
      const status = missing.has(item.id) ? 'File moved or removed' : item.paused ? 'Paused' : item.running ? 'Downloading' : category(item);
      const ratio = item.total ? Math.min(100,Math.max(0,item.bytes/item.total*100)) : null;
      const progress = item.running && ratio !== null ? ' of '+size(item.total)+'  ·  '+Math.floor(ratio)+'%' : '';
      details.append(make('strong','',item.file),make('small','',status+'  ·  '+size(item.bytes)+progress+'  ·  '+item.date));
      if (item.running) {
        const bar = make('progress','');
        bar.max=100;
        bar.setAttribute('aria-label',item.file);
        if (ratio !== null) bar.value=ratio;
        details.append(bar);
      }
      const buttons = make('div','transfer-actions');
      const action = (label, key) => {
        const node = control(label,()=>key==='cancel' ? send('downloads-cancel',item.id) : send('downloads-action',{action:key,id:item.id}));
        node.id='transfer-'+item.id+'-'+(key==='pause'?'resume':key);
        node.setAttribute('aria-label',label+' · '+item.file);
        buttons.append(node);
      };
      if (item.running) {
        if (item.paused) action('Resume','resume');
        else action('Pause','pause');
        action('Cancel','cancel');
      } else {
        if (item.complete && item.reveal && !missing.has(item.id)) action('Show in folder','reveal');
        action('Remove from list','remove');
      }
      row.append(make('span','transfer-type',ext),details,buttons);
      fragment.append(row);
    }
    if (matches.length>limit) fragment.append(control('Show more',()=>{limit+=60;draw();}));
    list.replaceChildren(fragment);
    if (focusId) get(focusId)?.focus({preventScroll:true});
  }
  (window.luxiHost || window.chrome.webview).addEventListener('message',({data})=>{
    if (data.type==='transfer-missing') { missing.add(data.id); draw(); }
  });
  window.luxiTransfers = { render(next) {
    const snapshot=JSON.stringify(next);
    if(last===snapshot)return;
    items=next;
    last=snapshot;
    draw();
  }};
})();
