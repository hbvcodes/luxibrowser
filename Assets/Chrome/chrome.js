'use strict';

const byId = id => document.getElementById(id);
const show = (element, visible) => element.classList.toggle('hidden', !visible);
const visible = element => !element.classList.contains('hidden');
const host = window.luxiHost || window.chrome.webview;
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
const dropdowns = ['workspace-menu', 'browser-menu', 'tab-context-menu', 'address-suggestions', 'extensions-menu'];
let state = null;
let actions = null;
let menuGeneration = 0;
let activeMenu = null;
let dragTab = null;
let dragDial = null;
const dialDrafts = new Map();
let suggestionsTicket = 0;
let suggestionIndex = -1;
let layoutFrame = 0;
let lastLayout = '';
let renderedTabs = '';
let renderedWorkspaces = '';
let renderedDial = '';
let promptId = null;
function renderNotice(message) {
  const host = byId('notices');
  const id = 'notice-' + message.id;
  byId(id)?.remove();
  if (!message.remove) {
    const card = document.createElement('article');
    card.className = 'liquid-glass-strong';
    card.id = id;
    const open = document.createElement('button');
    const close = document.createElement('button');
    close.textContent = '×';
    close.setAttribute('aria-label', 'Dismiss notification');
    for (const [tag, value] of [['small', message.origin], ['strong', message.title], ['span', message.body]]) {
      const line = document.createElement(tag);
      line.textContent = value;
      open.append(line);
    }
    const act = action => {
      if (!card.isConnected) return;
      card.remove();
      scheduleLayout();
      send(action, message.id);
    };
    open.onclick = () => act('notice-click');
    close.onclick = () => act('notice-dismiss');
    card.append(open, close);
    host.prepend(card);
    if (!message.sticky) {
      const expire = () => {
        if (!card.isConnected) return;
        if (!document.hasFocus() || card.matches(':hover,:focus-within')) setTimeout(expire, 3000);
        else act('notice-dismiss');
      };
      setTimeout(expire, 10000);
    }
  }
  scheduleLayout();
}

// A dock tool owns the same drawer as the built-in panels. Only one is mounted
// at a time, so opening another panel can flush edits and release listeners.
const dockTools = new Map();
let mountedTool = null;
function unregisterView() {
  if (!mountedTool) return;
  const { view } = mountedTool;
  mountedTool = null;
  view?.dispose?.();
  delete panel.dataset.tool;
  document.querySelectorAll('#main-dock [data-tool]').forEach(b => b.classList.remove('active'));
  byId('panel-body').replaceChildren();
}

function openTool(key, payload, toggle = true) {
  const tool = dockTools.get(key);
  if (!tool || !state || visible(entryModal)) return;
  if (mountedTool?.key === key && toggle && !payload) { hidePanel(); return; }
  closeMenus();
  unregisterView();
  if (actions) send('tool-view');
  actions = null;
  show(palette, false);
  show(panel, true);
  byId('panel-title').textContent = tool.title;
  byId('metrics').textContent = '';
  const body = byId('panel-body');
  body.replaceChildren();
  delete body.dataset.generation;
  panel.dataset.tool = key;
  document.querySelectorAll('#main-dock [data-tool]').forEach(b => b.classList.toggle('active', b.dataset.tool === key));
  panel.scrollTop = 0;
  mountedTool = { key, view: tool.mount(body, state, payload) };
  scheduleLayout();
}

globalThis.luxiTools = {
  register(key, title, mount) { dockTools.set(key, { title, mount }); },
  open: openTool,
  close: () => hidePanel(true),
  active: () => mountedTool?.key
};

function editorOpen() {
  return !!(byId('release-dialog')?.open || globalThis.luxiCapture?.isOpen() || globalThis.luxiAtlas?.isOpen() || globalThis.luxiSwitcher?.isOpen());
}

const icon = name => {
  const element = document.createElement('span');
  element.className = 'material-symbols-outlined text-[16px] shrink-0';
  element.setAttribute('aria-hidden', 'true');
  element.textContent = name;
  return element;
};

