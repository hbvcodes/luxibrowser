'use strict';
(() => {
  const dial = byId('view-speed-dial');
  const date = new Intl.DateTimeFormat(undefined, { weekday:'long', day:'numeric', month:'long' });
  let timer, last;
  const pad = v => String(v).padStart(2,'0');
  function paint() {
    clearTimeout(timer);
    if (!state?.home) return;
    const h = state.home;
    const active = !document.hidden && visible(dial) && !visible(palette) && !visible(entryModal) && !editorOpen();
    luxiSilk.set({visible:active, style:h.scene === 'wallpaper' ? 'plain' : h.scene, accent:h.accent, motion:h.motion});
    if (!active) return;
    const now = new Date(), hr = now.getHours(), twelve = h.clock === '12', logo = h.clock === 'off';
    const intro = state.privateWindow ? 'Private browsing' : h.name ?
      (hr < 12 ? 'Good morning, ' : hr < 18 ? 'Good afternoon, ' : 'Good evening, ') + h.name : '';
    byId('dial-time').textContent = logo ? intro || 'Luxi Browser' :
      (twelve ? hr % 12 || 12 : pad(hr)) + ':' + pad(now.getMinutes()) + (h.seconds ? ':' + pad(now.getSeconds()) : '');
    byId('dial-suffix').textContent = twelve ? (hr < 12 ? 'am' : 'pm') : '';
    byId('dial-date').textContent = (!logo && intro ? intro + '  ·  ' : '') + date.format(now);
    const interval = h.seconds && !logo ? 1000 : 60000;
    timer = setTimeout(paint, interval - Date.now() % interval + 10);
  }
  const observer = new MutationObserver(paint);
  for (const el of [dial,palette,entryModal]) observer.observe(el,{attributes:true,attributeFilter:['class']});
  document.addEventListener('visibilitychange', paint);
  globalThis.luxiHome = {paint, update(model) {
    const h = model.home, key = JSON.stringify(h);
    if (key !== last) {
      last = key;
      document.documentElement.style.setProperty('--accent',h.accent);
      show(byId('dial-logo'), h.clock === 'off');
      dial.dataset.clock = h.clock;
      show(byId('dial-links'), h.shortcuts && !model.privateWindow);
      paint();
    }
    byId('statusbar').classList.toggle('idle', model.status === 'Speed Dial' && !model.dialPane);
    for (const item of document.querySelectorAll('[data-command=capture-page]')) item.disabled = !model.isWebPage;
    if (model.focusDial) byId('dial-scroll').scrollTop = 0;
  }};
  const set = (key,choice) => send('home-setting',{key,choice});
  luxiTools.register('customize','Customize',(body,model) => {
    const picks = [];
    function group(label,key,items) {
      const title = document.createElement('h3');
      title.textContent = label;
      const row = document.createElement('div');
      row.className = 'studio-options ' + key;
      for (const [value,caption] of items) {
        const b = button(caption,()=>set(key,value),'studio-option');
        b.dataset.value = value;
        if (key === 'accent') b.style.backgroundColor = value;
        else b.textContent = caption;
        b.title = caption;
        row.append(b);
        picks.push([key,value,b]);
      }
      body.append(title,row);
    }
    group('Scene','scene',[['silk','Silk'],['orbit','Orbit'],['plain','Still']]);
    group('Light','accent',[['#FFFFFF','Pearl'],['#95DEFF','Ice'],['#BBABFF','Iris'],['#FFAACC','Rose'],['#FFC894','Amber'],['#84EAC2','Mint']]);
    group('Clock','clock',[['12','12 h'],['24','24 h'],['off','Logo']]);
    for (const [key,label] of [['seconds','Show seconds'],['motion','Animate scene'],['shortcuts','Speed Dial shortcuts']]) {
      if (key === 'shortcuts' && model.privateWindow) continue;
      const b = button(label,()=>set(key,!state.home[key]),'studio-switch');
      b.textContent = label;
      body.append(b);
      picks.push([key,true,b]);
    }
    const name = document.createElement('input');
    name.placeholder = 'Your name for greetings';
    name.setAttribute('aria-label', name.placeholder);
    name.maxLength = 36;
    name.addEventListener('input',()=>set('name',name.value));
    if (!model.privateWindow) body.append(name);
    const reset = button('Restore defaults',()=>set('reset',true),'store-button');
    reset.textContent = 'Restore defaults';
    body.append(reset);
    function update({home}) {
      for (const [key,value,b] of picks) {
        b.setAttribute('aria-pressed',String(home[key] === value));
        b.disabled = key === 'seconds' && home.clock === 'off' || key === 'motion' && (motion.matches || ['plain','wallpaper'].includes(home.scene));
      }
      if (document.activeElement !== name) name.value = home.name;
    }
    update(model);
    return {update};
  });
})();
