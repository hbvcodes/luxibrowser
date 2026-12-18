'use strict';

(() => {
  const key = 'luxi.notes.v1';
  let records, active, removed, storageError = false, baseline = new Map();
  const newId = () => crypto.randomUUID();
  const same = (a,b) => a?.text === b?.text && a?.url === b?.url;
  function readNotes() {
    const data = JSON.parse(localStorage.getItem(key) ?? '[]');
    if (!Array.isArray(data) || !data.every(note => note && typeof note.text === 'string' &&
        typeof note.url === 'string' && Number.isFinite(note.updated))) throw new Error();
    // Older notes have no ID. Two windows must assign the same ID before the first save.
    const byId = new Map();
    data.forEach((note, i) => {
      note.id ??= 'legacy-' + i;
      if (typeof note.id !== 'string' || byId.has(note.id)) throw new Error();
      byId.set(note.id, note);
    });
    return byId;
  }
  function snapshot() {
    baseline = new Map(records.map(note => [note.id, { ...note }]));
  }
  function mergeChanges() {
    const disk = readNotes();
    const remaining = new Set(baseline.keys());
    let conflict = false;
    for (const note of records) {
      remaining.delete(note.id);
      const before = baseline.get(note.id), other = disk.get(note.id);
      if (same(note, before) || same(note, other)) continue;
      if (!same(before, other)) {
        // Preserve both versions if another window edited the same note.
        note.id = newId();
        conflict = true;
      }
      disk.set(note.id, note);
    }
    for (const id of remaining) {
      if (same(disk.get(id), baseline.get(id))) disk.delete(id);
      else if (disk.has(id)) conflict = true;
    }
    const merged = [...disk.values()].sort((a,b) => b.updated - a.updated);
    localStorage.setItem(key, JSON.stringify(merged));
    // Keep the open editor and list stable. Reload remote changes on next mount.
    snapshot();
    return conflict;
  }
  function load(privateWindow) {
    records ??= [];
    if (privateWindow || storageError) return;
    try {
      const data = readNotes();
      records = [...data.values()];
      active = data.get(active?.id);
      snapshot();
    } catch { storageError = true; }
  }

  function webLink(url) {
    try {
      const parsed = new URL(url);
      if (['https:', 'http:'].includes(parsed.protocol) && !parsed.username && !parsed.password) return parsed;
    } catch { /* Internal or blank page */ }
    return null;
  }
  function blank() { return { id: newId(), text: '', url: '', updated: Date.now() }; }

  luxiTools.register('notes', 'Notes', (body, model) => {
    load(model.privateWindow);
    active ??= records[0] ?? blank();
    const layout = document.createElement('div');
    layout.id = 'notes-pad';
    layout.innerHTML = `
      <div class="notes-head">
        <input type="search" id="notes-search" aria-label="Search notes" placeholder="Search notes" autocomplete="off">
        <button type="button" id="notes-new">+ New</button>
      </div>
      <div id="notes-list" aria-label="Saved notes"></div>
      <div class="notes-sheet">
        <textarea id="notes-editor" maxlength="60000" aria-label="Note" placeholder="Write a note…" autocomplete="off" spellcheck="false"></textarea>
        <div id="notes-source">
          <button type="button" id="notes-link"></button>
          <button type="button" id="notes-unlink" title="Detach page" aria-label="Detach page">×</button>
        </div>
        <div class="notes-foot">
          <button type="button" id="notes-attach">Attach page</button>
          <span id="notes-count"></span>
          <button type="button" id="notes-remove">Delete</button>
        </div>
      </div>
      <div id="notes-status" role="status"></div>
      <button type="button" id="notes-undo">Undo deletion</button>`;
    body.append(layout);
    const part = id => layout.querySelector('#notes-' + id);
    const input = part('editor'), filter = part('search'), list = part('list');
    let pending = 0;
    function feedback(message = 'Saved on this device') {
      part('status').textContent = model.privateWindow ? 'Private · erased when this window closes' :
        storageError ? 'Storage unavailable. Changes stay in this window only.' : message;
    }
    function save() {
      clearTimeout(pending);
      if (!pending) return;
      let conflict = false;
      if (pending && !model.privateWindow && !storageError) {
        try { conflict = mergeChanges(); }
        catch { storageError = true; }
      }
      pending = 0;
      feedback(conflict ? 'Another window edited this note. Reopen Notes to see both changes.' :
        records.length ? 'Saved on this device' : 'Notes are stored locally');
    }
    function schedule() {
      clearTimeout(pending);
      feedback('Saving…');
      pending = setTimeout(save, 220);
    }
    function renderList() {
      const term = filter.value.toLowerCase().trim();
      list.replaceChildren();
      for (const note of records) {
        if (term && !(note.text + ' ' + note.url).toLowerCase().includes(term)) continue;
        const row = document.createElement('button');
        row.type = 'button';
        row.setAttribute('aria-pressed', String(note === active));
        const label = document.createElement('span');
        label.textContent = note.text.trim().split('\n')[0] || webLink(note.url)?.hostname || 'Untitled';
        const time = document.createElement('small');
        time.textContent = new Date(note.updated).toLocaleDateString(undefined, { day:'numeric', month:'short' });
        row.append(label, time);
        row.addEventListener('click', () => select(note));
        list.append(row);
      }
      if (!list.children.length && term) list.textContent = 'No matching notes';
    }
    function update(model) {
      const url = webLink(model.address);
      const link = webLink(active.url);
      part('attach').disabled = !url || url.href === active.url;
      part('attach').textContent = link ? 'Replace page' : 'Attach page';
      part('attach').title = url ? url.href : 'Open a webpage to attach it';
      part('source').hidden = !link;
      part('link').textContent = link?.hostname || '';
      part('link').title = link?.href || '';
      part('remove').disabled = !records.includes(active);
      part('undo').hidden = !removed;
      const count = active.text.trim().match(/\S+/g)?.length ?? 0;
      part('count').textContent = count + (count === 1 ? ' word' : ' words');
    }
    function select(note, focus = true) {
      active = note;
      input.value = active.text;
      renderList();
      update(state);
      if (focus) input.focus();
    }
    function edit() {
      records = records.filter(note => note !== active);
      active.text = input.value;
      active.updated = Date.now();
      if (active.text || active.url) records.unshift(active);
      renderList();
      update(state);
      schedule();
    }
    input.addEventListener('input', edit);
    input.addEventListener('blur', save);
    filter.addEventListener('input', renderList);
    part('new').onclick = () => { filter.value = ''; select(blank()); };
    part('attach').onclick = () => {
      const url = webLink(state.address);
      if (url) { active.url = url.href; edit(); save(); }
    };
    part('unlink').onclick = () => { active.url = ''; edit(); save(); };
    part('link').onclick = () => {
      const url = webLink(active.url);
      if (url) send('open-input', url.href);
    };
    part('remove').onclick = () => {
      if (!records.includes(active)) return;
      removed = active;
      records = records.filter(note => note !== active);
      select(records[0] ?? blank(), false);
      schedule();
      save();
    };
    part('undo').onclick = () => {
      if (!removed) return;
      records.unshift(removed);
      removed = null;
      filter.value = '';
      select(records[0]);
      schedule();
      save();
    };
    select(active);
    feedback(records.length ? 'Saved on this device' : 'Notes are stored locally');
    window.addEventListener('pagehide', save);
    return { update, dispose() { save(); window.removeEventListener('pagehide', save); } };
  });
})();
