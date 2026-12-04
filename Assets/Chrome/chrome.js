'use strict';

const byId = id => document.getElementById(id);
const show = (element, visible) => element.classList.toggle('hidden', !visible);
const visible = element => !element.classList.contains('hidden');
const host = window.chrome.webview;
const send = (action, value = null) => host.postMessage({ action, value });
const address = byId('address-input');
const search = byId('dial-input');
const palette = byId('command-palette');
const panel = byId('feature-panel');
const paletteInput = byId('palette-input');
const entryModal = byId('entry-modal');
const entryInput = byId('entry-input');
const reader = byId('reader-view');
const suggestions = byId('address-suggestions');
const dropdowns = ['workspace-menu', 'browser-menu', 'tab-context-menu', 'address-suggestions'];
let state = null;
let renderedDownloads = '';
let actions = null;
let menuGeneration = 0;
let activeMenu = null;
let dragTab = null;
let suggestionsTicket = 0;
let suggestionIndex = -1;
let layoutFrame = 0;
let lastLayout = '';
let renderedTabs = '';
let renderedWorkspaces = '';
let renderedDial = '';
let promptId = null;

const icon = name => {
  const element = document.createElement('span');
  element.className = 'material-symbols-outlined text-[16px] shrink-0';
  element.setAttribute('aria-hidden', 'true');
  element.textContent = name;
  return element;
};

function button(label, run, style = 'mini-row') {
  const element = document.createElement('button');
  element.type = 'button';
  element.className = style;
  element.setAttribute('aria-label', label);
  if (run) element.addEventListener('click', run);
  return element;
}

function selectRow(title, detail, run, glyph) {
  const row = button(title, run);
  const content = document.createElement('span');
  content.className = 'flex items-center gap-2.5 min-w-0';
  if (glyph) content.append(icon(glyph));
  const label = document.createElement('span');
  label.className = 'mini-title';
  label.textContent = title;
  content.append(label);
  row.append(content);
  if (detail) {
    const hint = document.createElement('span');
    hint.className = 'mini-detail';
    hint.textContent = detail;
    row.append(hint);
  }
  return row;
}

function scheduleLayout() {
  if (layoutFrame) return;
  layoutFrame = requestAnimationFrame(() => {
    layoutFrame = 0;
    const rect = element => {
      const r = element.getBoundingClientRect();
      return [r.x, r.y, r.width, r.height];
    };
    const cuts = dropdowns.map(byId).filter(visible).map(rect);
    const layout = { rect: rect(byId('page-slot')), cuts, covered: visible(palette) || visible(entryModal) || visible(reader) || (visible(panel) && innerWidth < 700) };
    const serialized = JSON.stringify(layout);
    if (lastLayout !== serialized) {
      lastLayout = serialized;
      send('layout', layout);
    }
  });
}

function closeMenus(keep) {
  for (const id of dropdowns) if (id !== keep) show(byId(id), false);
  document.querySelectorAll('[data-menu]').forEach(trigger =>
    trigger.setAttribute('aria-expanded', String(trigger.dataset.menu === keep)));
  if (keep !== 'address-suggestions') suggestionIndex = -1;
  activeMenu = keep || null;
  scheduleLayout();
}

function openMenu(id) {
  const target = byId(id);
  const open = !visible(target);
  closeMenus(open ? id : null);
  show(target, open);
  scheduleLayout();
  if (open) target.querySelector('button:not(:disabled)')?.focus({ preventScroll: true });
}

function showTabMenu(tab, x, y) {
  closeMenus('tab-context-menu');
  byId('tab-ctx-header').textContent = tab.title;
  byId('tab-actions').replaceChildren();
  const menu = byId('tab-context-menu');
  menu.style.left = Math.max(8, Math.min(x, innerWidth - 270)) + 'px';
  menu.style.top = Math.max(8, Math.min(y + 8, innerHeight - 180)) + 'px';
  show(menu, true);
  send('tab-menu', { id: tab.id, generation: ++menuGeneration });
  scheduleLayout();
}

