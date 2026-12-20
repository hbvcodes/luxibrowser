'use strict';

(() => {
  // The original stays in memory for undo. Export reads only the canvas containing
  // committed marks. Handles, crop shading and live strokes use separate layers.
  const paths = {
    focus: 'M8 3H5a2 2 0 0 0-2 2v3m13-5h3a2 2 0 0 1 2 2v3M3 16v3a2 2 0 0 0 2 2h3m13-5v3a2 2 0 0 1-2 2h-3M7 12a5 5 0 1 0 10 0a5 5 0 1 0-10 0',
    crop: 'M6 3v13a2 2 0 0 0 2 2h13M3 6h13a2 2 0 0 1 2 2v13',
    pen: 'm16 4 4 4M4 20l4.8-1 11.4-11.4a2 2 0 0 0 0-2.8l-1-1a2 2 0 0 0-2.8 0L5 15.2 4 20Z',
    arrow: 'M5 19 19 5M7.5 5H19v11.5',
    box: 'M6 4h12a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z',
    step: 'M3 12a9 9 0 1 1 18 0a9 9 0 1 1-18 0M10 10l2.5-2v8M10 16h5',
    redact: 'M5 5h10M4 19h12M3 9h18v6H3zM6 12h12',
    undo: 'M9 5 3 11l6 6M4 11h10a6 6 0 0 1 6 6v2',
    redo: 'm15 5 6 6-6 6m5-6H10a6 6 0 0 0-6 6v2',
    reset: 'M4 11a8 8 0 1 1 1.8 6.1M4 4v7h7',
    copy: 'M10 8h9a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-9a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2ZM4 16a1 1 0 0 1-1-1V5a2 2 0 0 1 2-2h10a1 1 0 0 1 1 1',
    save: 'M12 3v12m-5-5 5 5 5-5M4 16v3a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-3',
    close: 'M6 6l12 12M18 6 6 18'
  };
  const tools = [
    ['crop', 'Crop', 'C', 'Drag to select an area'],
    ['pen', 'Pen', 'P', 'Drag to draw'],
    ['arrow', 'Arrow', 'A', 'Drag towards a point of interest'],
    ['box', 'Outline', 'B', 'Drag to outline an area'],
    ['step', 'Numbered step', 'N', 'Click to place a numbered step'],
    ['redact', 'Redact', 'R', 'Drag to cover details with solid black']
  ];
  const inks = [['White', '#ffffff'], ['Coral', '#ff7a7e'], ['Gold', '#ffda75'], ['Mint', '#7ce7cb']];
  const weights = ['Fine', 'Medium', 'Heavy'];
  const clamp = (n, low, high) => Math.min(high, Math.max(low, n));
  const glyph = name => '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="' + paths[name] + '"/></svg>';

  const dialog = document.createElement('dialog');
  dialog.id = 'capture-editor';
  dialog.className = 'hidden';
  dialog.setAttribute('aria-labelledby', 'capture-title');
  dialog.innerHTML = `
    <div class="cap-head">
      <div class="cap-title"><span class="cap-logo">${glyph('focus')}</span>
        <h1 id="capture-title">Capture</h1><span id="capture-private" hidden>Private</span>
      </div>
      <div id="capture-output"></div>
    </div>
    <div id="capture-stage">
      <div id="capture-photo" tabindex="0" role="group" aria-label="Image editor" aria-describedby="capture-hint">
        <canvas id="capture-canvas"></canvas>
        <canvas id="capture-preview" aria-hidden="true"></canvas>
        <div id="capture-selection" aria-hidden="true">
          <i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i>
        </div>
      </div>
    </div>
    <div class="cap-info">
      <span id="capture-hint" role="status"></span><span id="capture-size"></span>
    </div>
    <div class="cap-toolbar liquid-glass-strong">
      <div id="capture-tools" role="group" aria-label="Markup tools"></div>
      <div id="capture-colors" role="group" aria-label="Ink"></div>
      <div id="capture-edits" role="group" aria-label="Edit history"></div>
    </div>`;
  document.body.append(dialog);

  const el = id => dialog.querySelector('#capture-' + id);
  const stage = el('stage');
  const photo = el('photo');
  const canvas = el('canvas');
  const preview = el('preview');
  const selection = el('selection');
  const ctx = canvas.getContext('2d', { alpha: false });
  const overlay = preview.getContext('2d');
  let session = null;
  let drag = null;
  let previewFrame = 0;
  const full = () => ({ x: 0, y: 0, w: canvas.width, h: canvas.height });
  const isFull = rect => rect.w === canvas.width && rect.h === canvas.height;

  function control(group, name, label, key, run, text = '') {
    const b = document.createElement('button');
    b.id = 'capture-' + name;
    b.type = 'button';
    b.title = label + (key ? ' (' + key + ')' : '');
    b.setAttribute('aria-label', label);
    if (paths[name]) b.innerHTML = glyph(name);
    if (text) b.append(text);
    b.addEventListener('click', () => {
      if (session?.image && !session.busy && !drag) run();
    });
    el(group).append(b);
    return b;
  }
  for (const [tool, name, key] of tools) control('tools', tool, name, key, () => select(tool));
  inks.forEach(([label, color], index) => {
    const b = control('colors', 'ink-' + index, label + ' ink', String(index + 1), () => chooseInk(index));
    b.style.setProperty('--cap-ink', color);
  });
  control('colors', 'weight', 'Stroke width', '', () => {
    session.weight = (session.weight + 1) % weights.length;
    if (!['pen', 'arrow', 'box'].includes(session.tool)) session.tool = 'pen';
    update();
  });
  control('edits', 'undo', 'Undo', 'Ctrl+Z', () => travel(-1));
  control('edits', 'redo', 'Redo', 'Ctrl+Shift+Z', () => travel(1));
  control('edits', 'reset', 'Reset capture', 'Ctrl+0', reset);
  control('output', 'copy', 'Copy image', 'Ctrl+C', () => output('copy'), 'Copy');
  control('output', 'save', 'Save PNG', 'Ctrl+S', () => output('save'), 'Save PNG');
  control('output', 'close', 'Close capture', 'Esc', () => close());

  function select(tool) {
    session.tool = tool;
    update();
  }
  function chooseInk(index) {
    session.ink = index;
    if (['crop', 'redact'].includes(session.tool)) session.tool = 'pen';
    update();
  }
  function update(message) {
    const s = session;
    if (!s?.image) return;
    for (const [tool] of tools) el(tool).setAttribute('aria-pressed', String(tool === s.tool));
    inks.forEach((_, i) => el('ink-' + i).setAttribute('aria-pressed', String(s.ink === i)));
    el('weight').style.setProperty('--cap-weight', (4 + s.weight * 3) + 'px');
    el('weight').title = 'Stroke width · ' + weights[s.weight];
    el('weight').setAttribute('aria-label', el('weight').title);
    for (const b of dialog.querySelectorAll('button')) b.disabled = s.busy;
    el('undo').disabled = s.busy || !s.cursor;
    el('redo').disabled = s.busy || s.cursor === s.history.length;
    el('reset').disabled = s.busy || !s.cursor || s.history[s.cursor - 1].kind === 'reset';
    el('hint').textContent = message || (s.tool === 'crop' && !isFull(s.crop)
      ? 'Drag to move · Double-click to restore full size'
      : tools.find(tool => tool[0] === s.tool)[3]);
    photo.style.cursor = s.busy ? 'wait' : 'crosshair';
    updateSelection(s.crop);
  }

  function updateSelection(rect) {
    const { x, y, w, h } = rect;
    const sx = 100 / canvas.width, sy = 100 / canvas.height;
    Object.assign(selection.style, {
      left: x * sx + '%', top: y * sy + '%', width: w * sx + '%', height: h * sy + '%'
    });
    selection.classList.toggle('cap-handles', session.tool === 'crop');
    selection.classList.toggle('cap-grid', drag?.kind === 'crop');
    selection.hidden = session.tool !== 'crop' && isFull(rect);
    el('size').textContent = w + ' × ' + h + ' px';
  }

  function resize() {
    if (!session?.image || !dialog.open) return;
    const scale = Math.min(1, (stage.clientWidth - 24) / canvas.width, (stage.clientHeight - 24) / canvas.height);
    if (scale <= 0) return;
    photo.style.width = Math.max(1, Math.round(canvas.width * scale)) + 'px';
    photo.style.height = Math.max(1, Math.round(canvas.height * scale)) + 'px';
    const ratio = Math.min(1, scale * devicePixelRatio, Math.sqrt(3200000 / (canvas.width * canvas.height)));
    preview.width = Math.max(1, Math.round(canvas.width * ratio));
    preview.height = Math.max(1, Math.round(canvas.height * ratio));
    overlay.setTransform(preview.width / canvas.width, 0, 0, preview.height / canvas.height, 0, 0);
    if (drag) paintPreview();
  }
  new ResizeObserver(resize).observe(stage);

  function bounds(a, b) {
    const x = clamp(Math.floor(Math.min(a.x, b.x)), 0, canvas.width - 1);
    const y = clamp(Math.floor(Math.min(a.y, b.y)), 0, canvas.height - 1);
    return { x, y, w: Math.max(1, Math.ceil(Math.max(a.x, b.x)) - x), h: Math.max(1, Math.ceil(Math.max(a.y, b.y)) - y) };
  }

  function draw(target, mark) {
    const { kind, a, b, ink, weight } = mark;
    const rect = bounds(a, b);
    if (kind === 'redact') {
      target.fillStyle = '#000000';
      target.fillRect(rect.x, rect.y, rect.w, rect.h);
      return;
    }
    target.lineCap = 'round';
    target.lineJoin = 'round';
    target.beginPath();
    if (kind === 'step') {
      const radius = Math.max(13, Math.round(Math.min(canvas.width, canvas.height) / 45));
      target.arc(a.x, a.y, radius, 0, Math.PI * 2);
      target.fillStyle = ink;
      target.fill();
      target.strokeStyle = '#050507bb';
      target.lineWidth = Math.max(1, radius / 10);
      target.stroke();
      target.fillStyle = '#050507';
      target.font = 'bold ' + radius + 'px Inter';
      target.textAlign = 'center';
      target.textBaseline = 'middle';
      target.fillText(String(mark.number), a.x, a.y, radius * 1.7);
      return;
    }
    if (kind === 'pen') {
      target.moveTo(a.x, a.y);
      for (const p of mark.points) target.lineTo(p.x, p.y);
      target.lineTo(b.x, b.y);
    } else if (kind === 'box') {
      target.roundRect(rect.x, rect.y, rect.w, rect.h, weight);
    } else if (kind === 'arrow') {
      const angle = Math.atan2(b.y - a.y, b.x - a.x);
      const head = Math.min(Math.hypot(b.y - a.y, b.x - a.x) * .55, Math.max(12, weight * 5));
      target.moveTo(a.x, a.y);
      target.lineTo(b.x, b.y);
      target.moveTo(b.x - head * Math.cos(angle - .55), b.y - head * Math.sin(angle - .55));
      target.lineTo(b.x, b.y);
      target.lineTo(b.x - head * Math.cos(angle + .55), b.y - head * Math.sin(angle + .55));
    }
    // A dark keyline keeps even white ink readable on a white page.
    target.lineWidth = weight + Math.max(1.5, weight * .4);
    target.strokeStyle = '#050507aa';
    target.stroke();
    target.lineWidth = weight;
    target.strokeStyle = ink;
    target.stroke();
  }

  function apply(action) {
    const s = session;
    if (action.kind === 'reset') {
      ctx.drawImage(s.image, 0, 0);
      s.crop = full();
      s.counter = 0;
    } else if (action.kind === 'crop') s.crop = action.rect;
    else {
      if (action.kind === 'step') s.counter++;
      draw(ctx, action);
    }
  }
  function commit(action) {
    const s = session;
    if (s.cursor >= 160) { update('Edit limit reached. Undo a mark or export.'); return; }
    s.history.splice(s.cursor, s.history.length, action);
    s.cursor++;
    apply(action);
    update();
  }
  function travel(change) {
    const s = session;
    const to = clamp(s.cursor + change, 0, s.history.length);
    if (to === s.cursor) return;
    s.cursor = to;
    apply({ kind: 'reset' });
    for (let i = 0; i < s.cursor; ++i) apply(s.history[i]);
    update();
  }
  function reset() {
    if (!el('reset').disabled) commit({ kind: 'reset' });
  }

  function point(event) {
    const r = photo.getBoundingClientRect();
    return {
      x: clamp((event.clientX - r.left) / r.width, 0, 1) * canvas.width,
      y: clamp((event.clientY - r.top) / r.height, 0, 1) * canvas.height
    };
  }
  function hit(p) {
    const { x, y, w, h } = session.crop;
    const radius = 9 * canvas.width / Math.max(1, photo.clientWidth);
    if (p.x < x - radius || p.x > x + w + radius || p.y < y - radius || p.y > y + h + radius) return 'new';
    const dx = Math.min(radius, w / 3), dy = Math.min(radius, h / 3);
    const hSide = Math.abs(p.x - x) <= dx ? 'w' : Math.abs(p.x - x - w) <= dx ? 'e' : '';
    const vSide = Math.abs(p.y - y) <= dy ? 'n' : Math.abs(p.y - y - h) <= dy ? 's' : '';
    return (vSide + hSide) || (isFull(session.crop) ? 'new' : 'move');
  }
  function cropFor(g) {
    if (g.edge === 'new') return bounds(g.a, g.b);
    const { x, y, w, h } = session.crop;
    const dx = Math.round(g.b.x - g.a.x), dy = Math.round(g.b.y - g.a.y);
    if (g.edge === 'move') return { x: clamp(x + dx, 0, canvas.width - w), y: clamp(y + dy, 0, canvas.height - h), w, h };
    const x0 = g.edge.includes('w') ? clamp(x + dx, 0, x + w - 1) : x;
    const y0 = g.edge.includes('n') ? clamp(y + dy, 0, y + h - 1) : y;
    const x1 = g.edge.includes('e') ? clamp(x + w + dx, x + 1, canvas.width) : x + w;
    const y1 = g.edge.includes('s') ? clamp(y + h + dy, y + 1, canvas.height) : y + h;
    return { x: x0, y: y0, w: x1 - x0, h: y1 - y0 };
  }
  function paintPreview() {
    previewFrame = 0;
    if (!drag) return;
    if (drag.kind === 'crop') updateSelection(cropFor(drag));
    else {
      overlay.clearRect(0, 0, canvas.width, canvas.height);
      draw(overlay, drag);
    }
  }
  function cancelDrag() {
    drag = null;
    cancelAnimationFrame(previewFrame);
    previewFrame = 0;
    overlay.clearRect(0, 0, canvas.width, canvas.height);
    if (session?.image) updateSelection(session.crop);
  }

  photo.addEventListener('pointerdown', e => {
    if (!session?.image || session.busy || drag || e.button !== 0) return;
    e.preventDefault();
    photo.focus({ preventScroll: true });
    if (e.isTrusted) photo.setPointerCapture(e.pointerId);
    const p = point(e);
    drag = {
      kind: session.tool, id: e.pointerId, a: p, b: p, points: [], edge: hit(p),
      ink: inks[session.ink][1], number: session.counter + 1,
      weight: Math.max(2, Math.round(Math.min(canvas.width, canvas.height) / 300)) * (session.weight + 1)
    };
    if (drag.kind !== 'crop') paintPreview();
  });
  photo.addEventListener('pointermove', e => {
    if (!session?.image || session.busy) return;
    if (!drag && session.tool === 'crop') {
      const edge = hit(point(e));
      photo.style.cursor = edge === 'new' ? 'crosshair' : edge === 'move' ? 'move' : edge + '-resize';
    }
    if (!drag || e.pointerId !== drag.id) return;
    drag.b = point(e);
    if (drag.kind === 'pen') {
      drag.points.push(drag.b);
      if (drag.points.length > 1024) drag.points = drag.points.filter((_, i) => i % 2 === 0);
    }
    if (!previewFrame) previewFrame = requestAnimationFrame(paintPreview);
  });
  photo.addEventListener('pointerup', e => {
    if (!drag || drag.id !== e.pointerId) return;
    const action = drag;
    action.b = point(e);
    cancelDrag();
    const tiny = Math.hypot(action.a.x - action.b.x, action.a.y - action.b.y) < 2;
    if (action.kind === 'crop') {
      const rect = cropFor(action);
      if (!tiny && rect.w >= 2 && rect.h >= 2) commit({ kind: 'crop', rect });
    } else if (!tiny || action.kind === 'step' || action.kind === 'pen') commit(action);
  });
  for (const type of ['pointercancel', 'lostpointercapture']) {
    photo.addEventListener(type, e => { if (drag?.id === e.pointerId) cancelDrag(); });
  }
  photo.addEventListener('dblclick', () => {
    if (session?.tool === 'crop' && !session.busy && !isFull(session.crop)) commit({ kind: 'crop', rect: full() });
  });

  function output(mode) {
    const s = session;
    if (!s?.image || s.busy || drag) return;
    const { x, y, w, h } = s.crop;
    s.busy = true;
    update(mode === 'copy' ? 'Copying…' : 'Saving…');
    try {
      const pixels = ctx.getImageData(x, y, w, h).data;
      new Uint8Array(s.buffer, 0, pixels.length).set(pixels);
      send('capture-export', { id: s.id, width: w, height: h, mode, ...(window.luxiHost ? {pixels} : {}) });
    } catch {
      s.busy = false;
      update('Could not prepare the image. Try a smaller crop.');
    }
  }

  function close(notify = true) {
    const s = session;
    if (!s || (notify && s.busy)) return;
    session = null;
    cancelDrag();
    s.image?.close();
    canvas.width = canvas.height = preview.width = preview.height = 0;
    if (dialog.open) dialog.close();
    show(dialog, false);
    host.releaseBuffer(s.buffer);
    if (notify) send('capture-close', { id: s.id });
    scheduleLayout();
  }
  dialog.addEventListener('cancel', e => { e.preventDefault(); close(); });

  if (window.luxiHost) host.addEventListener('message', ({data}) => {
    if(data.type!=='mac-capture') return;
    const buffer=new ArrayBuffer(Math.max(data.bytes,data.width*data.height*4));
    new Uint8Array(buffer).set(data.png);
    receiveCapture({getBuffer:()=>buffer,additionalData:data});
  });
  host.addEventListener('sharedbufferreceived', receiveCapture);
  async function receiveCapture(e) {
    const info = e.additionalData;
    if (info?.type !== 'luxi-capture') return;
    const buffer = e.getBuffer();
    if (session || !info.id || !ctx || !overlay || info.width * info.height * 4 > buffer.byteLength ||
        info.bytes < 33 || info.bytes > buffer.byteLength || (state?.focusedId && state.focusedId !== info.tab)) {
      host.releaseBuffer(buffer);
      send('capture-error', { id: info.id });
      return;
    }
    const s = session = {
      id: info.id, tab: info.tab, buffer, history: [], cursor: 0, busy: false,
      tool: 'crop', ink: 0, weight: 0, counter: 0
    };
    try {
      const png = new Blob([new Uint8Array(buffer, 0, info.bytes)], { type: 'image/png' });
      const image = await createImageBitmap(png);
      if (session !== s) { image.close(); return; }
      s.image = image;
      if (image.width !== info.width || image.height !== info.height) throw new Error('Capture size changed');
      closeMenus();
      canvas.width = image.width;
      canvas.height = image.height;
      apply({ kind: 'reset' });
      el('private').hidden = !info.privateWindow;
      update();
      show(dialog, true);
      dialog.showModal();
      resize();
      photo.focus({ preventScroll: true });
      send('capture-ready', { id: s.id });
      scheduleLayout();
    } catch {
      if (session === s) {
        close(false);
        send('capture-error', { id: s.id });
      }
    }
  }
  host.addEventListener('message', e => {
    const m = e.data;
    if (!session) return;
    if ((m.type === 'state' && m.data.focusedId !== session.tab) || m.type === 'prompt') close();
    else if (m.id === session.id) {
      if (m.type === 'capture-dismiss') close(false);
      else if (m.type === 'capture-resume') {
        session.busy = false;
        update(m.error);
        photo.focus({ preventScroll: true });
      }
    }
  });

  document.addEventListener('keydown', e => {
    const s = session;
    if (!s || !dialog.open) return;
    e.stopImmediatePropagation();
    if (e.key === 'Tab') return;
    if (e.key === 'Escape') {
      e.preventDefault();
      if (drag) cancelDrag();
      else close();
      return;
    }
    if (s.busy || drag || e.isComposing) return;
    const key = e.key.toLowerCase();
    if (e.ctrlKey && !e.altKey) {
      if (key === 'z') travel(e.shiftKey ? 1 : -1);
      else if (key === 'y') travel(1);
      else if (key === '0') reset();
      else if (key === 'c') output('copy');
      else if (key === 's' && !e.shiftKey) output('save');
      else return;
    } else if (!e.ctrlKey && !e.altKey && !e.metaKey) {
      const tool = tools.find(item => item[2].toLowerCase() === key);
      if (tool) select(tool[0]);
      else if (/^[1-4]$/.test(key)) chooseInk(Number(key) - 1);
      else if (key.startsWith('arrow') && s.tool === 'crop' && !isFull(s.crop)) {
        const { x, y, w, h } = s.crop;
        const distance = e.shiftKey ? 10 : 1;
        const dx = key === 'arrowright' ? distance : key === 'arrowleft' ? -distance : 0;
        const dy = key === 'arrowdown' ? distance : key === 'arrowup' ? -distance : 0;
        const rect = { x: clamp(x + dx, 0, canvas.width - w), y: clamp(y + dy, 0, canvas.height - h), w, h };
        if (rect.x !== x || rect.y !== y) commit({ kind: 'crop', rect });
      } else return;
    } else return;
    e.preventDefault();
  }, true);

  globalThis.luxiCapture = Object.freeze({ isOpen: () => dialog.open, close: () => close() });
})();