const featuredExtensions = [
  ['omghfjlpggmjjaagoclmmobgdodcjboh','Browsec VPN','Desktop VPN and browser proxy settings','public'],
  ['eimadpbcbfnmbkopoojfekhnkhdbieeh','Dark Reader','Dark themes for websites','dark_mode'],
  ['nngceckbapebfimnlniiiahkandclblb','Bitwarden','Password manager','lock'],
  ['ddkjiahejlhfcafbddmgiahcphecmpfh','uBlock Origin Lite','Content filtering','shield']
];
function renderExtensionShelf(items) {
  const ids=new Set(items.map(item=>item.id));
  const installed=byId('installed-list'), discover=byId('discover-list');
  const card=(id,name,detail,icon,installed)=>{
    const vpn=id===featuredExtensions[0][0]&&!installed;
    const el=button(name,()=>send(vpn?'network':installed?'store-details':'store-discover',id),'extension-card');
    const mark=document.createElement('span'), title=document.createElement('strong');
    mark.className='material-symbols-outlined';
    mark.textContent=icon;
    title.textContent=name;
    const description=document.createElement('small');
    description.textContent=detail;
    const action=document.createElement('span');
    action.textContent=installed?'Manage':vpn?'Set up':'View ↗';
    el.append(mark,title,description,action);
    return el;
  };
  byId('installed-count').textContent=items.length;
  installed.replaceChildren(...items.map(item=>card(item.id,item.name,item.enabled?'Enabled':'Disabled',
    featuredExtensions.find(entry=>entry[0]===item.id)?.[3]||'extension',true)));
  if (!items.length) installed.textContent=state?.privateWindow?'Extensions are off in private browsing.':'No extensions installed yet.';
  discover.replaceChildren(...featuredExtensions.filter(([id])=>!ids.has(id)).map(entry=>card(...entry,false)));
  show(discover.parentElement,!!discover.children.length);
}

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
    globalThis.luxiHome?.paint();
    const rect = element => {
      const r = element.getBoundingClientRect();
      return [r.x, r.y, r.width, r.height];
    };
    const cuts = dropdowns.map(byId).filter(visible).map(rect);
    if (visible(byId('find-bar'))) cuts.unshift(rect(byId('find-bar')));
    if (byId('notices').childElementCount) cuts.unshift(rect(byId('notices')));
    const layout = {
      rect: rect(byId('page-slot')), cuts, extensionAnchor: rect(byId('extension-trigger')),
      covered: editorOpen() || visible(palette) || visible(entryModal) || visible(reader) || (visible(panel) && innerWidth < 700)
        || (!!window.luxiHost && !!document.querySelector('dialog[open]'))
    };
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
  if (open && id === 'extensions-menu') send('toolbar-extensions');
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
  if (tab.instanceId) send('tab-menu', { id: tab.instanceId, generation: ++menuGeneration });
  scheduleLayout();
}

function fitContextMenu() {
  const menu = byId('tab-context-menu');
  const rect = menu.getBoundingClientRect();
  if (rect.bottom > innerHeight - 8) menu.style.top = Math.max(8, innerHeight - rect.height - 8) + 'px';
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
        fitContextMenu();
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
    const select = button(tab.title, () => send('switch-tab', tab.instanceId), 'flex flex-1 items-center gap-2 min-w-0 text-left text-[12px] font-medium');
    select.setAttribute('role', 'tab');
    select.setAttribute('aria-selected', String(tab.active));
    select.dataset.tab = tab.id;
    select.dataset.instance = tab.instanceId;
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
    const close = button('Close ' + tab.title, () => send('close-tab', tab.instanceId), options.className);
    close.append(icon('close'));
    item.append(select);
    if (tab.playing || tab.muted) {
      const sound = button(tab.muted ? 'Unmute tab' : 'Mute tab', () => send('toggle-mute', tab.instanceId), 'tab-audio');
      sound.append(icon(tab.muted ? 'volume_off' : 'volume_up'));
      sound.title = sound.getAttribute('aria-label') + ' · Ctrl+M';
      item.append(sound);
    }
    item.classList.toggle('page-loading', !!tab.loading);
    item.append(options, close);
    item.addEventListener('mousedown', e => {
      if (e.button === 1) e.preventDefault();
    });
    item.addEventListener('auxclick', e => {
      if (e.button !== 1) return;
      e.preventDefault();
      send('close-tab', tab.instanceId);
    });
    item.title = tab.group ? tab.group + ' · ' + tab.description : tab.description;
    item.draggable = true;
    item.addEventListener('dragstart', e => { dragTab = tab.instanceId; e.dataTransfer.setData('text/plain', tab.title); });
    item.addEventListener('dragend', () => { dragTab = null; });
    item.addEventListener('dragover', e => { if (dragTab !== null) e.preventDefault(); });
    item.addEventListener('drop', e => {
      if (dragTab === null) return;
      e.preventDefault();
      send('move-tab', { from: dragTab, to: tab.instanceId });
      dragTab = null;
    });
    item.addEventListener('contextmenu', e => { e.preventDefault(); showTabMenu(tab, e.clientX, e.clientY); });
    strip.append(item);
  }
  strip.scrollLeft = scroll;
  if (selectedId) Array.from(strip.querySelectorAll('[data-tab]')).find(b => b.dataset.tab === selectedId)?.focus({ preventScroll: true });
}