function renderMenu(items, parent, generation) {
  parent.replaceChildren();
  for (const item of items) {
    if (item.separator) {
      const line = document.createElement('div');
      line.className = 'my-1 border-t border-white/10';
      parent.append(line);
      continue;
    }
    const row = selectRow(item.title, item.checked ? '✓' : item.children.length ? '›' : item.detail, () => {
      if (item.children.length) {
        const opened = parent.querySelector('.mini-submenu');
        if (opened?.dataset.owner === item.title) { opened.remove(); scheduleLayout(); return; }
        opened?.remove();
        const sub = document.createElement('div');
        sub.className = 'mini-submenu ml-3 pl-1 border-l border-white/10';
        sub.dataset.owner = item.title;
        row.after(sub);
        renderMenu(item.children, sub, generation);
        sub.querySelector('button:not(:disabled)')?.focus();
        scheduleLayout();
      } else {
        closeMenus();
        send('run-menu', { generation, index: item.index });
      }
    }, item.glyph);
    row.disabled = !item.enabled;
    if (item.checkable) row.setAttribute('aria-pressed', String(item.checked));
    parent.append(row);
  }
}

function renderTabs(model) {
  const strip = byId('tab-strip');
  const scroll = strip.scrollLeft;
  const selectedId = document.activeElement?.dataset.tab;
  strip.replaceChildren();
  for (const tab of model.tabs) {
    const item = document.createElement('div');
    item.className = (tab.active ? 'liquid-pill-active' : 'liquid-pill') + ' tab-pill group px-2.5 py-1.5 rounded-pill flex items-center gap-2';
    const select = button(tab.title, () => send('switch-tab', tab.id), 'flex flex-1 items-center gap-2 min-w-0 text-left text-[12px] font-medium');
    select.setAttribute('role', 'tab');
    select.setAttribute('aria-selected', String(tab.active));
    select.dataset.tab = tab.id;
    select.append(icon(tab.pinned ? 'push_pin' : tab.url.startsWith('luxi://') ? 'apps' : tab.url ? 'language' : 'apps'));
    const title = document.createElement('span');
    title.className = 'truncate';
    title.textContent = tab.title;
    select.append(title);
    if (tab.keep) select.append(icon('lock'));
    const options = button('Tab options for ' + tab.title, e => {
      e.stopPropagation();
      const r = e.currentTarget.getBoundingClientRect();
      showTabMenu(tab, r.x, r.bottom);
    }, 'rounded-full flex items-center justify-center text-ink-muted hover:bg-white/15');
    options.append(icon('more_horiz'));
    const close = button('Close ' + tab.title, () => send('close-tab', tab.id), options.className);
    close.append(icon('close'));
    item.append(select, options, close);
    item.addEventListener('mousedown', e => {
      if (e.button === 1) e.preventDefault();
    });
    item.addEventListener('auxclick', e => {
      if (e.button !== 1) return;
      e.preventDefault();
      send('close-tab', tab.id);
    });
    item.title = tab.group ? tab.group + ' · ' + tab.description : tab.description;
    item.draggable = true;
    item.addEventListener('dragstart', e => { dragTab = tab.id; e.dataTransfer.setData('text/plain', tab.title); });
    item.addEventListener('dragend', () => { dragTab = null; });
    item.addEventListener('dragover', e => { if (dragTab !== null) e.preventDefault(); });
    item.addEventListener('drop', e => {
      if (dragTab === null) return;
      e.preventDefault();
      send('move-tab', { from: dragTab, to: tab.id });
      dragTab = null;
    });
    item.addEventListener('contextmenu', e => { e.preventDefault(); showTabMenu(tab, e.clientX, e.clientY); });
    strip.append(item);
  }
  const add = button('New tab (Ctrl+T)', () => send('new'), 'liquid-pill w-8 h-8 rounded-pill flex items-center justify-center text-ink-muted');
  add.append(icon('add'));
  strip.append(add);
  strip.scrollLeft = scroll;
  if (selectedId) Array.from(strip.querySelectorAll('[data-tab]')).find(b => b.dataset.tab === selectedId)?.focus({ preventScroll: true });
}

function renderWorkspaces(model) {
  const menu = byId('workspace-menu');
  menu.replaceChildren();
  const heading = document.createElement('p');
  heading.className = 'mini-note uppercase tracking-wider';
  heading.textContent = 'Workspaces';
  menu.append(heading);
  for (const item of model.workspaces) {
    const row = selectRow(item.name, item.count + ' tabs' + (item.name === model.workspace ? ' · Active' : ''), () => {
      closeMenus(); send('workspace', item.index);
    }, 'folder');
    row.dataset.workspaceEntry = '';
    menu.append(row);
  }
  menu.append(selectRow('New workspace', '', () => { closeMenus(); send('new-workspace'); }, 'add'),
    selectRow('Manage workspaces', '', () => { closeMenus(); send('panel', 'workspaces'); }, 'settings'));
}

