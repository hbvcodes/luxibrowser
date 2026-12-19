'use strict';
(() => {
  const bar=byId('find-bar'), input=byId('find-text'), count=byId('find-count');
  const matchCase=byId('find-case'), whole=byId('find-word');
  let timer;
  const pressed=el=>el.getAttribute('aria-pressed')==='true';
  function update(){
    clearTimeout(timer);
    count.textContent=input.value?'…':'';
    send('find-query',{text:input.value,matchCase:pressed(matchCase),whole:pressed(whole)});
  }
  for(const el of [matchCase,whole]) el.onclick=()=>{
    el.setAttribute('aria-pressed',String(!pressed(el)));
    update();
    input.focus();
  };
  input.oninput=()=>{clearTimeout(timer);timer=setTimeout(update,120);};
  for(const action of ['prev','next','close']) byId('find-'+action).onclick=()=>send('find-'+action);
  bar.addEventListener('keydown',e=>{
    if(e.isComposing) return;
    if(e.key==='Escape'||(e.key==='Enter' && e.target===input)){
      e.preventDefault(); e.stopPropagation();
      send(e.key==='Escape'?'find-close':e.shiftKey?'find-prev':'find-next');
    }
  });
  host.addEventListener('message',({data})=>{
    if(data.type==='find-show'){
      closeMenus();
      show(bar,true);
      input.focus(); input.select(); scheduleLayout();
    } else if(data.type==='find-hide'){
      clearTimeout(timer);
      show(bar,false);
      input.value=count.textContent='';
      scheduleLayout();
    } else if(data.type==='find-result' && visible(bar)){
      count.textContent=input.value?(data.count?data.index+' / '+data.count:'No results'):'';
      scheduleLayout();
    }
  });
})();