byId('tab-strip').addEventListener('wheel', event => {
  const strip = event.currentTarget;
  if (state?.vertical || event.ctrlKey || event.shiftKey || event.deltaX || strip.scrollWidth <= strip.clientWidth) return;
  event.preventDefault();
  strip.scrollLeft += event.deltaY * (event.deltaMode === 1 ? 18 : 1);
}, { passive: false });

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
    tile.title = entry.title + '\n' + entry.url;
    tile.addEventListener('click', e => {
      e.preventDefault();
      send(e.ctrlKey ? 'dial-background' : 'dial-navigate', entry.url);
    });
    tile.addEventListener('mousedown', e => { if (e.button === 1) e.preventDefault(); });
    tile.addEventListener('auxclick', e => {
      if (e.button !== 1) return;
      e.preventDefault();
      send('dial-background', entry.url);
    });
    if (entry.editable) {
      tile.draggable = true;
      tile.addEventListener('dragstart', e => {
        dragDial = entry.url;
        e.dataTransfer.effectAllowed = 'move';
        e.dataTransfer.setData('text/plain', entry.url);
      });
      tile.addEventListener('dragover', e => {
        if (!dragDial || dragDial === entry.url) return;
        e.preventDefault();
        tile.classList.add('drop-target');
      });
      tile.addEventListener('dragleave', () => tile.classList.remove('drop-target'));
      tile.addEventListener('dragend', () => {
        dragDial = null;
        for (const item of dialGrid.children) item.classList.remove('drop-target');
      });
      tile.addEventListener('drop', e => {
        tile.classList.remove('drop-target');
        if (!dragDial || dragDial === entry.url) return;
        e.preventDefault();
        send('move-dial', { from: dragDial, to: entry.url });
        dragDial = null;
      });
    }
    if (entry.editable) tile.addEventListener('contextmenu', e => {
      e.preventDefault();
      showTabMenu({title: entry.title, id: -1}, e.clientX, e.clientY);
      send('dial-menu', {index: entry.index, generation: ++menuGeneration});
    });
    dialGrid.append(tile);
  }
}

function updateAnswer() {
  const answer = quickAnswer(search.value);
  byId('answer-value').textContent = answer ?? '';
  show(byId('quick-answer'), answer !== null);
}
search.addEventListener('input', updateAnswer);
byId('answer-use').addEventListener('click', () => {
  search.value = byId('answer-value').textContent;
  updateAnswer();
  search.focus();
});