const dialGrid = byId('dial-grid');
const defaultTiles = Object.fromEntries([...dialGrid.querySelectorAll('[data-site]')].map(el => [el.dataset.site, el.cloneNode(true)]));
function renderDial(model) {
  dialGrid.replaceChildren();
  for (const entry of model.dial) {
    const tile = defaultTiles[entry.site]?.cloneNode(true) ?? button(entry.title, null, 'liquid-tile rounded-panel p-4 flex flex-col items-center gap-3 text-center');
    if (entry.site) tile.querySelector('p').textContent = entry.title;
    else {
      tile.append(icon('language'));
      const name = document.createElement('span');
      name.textContent = entry.title;
      const host = document.createElement('span');
      host.className = 'mini-detail';
      host.textContent = entry.url;
      tile.append(name, host);
    }
    tile.addEventListener('click', e => { e.preventDefault(); send('dial-navigate', entry.url); });
    if (entry.editable) tile.addEventListener('contextmenu', e => {
      e.preventDefault();
      showTabMenu({title: entry.title, id: -1}, e.clientX, e.clientY);
      send('dial-menu', {index: entry.index, generation: ++menuGeneration});
    });
    dialGrid.append(tile);
  }
}

function render(model) {
  const old = state;
  state = model;
  if (old && old.address !== model.address && visible(reader)) show(reader, false);
  byId('ws-label').textContent = model.workspace;
  show(byId('private-pill'), model.privateWindow);
  byId('view-speed-dial').querySelector('h1').textContent = model.privateWindow ? 'Private browsing' : 'Luxi Browser';
  show(document.querySelector('[data-command=add-shortcut]').closest('.w-full.flex.flex-col.gap-4'), !model.privateWindow);
  byId('frame').classList.toggle('fullscreen', model.fullscreen);
  const strip = byId('tab-strip');
  const rail = byId('vertical-tabs');
  show(rail, model.vertical && !model.fullscreen);
  rail.style.width = model.sidebar + 'px';
  rail.style.order = model.right ? '2' : '0';
  const stripHost = model.vertical ? rail : byId('tab-anchor');
  if (strip.parentElement !== stripHost) stripHost.append(strip);
  dialGrid.style.setProperty('--dial-columns', model.columns);
  const tabs = JSON.stringify(model.tabs);
  if (tabs !== renderedTabs) { renderedTabs = tabs; renderTabs(model); }
  const ws = JSON.stringify([model.workspace, model.workspaces]);
  if (ws !== renderedWorkspaces) { renderedWorkspaces = ws; renderWorkspaces(model); }
  const dialLinks = JSON.stringify(model.dial);
  if (dialLinks !== renderedDial) { renderedDial = dialLinks; renderDial(model); }
  const dial = byId('view-speed-dial');
  show(dial, model.speedDial && !model.fullscreen && !visible(reader));
  if (model.dialPane) dial.dataset.split = model.dialPane;
  else delete dial.dataset.split;
  const width = model.dialPane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  dial.style.setProperty('--pane-width', 'calc(' + width * 100 + '% - 3px)');
  const store = byId('extensions-store');
  show(store, model.extensionStore && !model.fullscreen && !visible(reader));
  if (model.storePane) store.dataset.split = model.storePane;
  else delete store.dataset.split;
  const storeWidth = model.storePane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  store.style.setProperty('--pane-width', 'calc(' + storeWidth * 100 + '% - 3px)');
  const browsec = byId('browsec-button');
  browsec.textContent = ({ installed: 'Open controls', disabled: 'Enable Browsec', busy: 'Working…' })[model.browsecState] || 'Install Browsec';
  browsec.disabled = model.privateWindow || model.browsecState === 'busy';
  store.querySelector('[data-command=store-manage]').disabled = model.privateWindow;
  show(byId('store-private-note'), model.privateWindow);
  byId('browsec-store-status').textContent = model.browsecStatus;
  const listing = byId('store-current');
  show(listing, model.storeListing);
  listing.disabled = model.storeImportBusy || model.browsecState === 'busy';
  listing.textContent = listing.disabled ? 'Checking…' : model.storeListingInstalled ? 'Manage extension' : 'Add to Luxi';
  byId('chatgpt-preview').disabled = model.privateWindow || model.storeImportBusy;
  listing.setAttribute('aria-label', listing.textContent);
  byId('store-import').disabled = model.privateWindow || model.storeImportBusy;
  byId('store-import-status').textContent = model.storeImportStatus;
  if (model.extensionStore && !old?.extensionStore) send('store-refresh');
  const downloads = byId('downloads-view');
  show(downloads, model.downloadsPage && !model.fullscreen && !visible(reader));
  if (model.downloadsPane) downloads.dataset.split = model.downloadsPane;
  else delete downloads.dataset.split;
  const downloadWidth = model.downloadsPane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  downloads.style.setProperty('--pane-width', 'calc(' + downloadWidth * 100 + '% - 3px)');
  if (model.downloadsPage && !old?.downloadsPage) send('downloads-refresh');
  show(byId('page-placeholder'), model.failed);
  byId('status-msg').textContent = model.status;
  if (!old || old.address !== model.address) address.value = model.address || 'luxi://speed-dial';
  address.placeholder = model.google ? 'Search with Google or enter a URL' : 'Search or enter a URL';
  search.placeholder = model.google ? 'Search with Google or enter an address' : 'Search or enter an address';
  byId('omni-icon').textContent = model.address.startsWith('https:') ? 'lock' : 'search';
  byId('zoom-val').textContent = model.zoom + '%';
  byId('bookmark-icon').style.fontVariationSettings = model.bookmarked ? '"FILL" 1' : '"FILL" 0';
  document.querySelector('[data-command=back]').disabled = !model.back;
  document.querySelector('[data-command=forward]').disabled = !model.forward;
  scheduleLayout();
}

