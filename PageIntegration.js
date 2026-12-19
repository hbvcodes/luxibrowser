// Runs in ordinary web documents. Never read or relay form values.
(() => {
  if (window.top !== window || !/^https?:$/.test(location.protocol) || window.__luxiPageReady) return;
  window.__luxiPageReady = true;
  let hint, timeout, invalidBatch = false;
  document.addEventListener('invalid', event => {
    const field = event.target;
    if (!field.matches?.('input,textarea,select') || !field.getClientRects().length) return;
    event.preventDefault();
    if (invalidBatch) return;
    invalidBatch = true;
    queueMicrotask(()=>invalidBatch=false);
    hint?.remove();
    clearTimeout(timeout);
    field.focus();
    const rect = field.getBoundingClientRect();
    const box = document.createElement('div');
    hint = box;
    box.setAttribute('role','alert');
    box.dataset.luxiValidation = '';
    box.textContent = field.validationMessage || 'Check this field.';
    box.style.cssText = 'all:initial;position:fixed;z-index:2147483647;max-width:min(300px,85vw);box-sizing:border-box;pointer-events:none;color:white;background:#101014f5;border:1px solid #ffffff40;box-shadow:0 12px 32px #0005;border-radius:14px;padding:11px 16px;font:500 13px/1.4 Inter,system-ui,sans-serif;overflow-wrap:anywhere';
    document.documentElement.append(box);
    box.style.left = Math.max(8, Math.min(rect.left,innerWidth-box.offsetWidth-8))+'px';
    box.style.top = Math.max(8, rect.bottom+box.offsetHeight+16>innerHeight ? rect.top-box.offsetHeight-8 : rect.bottom+8)+'px';
    const hide=()=>box.remove();
    field.addEventListener('input',hide,{once:true});
    field.addEventListener('blur',hide,{once:true});
    timeout=setTimeout(hide,5000);
  },true);

  if (location.protocol!=='https:' || !window.chrome?.webview) return;
  const bridge=window.chrome.webview;
  document.addEventListener('submit',event=>{
    if (!event.isTrusted || !navigator.userActivation.hasBeenActive) return;
    const form=event.target;
    if (form.querySelector('input[type=password]') &&
        form.querySelector('input[type=email],input[autocomplete=username],input[type=text],input:not([type])'))
      bridge.postMessage('luxi-login-form');
  },true);

  if (!['chromewebstore.google.com','chrome.google.com'].includes(location.hostname)) return;
  let installed=false,busy=false,scheduled=false;
  const action=document.createElement('button');
  action.type='button';
  action.dataset.luxiInstall='';
  action.style.cssText='cursor:pointer;background:#050507;color:white;padding:12px 24px;border-radius:40px;border:1px solid #ffffff50;font:600 14px Inter,system-ui,sans-serif;box-shadow:0 4px 15px #0003';
  action.onclick=event=>{
    if (!event.isTrusted || busy) return;
    event.preventDefault();
    event.stopPropagation();
    bridge.postMessage('luxi-install-listing');
  };
  let replaced;
  function update(){
    scheduled=false;
    if(!/\/(?:webstore\/)?detail\/(?:[^/]+\/)?[a-p]{32}\/?$/.test(location.pathname)){
      action.remove();
      if(replaced){replaced.hidden=false;replaced.style.removeProperty('display');}
      replaced=null;
      return;
    }
    const label=busy?'Checking…':installed?'Manage extension':'Add to Luxi';
    if(action.textContent!==label)action.textContent=label;
    action.disabled=busy;
    if (action.isConnected && replaced?.isConnected) return;
    const original=Array.from(document.querySelectorAll('button,[role=button]')).find(el=>
      el!==action && /^(?:add to (?:chrome|edge|microsoft edge)|install extension)$/i.test(el.textContent.trim()) && el.getClientRects().length);
    if(original){
      original.hidden=true;
      original.style.setProperty('display','none','important');
      replaced=original;
      action.style.position='static';
      original.after(action);
    }else if(!action.isConnected && document.body){
      action.style.cssText+=';position:fixed;top:84px;right:32px;z-index:2147483646';
      document.body.append(action);
    }
  }
  new MutationObserver(()=>{if(!scheduled){scheduled=true;requestAnimationFrame(update);}})
    .observe(document.documentElement,{childList:true,subtree:true});
  bridge.addEventListener('message',({data})=>{
    if(data.type!=='luxi-listing')return;
    installed=data.installed;
    busy=data.busy;
    update();
  });
  update();
})();
