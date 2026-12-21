'use strict';
(() => {
  const key = 'library-plus';
  const element = (tag, label = '', cls = '') => {
    const node = document.createElement(tag);
    node.className = cls;
    node.textContent = label;
    return node;
  };
  const control = (label, run, cls = '') => {
    const node = element('button', label, cls);
    node.type = 'button';
    node.onclick = run;
    return node;
  };
  let accept;
  host.addEventListener('message', ({data}) => {
    if (data.type === 'library-plus-data') accept?.(data);
  });

  luxiTools.register(key, 'Organize saved pages', (body, model, payload) => {
    if (model.privateWindow || !payload) return;
    body.innerHTML = `
      <section id="lp" aria-label="Saved page organizer">
        <div id="lp-tabs"></div>
        <input id="lp-search" type="search" placeholder="Search titles, addresses or tags" aria-label="Search saved pages">
        <div id="lp-filters"></div>
        <div id="lp-head"><button id="lp-select"></button><button id="lp-sort"></button></div>
        <div id="lp-edit" hidden>
          <form id="lp-editor" novalidate>
            <input id="lp-tag" aria-label="Tag name" maxlength="32" placeholder="Tag name" autocomplete="off">
            <button type="submit" id="lp-add">Apply</button>
          </form>
          <div id="lp-tools"></div>
        </div>
        <p id="lp-note" role="status"></p>
        <div id="lp-results"></div>
      </section>`;
    const el = id => byId('lp-' + id);
    const input = el('search'), tag = el('tag'), results = el('results');
    const selected = new Set();
    let items, filter = payload.reading ? 'reading' : 'bookmark', label = null;
    let visibleItems = [], limit = 50, alphabetical = false;
    const order = new Intl.Collator(undefined, { numeric:true, sensitivity:'base' });
    const note = msg => { el('note').textContent = msg; };
    const dispatch = (action, urls = [...selected]) => send(key, {action, urls, tag: tag.value.trim(), reading:filter !== 'bookmark'});
    const tabs = [['bookmark','Bookmarks'],['reading','Reading'],['unread','Unread']];
    const inTab = item => filter === 'unread' ? item.reading && !item.read : item[filter];
    for (const [id, title] of tabs) {
      const b = control(title, () => { filter = id; label = null; reset(); });
      b.dataset.list = id;
      el('tabs').append(b);
    }
    function tools() {
      el('select').textContent = selected.size ? 'Clear selection · ' + selected.size : 'Select all · ' + visibleItems.length;
      el('select').disabled = !visibleItems.length;
      el('sort').textContent = alphabetical ? 'A–Z ✓' : 'A–Z';
      el('sort').setAttribute('aria-pressed', String(alphabetical));
      el('edit').hidden = !selected.size;
      el('tools').replaceChildren();
      const action = (name, fn) => el('tools').append(control(name,fn));
      if (filter !== 'bookmark') {
        action('Mark read', () => dispatch('read'));
        if (filter !== 'unread') action('Mark unread', () => dispatch('unread'));
        action('Bookmark', () => dispatch('bookmark'));
      } else action('Save to reading list', () => dispatch('reading'));
      if (label) action('Remove #'+label, () => {tag.value = label; dispatch('untag');});
      if (selected.size === 1) action('Split View', () => dispatch('split'));
      scheduleLayout();
    }
    function draw() {
      tools();
      results.replaceChildren();
      for (const item of visibleItems.slice(0,limit)) {
        const row = element('div','','lp-row');
        const check = control('', () => {
          if (selected.has(item.url)) selected.delete(item.url); else selected.add(item.url);
          sync(); tools(); note('');
        },'lp-check');
        const sync = () => {
          const checked = selected.has(item.url);
          check.setAttribute('aria-pressed',String(checked));
          check.textContent = checked ? '✓' : '';
          row.classList.toggle('lp-selected',checked);
        };
        check.setAttribute('aria-label','Select '+item.title);
        sync();
        const open = control('', () => dispatch('open',[item.url]), 'lp-open');
        open.title = item.url;
        open.append(element('strong',item.title || item.url),element('small',item.url));
        const badges = [...item.tags].map(t => '#'+t);
        if (filter !== 'bookmark') badges.unshift(item.read?'Read':'Unread');
        if (badges.length) open.append(element('span',badges.join('   ')));
        row.append(check,open);
        results.append(row);
      }
      if (!visibleItems.length) results.append(element('p',items.some(inTab)?'No matches. Try a different search or tag.':'Nothing saved here yet.'));
      if (visibleItems.length > limit) results.append(control('Show more',()=>{limit+=50; draw();}));
    }
    function search() {
      const words = input.value.toLocaleLowerCase().trim().split(/\s+/);
      visibleItems = items.filter(item => inTab(item) &&
        (label === null || (label ? item.tags.includes(label) : !item.tags.length)) &&
        words.every(w => item.index.includes(w)));
      if (alphabetical) visibleItems.sort((a,b)=>order.compare(a.title,b.title));
      limit = 50;
      selected.clear();
      note('');
      draw();
    }
    function reset(){
      for (const b of el('tabs').children) b.setAttribute('aria-pressed',String(b.dataset.list===filter));
      const tags = new Set(items.filter(inTab).flatMap(b=>b.tags));
      if (label && !tags.has(label)) label=null;
      const filters = el('filters');
      filters.replaceChildren();
      for(const name of [null,'',...[...tags].sort(order.compare)]) {
        const b = control(name===null?'All':name?'#'+name:'Untagged',()=>{
          label=name;
          for(const item of filters.children)item.setAttribute('aria-pressed',String(item===b));
          search();
        });
        b.setAttribute('aria-pressed',String(name===label));
        filters.append(b);
      }
      search();
    }
    el('select').onclick = () => {
      if (selected.size) selected.clear();
      else for (const item of visibleItems) selected.add(item.url);
      draw(); note('');
    };
    el('sort').onclick = () => {
      alphabetical=!alphabetical;
      const previous=[...selected];
      search();
      previous.forEach(url=>selected.add(url)); draw();
    };
    el('editor').onsubmit = event => {
      event.preventDefault();
      if (!tag.value.trim()){note('Enter a tag name.');tag.focus();return;}
      dispatch('tag');
    };
    input.oninput = search;
    accept = data => {
      items = data.items.map(item => ({...item,index:[item.title,item.url,...item.tags.map(t=>'#'+t)].join(' ').toLocaleLowerCase()}));
      reset();
      tag.value='';
      note(data.notice || 'Tags are saved on this device.');
    };
    accept(payload);
    input.focus();
    return {dispose(){accept=null;}};
  });
})();
