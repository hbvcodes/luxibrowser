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
  function choose(mode){
    if(!choices.includes(mode))return;
    choice=mode;
    try { localStorage.setItem('luxi.theme',choice); } catch {}
    apply();
  }
  const bridge=window.luxiHost || window.chrome?.webview;
  if(window.luxiHost){
    const slot=document.getElementById('page-slot');
    const handle=document.createElement('div');
    handle.id='mac-divider';
    handle.role='separator';
    handle.ariaLabel='Resize split panes';
    handle.ariaOrientation='vertical';
    handle.tabIndex=0;
    handle.hidden=true;
    document.body.append(handle);
    let ratio=.5;
    function position(){
      const r=slot.getBoundingClientRect();
      Object.assign(handle.style,{left:(r.left+r.width*ratio-3)+'px',top:r.top+'px',height:r.height+'px'});
      handle.ariaValueNow=String(Math.round(ratio*100));
    }
    const resize=value=>bridge.postMessage({action:'resize-split',value});
    handle.onpointerdown=e=>handle.setPointerCapture(e.pointerId);
    handle.onpointermove=e=>{
      if(!handle.hasPointerCapture(e.pointerId))return;
      const r=slot.getBoundingClientRect();
      resize((e.clientX-r.left)/r.width);
    };
    handle.ondblclick=()=>resize(.5);
    handle.onkeydown=e=>{
      if(e.key==='ArrowLeft'||e.key==='ArrowRight')resize(ratio+(e.key==='ArrowLeft'?-.05:.05));
      if(e.key==='Escape')resize(0);
    };
    new ResizeObserver(position).observe(slot);
    bridge.addEventListener('message',({data})=>{
      if(data.type==='state'){
        handle.hidden=!data.data.macSplit;
        ratio=data.data.splitRatio;
        requestAnimationFrame(position);
      }
    });
  }
  bridge?.addEventListener('message',({data})=>{
    if(data.type==='theme-choice')choose(data.mode);
  });
  document.getElementById('luxi-theme').onclick=()=>choose(choices[(choices.indexOf(choice)+1)%choices.length]);
  media.addEventListener('change',apply);
  window.addEventListener('storage',read);
  read();
})();