function render(model) {
  const old = state;
  state = model;
  const switched = old?.focusedId !== model.focusedId;
  if (old && visible(reader) && (switched || old.address !== model.address || old.workspace !== model.workspace)) closeReader(false);
  if (old?.dialId !== model.dialId) {
    if (old?.dialId && search.value) dialDrafts.set(old.dialId, search.value);
    search.value = dialDrafts.get(model.dialId) ?? '';
    dialDrafts.delete(model.dialId);
    updateAnswer();
  }
  if (dialDrafts.size) {
    const open = new Set(model.openDials);
    for (const key of dialDrafts.keys()) if (!open.has(key)) dialDrafts.delete(key);
  }
  byId('ws-label').textContent = model.workspace;
  show(byId('private-pill'), model.privateWindow);
  show(byId('account-menu'), !model.privateWindow);
  byId('frame').classList.toggle('private-window', model.privateWindow);
  byId('frame').classList.toggle('fullscreen', model.fullscreen);
  const strip = byId('tab-strip');
  const rail = byId('vertical-tabs');
  show(rail, model.vertical && !model.fullscreen);
  rail.style.width = model.sidebar + 'px';
  rail.style.order = model.right ? '2' : '0';
  const stripHost = model.vertical ? rail : byId('tab-anchor');
  if (strip.parentElement !== stripHost) stripHost.append(strip, byId('new-tab'));
  strip.setAttribute('aria-orientation', model.vertical ? 'vertical' : 'horizontal');
  dialGrid.style.setProperty('--dial-columns', model.columns);
  const tabs = JSON.stringify(model.tabs);
  const tabsChanged = tabs !== renderedTabs;
  if (tabsChanged) { renderedTabs = tabs; renderTabs(model); }
  if (switched || old?.vertical !== model.vertical || (tabsChanged &&
      old?.tabs.findIndex(t => t.instanceId === model.focusedId) !== model.tabs.findIndex(t => t.instanceId === model.focusedId))) {
    strip.querySelector('[data-instance="' + model.focusedId + '"]')?.closest('.tab-pill')
      .scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }
  const ws = JSON.stringify([model.workspace, model.workspaces]);
  if (ws !== renderedWorkspaces) { renderedWorkspaces = ws; renderWorkspaces(model); }
  const dialLinks = JSON.stringify(model.dial);
  if (dialLinks !== renderedDial) { renderedDial = dialLinks; renderDial(model); }
  const dial = byId('view-speed-dial');
  show(dial, model.speedDial && !visible(reader));
  if (model.dialPane) dial.dataset.split = model.dialPane;
  else delete dial.dataset.split;
  const width = model.dialPane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  dial.style.setProperty('--pane-width', 'calc(' + width * 100 + '% - 3px)');
  const store = byId('extensions-store');
  show(store, model.extensionStore && !visible(reader));
  if (model.storePane) store.dataset.split = model.storePane;
  else delete store.dataset.split;
  const storeWidth = model.storePane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  store.style.setProperty('--pane-width', 'calc(' + storeWidth * 100 + '% - 3px)');
  if (model.extensionStore && (!old?.extensionStore || (old.storeImportBusy && !model.storeImportBusy))) send('toolbar-extensions');
  show(byId('store-manage'), !model.privateWindow);
  show(byId('extension-toolbar'), !model.privateWindow);
  show(byId('store-import'), !model.privateWindow);
  byId('store-import').disabled = model.storeImportBusy;
  byId('store-import-status').textContent = model.storeImportStatus;
  const downloads = byId('downloads-view');
  show(downloads, model.downloadsPage && !visible(reader));
  if (model.downloadsPane) downloads.dataset.split = model.downloadsPane;
  else delete downloads.dataset.split;
  const downloadWidth = model.downloadsPane === 'right' ? 1 - model.splitRatio : model.splitRatio;
  downloads.style.setProperty('--pane-width', 'calc(' + downloadWidth * 100 + '% - 3px)');
  if (model.downloadsPage && !old?.downloadsPage) send('downloads-refresh');
  show(byId('page-placeholder'), model.failed);
  byId('status-msg').textContent = model.status;
  if (!old || switched || old.address !== model.address || model.focusDial) address.value = model.address || 'luxi://speed-dial';
  address.placeholder = model.google ? 'Search with Google or enter a URL' : 'Search or enter a URL';
  search.placeholder = model.google ? 'Search with Google or enter an address' : 'Search or enter an address';
  byId('omni-icon').textContent = model.address.startsWith('https:') ? 'lock' : 'search';
  byId('zoom-val').textContent = model.zoom + '%';
  byId('bookmark-icon').style.fontVariationSettings = model.bookmarked ? '"FILL" 1' : '"FILL" 0';
  document.querySelector('[data-command=back]').disabled = !model.back;
  const reload = document.querySelector('[data-command=reload]');
  reload.firstElementChild.textContent = model.loading ? 'close' : 'refresh';
  reload.title = model.loading ? 'Stop loading' : 'Reload (Ctrl+R)';
  reload.setAttribute('aria-label', model.loading ? 'Stop loading' : 'Reload');
  document.querySelector('[data-command=forward]').disabled = !model.forward;
  mountedTool?.view?.update?.(model, old);
  globalThis.luxiHome?.update(model, old);
  if (model.focusDial && visible(dial) && !visible(entryModal) && !editorOpen()) {
    if (visible(panel) && innerWidth < 700) hidePanel(true);
    closeMenus();
    dial.scrollTop = 0;
    search.focus();
    search.setSelectionRange(search.value.length, search.value.length);
    search.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }
  scheduleLayout();
}