function filterRows(container, model, query) {
  const words = query.trim().toLowerCase().split(/\s+/);
  container.replaceChildren();
  const matches = model.rows.filter(row => words.every(word => (row.title + ' ' + row.detail).toLowerCase().includes(word)));
  for (const row of matches) container.append(selectRow(row.title, row.detail, () => {
    if (!model.live) hidePanel();
    send('run-row', { generation: model.generation, index: row.index });
  }, row.glyph));
  if (!matches.length) {
    const note = document.createElement('p');
    note.className = 'mini-note';
    note.textContent = model.empty || 'No matching results';
    container.append(note);
  }
}

function displayActions(model) {
  actions = model;
  closeMenus();
  if (model.palette) {
    show(palette, true);
    paletteInput.value = '';
    filterRows(byId('palette-results'), model, '');
    paletteInput.focus();
  } else {
    show(palette, false);
    show(panel, true);
    byId('panel-title').textContent = model.title;
    const body = byId('panel-body');
    if (model.live && body.dataset.generation === String(model.generation)) {
      filterRows(byId('panel-results'), model, '');
    } else {
      body.dataset.generation = String(model.generation);
      body.replaceChildren();
      if (model.help) {
        const note = document.createElement('p');
        note.className = 'mini-note';
        note.textContent = model.help;
        body.append(note);
      }
      const rows = document.createElement('div');
      rows.id = 'panel-results';
      rows.className = 'mini-list';
      if (!model.live) {
        const query = document.createElement('input');
        query.type = 'search';
        query.placeholder = 'Search ' + model.title.toLowerCase() + '…';
        query.setAttribute('aria-label', query.placeholder);
        query.className = 'w-full px-3 py-2 rounded-pill bg-white/5 border border-white/10 text-[12px] text-ink';
        query.addEventListener('input', () => filterRows(rows, model, query.value));
        body.append(query);
      }
      body.append(rows);
      filterRows(rows, model, '');
    }
    if (model.metrics) byId('metrics').textContent = model.metrics;
  }
  scheduleLayout();
}

function hidePanel(notify = false) {
  if (visible(panel)) show(panel, false);
  if (visible(palette)) show(palette, false);
  actions = null;
  byId('metrics').textContent = '';
  if (notify) send('close-panel');
  scheduleLayout();
}

