'use strict';
(() => {
  const article = byId('reader-article');
  const copy = byId('reader-copy');
  const tools = byId('reader-tools');
  const styles = ['Sans', 'Serif', 'Mono'];
  const spacing = ['Compact', 'Regular', 'Open'];
  const positions = new Map();
  const prefs = { font: 0, leading: 1 };
  let page, minutes;

  function control(id, label, click) {
    const el = document.createElement('button');
    el.type = 'button';
    el.id = 'reading-' + id;
    el.title = el.textContent = label;
    el.addEventListener('click', click);
    tools.insertBefore(el, byId('reader-width'));
    return el;
  }
  const font = control('font', 'Typeface', () => cycle('font'));
  const leading = control('leading', 'Line spacing', () => cycle('leading'));
  const guide = control('guide', 'Line focus', () => {
    const ratio = readerContent.scrollTop / Math.max(1, readerRange());
    const on = reader.classList.toggle('reading-focus');
    readerContent.scrollTop = readerRange() * ratio;
    guide.setAttribute('aria-pressed', String(on));
    readerContent.focus({preventScroll:true});
  });
  guide.setAttribute('aria-pressed','false');

  const footer = document.createElement('div');
  footer.id = 'reading-footer';
  const start = document.createElement('button');
  start.type = 'button';
  start.textContent = '↑ Top';
  start.title = 'Return to the beginning';
  start.onclick = () => {
    readerContent.scrollTop = 0;
    readerContent.focus({preventScroll:true});
    progress();
  };
  const time = document.createElement('span');
  const seek = document.createElement('input');
  seek.type = 'range';
  seek.min = 0;
  seek.max = 100;
  seek.setAttribute('aria-label','Reading position');
  seek.oninput = () => {
    readerContent.scrollTop = readerRange() * seek.valueAsNumber / 100;
    progress();
  };
  footer.append(start, seek, time);
  reader.append(footer);

  function apply() {
    reader.dataset.typeface = styles[prefs.font];
    reader.style.setProperty('--reading-leading', [1.4,1.65,2][prefs.leading]);
    font.textContent = styles[prefs.font];
    leading.textContent = spacing[prefs.leading];
    font.setAttribute('aria-label','Change typeface, currently ' + font.textContent);
    leading.setAttribute('aria-label','Change line spacing, currently ' + leading.textContent);
  }
  function cycle(key) {
    const ratio = readerContent.scrollTop / Math.max(1, readerRange());
    prefs[key] = (prefs[key] + 1) % 3;
    apply();
    readerContent.scrollTop = readerRange() * ratio;
    progress();
    if (state && !state.privateWindow) {
      try { localStorage.setItem('luxi.typography',JSON.stringify(prefs)); } catch { /* Session only */ }
    }
  }
  function progress() {
    if (!page || !visible(reader)) return;
    const range = readerRange();
    const ratio = range > 0 ? Math.min(1, Math.max(0,readerContent.scrollTop / range)) : 1;
    const percent = Math.round(ratio * 100);
    seek.disabled = range <= 0;
    seek.value = percent;
    seek.style.setProperty('--read',percent+'%');
    const rest = Math.ceil(minutes * (1-ratio));
    time.textContent = rest ? percent + '% · ' + rest + ' min left' : '100% · Finished';
    if (range > 0) positions.set(page, ratio);
    updateReaderProgress();
  }
  readerContent.addEventListener('scroll',progress,{passive:true});
  new ResizeObserver(progress).observe(article);
  new MutationObserver(() => {
    if (!visible(reader)) {
      page = null;
      reader.classList.remove('reading-focus');
      guide.setAttribute('aria-pressed','false');
      return;
    }
    if (state && !state.privateWindow) {
      try {
        const cached = JSON.parse(localStorage.getItem('luxi.typography'));
        for (const key of Object.keys(prefs)) if ([0,1,2].includes(cached?.[key])) prefs[key] = cached[key];
      } catch { /* Use defaults */ }
    }
    apply();
    minutes = parseInt(byId('reader-meta').textContent,10) || 1;
    page = JSON.stringify([state?.focusedId,state?.address,copy.textContent.length]);
    readerContent.scrollTop = (positions.get(page) || 0) * readerRange();
    progress();
    if (positions.size > 64) positions.delete(positions.keys().next().value);
  }).observe(copy,{childList:true});
})();