function filterRows(container, model, query) {
  const words = query.trim().toLowerCase().split(/\s+/);
  container.replaceChildren();
  const matches = model.rows.filter(row => words.every(word => (row.title + ' ' + row.detail).toLowerCase().includes(word)));
  for (const row of matches) {
    const run = options => {
      if (!model.live) hidePanel();
      send('run-row', { generation: model.generation, index: row.index, options });
    };
    const primary = selectRow(row.title, row.detail, () => run(false), row.glyph);
    if (!row.options) {
      container.append(primary);
      continue;
    }
    const item = document.createElement('div');
    item.className = 'saved-link';
    const options = button('Options for ' + row.title, () => run(true), 'saved-link-options');
    options.title = 'More options';
    options.append(icon('more_horiz'));
    primary.title = row.title + '\n' + row.detail;
    primary.addEventListener('contextmenu', e => { e.preventDefault(); run(true); });
    item.append(primary, options);
    container.append(item);
  }
  if (!matches.length && (model.rows.length || model.empty || !model.help)) {
    const note = document.createElement('p');
    note.className = 'mini-note';
    note.textContent = model.empty || 'No matching results';
    container.append(note);
  }
}

function displayActions(model) {
  unregisterView();
  actions = model;
  closeMenus();
  if (model.palette) {
    show(panel, false);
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
    byId('metrics').textContent = model.metrics || '';
  }
  scheduleLayout();
}