host.addEventListener('message', e => {
  const message = e.data;
  if (message.type === 'state') render(message.data);
  if (message.type === 'downloads') renderDownloads(message.items);
  if (message.type === 'panel') displayActions(message.data);
  if (message.type === 'closed') hidePanel();
  if (message.type === 'reader') {
    byId('reader-title').textContent = message.title;
    byId('reader-copy').textContent = message.text;
    show(byId('view-speed-dial'), false);
    show(byId('extensions-store'), false);
    show(byId('downloads-view'), false);
    show(reader, true);
    reader.scrollTop = 0;
    scheduleLayout();
  }
  if (message.type === 'dismiss-menus') closeMenus();
  if (message.type === 'history-cleared') {
    suggestionsTicket++;
    suggestions.replaceChildren();
    closeMenus();
  }
  if (message.type === 'prompt') {
    closeMenus();
    promptId = message.id;
    byId('entry-title').textContent = message.title;
    byId('entry-submit').textContent = message.submitLabel || 'OK';
    byId('entry-label').textContent = message.label;
    entryInput.value = message.initial;
    show(entryInput, !message.confirmOnly);
    show(entryModal, true);
    if (message.confirmOnly) byId('entry-cancel').focus();
    else { entryInput.focus(); entryInput.select(); }
    scheduleLayout();
  }
  if (message.type === 'appearance') {
    for (const [id, image] of [['view-speed-dial', message.dial], ['frame', message.frame]]) {
      const style = byId(id).style;
      style.backgroundImage = image ? 'linear-gradient(#05050788,#050507b0),url("' + image + '")' : '';
      style.backgroundSize = ({ Fit: 'contain', Center: 'auto', Crop: 'cover', Fill: '100% 100%' })[message.fit] || 'cover';
      style.backgroundPosition = 'center';
      style.backgroundRepeat = 'no-repeat';
    }
  }
  if (message.type === 'pointer' && !motion.matches) moveGlow(message.x, message.y);
  if (message.type === 'focus-address') { address.focus(); address.select(); }
  if (message.type === 'tab-menu' && message.generation === menuGeneration) {
    const box = byId('tab-context-menu');
    renderMenu(message.items, byId('tab-actions'), message.generation);
    const rect = box.getBoundingClientRect();
    if (rect.bottom > innerHeight - 8) box.style.top = Math.max(8, innerHeight - rect.height - 8) + 'px';
    box.querySelector('button:not(:disabled)')?.focus();
    scheduleLayout();
  }
  if (message.type === 'suggestions' && message.ticket === suggestionsTicket && document.activeElement === address) {
    suggestions.replaceChildren();
    message.items.forEach((entry, index) => {
      const row = selectRow(entry.title, entry.url, () => { closeMenus(); send('navigate', entry.url); }, entry.bookmark ? 'star' : 'history');
      row.dataset.suggestion = index;
      row.addEventListener('pointerdown', e => e.preventDefault());
      suggestions.append(row);
    });
    show(suggestions, message.items.length > 0);
    activeMenu = message.items.length ? 'address-suggestions' : null;
    scheduleLayout();
  }
});

function renderDownloads(items) {
  const key = JSON.stringify(items);
  if (key === renderedDownloads) return;
  renderedDownloads = key;
  show(byId('downloads-empty'), items.length === 0);
  byId('downloads-clear').disabled = !items.some(item => !item.running);
  const rows = document.createDocumentFragment();
  for (const item of items) {
    const row = document.createElement('li');
    row.className = 'liquid-glass-strong rounded-panel download-item';
    const label = document.createElement('div');
    const file = document.createElement('p');
    file.textContent = item.file;
    const detail = document.createElement('small');
    detail.textContent = item.detail + ' · ' + item.date;
    label.append(file, detail);
    row.append(label);
    if (item.running) row.append(button('Cancel', () => send('downloads-cancel', item.id), 'store-button'));
    rows.append(row);
  }
  byId('downloads-list').replaceChildren(rows);
}

setInterval(() => {
  if (!document.hidden && visible(byId('downloads-view'))) send('downloads-refresh');
}, 1000);

document.addEventListener('click', e => {
  const trigger = e.target.closest('[data-command],[data-menu],[data-panel]');
  if (trigger) {
    if (trigger.dataset.menu) { openMenu(trigger.dataset.menu); return; }
    if (trigger.dataset.panel) { closeMenus(); send('panel', trigger.dataset.panel); return; }
    if (trigger.dataset.command === 'close-panel') { hidePanel(true); return; }
    closeMenus();
    send(trigger.dataset.command);
    return;
  }
  if (e.target === palette) { hidePanel(true); return; }
  if (!e.target.closest('#workspace-menu,#browser-menu,#tab-context-menu,#address-suggestions,#address-input')) closeMenus();
});

for (const input of [address, search]) input.form.addEventListener('submit', e => {
  e.preventDefault();
  const candidate = input === address && suggestionIndex >= 0 ? suggestions.children[suggestionIndex] : null;
  if (candidate) { candidate.click(); return; }
  const value = input.value.trim();
  closeMenus();
  if (input === search) input.value = '';
  send(input === search ? 'dial-navigate' : 'navigate', value);
});

