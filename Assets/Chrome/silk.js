'use strict';

// Draw the intricate geometry once per size and palette. Animate a few threads
// and the light over that cached layer. Both canvases shrink when hidden.
globalThis.luxiSilk = (() => {
  const canvas = document.getElementById('silk');
  const out = canvas?.getContext('2d');
  if (!out) return { set() {}, destroy() {} };

  const still = matchMedia('(prefers-reduced-motion: reduce)');
  const sheet = document.createElement('canvas');
  const settings = { visible: false, style: 'silk', accent: '#FFFFFF', motion: true };
  const pointer = { x: 0, y: 0, targetX: 0, targetY: 0 };
  let w = 0, h = 0, unit = 1, frame = 0, previous = 0, time = 0;
  let destroyed = false, tint = '', light = '';
  let seed = 0;
  const random = () => (seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296;
  const color = (rgb, a) => 'rgba(' + rgb + ',' + a + ')';

  function halo(ctx, x, y, rx, ry, alpha, rgb = tint) {
    ctx.save();
    ctx.translate(x, y);
    ctx.scale(rx, ry);
    const glow = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
    glow.addColorStop(0, color(rgb, alpha));
    glow.addColorStop(.37, color(rgb, alpha * .42));
    glow.addColorStop(1, color(rgb, 0));
    ctx.fillStyle = glow;
    ctx.fillRect(-1, -1, 2, 2);
    ctx.restore();
  }

  function gleam(ctx, x, y, strength) {
    halo(ctx, x, y, 24 * unit, 24 * unit, .25 * strength);
    halo(ctx, x, y, 27 * unit, 1.3 * unit, .53 * strength, light);
    halo(ctx, x, y, 1.2 * unit, 8 * unit, .37 * strength, light);
    halo(ctx, x, y, 4 * unit, 4 * unit, strength, '255,255,255');
  }

  function dust(ctx, count) {
    for (let i = 0; i < count; i++) {
      const x = random(), y = random();
      const sparkle = Math.pow(random(), 4);
      const size = unit * (.55 + sparkle * 1.25);
      const edge = Math.min(1, 3 * Math.abs(x - .5) + Math.abs(y - .45));
      ctx.fillStyle = color(light, (.13 + sparkle * .53) * edge);
      ctx.fillRect(w * x, h * y, size, size);
    }
  }

  // Knots describe the seam (x, y), twist and fold in normalized coordinates.
  // Interpolating the section knots with cubic splines gathers light naturally
  // where many strands double back across the same area.
  const silk = [
    [-.100,  .690,  .084, -.150],
    [ .035,  .500,  .210,  .055],
    [ .147,  .520,  .060,  .043],
    [ .239,  .680, -.120,  .029],
    [ .435,  .851, -.103,  .071],
    [ .582,  .842, -.058,  .040],
    [ .746,  .710, -.011,  .073],
    [ .861,  .486,  .130,  .046],
    [ .963,  .427,  .188,  .049],
    [1.132,  .510,  .153, -.347]
  ];
  const veil = [
    [-.120,  .670,  .160,  .170],
    [ .042,  .617, -.120,  .079],
    [ .175,  .426,  .003,  .072],
    [ .334,  .614,  .066, -.032],
    [ .485,  .818, -.070, -.090],
    [ .745,  .688, -.060,  .074],
    [ .920,  .589,  .106,  .040],
    [1.140,  .803,  .060,  .150]
  ];

  function strand(ctx, sections, r, phase) {
    const fold = r * r;
    const curl = Math.sin(r * 3.7 + phase);
    const points = sections.map(([x, y, turn, bend], i) => [
      (x + .008 * curl * Math.cos(i * 1.8)) * w,
      (y + turn * r + bend * fold + .011 * curl * Math.sin(i * 2.3)) * h
    ]);
    ctx.beginPath();
    ctx.moveTo(...points[0]);
    for (let j = 1; j < points.length; j++) {
      const a = points[j - 2] || points[0], b = points[j - 1], c = points[j], d = points[j + 1] || c;
      ctx.bezierCurveTo(b[0] + (c[0] - a[0]) / 6, b[1] + (c[1] - a[1]) / 6,
        c[0] - (d[0] - b[0]) / 6, c[1] - (d[1] - b[1]) / 6, c[0], c[1]);
    }
    ctx.stroke();
  }

  function weave(ctx, sections, count, strength) {
    const fiber = ctx.createLinearGradient(0, 0, w, 0);
    for (const [offset, alpha] of [[0, .65], [.10, 1], [.29, .26], [.48, .15], [.63, .29], [.76, .45], [.93, 1], [1, .63]])
      fiber.addColorStop(offset, color(offset === .10 || offset === .93 ? light : tint, alpha));
    ctx.strokeStyle = fiber;
    for (let i = 0; i < count; i++) {
      const r = 2 * (i + .45 * random()) / count - 1;
      const brilliance = .5 + .5 * Math.cos(r * 9 + .4);
      ctx.globalAlpha = strength * (.09 + .21 * brilliance + .13 * random());
      ctx.lineWidth = unit * (.28 + .78 * random() ** 3);
      strand(ctx, sections, r, 0);
    }
    ctx.globalAlpha = 1;
  }

  function fabric(ctx) {
    halo(ctx, w * .055, h * .40, w * .33, h * .31, .125);
    halo(ctx, w * .92, h * .41, w * .29, h * .42, .13);
    halo(ctx, w * .55, h * .90, w * .49, h * .15, .08);
    weave(ctx, veil, 100, .40);
    weave(ctx, silk, 183, 1);
    halo(ctx, w * .179, h * .59, w * .115, h * .13, .102, light);
    halo(ctx, w * .857, h * .421, w * .129, h * .157, .121, light);
    gleam(ctx, w * .188, h * .579, .83);
    gleam(ctx, w * .857, h * .421, .72);
  }

  function orbit(ctx) {
    const cx = w * .57, radius = Math.max(h * .74, w * .65), cy = h * .71 + radius;
    halo(ctx, w * .84, h * .71, w * .55, h * .44, .1);
    halo(ctx, w * .18, h * .65, w * .27, h * .52, .061);
    // Accelerating falloff just above the planet's horizon.
    const limb = ctx.createRadialGradient(cx, cy, radius * .88, cx, cy, radius + h * .38);
    for (const [height, alpha] of [[0, .67], [.003, .39], [.025, .16], [.094, .08], [.38, 0]])
      limb.addColorStop((radius * .12 + h * height) / (radius * .12 + h * .38), color(light, alpha));
    limb.addColorStop(0, color(tint, .025));
    limb.addColorStop(Math.max(0, radius * .12 - unit) / (radius * .12 + h * .38), color(tint, .055));
    ctx.fillStyle = limb;
    ctx.fillRect(0, 0, w, h);

    // The atmosphere occludes stars and falls away into the night side.
    const interior = ctx.createRadialGradient(cx, cy, radius - h * .12, cx, cy, radius);
    interior.addColorStop(0, 'rgba(3,3,5,1)');
    interior.addColorStop(.84, 'rgba(8,8,11,.72)');
    interior.addColorStop(.99, 'rgba(8,8,11,.12)');
    interior.addColorStop(1, 'rgba(8,8,11,0)');
    ctx.fillStyle = interior;
    ctx.fillRect(0, h * .71, w, h * .29);

    const starX = w * .852;
    const starY = cy - Math.sqrt(radius ** 2 - (starX - cx) ** 2);
    halo(ctx, starX, starY, w * .19, h * .16, .30);
    halo(ctx, starX, starY, w * .125, h * .022, .29, light);
    gleam(ctx, starX, starY, 1);
    ctx.save();
    ctx.translate(w * .5, h * .6);
    ctx.rotate(-.21);
    const rings = ctx.createLinearGradient(-w * .53, 0, w * .53, 0);
    for (const [offset, alpha] of [[0, .5], [.14, .9], [.4, .07], [.62, .04], [.92, .8], [1, .6]])
      rings.addColorStop(offset, color(light, alpha));
    ctx.strokeStyle = rings;
    for (let i = 0; i < 22; i++) {
      const distance = .42 + i * .011 + .009 * random();
      ctx.lineWidth = unit * (i === 5 || i === 9 ? .89 : .48);
      ctx.globalAlpha = i === 5 || i === 9 ? .53 : .06 + random() * .22;
      ctx.beginPath();
      ctx.ellipse(0, 0, distance * w, distance * h * .52, 0, 0, Math.PI * 2);
      ctx.stroke();
    }
    ctx.globalAlpha = 1;
    for (let i = 0; i < 1250; ++i) {
      const t = random() * 2 * Math.PI;
      const d = .408 + random() * .245;
      const px = Math.cos(t) * d, py = Math.sin(t) * d * .52;
      const size = (.32 + random() * 1.12) * unit;
      ctx.fillStyle = color(light, Math.abs(px) * (.24 + random() * .57));
      ctx.fillRect(px * w, py * h, size, size);
    }
    ctx.restore();
    gleam(ctx, w * .83, h * .28, .8);
    gleam(ctx, w * .19, h * .33, .42);
    gleam(ctx, w * .24, h * .76, .97);
  }

  function paint() {
    sheet.width = w;
    sheet.height = h;
    const ctx = sheet.getContext('2d');
    if (!ctx) return;
    const channels = settings.accent.slice(1).match(/../g).map(v => parseInt(v, 16));
    tint = channels.map((v, i) => Math.round(.76 * v + [41, 47, 61][i])).join(',');
    light = channels.map((v, i) => Math.round(.38 * v + [146, 150, 158][i])).join(',');
    unit = Math.max(.65, Math.min(1.8, Math.sqrt(w * h / 800000)));
    seed = 1749;
    dust(ctx, settings.style === 'orbit' ? 630 : 240);
    if (settings.style === 'orbit') orbit(ctx);
    else fabric(ctx);
  }

  function draw() {
    const dx = pointer.x, dy = pointer.y;
    const x = w * (-.023 + .011 * dx + .010 * Math.sin(time * .18));
    const y = h * (-.035 + .018 * dy + .014 * Math.sin(time * .32));
    out.clearRect(0, 0, w, h);
    out.drawImage(sheet, x, y, w * 1.046, h * 1.07);
    if (settings.style === 'orbit') {
      const phase = -2.47 + time * .066;
      const u = w * .483 * Math.cos(phase), v = h * .251 * Math.sin(phase);
      gleam(out, x + 1.046 * (w * .5 + u * Math.cos(.21) + v * Math.sin(.21)),
        y + 1.07 * (h * .6 - u * Math.sin(.21) + v * Math.cos(.21)), 1);
    } else {
      out.save();
      out.translate(x, y);
      out.scale(1.046, 1.07);
      for (let i = 0; i < 9; ++i) {
        const wave = .895 * Math.sin(time * .16 + i * .76);
        out.strokeStyle = color(light, .071 + .043 * Math.cos(i * 2.83));
        out.lineWidth = .54 * unit;
        strand(out, silk, wave, .15 * dx + time * .24);
      }
      out.restore();
      halo(out, w * (.12 + .04 * Math.sin(time * .42) + dx * .028),
        h * (.5 + dy * .053), w * .15, h * .21, .067);
      halo(out, w * (.93 + .035 * Math.sin(time * .37) + dx * .018),
        h * (.52 + dy * .063), w * .13, h * .28, .07);
    }
  }

  function animate(now) {
    frame = requestAnimationFrame(animate);
    if (now - previous < 1000 / 20 - 1) return;
    const delta = Math.min(.1, (now - previous) / 1000);
    previous = now;
    time += delta;
    pointer.x += (pointer.targetX - pointer.x) * delta * 3;
    pointer.y += (pointer.targetY - pointer.y) * delta * 3;
    draw();
  }

  function refresh(force = false) {
    if (destroyed) return;
    cancelAnimationFrame(frame);
    frame = 0;
    const showing = settings.visible && settings.style !== 'plain' && !document.hidden;
    const width = showing && canvas.clientWidth, height = showing && canvas.clientHeight;
    if (!width || !height) {
      if (w) canvas.width = canvas.height = sheet.width = sheet.height = 1;
      w = h = 0;
      return;
    }
    const scale = Math.min(window.devicePixelRatio || 1, 1.5,
      4096 / Math.max(width, height), Math.sqrt(1600000 / (width * height)));
    const nextW = Math.max(1, Math.round(width * scale)), nextH = Math.max(1, Math.round(height * scale));
    if (force || w !== nextW || h !== nextH) {
      canvas.width = w = nextW;
      canvas.height = h = nextH;
      paint();
    }
    if (!settings.motion || still.matches) {
      time = pointer.x = pointer.y = pointer.targetX = pointer.targetY = 0;
    } else if (document.hasFocus()) {
      previous = performance.now();
      frame = requestAnimationFrame(animate);
    }
    draw();
  }

  function aim(event) {
    if (!frame) return;
    const box = canvas.getBoundingClientRect();
    if (!box.width || !box.height) return;
    pointer.targetX = Math.max(-1, Math.min(1, 2 * (event.clientX - box.left) / box.width - 1));
    pointer.targetY = Math.max(-1, Math.min(1, 2 * (event.clientY - box.top) / box.height - 1));
  }
  const update = () => refresh();
  const observer = new ResizeObserver(update);
  observer.observe(canvas);
  document.addEventListener('visibilitychange', update);
  window.addEventListener('focus', update);
  window.addEventListener('blur', update);
  window.addEventListener('pointermove', aim, { passive: true });
  still.addEventListener('change', update);
  return {
    set({ visible = settings.visible, style = settings.style, accent = settings.accent, motion = settings.motion } = {}) {
      if (destroyed) return;
      if (!['orbit', 'silk', 'plain'].includes(style)) style = 'silk';
      if (typeof accent !== 'string' || !/^#[a-f\d]{6}$/i.test(accent)) accent = '#FFFFFF';
      const force = style !== settings.style || accent !== settings.accent;
      if (!force && visible === settings.visible && motion === settings.motion) return;
      Object.assign(settings, { visible, style, accent, motion });
      refresh(force);
    },
    destroy() {
      if (destroyed) return;
      settings.visible = false;
      refresh();
      destroyed = true;
      observer.disconnect();
      document.removeEventListener('visibilitychange', update);
      window.removeEventListener('focus', update);
      window.removeEventListener('blur', update);
      window.removeEventListener('pointermove', aim);
      still.removeEventListener('change', update);
    }
  };
})();
