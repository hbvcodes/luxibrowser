'use strict';
(()=>{
  const media=matchMedia('(prefers-color-scheme: light)');
  const choices=['Dark','Light','System'];
  let choice='Dark';
  function apply(){
    const light=choice==='Light'||(choice==='System'&&media.matches);
    document.documentElement.classList.toggle('luxi-light',light);
    document.getElementById('theme-choice').textContent=choice;
    (window.chrome?.webview)?.postMessage({action:'theme',value:light});
  }
  function read(){
    try { choice=localStorage.getItem('luxi.theme')||'Dark'; } catch {}
    apply();
  }
  function choose(mode){
    if(!choices.includes(mode))return;
    choice=mode;
    try { localStorage.setItem('luxi.theme',choice); } catch {}
    apply();
  }
  const bridge=window.chrome?.webview;
  bridge?.addEventListener('message',({data})=>{
    if(data.type==='theme-choice')choose(data.mode);
  });
  document.getElementById('luxi-theme').onclick=()=>choose(choices[(choices.indexOf(choice)+1)%choices.length]);
  media.addEventListener('change',apply);
  window.addEventListener('storage',read);
  read();
})();