address.addEventListener('focus', () => address.select());
address.addEventListener('input', () => {
  const ticket = ++suggestionsTicket;
  suggestionIndex = -1;
  if (address.value.trim().length < 2) { closeMenus(); return; }
  send('suggest', { ticket, query: address.value });
});
address.addEventListener('blur', () => { if (activeMenu === 'address-suggestions') closeMenus(); });
paletteInput.addEventListener('input', () => {
  if (actions?.palette) filterRows(byId('palette-results'), actions, paletteInput.value);
});

document.addEventListener('keydown', e => {
  if (e.key === 'Escape') {
    if (visible(entryModal)) { finishPrompt(false); return; }
    if (visible(reader)) closeReader();
    if (visible(palette) || visible(panel)) hidePanel(true);
    closeMenus();
    return;
  }
  if (document.activeElement === address && visible(suggestions) && ['ArrowDown','ArrowUp'].includes(e.key)) {
    const count = suggestions.children.length;
    suggestionIndex = Math.max(-1, Math.min(count - 1, suggestionIndex + (e.key === 'ArrowDown' ? 1 : -1)));
    Array.from(suggestions.children).forEach((el, i) => el.setAttribute('aria-selected', String(i === suggestionIndex)));
    e.preventDefault();
  } else if (visible(palette) && e.key === 'Enter' && document.activeElement === paletteInput) {
    byId('palette-results').querySelector('button')?.click();
    e.preventDefault();
  } else if (visible(palette) && e.key === 'ArrowDown' && document.activeElement === paletteInput) {
    byId('palette-results').querySelector('button')?.focus();
    e.preventDefault();
  }
});

function finishPrompt(accepted) {
  if (promptId === null) return;
  const id = promptId;
  promptId = null;
  send('prompt-result', { id, answer: accepted ? entryInput.value : null });
  show(entryModal, false);
  scheduleLayout();
}
byId('entry-cancel').addEventListener('click', () => finishPrompt(false));
byId('entry-form').addEventListener('submit', e => { e.preventDefault(); finishPrompt(true); });

let readerSize = 18;
let wideReader = true;
function closeReader() {
  show(reader, false);
  if (state) show(byId('view-speed-dial'), state.speedDial && !state.fullscreen);
  if (state) show(byId('extensions-store'), state.extensionStore && !state.fullscreen);
  if (state) show(byId('downloads-view'), state.downloadsPage && !state.fullscreen);
  scheduleLayout();
}
function adjustReader(change) {
  readerSize = Math.min(32, Math.max(12, readerSize + change));
  reader.style.setProperty('--reader-size', readerSize + 'px');
}
byId('reader-close').addEventListener('click', closeReader);
byId('reader-smaller').addEventListener('click', () => adjustReader(-1));
byId('reader-larger').addEventListener('click', () => adjustReader(1));
byId('reader-width').addEventListener('click', () => {
  wideReader = !wideReader;
  reader.style.setProperty('--reader-width', wideReader ? '680px' : '500px');
});

const observer = new ResizeObserver(scheduleLayout);
for (const id of ['frame','page-slot','feature-panel',...dropdowns]) observer.observe(byId(id));
window.addEventListener('resize', scheduleLayout);
document.querySelector('header').addEventListener('pointerdown', e => {
  if (e.button === 0 && !e.target.closest('button,input,form,#tab-strip,[data-menu]')) send('drag-window');
});
document.querySelector('header').addEventListener('dblclick', e => {
  if (!e.target.closest('button,input,form,#tab-strip,[data-menu]')) send('maximize');
});

const motion = matchMedia('(prefers-reduced-motion: reduce)');
let pointerFrame = 0;
let pointerX = .5;
let pointerY = .38;
function glow() {
  pointerFrame = 0;
  const style = document.documentElement.style;
  style.setProperty('--glow-x', (pointerX * 100).toFixed(1) + '%');
  style.setProperty('--glow-y', (pointerY * 100).toFixed(1) + '%');
  style.setProperty('--trail-x', ((1 - pointerX * .6) * 100).toFixed(1) + '%');
  style.setProperty('--trail-y', ((pointerY * .7 + .15) * 100).toFixed(1) + '%');
}
function moveGlow(x, y) {
  if (motion.matches) return;
  pointerX = x / innerWidth;
  pointerY = y / innerHeight;
  if (!pointerFrame) pointerFrame = requestAnimationFrame(glow);
}
document.addEventListener('pointermove', e => moveGlow(e.clientX, e.clientY), { passive: true });
send('ready');
scheduleLayout();
