const {contextBridge,ipcRenderer}=require('electron')
if(process.isMainFrame && location.protocol==='file:'){
  contextBridge.exposeInMainWorld('luxiHost',{
    postMessage:msg=>ipcRenderer.send('luxi',msg),
    addEventListener:(type,fn)=>{
      if(type==='message') ipcRenderer.on('model',(_,data)=>fn({data}))
    },
    releaseBuffer:()=>{}
  })
}
