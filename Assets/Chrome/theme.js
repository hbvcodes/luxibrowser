'use strict';
(()=>{
  const media=matchMedia('(prefers-color-scheme: light)');
  const choices=['Dark','Light','System'];
  if(window.luxiHost) document.documentElement.classList.add('mac');
  let choice='Dark';
  function apply(){
    const light=choice==='Light'||(choice==='System'&&media.matches);
    document.documentElement.classList.toggle('luxi-light',light);
    document.getElementById('theme-choice').textContent=choice;
    (window.luxiHost || window.chrome?.webview)?.postMessage({action:'theme',value:light});
  }
  function read(){
    try { choice=localStorage.getItem('luxi.theme')||'Dark'; } catch {}
    apply();
  }
  document.getElementById('luxi-theme').onclick=()=>{
    choice=choices[(choices.indexOf(choice)+1)%choices.length];
    try { localStorage.setItem('luxi.theme',choice); } catch {}
    apply();
  };
  media.addEventListener('change',apply);
  window.addEventListener('storage',read);
  read();
})();
