// This isolated preload has no privileged browser or account bridge.
const {ipcRenderer}=require('electron')
if(process.isMainFrame && location.protocol==='https:'){
  globalThis.chrome ||= {}
  globalThis.chrome.webview={
    postMessage:action=>ipcRenderer.send('site-action',action),
    addEventListener:(_,fn)=>ipcRenderer.on('listing',(_,data)=>fn({data}))
  }
}
