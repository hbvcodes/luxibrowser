const assert=require('node:assert/strict')
module.exports=({chrome,app,tabs,run,win})=>{
 const fail=e=>{console.error(e);app.exit(1)}
 const wait=ms=>new Promise(r=>setTimeout(r,ms))
 const js=s=>chrome.executeJavaScript(s)
 async function until(fn,label){
   for(let i=0;i<100;i++){if(await fn())return;await wait(100)}
   throw Error('Timed out waiting for '+label)
 }
 setTimeout(()=>fail('Smoke timeout'),45000)
 chrome.on('console-message',(_,details)=>{if(details.level==='error')fail(details.message)})
 chrome.once('did-finish-load',async()=>{
  try {
   await until(()=>js('!!state?.speedDial'),'Speed Dial')
   run('panel','settings')
   await until(()=>js("byId('panel-results')?.innerText.includes('Export settings')"),'settings')
   await js("Array.from(byId('panel-results').querySelectorAll('button')).find(b=>b.innerText.includes('Startup and search')).click()")
   await until(()=>js("byId('panel-results')?.innerText.includes('Keep open for notifications')"),'notification setting')
   run('panel','performance')
   await until(()=>js("byId('panel-results')?.innerText.includes('Idle seconds')"),'memory controls')
   await js("hidePanel(true)")
   run('new');await wait(300)
   assert.equal(await js('state.tabs.length'),2)
   await js("document.getElementById('luxi-theme').click()")
   assert(await js("document.documentElement.classList.contains('luxi-light')"))
   run('downloads');await wait(300)
   assert(await js('state.downloadsPage'))
   run('panel','account');await wait(900)
   const account=tabs.at(-1).view.webContents
   await until(()=>account.executeJavaScript("!!window.luxiHost && !!document.getElementById('rememberBox') && !document.getElementById('rememberBox').hidden"),'account bridge')
   run('tab-switcher');await wait(300)
   assert(await js("!!document.querySelector('dialog[open]')"))
   run('switcher-select',tabs[0].instanceId)
   const server=require('node:http').createServer((req,res)=>{
     res.setHeader('Content-Type','text/html')
     res.end('<title>Luxi Test</title><article>'+('Test content. '.repeat(90))+'</article>')
   })
   await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve))
   const url='http://127.0.0.1:'+server.address().port+'/'
   run('navigate',url)
   const first=tabs[0]
   await until(()=>first.view.webContents.getTitle()==='Luxi Test','first page')
   assert.equal(first.view.webContents.getTitle(),'Luxi Test')
   assert(await first.view.webContents.executeJavaScript('!window.luxiHost && !window.require'))
   run('bookmark');run('open-input',url+'two')
   await until(()=>tabs.at(-1).view.webContents.getTitle()==='Luxi Test','second page')
   run('split',first.instanceId);await wait(200)
   assert(first.view.getBounds().width<win.getBounds().width*.6)
   assert(first.view.getBounds().width>150)
   run('mute');assert(tabs.at(-1).view.webContents.isAudioMuted())
   run('find');await wait(250)
   await js("byId('find-text').value='content';byId('find-text').dispatchEvent(new Event('input'))");await wait(600)
   await until(()=>js("byId('find-count').textContent.includes('90')"),'live find results')
   await js("byId('find-word').click();byId('find-text').value='conten';byId('find-text').dispatchEvent(new Event('input'))")
   await until(()=>js("byId('find-count').textContent==='No results'"),'whole word filter')
   run('find-close');run('reader');await wait(350)
   await until(()=>js("byId('reader-copy').textContent.includes('Test content')"),'reader')
   const sites=first.view.webContents.session
   const network=require('./network')
   const localProxy=require('node:http').createServer((req,res)=>res.end('test route '+req.url))
   await new Promise(resolve=>localProxy.listen(0,'127.0.0.1',resolve))
   await network.configure(sites,'http://127.0.0.1:'+localProxy.address().port)
   const target='http://luxi-network-test.invalid/fixture'
   assert.equal(await (await sites.fetch(target)).text(),'test route '+target)
   await network.configure(sites,'')
   localProxy.close()
   console.log('Browser session routed through local test proxy')
   server.close()
   console.log('Luxi macOS smoke passed',process.arch)
   app.exit(0)
  }catch(e){fail(e)}
 })
}
