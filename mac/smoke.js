const assert=require('node:assert/strict')
module.exports=({chrome,app,tabs,run,win})=>{
 const fail=e=>{console.error(e);app.exit(1)}
 const wait=ms=>new Promise(r=>setTimeout(r,ms))
 const js=s=>chrome.executeJavaScript(s)
 setTimeout(()=>fail('Smoke timeout'),45000)
 chrome.on('console-message',(_,details)=>{if(details.level==='error')fail(details.message)})
 chrome.once('did-finish-load',async()=>{
  try {
   await wait(900)
   assert.equal(await js('state.speedDial'),true)
   run('new');await wait(300)
   assert.equal(await js('state.tabs.length'),2)
   await js("document.getElementById('luxi-theme').click()")
   assert(await js("document.documentElement.classList.contains('luxi-light')"))
   run('downloads');await wait(300)
   assert(await js('state.downloadsPage'))
   run('panel','account');await wait(900)
   const account=tabs.at(-1).view.webContents
   assert(await account.executeJavaScript("!!window.luxiHost && !document.getElementById('rememberBox').hidden"))
   run('tab-switcher');await wait(300)
   assert(await js("!!document.querySelector('dialog[open]')"))
   console.log('Luxi macOS smoke passed',process.arch)
   app.exit(0)
  }catch(e){fail(e)}
 })
}
