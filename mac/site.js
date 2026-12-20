// This isolated preload has no privileged browser or account bridge.
const {ipcRenderer,contextBridge}=require('electron')
if(process.isMainFrame && /^https?:$/.test(location.protocol)){
  let dirty=false
  document.addEventListener('input',event=>{
    if(event.isTrusted&&!dirty){dirty=true;ipcRenderer.send('site-state','dirty')}
  },true)
  if(location.protocol==='https:'){
    // Preserve Chromium permission handling and the site's own click listeners.
    contextBridge.executeInMainWorld({func:()=>{
      if(typeof Notification!=='function')return
      window.Notification=new Proxy(Notification,{
        construct(target,args,receiver){
          const n=Reflect.construct(target,args,receiver)
          n.addEventListener('click',event=>{
            if(event.isTrusted)window.dispatchEvent(new Event('luxi-notification-activate'))
          })
          return n
        }
      })
    }})
    window.addEventListener('luxi-notification-activate',()=>{
      if(navigator.userActivation.isActive)ipcRenderer.send('site-state','notification-click')
    })
  }
}
if(process.isMainFrame && location.protocol==='https:'){
  globalThis.chrome ||= {}
  globalThis.chrome.webview={
    postMessage:action=>ipcRenderer.send('site-action',action),
    addEventListener:(_,fn)=>ipcRenderer.on('listing',(_,data)=>fn({data}))
  }
}
