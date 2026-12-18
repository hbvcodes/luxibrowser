'use strict';

(() => {
  const root = document.createElement('dialog');
  root.id = 'tab-atlas';
  root.setAttribute('aria-labelledby', 'atlas-title');
  // All site and workspace text is added with textContent after this static template.
  root.innerHTML = '<div class="atlas-inner">' +
    '<div class="atlas-bar">' +
      '<div class="atlas-heading"><span id="atlas-mark"></span><h1 id="atlas-title">Tab Atlas</h1></div>' +
      '<label class="atlas-search"><input id="atlas-query" type="search" maxlength="512" placeholder="Find a tab, site or group" aria-label="Find a tab, site or group" autocomplete="off" autofocus spellcheck="false"><kbd>/</kbd></label>' +
      '<button type="button" id="atlas-sort" title="Toggle recently used order" aria-pressed="false">Recent</button>' +
      '<button type="button" id="atlas-done" aria-label="Close Tab Atlas" title="Close Tab Atlas (Esc)"></button>' +
    '</div>' +
    '<div class="atlas-tools"><div id="atlas-spaces" role="group" aria-label="Filter by workspace"></div>' +
      '<span id="atlas-count" role="status"></span></div>' +
    '<div id="atlas-results"><div id="atlas-cards" role="list" aria-label="Tabs"></div>' +
      '<div id="atlas-empty"><p>No matching tabs</p><button type="button">Show all tabs</button></div></div>' +
    '<div class="atlas-footer"><div id="atlas-tips"><span><kbd>↑</kbd><kbd>↓</kbd> Navigate</span><span><kbd>Space</kbd> Select</span><span><kbd>Enter</kbd> Open</span><span><kbd>Esc</kbd> Close</span></div>' +
      '<div id="atlas-selection"><button type="button" id="atlas-clear" title="Clear selection" aria-label="Clear selection"></button>' +
      '<span id="atlas-selected"></span><button type="button" id="atlas-move" aria-haspopup="dialog" aria-expanded="false">Move to workspace</button></div>' +
      '<span id="atlas-notice" role="status"></span></div>' +
    '<div id="atlas-sheet" role="dialog" aria-label="Move to workspace" hidden>' +
      '<div class="atlas-sheet-head"><h2>Move to workspace</h2><button id="atlas-cancel" aria-label="Cancel move" type="button"></button></div>' +
      '<div id="atlas-destinations"></div>' +
      '<form id="atlas-create"><input id="atlas-name" maxlength="80" aria-label="New workspace name" placeholder="New workspace name" autocomplete="off"><button type="submit">Create</button></form>' +
      '<div id="atlas-error" role="alert"></div></div></div>';
  document.body.append(root);

  const paths = {
    grid: 'M4 3h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z M14 3h6a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-6z M3 14h7v7H4a1 1 0 0 1-1-1z M14 14h7v6a1 1 0 0 1-1 1h-6z',
    search: 'M17 10.5a6.5 6.5 0 1 1-13 0 6.5 6.5 0 0 1 13 0z M15.5 15.5 21 21',
    close: 'M6 6l12 12M6 18 18 6',
    clock: 'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0zM12 7v5l3 2',
    check: 'M5 12l4 4L19 6',
    move: 'M3 15V6a2 2 0 0 1 2-2h5l3 3h6a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-6M3 17h7m-3-3 3 3-3 3',
    split: 'M5 4h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zM12 4v16',
    pin: 'M14 3l7 7-4 1-4 4-1 4-7-7 4-1 4-4zM8 16l-5 5',
    moon: 'M20.5 14A9 9 0 0 1 10 3.5 8.6 8.6 0 1 0 20.5 14z',
    mark: 'M7 4v13h11M19 6.5a1.6 1.6 0 1 1-3.2 0 1.6 1.6 0 1 1 3.2 0',
    download: 'M12 3v12m-5-5 5 5 5-5M4 16v4h16v-4'
  };
  function glyph(key) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    const path = document.createElementNS(svg.namespaceURI, 'path');
    path.setAttribute('d', paths[key]);
    svg.append(path);
    return svg;
  }
  function element(tag, style, text) {
    const el = document.createElement(tag);
    el.className = style;
    if (text != null) el.textContent = text;
    return el;
  }
  const find = selector => root.querySelector(selector);
  const query = find('#atlas-query');
  const cards = find('#atlas-cards');
  const results = find('#atlas-results');
  const spaces = find('#atlas-spaces');
  const move = find('#atlas-move');
  const sheet = find('#atlas-sheet');
  const name = find('#atlas-name');
  const sort = find('#atlas-sort');
  const notice = find('#atlas-notice');
  find('#atlas-mark').append(glyph('grid'));
  query.before(glyph('search'));
  sort.prepend(glyph('clock'));
  move.prepend(glyph('move'));
  for (const id of ['#atlas-cancel', '#atlas-done', '#atlas-clear']) find(id).append(glyph('close'));

  let generation = 0;
  let data = null;
  let filter = null;
  let recent = false;
  let dragging = null;
  let noticeTimer;
  const previews = new Map();
  const buttons = new Map();
  const selected = new Set();
  const request = (action, payload = {}) => send('atlas-' + action, { generation, ...payload });

  function dismiss(notify = true) {
    if (!root.open) return;
    if (notify) request('dismiss');
    root.close();
    endDrag();
    hideSheet(false);
    clearTimeout(noticeTimer);
    notice.textContent = '';
    cards.replaceChildren();
    spaces.replaceChildren();
    buttons.clear();
    previews.clear();
    selected.clear();
    query.value = '';
    data = filter = null;
    scheduleLayout();
  }

  function hideSheet(restore = true) {
    if (sheet.hidden) return;
    sheet.hidden = true;
    find('#atlas-error').textContent = '';
    find('#atlas-destinations').replaceChildren();
    name.value = '';
    move.setAttribute('aria-expanded', 'false');
    if (restore) move.focus();
  }

  function moveSelection(destination, ids = [...selected], create = false) {
    if (ids.length && root.open) request('move', { destination, ids, create });
  }

  function showSheet() {
    if (!selected.size || !data) return;
    const origins = new Set(data.tabs.filter(tab => selected.has(tab.id)).map(tab => tab.workspace));
    const destinations = find('#atlas-destinations');
    destinations.replaceChildren();
    for (const workspace of data.workspaces) {
      if (origins.size === 1 && origins.has(workspace)) continue;
      const item = button(workspace, () => moveSelection(workspace), 'atlas-destination');
      item.append(glyph('move'), element('span', '', workspace));
      destinations.append(item);
    }
    sheet.hidden = false;
    move.setAttribute('aria-expanded', 'true');
    (destinations.querySelector('button') || name).focus();
  }

  function updateSelection() {
    find('#atlas-selected').textContent = selected.size + ' selected';
    find('#atlas-selection').hidden = !selected.size;
    find('#atlas-tips').hidden = !!selected.size;
    if (!selected.size) hideSheet(false);
    root.classList.toggle('atlas-selecting', !!selected.size);
    for (const [id, card] of buttons) {
      card.classList.toggle('atlas-chosen', selected.has(id));
      card.querySelector('.atlas-check').setAttribute('aria-pressed', String(selected.has(id)));
    }
  }

  function toggle(tab) {
    if (selected.has(tab.id)) selected.delete(tab.id);
    else selected.add(tab.id);
    updateSelection();
  }

  function setPreview(id) {
    const preview = buttons.get(id)?.querySelector('.atlas-preview');
    if (!preview) return;
    preview.querySelector('img')?.remove();
    if (!previews.has(id)) return;
    const img = element('img', 'atlas-image');
    img.draggable = false;
    img.alt = '';
    img.src = previews.get(id);
    img.addEventListener('error', () => img.remove(), { once: true });
    preview.append(img);
  }

  function createCard(tab) {
    const card = element('article', 'atlas-card');
    card.setAttribute('role', 'listitem');
    card.dataset.id = tab.id;
    card.draggable = true;
    const open = button(tab.title, e => {
      if (e.ctrlKey || e.metaKey || e.shiftKey) toggle(tab);
      else request('open', { id: tab.id });
    }, 'atlas-open');
    open.title = tab.title + '\n' + tab.url;
    if (tab.id === data.current) open.setAttribute('aria-current', 'page');
    const preview = element('span', 'atlas-preview');
    const internal = tab.url.startsWith('luxi://');
    const host = tab.url.replace(/^(www\.|luxi:\/\/)/i, '').split('/')[0];
    const symbol = element('span', 'atlas-symbol');
    if (internal) symbol.append(glyph(tab.url.includes('downloads') ? 'download' : tab.url.includes('speed-dial') ? 'mark' : 'grid'));
    else symbol.textContent = Array.from(host.toUpperCase())[0] || '·';
    let seed = 0;
    for (const ch of host) seed = (seed * 31 + ch.codePointAt(0)) % 360;
    preview.style.setProperty('--atlas-turn', seed + 'deg');
    preview.append(symbol);
    const details = element('span', 'atlas-details');
    const title = element('span', 'atlas-name', tab.title);
    if (tab.pinned) title.prepend(glyph('pin'));
    else if (tab.sleeping) title.prepend(glyph('moon'));
    const url = element('span', 'atlas-url', tab.url);
    title.dir = url.dir = 'auto';
    details.append(title, url);
    open.append(preview, details);
    if (tab.id === data.current || tab.split) {
      const badge = element('span', 'atlas-current', tab.id === data.current ? 'Current' : 'Split');
      preview.append(badge);
    }

    const action = (label, icon, style, run) => {
      const control = button(label + ' ' + tab.title, run, 'atlas-action ' + style);
      control.title = label;
      control.append(glyph(icon));
      return control;
    };
    const check = action('Select', 'check', 'atlas-check', () => toggle(tab));
    const close = action('Close', 'close', 'atlas-close-tab', () => request('close-tab', { id: tab.id }));
    const tools = element('div', 'atlas-actions');
    if (tab.canCompare) tools.append(action('Open in Split View', 'split', 'atlas-compare', () => request('compare', { id: tab.id })));
    tools.append(action('Move to workspace', 'move', 'atlas-move-one', () => {
      if (!selected.has(tab.id)) {
        selected.clear();
        toggle(tab);
      }
      showSheet();
    }));
    card.append(open, check, close, tools);
    card.addEventListener('auxclick', e => {
      if (e.button === 1 && open.contains(e.target)) { e.preventDefault(); request('close-tab', { id: tab.id }); }
    });
    card.addEventListener('dragstart', e => {
      dragging = selected.has(tab.id) ? [...selected] : [tab.id];
      e.dataTransfer.effectAllowed = 'move';
      e.dataTransfer.setData('text/plain', 'Luxi tabs');
      root.classList.add('atlas-dragging');
    });
    card.addEventListener('dragend', endDrag);
    buttons.set(tab.id, card);
    setPreview(tab.id);
    return card;
  }

  function endDrag() {
    dragging = null;
    root.classList.remove('atlas-dragging');
    for (const target of spaces.children) target.classList.remove('atlas-target');
  }

  function showWorkspace(workspace) {
    filter = workspace;
    results.scrollTop = 0;
    render();
    const current = spaces.querySelector('[aria-pressed=true]');
    current?.focus({ preventScroll: true });
    current?.scrollIntoView({ inline: 'nearest', block: 'nearest' });
  }

  function workspaceChip(workspace, count) {
    const chip = button(workspace ?? 'All tabs', () => showWorkspace(workspace), 'atlas-workspace');
    chip.setAttribute('aria-pressed', String(workspace === filter));
    chip.append(element('span', '', workspace ?? 'All tabs'), element('small', '', count));
    if (workspace === null) return chip;
    chip.title = workspace;
    chip.addEventListener('dragover', e => {
      if (!dragging) return;
      e.preventDefault();
      chip.classList.add('atlas-target');
    });
    chip.addEventListener('dragleave', e => { if (!chip.contains(e.relatedTarget)) chip.classList.remove('atlas-target'); });
    chip.addEventListener('drop', e => {
      if (!dragging) return;
      e.preventDefault();
      moveSelection(workspace, dragging);
      endDrag();
    });
    return chip;
  }

  function render() {
    if (!data) return;
    const focusedCard = document.activeElement?.closest('.atlas-card')?.dataset.id;
    const previousIndex = focusedCard ? [...buttons.keys()].indexOf(focusedCard) : -1;
    const restoreScroll = results.scrollTop;
    const workspaceScroll = spaces.scrollLeft;
    const rows = [...data.tabs];
    const counts = new Map();
    for (const tab of rows) counts.set(tab.workspace, (counts.get(tab.workspace) || 0) + 1);
    spaces.replaceChildren(workspaceChip(null, rows.length), ...data.workspaces.map(space => workspaceChip(space, counts.get(space) || 0)));
    spaces.scrollLeft = workspaceScroll;
    const words = query.value.trim().toLowerCase().split(/\s+/);
    const matches = rows.filter(tab => {
      if (filter !== null && tab.workspace !== filter) return false;
      const text = [tab.title, tab.url, tab.group, tab.workspace].join(' ').toLowerCase();
      return words.every(word => text.includes(word));
    });
    if (recent) matches.sort((a, b) => b.recent - a.recent);
    buttons.clear();
    const fragment = document.createDocumentFragment();
    for (const tab of matches) fragment.append(createCard(tab));
    cards.replaceChildren(fragment);
    find('#atlas-empty').hidden = matches.length > 0;
    find('#atlas-count').textContent = (data.privateWindow ? 'Private · ' : '') + matches.length + (matches.length === 1 ? ' tab' : ' tabs');
    updateSelection();
    results.scrollTop = restoreScroll;
    if (focusedCard) {
      const card = buttons.get(focusedCard) || cards.children[Math.min(previousIndex, cards.childElementCount - 1)];
      (card?.querySelector('.atlas-open') || query).focus({ preventScroll: true });
    }
  }

  query.addEventListener('input', () => { results.scrollTop = 0; render(); });
  sort.addEventListener('click', () => {
    recent = !recent;
    sort.setAttribute('aria-pressed', String(recent));
    results.scrollTop = 0;
    render();
  });
  find('#atlas-empty button').addEventListener('click', () => { query.value = ''; showWorkspace(null); query.focus(); });
  find('#atlas-done').addEventListener('click', () => dismiss());
  find('#atlas-clear').addEventListener('click', () => { selected.clear(); updateSelection(); query.focus(); });
  move.addEventListener('click', () => sheet.hidden ? showSheet() : hideSheet());
  find('#atlas-cancel').addEventListener('click', () => hideSheet());
  find('#atlas-create').addEventListener('submit', event => {
    event.preventDefault();
    if (name.value.trim()) moveSelection(name.value.trim(), [...selected], true);
    else name.focus();
  });
  root.addEventListener('pointerdown', event => {
    if (!sheet.hidden && !sheet.contains(event.target) && !move.contains(event.target)) hideSheet(false);
  });
  root.addEventListener('cancel', e => { e.preventDefault(); dismiss(); });
  root.addEventListener('keydown', e => {
    if (e.isComposing) return;
    if (e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      if (!sheet.hidden) hideSheet();
      else dismiss();
      return;
    }
    if (!sheet.hidden) {
      if (e.key === 'Tab') {
        const controls = [...sheet.querySelectorAll('button,input')];
        const next = controls.indexOf(e.target) + (e.shiftKey ? -1 : 1);
        controls[(next + controls.length) % controls.length].focus();
        e.preventDefault();
      }
      return;
    }
    if (e.ctrlKey || e.altKey || e.metaKey) return;
    if (e.key === '/' && e.target !== query) { e.preventDefault(); query.focus(); query.select(); return; }
    if (!buttons.size) return;
    if (e.target === query) {
      if (e.key === 'Enter') cards.querySelector('.atlas-open').click();
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault();
        (e.key === 'ArrowDown' ? cards.firstElementChild : cards.lastElementChild).querySelector('.atlas-open').focus();
      }
      return;
    }
    const card = e.target.closest('.atlas-card');
    if (!card) return;
    if (e.key === ' ' && e.target.classList.contains('atlas-open')) {
      e.preventDefault();
      card.querySelector('.atlas-check').click();
      return;
    }
    if (!['ArrowLeft', 'ArrowRight', 'ArrowDown', 'ArrowUp', 'Home', 'End'].includes(e.key)) return;
    e.preventDefault();
    const index = [...cards.children].indexOf(card);
    const cols = getComputedStyle(cards).gridTemplateColumns.split(' ').length;
    const destinations = {
      ArrowLeft: index - 1, ArrowRight: index + 1, ArrowUp: index - cols,
      ArrowDown: index + cols, Home: 0, End: buttons.size - 1
    };
    const next = destinations[e.key];
    if (next < 0) query.focus();
    else cards.children[Math.min(next, buttons.size - 1)].querySelector('.atlas-open').focus();
  });

  host.addEventListener('message', event => {
    const message = event.data;
    if (message.type === 'atlas-show') {
      if (root.open) dismiss(false);
      generation = message.generation;
      closeMenus();
      root.showModal();
      query.focus();
      scheduleLayout();
      return;
    }
    if (!root.open || message.generation !== generation) return;
    if (message.type === 'atlas-hide') dismiss(false);
    if (message.type === 'atlas-data') {
      data = message;
      const ids = new Set(data.tabs.map(tab => tab.id));
      for (const id of selected) if (!ids.has(id)) selected.delete(id);
      for (const id of previews.keys()) if (!ids.has(id)) previews.delete(id);
      if (!data.workspaces.includes(filter)) filter = null;
      render();
    }
    if (message.type === 'atlas-preview' && !data?.privateWindow) {
      if (message.image) previews.set(message.id, message.image);
      else previews.delete(message.id);
      setPreview(message.id);
    }
    if (message.type === 'atlas-invalid') {
      find('#atlas-error').textContent = 'Choose a different workspace name.';
      name.focus();
      name.select();
    }
    if (message.type === 'atlas-moved') {
      hideSheet(false);
      selected.clear();
      updateSelection();
      query.focus();
      notice.textContent = 'Moved ' + message.count + (message.count === 1 ? ' tab to ' : ' tabs to ') + message.destination;
      clearTimeout(noticeTimer);
      noticeTimer = setTimeout(() => { notice.textContent = ''; }, 2800);
    }
  });
  globalThis.luxiAtlas = { isOpen: () => root.open, close: () => dismiss() };
})();