function hidePanel(notify = false) {
  unregisterView();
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
  if (message.type === 'tool') openTool(message.key, message.payload);
  if (message.type === 'downloads') window.luxiTransfers.render(message.items);
  if (message.type === 'toolbar-extensions') {
    renderExtensionShelf(message.items);
    const rows = message.items.map(item => selectRow(item.name, item.enabled ? '' : 'Disabled', () => {
      closeMenus();
      send('toolbar-extension-open', item.id);
    }));
    if(!state?.privateWindow)rows.push(selectRow('VPN and proxy','',()=>{closeMenus();send('network')},'public'));
    byId('toolbar-extension-items').replaceChildren(...rows);
    scheduleLayout();
  }
  if (message.type === 'panel') displayActions(message.data);
  if (message.type === 'closed') hidePanel();
  if (message.type === 'reader') openReader(message);
  if (message.type === 'dismiss-menus') closeMenus();
  if (message.type === 'history-cleared') {
    suggestionsTicket++;
    suggestions.replaceChildren();
    closeMenus();
  }
  if (message.type === 'notice') renderNotice(message);
  if (message.type === 'cancel-site' && message.id === promptId) finishPrompt(false);
  if (message.type === 'prompt') {
    closeMenus();
    promptId = message.id;
    byId('entry-origin').textContent = message.origin ? 'Luxi   /   ' + message.origin : '';
    byId('entry-cancel').textContent = message.cancel || 'Cancel';
    entryModal.classList.toggle('site-prompt', !!message.origin);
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
  if (message.type === 'search-prefix' && state?.dialId) {
    search.value = message.prefix + ' ';
    updateAnswer();
    search.focus();
  }
  if (message.type === 'tab-menu' && message.generation === menuGeneration) {
    const box = byId('tab-context-menu');
    renderMenu(message.items, byId('tab-actions'), message.generation);
    fitContextMenu();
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

setInterval(() => {
  if (!document.hidden && visible(byId('downloads-view'))) send('downloads-refresh');
}, 1000);

document.addEventListener('click', e => {
  const trigger = e.target.closest('[data-command],[data-menu],[data-panel],button[data-tool]');
  if (trigger) {
    if (trigger.dataset.tool) { openTool(trigger.dataset.tool); return; }
    if (trigger.dataset.menu) { openMenu(trigger.dataset.menu); return; }
    if (trigger.dataset.panel) { closeMenus(); send('panel', trigger.dataset.panel); return; }
    if (trigger.dataset.command === 'close-panel') { hidePanel(true); return; }
    closeMenus();
    send(trigger.dataset.command);
    return;
  }
  if (e.target === palette) { hidePanel(true); return; }
  if (!e.target.closest('#workspace-menu,#browser-menu,#extensions-menu,#tab-context-menu,#address-suggestions,#address-input')) closeMenus();
});

for (const input of [address, search]) input.form.addEventListener('submit', e => {
  e.preventDefault();
  const candidate = input === address && suggestionIndex >= 0 ? suggestions.children[suggestionIndex] : null;
  if (candidate) { candidate.click(); return; }
  const value = input.value.trim();
  closeMenus();
  if (input === search) { input.value = ''; updateAnswer(); }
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
  if (e.isComposing || e.defaultPrevented || editorOpen()) return;
  if (e.altKey && e.key === 'Enter' && (e.target === address || e.target === search)) {
    e.preventDefault();
    const value = e.target.value.trim();
    if (value) { closeMenus(); send('open-input', value); }
    return;
  }
  if (e.key === 'Escape') {
    if (visible(entryModal)) { finishPrompt(false); return; }
    if (visible(reader) && !activeMenu && !visible(palette) && !visible(panel)) closeReader();
    if (visible(palette) || visible(panel)) hidePanel(true);
    closeMenus();
    return;
  }
  if (document.activeElement === address && visible(suggestions) && ['ArrowDown','ArrowUp'].includes(e.key)) {
    const count = suggestions.children.length;
    suggestionIndex = Math.max(-1, Math.min(count - 1, suggestionIndex + (e.key === 'ArrowDown' ? 1 : -1)));
    Array.from(suggestions.children).forEach((el, i) => el.setAttribute('aria-selected', String(i === suggestionIndex)));
    e.preventDefault();
  } else if (visible(palette) && palette.contains(e.target)) {
    const buttons = [...byId('palette-results').querySelectorAll('button.mini-row')];
    if (e.key === 'Enter' && e.target === paletteInput) {
      buttons[0]?.click();
      e.preventDefault();
    } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      const items = [paletteInput, ...buttons];
      const next = items.indexOf(e.target) + (e.key === 'ArrowDown' ? 1 : -1);
      items[(next + items.length) % items.length].focus();
    }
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

const readerContent = byId('reader-content');
const readerThemes = [...reader.querySelectorAll('button[data-theme]')];
const readerWidths = [{ name: 'Narrow', px: 520 }, { name: 'Standard', px: 680 }, { name: 'Wide', px: 860 }];
const readerOptions = { size: 18, width: 1, theme: 'obsidian' };

function openReader({ title, text }) {
  if (state && !state.privateWindow) {
    try {
      const saved = JSON.parse(localStorage.getItem('luxi.reader'));
      if (Number.isInteger(saved?.size) && saved.size >= 12 && saved.size <= 32) readerOptions.size = saved.size;
      if (Number.isInteger(saved?.width) && readerWidths[saved.width]) readerOptions.width = saved.width;
      if (readerThemes.some(button => button.dataset.theme === saved?.theme)) readerOptions.theme = saved.theme;
    } catch { /* Use the window's settings if storage is unavailable. */ }
  }
  byId('reader-title').textContent = title;
  byId('reader-copy').textContent = text;
  let words = 0;
  const segments = new Intl.Segmenter(undefined, { granularity: 'word' }).segment(text);
  for (const segment of segments) if (segment.isWordLike) words++;
  byId('reader-meta').textContent = Math.max(1, Math.ceil(words / 220)) + ' min read · ' +
    words.toLocaleString() + (words === 1 ? ' word' : ' words');
  show(reader.querySelector('[data-command="save-reading"]'), !!state && !state.privateWindow);
  show(byId('view-speed-dial'), false);
  show(byId('extensions-store'), false);
  show(byId('downloads-view'), false);
  show(reader, true);
  applyReaderOptions(false);
  readerContent.scrollTop = 0;
  readerContent.focus({ preventScroll: true });
  updateReaderProgress();
  scheduleLayout();
}

function closeReader(restoreFocus = true) {
  show(reader, false);
  byId('reader-title').textContent = '';
  byId('reader-copy').textContent = '';
  if (state) show(byId('view-speed-dial'), state.speedDial);
  if (state) show(byId('extensions-store'), state.extensionStore);
  if (state) show(byId('downloads-view'), state.downloadsPage);
  if (restoreFocus) document.querySelector('[data-menu="browser-menu"]').focus({ preventScroll: true });
  scheduleLayout();
}

function readerRange() {
  return readerContent.scrollHeight - readerContent.clientHeight;
}
function updateReaderProgress() {
  if (!visible(reader)) return;
  const range = readerRange();
  const ratio = range > 0 ? Math.min(1, Math.max(0, readerContent.scrollTop / range)) : 1;
  const progress = byId('reader-progress');
  progress.style.setProperty('--progress', ratio);
  progress.setAttribute('aria-valuenow', Math.round(ratio * 100));
}
readerContent.addEventListener('scroll', updateReaderProgress, { passive: true });
const readerObserver = new ResizeObserver(updateReaderProgress);
readerObserver.observe(readerContent);
readerObserver.observe(byId('reader-article'));

function applyReaderOptions(save = true) {
  const position = save ? readerContent.scrollTop / Math.max(1, readerRange()) : 0;
  const { size, width, theme } = readerOptions;
  reader.dataset.theme = theme;
  reader.style.setProperty('--reader-size', size + 'px');
  reader.style.setProperty('--reader-width', readerWidths[width].px + 'px');
  byId('reader-width-label').textContent = readerWidths[width].name;
  byId('reader-width').setAttribute('aria-label', 'Change line width, currently ' + readerWidths[width].name);
  byId('reader-size').textContent = size + ' px';
  byId('reader-size').setAttribute('aria-label', 'Reset text size, currently ' + size + ' pixels');
  byId('reader-smaller').disabled = size === 12;
  byId('reader-larger').disabled = size === 32;
  for (const button of readerThemes) button.setAttribute('aria-pressed', button.dataset.theme === theme);
  readerContent.scrollTop = readerRange() * position;
  if (save && state && !state.privateWindow) {
    try { localStorage.setItem('luxi.reader', JSON.stringify(readerOptions)); } catch { /* Keep in memory. */ }
  }
}
function adjustReader(change) {
  readerOptions.size = change ? Math.min(32, Math.max(12, readerOptions.size + change)) : 18;
  applyReaderOptions();
}
function cycleReaderWidth() {
  readerOptions.width = (readerOptions.width + 1) % readerWidths.length;
  applyReaderOptions();
}
byId('reader-close').addEventListener('click', () => closeReader());
byId('reader-smaller').addEventListener('click', () => adjustReader(-1));
byId('reader-larger').addEventListener('click', () => adjustReader(1));
byId('reader-size').addEventListener('click', () => adjustReader(0));
byId('reader-width').addEventListener('click', cycleReaderWidth);
for (const button of readerThemes) button.addEventListener('click', () => {
  readerOptions.theme = button.dataset.theme;
  applyReaderOptions();
});
reader.addEventListener('keydown', e => {
  if (e.ctrlKey || e.altKey || e.metaKey || e.isComposing) return;
  switch (e.key.toLowerCase()) {
    case '+': case '=': adjustReader(1); break;
    case '-': adjustReader(-1); break;
    case '0': adjustReader(0); break;
    case 'w': cycleReaderWidth(); break;
    default: return;
  }
  e.preventDefault();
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
window.addEventListener('DOMContentLoaded', () => {
  send('ready');
  scheduleLayout();
}, { once: true });
