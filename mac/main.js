'use strict'
const {app,BrowserWindow,WebContentsView,ipcMain,session,safeStorage,dialog,clipboard,nativeImage,shell,Menu}=require('electron')
const fs=require('node:fs'),path=require('node:path'),{pathToFileURL}=require('node:url')
const {randomUUID:id}=require('node:crypto')
const smoke=process.argv.includes('--luxi-smoke')
if(smoke) app.setPath('userData',fs.mkdtempSync(path.join(app.getPath('temp'),'luxi-test-')))
const root=app.getPath('userData'),profile=path.join(root,'browser.json'),vault=path.join(root,'session')
const preload=path.join(__dirname,'preload.js')
const ui=path.join(__dirname,'Chrome','index.html'),account=path.join(__dirname,'Chrome','accounts','index.html')
const version=require('./package.json').version.split('-')[0]
const internal=['speed-dial','downloads','extensions','account'].map(n=>'luxi://'+n)
const [home,downloads,extensions,login]=internal
const web=url=>{try{return ['https:','http:'].includes(new URL(url).protocol)}catch{return false}}
const defaults={clock:'24',scene:'silk',accent:'#ffffff',motion:true,shortcuts:true,name:''}
function initial(){
  const dial=[['Wikipedia','www.wikipedia.org','wikipedia'],['Microsoft Learn','learn.microsoft.com','learn'],['GitHub','github.com','github'],['OpenStreetMap','www.openstreetmap.org','osm']]
  return {home:{...defaults},workspaces:['Personal'],history:[],bookmarks:[],reading:[],downloads:[],snapshots:[],permissions:{},dial:dial.map(([title,domain,site])=>({title,url:'https://'+domain+'/',site}))}
}
function write(file,bytes){
  fs.writeFileSync(file+'.tmp',bytes,{mode:0o600})
  fs.renameSync(file+'.tmp',file)
}
function readSession(){return fs.existsSync(vault)?safeStorage.decryptString(fs.readFileSync(vault)):null}
const prefs=require('./preferences')
function resolveInput(input,searchUrl){
  const raw=input.trim()
  if(internal.includes(raw)||web(raw)) return raw
  if(/^(localhost|[\w-]+(\.[\w-]+)+)(:\d+)?([/?#]|$)/i.test(raw))return 'https://'+raw
  const aliases={'!yt':'https://www.youtube.com/results?search_query=','!w':'https://en.wikipedia.org/wiki/Special:Search?search=','!gh':'https://github.com/search?q=','!maps':'https://www.google.com/maps/search/','!img':'https://www.google.com/search?tbm=isch&q='}
  const key=raw.split(' ')[0]
  return Object.hasOwn(aliases,key)?aliases[key]+encodeURIComponent(raw.slice(key.length).trim()):searchUrl.replace('{query}',()=>encodeURIComponent(raw))
}
const trusted={sandbox:true,contextIsolation:true,nodeIntegration:false,preload}
let regular,pendingURL,quitting=false,route=''
const network=require('./network')
app.on('before-quit',()=>{quitting=true})
function create(priv=false){
 const db=!priv&&fs.existsSync(profile)?{...initial(),...JSON.parse(fs.readFileSync(profile))}:initial()
 let settings=prefs.apply(db,prefs.exportSettings(db))
 const urlFor=input=>resolveInput(input,settings.SearchUrl)
 const partition=priv?'private-'+id():'persist:sites'
 const sites=session.fromPartition(partition)
 if(!priv)route=db.route||''
 const routing=network.configure(sites,route)
 const win=new BrowserWindow({width:1320,height:870,minWidth:745,minHeight:520,frame:false,backgroundColor:'#050507',webPreferences:{...trusted,partition:priv?'chrome-'+id():'persist:ui'}})
 const chrome=win.webContents
 const tabs=[],closed=[],jobs=new Map()
 let active,other,space=db.workspaces[0],layout,ready=false,light=false,site='',generation=0,actions=[],menus=[],prompt,search='',timer,atlas=0,ratio=.5
 const send=(type,fields={})=>{if(!chrome.isDestroyed())chrome.send('model',{type,...fields})}
 const lookup=k=>tabs.find(t=>t.instanceId===k)
 const current=()=>tabs.filter(t=>t.workspace===space)
 const describe=t=>({url:t.url,title:t.title,workspace:t.workspace,pinned:t.pinned,group:t.group,muted:t.muted,mode:t.mode,keep:t.keep,zoom:t.zoom,scroll:t.scroll})
 function save(){
   if(priv)return
   db.tabs=tabs.map(describe);db.current=tabs.indexOf(active)
   write(profile,JSON.stringify(db))
 }
 function position(){
   if(!layout)return
   const [x,y,w,h]=layout.rect.map(Math.round)
   for(const t of tabs){
     if(!t.view)continue
     const showing=(t===active||t===other)&&!layout.covered
     t.view.setVisible(showing)
     if(!showing)continue
     const top=Math.max(y,...layout.cuts.filter(([a,b,c,d])=>a<x+w&&a+c>x&&b<y+h&&b+d>y).map(([,b,,d])=>Math.round(b+d+3)))
     const divider=Math.round(w*ratio)
     t.view.setBounds({x:x+(t===other?divider+3:0),y:top,width:Math.max(1,other?(t===other?w-divider-3:divider-3):w),height:Math.max(1,y+h-top)})
   }
 }
 function render(focusDial=false){
   if(!active||!ready||win.isDestroyed())return
   const wc=active.view?.webContents,url=active.url
   const data={focusedId:active.instanceId,address:url,focusDial,macSplit:!!other,workspace:space,privateWindow:priv,fullscreen:win.isFullScreen(),
     workspaces:db.workspaces.map((name,index)=>({index,name,count:tabs.filter(t=>t.workspace===name).length})),
     tabs:current().map(t=>({...describe(t),id:tabs.indexOf(t),instanceId:t.instanceId,active:t===active,sleeping:web(t.url)&&!t.view,playing:t.view?.webContents.isCurrentlyAudible(),loading:t.view?.webContents.isLoading()})),
     dialId:url===home?active.instanceId:null,openDials:tabs.filter(t=>t.url===home).map(t=>t.instanceId),dial:db.dial.map((d,index)=>({...d,index,editable:true})),
     speedDial:url===home,downloadsPage:url===downloads,extensionStore:url===extensions,storeImportStatus:'',isWebPage:web(url),
     sidebar:settings.SidebarWidth,vertical:!!db.vertical,right:db.vertical==='right',columns:settings.DialColumns,splitRatio:ratio,google:settings.SearchUrl===prefs.google,home:db.dialWallpaper?{...db.home,scene:'wallpaper'}:db.home,status:active.title,
     loading:!!wc?.isLoading(),failed:!!active.failed,zoom:Math.round((wc?.getZoomFactor()||1)*100),bookmarked:db.bookmarks.some(b=>b.url===url),
     back:wc?.navigationHistory.canGoBack(),forward:wc?.navigationHistory.canGoForward()}
   send('state',{data});position()
   clearTimeout(timer);timer=setTimeout(save,500)
 }
 function hotkeys(wc){
   wc.on('before-input-event',(e,k)=>{
     if(k.type!=='keyDown')return
     const cmd=k.meta||k.control
     const key=k.key.toLowerCase()
     const action=key==='f11'?'fullscreen':cmd?(k.shift?{t:'recent',a:'atlas',s:'capture-page',l:'split',p:'palette',n:'private',y:'notes',' ':'tab-switcher'}:{t:'new',w:'close-current',l:'address',r:'reload',m:'mute',f:'find',j:'downloads',h:'history',d:'bookmark','=':'zoom-in','-':'zoom-out','0':'zoom-reset'})[key]:null
     if(action){e.preventDefault();run(action)}
     if(cmd&&/^[1-9]$/.test(key)){e.preventDefault();select(current()[key==='9'?current().length-1:Number(key)-1])}
   })
 }
 function discard(t){
   if(!t.view)return
   const view=t.view;t.view=null
   win.contentView.removeChildView(view);view.webContents.close()
 }
 function attach(t){
   if(t.view||(!web(t.url)&&t.url!==login))return
   const local=t.url===login
   const v=t.view=new WebContentsView({webPreferences:local?{...trusted,partition:'persist:accounts'}:{sandbox:true,nodeIntegration:false,contextIsolation:true,partition,preload:path.join(__dirname,'site.js')}})
   const wc=v.webContents
   win.contentView.addChildView(v);v.setVisible(false);hotkeys(wc)
   wc.setWindowOpenHandler(({url})=>{if(web(url))open(url);return {action:'deny'}})
   wc.on('will-navigate',(e,url)=>{if(local||!web(url))e.preventDefault()})
   wc.on('will-redirect',(e,url)=>{if(local||!web(url))e.preventDefault()})
   if(local){wc.loadFile(account);return}
   wc.on('ipc-message',(event,channel,action)=>{
     if(priv||channel!=='site-action'||event.senderFrame!==wc.mainFrame||t!==active)return
     const url=new URL(wc.getURL())
     if(url.protocol!=='https:')return
     if(action==='luxi-login-form'){
       ask('Save a login for '+url.origin+' in Luxi Account?',()=>{
         site=url.origin;pendingLogin=site
         const b=open(login)
         b?.view?.webContents.send('model',{type:'login'})
       },'',true)
     }
     if(action==='luxi-install-listing'&&['chromewebstore.google.com','chrome.google.com'].includes(url.host)){
       const key=url.pathname.match(/^\/(?:webstore\/)?detail\/(?:[^/]+\/)?([a-p]{32})\/?$/)?.[1]
       if(key)run('store-import',key)
     }
   })
   wc.setAudioMuted(!!t.muted)
   wc.once('did-finish-load',()=>{
     if(t.zoom)wc.setZoomFactor(t.zoom)
     if(Number.isFinite(t.scroll)&&t.scroll>0)wc.executeJavaScriptInIsolatedWorld(1810,[{code:'window.scrollTo(0,'+t.scroll+')'}]).catch(()=>{})
   })
   wc.on('focus',()=>{
     if(win.isVisible()&&t===other)send('dismiss-menus')
     else if(t!==active&&allowsNotifications(t)&&win.isFocused())select(t)
   })
   wc.on('dom-ready',()=>{t.dirty=false;t.capturing=false})
   wc.on('ipc-message',(event,channel,action)=>{
     if(channel!=='site-state'||event.senderFrame!==wc.mainFrame)return
     if(action==='dirty')t.dirty=true
     if(action==='notification-click'&&allowsNotifications(t)){win.show();win.focus();select(t)}
   })
   const update=()=>{if(t.view===v){t.title=wc.getTitle()||t.url;render()}}
   wc.on('page-title-updated',()=>setImmediate(update))
   wc.on('did-start-loading',()=>{t.failed=false;render()})
   wc.on('did-stop-loading',()=>{if(t.view!==v)return
     if(!priv&&web(wc.getURL())&&!t.failed)db.history=[{title:wc.getTitle()||t.url,url:t.url},...db.history.filter(b=>b.url!==t.url)].slice(0,10000)
     update()
   })
   for(const event of ['did-navigate','did-navigate-in-page'])wc.on(event,(_,url,main)=>{if(main!==false&&web(url)){t.url=url;render()}})
   wc.on('audio-state-changed',()=>render())
   wc.on('found-in-page',(_,r)=>{if(t===active&&!search.whole)send('find-result',{count:r.matches,index:r.activeMatchOrdinal})})
   wc.on('render-process-gone',()=>{if(t.view===v){discard(t);t.failed=true;render()}})
   wc.on('context-menu',(_,p)=>{
     const template=[{role:'copy'},{role:'paste'},{role:'selectAll'}]
     if(web(p.linkURL))template.unshift({label:'Open in new tab',click:()=>open(p.linkURL)},{label:'Compare side by side',click:()=>{other=open(p.linkURL,true);attach(other);render()}},{label:'Copy link',click:()=>clipboard.writeText(p.linkURL)})
     Menu.buildFromTemplate(template).popup({window:win})
   })
   routing.then(()=>{if(t.view===v)return wc.loadURL(t.url)}).catch(err=>{if(err.code!=='ERR_ABORTED'&&t.view===v){t.failed=true;render()}})
 }
 function select(t){
   if(!t||!tabs.includes(t))return
   if(active!==t){if(active)active.recent=Date.now();send('find-hide');other=null}
   active=t;t.recent=Date.now();space=t.workspace;attach(t);render(t.url===home)
   if(t.url===home)chrome.focus()
 }
 function open(url=home,background=false,extra={}){
   if(!web(url)&&!internal.includes(url)||priv&&url===login)return
   if(url===login){const found=tabs.find(t=>t.url===login);if(found){select(found);return found}}
   const t={workspace:space,recent:Date.now(),...extra,instanceId:id(),url,title:extra.title||({[home]:'Speed Dial',[login]:'Account',[downloads]:'Downloads',[extensions]:'Extensions'}[url]||url)}
   tabs.push(t)
   if(!background)select(t);else {if(ready)attach(t);render()}
   return t
 }
 function navigate(input){
   const url=urlFor(input)
   if(priv&&url===login)return
   if(web(url)&&web(active.url)&&active.view){active.view.webContents.loadURL(url).catch(()=>{});return}
   if(url===login)return open(url)
   discard(active);active.url=url;active.title=({[home]:'Speed Dial',[downloads]:'Downloads',[extensions]:'Extensions'})[url]||url
   active.failed=false;other=null;select(active)
 }
 function close(t){
   if(!t||!tabs.includes(t))return
   closed.unshift(describe(t));tabs.splice(tabs.indexOf(t),1);discard(t)
   if(other===t)other=null
   if(active===t){active=null;current().length?select(current().at(-1)):open()}else render()
 }
 function panel(title,rows,palette=false,help=''){
   actions=rows
   chrome.focus()
   send('panel',{data:{title,palette,help,generation:++generation,rows:rows.map(([title,,detail='',options],index)=>({title,index,detail,options:!!options}))}})
 }
 function ask(title,fn,initial='',confirmOnly=false){
   if(prompt)return
   prompt={id:id(),fn};chrome.focus();send('prompt',{id:prompt.id,title,label:title,initial,confirmOnly})
 }
 function library(key){
   const list=db[key]
   panel(key[0].toUpperCase()+key.slice(1),[['Clear '+key,()=>ask('Clear '+key+'?',()=>{db[key]=[];render()},'',true)],...list.map(b=>[b.title,()=>open(b.url),b.read?'Read · '+b.url:b.url,()=>{
     const remove=()=>{db[key]=db[key].filter(entry=>entry.url!==b.url);render();library(key)}
     panel(b.title,[
       ['Open in new tab',()=>open(b.url)],
       ...(web(active.url)?[['Compare in Split View',()=>{other=open(b.url,true);render()}]]:[]),
       ['Copy link',()=>clipboard.writeText(b.url)],
       ...(key==='history'?[]:[['Rename',()=>ask('Title',title=>{if(title.trim())b.title=title.trim();render();library(key)},b.title)]]),
       ...(key==='reading'?[[b.read?'Mark unread':'Mark read',()=>{b.read=!b.read;save();library(key)}]]:[]),
       ['Remove from '+key,remove]
     ],false,b.url)
   }])])
 }
 function toggle(t){if(t){t.muted=!t.muted;t.view?.webContents.setAudioMuted(t.muted);render()}}
 function tabList(){
   const items=tabs.map(t=>({...describe(t),id:t.instanceId,recent:t.recent||0,address:t.url,current:t===active,canCompare:t!==active&&t.workspace===space&&web(t.url)&&web(active.url)}))
   send('switcher-data',{items});send('atlas-data',{generation:atlas,tabs:items,workspaces:db.workspaces,current:active.instanceId,privateWindow:priv})
 }

 function allowsNotifications(tab){
   return !priv&&tab.view&&web(tab.url)&&db.permissions[new URL(tab.url).origin+' notifications']===true
 }
 function protectedTab(t){
   const wc=t.view?.webContents
   return !wc||t===active||t===other||!web(t.url)||t.keep||t.pinned||t.mode==='performance'||t.dirty||
      t.downloading||wc.isLoading()||wc.isCurrentlyAudible()||allowsNotifications(t)||t.capturing
 }
 async function unload(t){
   if(protectedTab(t))return
   const view=t.view
   try{
     const snapshot=await view.webContents.executeJavaScriptInIsolatedWorld(1811,[{
       code:"({scroll:window.scrollY,media:[...document.querySelectorAll('video,audio')].some(el=>!el.paused||el.srcObject)})"
     }])
     if(t.view!==view||protectedTab(t)||snapshot.media)return
     t.scroll=snapshot.scroll;t.zoom=view.webContents.getZoomFactor()
     discard(t);render()
   }catch{}
 }
 const sleeper=setInterval(()=>{
   for(const t of prefs.candidates(tabs,Date.now(),settings,protectedTab))void unload(t)
 },5000)
 function setPref(key,value,show){
   settings=prefs.apply(db,{...prefs.exportSettings(db),[key]:value})
   if(key==='WallpaperFit')wallpapers()
   render();show()
 }
 const togglePref=(key,title,show)=>[title,()=>setPref(key,!settings[key],show),settings[key]?'On':'Off']
 function numberPref(key,title,show){
   const [min,max]=prefs.ranges[key]
   return [title,()=>ask(title+' ('+min+'–'+max+')',value=>{
     const n=Number(value)
     if(Number.isInteger(n)&&n>=min&&n<=max)setPref(key,n,show)
     else panel('Invalid number',[['Back',show]],false,'Enter an integer from '+min+' to '+max+'.')
   },String(settings[key])),String(settings[key])]
 }
 function memoryPanel(){
   panel('Memory',[
     ...[['Low memory',2,45],['Balanced',6,120]].map(([name,cap,seconds])=>[name,()=>{
       settings.LowMemory=cap===2;settings.LiveCap=cap;settings.IdleSeconds=seconds;render();memoryPanel()
     },cap+' live tabs · '+seconds+' seconds']),
     numberPref('LiveCap','Live tab limit',memoryPanel),numberPref('IdleSeconds','Idle seconds',memoryPanel),
     ...tabs.filter(t=>web(t.url)).map(t=>[t.title,()=>t.view?unload(t):select(t),!t.view?'Sleeping · open':protectedTab(t)?'Protected':'Unload'])
   ],false,'Active, pinned, playing and protected tabs stay open. Unsaved form edits and downloads prevent automatic sleep.')
 }
 function startupPanel(){
   panel('Startup and search',[
     togglePref('RestoreSession','Restore previous session',startupPanel),
     togglePref('RestoreProtected','Reopen protected tabs',startupPanel),
     togglePref('BackgroundNotifications','Keep open for notifications',startupPanel),
     ...['Homepage','SearchUrl'].map(key=>[key==='Homepage'?'Homepage':'Search URL with {query}',()=>ask(key,value=>{
       try{setPref(key,value.trim(),startupPanel)}
       catch{panel('Invalid address',[['Back',startupPanel]],false,'Use a valid web address. Search requires HTTPS and {query}.')}
     },settings[key]),settings[key]||'Speed Dial']),
     ['Use Google',()=>setPref('SearchUrl',prefs.google,startupPanel)]
   ])
 }
 function wallpapers(){
   const load=key=>{
     if(priv||!db[key])return ''
     try{return 'data:image/jpeg;base64,'+fs.readFileSync(path.join(root,key+'.jpg')).toString('base64')}catch{return ''}
   }
   send('appearance',{dial:load('dialWallpaper'),frame:load('frameWallpaper'),fit:settings.WallpaperFit})
 }
 async function chooseWallpaper(key){
   const pick=await dialog.showOpenDialog(win,{properties:['openFile'],filters:[{name:'Images',extensions:['jpg','jpeg','png','webp']}]})
   if(pick.canceled)return
   const file=pick.filePaths[0]
   if(fs.statSync(file).size>25000000)throw Error('Choose an image smaller than 25 MB.')
   let image=nativeImage.createFromPath(file)
   if(image.isEmpty())throw Error('Could not decode this image.')
   if(image.getSize().width>2560)image=image.resize({width:2560})
   write(path.join(root,key+'.jpg'),image.toJPEG(90));db[key]=true
   render();wallpapers();appearancePanel()
 }
 function appearancePanel(){
   const rows=[numberPref('SidebarWidth','Sidebar width',appearancePanel),numberPref('DialColumns','Speed Dial columns',appearancePanel)]
   if(!priv)for(const [key,title] of [['dialWallpaper','Speed Dial'],['frameWallpaper','Browser frame']]){
     rows.push([title+' wallpaper',()=>chooseWallpaper(key),'Choose image'])
     if(db[key])rows.push(['Remove '+title+' wallpaper',()=>{
       db[key]=false;fs.rmSync(path.join(root,key+'.jpg'),{force:true});render();wallpapers();appearancePanel()
     }])
   }
   for(const mode of prefs.choices.WallpaperFit)rows.push([mode,()=>setPref('WallpaperFit',mode,appearancePanel),settings.WallpaperFit===mode?'Selected':'Wallpaper sizing'])
   panel('Appearance',rows)
 }
 async function importSettings(){
   const pick=await dialog.showOpenDialog(win,{properties:['openFile'],filters:[{name:'Luxi settings',extensions:['json']}]})
   if(pick.canceled)return
   const file=pick.filePaths[0]
   if(fs.statSync(file).size>65536)throw Error('Settings file is too large.')
   const next=prefs.parse(JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,'')))
   ask('Import settings? Search address: '+next.SearchUrl+' · Home: '+(next.Homepage||'Speed Dial'),()=>{
     settings=prefs.apply(db,next);render();wallpapers();showPanel('settings')
   },'',true)
 }
 async function exportSettings(){
   const target=await dialog.showSaveDialog(win,{defaultPath:'Luxi-settings.json'})
   if(!target.canceled)fs.writeFileSync(target.filePath,JSON.stringify(prefs.exportSettings(db),null,2))
 }
 function siteControls(){
   if(!web(active.url))return []
   const origin=new URL(active.url).origin
   const permissions=Object.keys(db.permissions).filter(key=>key.startsWith(origin+' '))
   return permissions.map(key=>[key.slice(origin.length+1),()=>{delete db.permissions[key];save();showPanel('site-controls')},(db.permissions[key]?'Allowed':'Blocked')+' · Reset'])
 }
 function networkPanel(note){
   if(priv)return
   panel('VPN and proxy',[
     ['Open Browsec',async()=>{
       const target=['/Applications/Browsec.app','/Applications/Browsec VPN.app'].find(p=>fs.existsSync(p))
       if(!target)return open('https://browsec.com/en/vpn-mac')
       const error=await shell.openPath(target)
       if(error)throw Error(error)
     },'Mac desktop client'],
     ['Check public IP and location',()=>open('https://browsec.com/en/what-is-my-ip'),'Browsec'],
     ['Set browser proxy',()=>ask('Trusted HTTPS, SOCKS5 or local HTTP endpoint',async value=>{
       const proxy=network.endpoint(value.trim())
       await network.configure(sites,proxy)
       db.route=route=proxy;save();networkPanel('Proxy configured. Check your public IP. Reopen private windows to apply.')
     },route)],
     ['Use system routing',async()=>{await network.configure(sites,'');db.route=route='';save();networkPanel()}]
   ],false,note||(route?'Browser proxy configured. ':'System routing. ')+'Use the desktop VPN for device-wide routing. The Browsec extension requires Chrome APIs unavailable in this host. A browser proxy only routes website requests.')
 }
 function showPanel(key){
   if(key==='credentials'&&!priv)return panel('Passwords and passkeys',[
     ['Saved logins',()=>showPanel('account'),'Luxi Account'],
     ['Open Apple Passwords',()=>shell.openPath('/System/Applications/Passwords.app').then(error=>{if(error)panel('Passwords',[],false,'Open Passwords in macOS System Settings.')}) ,'Manage passkeys on macOS']
   ])
   if(key==='account'){if(web(active.url))site=new URL(active.url).origin;return open(login)}
   if(key==='downloads')return open(downloads)
   if(['bookmarks','history','reading'].includes(key))return library(key)
   if(key==='updates')return run('updates')
   if(key==='workspaces')return panel('Workspaces',[['New workspace',()=>run('new-workspace')],...db.workspaces.map((name,index)=>[name,()=>run('workspace',index)])])
   if(key==='performance')return memoryPanel()
   if(key==='site-controls')return panel('Site controls',[
     ['Mute or unmute',()=>toggle(active)],
     ...tabs.filter(t=>t.view?.webContents.isCurrentlyAudible()).map(t=>[t.title,()=>select(t),'Playing audio']),
     ['Picture in picture',()=>{if(web(active.url))return active.view.webContents.executeJavaScriptInIsolatedWorld(1810,[{code:"document.querySelector('video')?.requestPictureInPicture().then(()=>true)"}],true)}],
     ...siteControls(),['Reset all permissions',()=>{db.permissions={};save()}],
     ['Clear website data',()=>ask('Clear website cookies and storage?',()=>sites.clearStorageData(),'',true)]])
   const rows=[['Account',()=>showPanel('account')],['Check for updates',()=>run('updates'),version],
     ...['Light','Dark','System'].map(mode=>[mode+' mode',()=>send('theme-choice',{mode}),'Browser appearance']),
     ['Tabs',()=>{db.vertical=({left:'right',right:''})[db.vertical]??'left';render()},db.vertical||'Top'],
     ['Appearance and wallpaper',()=>appearancePanel()],
     ['Memory and sleeping tabs',()=>memoryPanel()],
     ['Startup and search',()=>startupPanel()],
     ...(!priv?[['VPN and proxy',()=>networkPanel()]]:[]),
     ...(!priv?[['Import settings',()=>importSettings()],['Export settings',()=>exportSettings()]]:[]),
     ['Customize Speed Dial',()=>{open();send('tool',{key:'customize',payload:{...db.home,home:db.home}})}],
     ['Save session snapshot',()=>ask('Snapshot name',name=>{db.snapshots.unshift({name,tabs:tabs.map(describe)});save()},new Date().toLocaleDateString())],
     ...db.snapshots.map(s=>[s.name,()=>{for(const t of s.tabs)open(t.url,true,t);render()},'Restore snapshot']),
     ['Default browser',()=>{app.setAsDefaultProtocolClient('http');app.setAsDefaultProtocolClient('https')}],
     ['Help and shortcuts',()=>run('palette')]]
   panel(key==='help'?'Help':'Settings',rows.filter(([title])=>!priv||!['Account','Default browser','Check for updates'].includes(title)))
 }
 async function dispatch(a,v){
   const t=active,wc=t?.view?.webContents
   switch(a){
    case 'theme':light=v;for(const b of tabs)if(b.url===login)b.view?.webContents.send('model',{type:'theme',light});return
    case 'ready':ready=true;wallpapers();render(t.url===home);if(!priv&&db.version!==version){
      if(db.version)send('receipt',{version,beta:true,success:true,previous:db.version})
      db.version=version;save()
    }return
    case 'layout':layout=v;return position()
    case 'close':return win.close()
    case 'maximize':return win.isMaximized()?win.unmaximize():win.maximize()
    case 'minimize':return win.minimize()
    case 'fullscreen':return win.setFullScreen(!win.isFullScreen())
    case 'new':return open()
    case 'private':return create(true)
    case 'close-current':return close(t)
    case 'close-tab':return close(lookup(v))
    case 'switch-tab':return select(lookup(v))
    case 'toggle-mute':return toggle(lookup(v))
    case 'mute':return toggle(t)
    case 'navigate':case 'dial-navigate':return navigate(v)
    case 'open-input':case 'dial-background':return open(urlFor(v),a==='dial-background')
    case 'home':return navigate(settings.Homepage||home)
    case 'address':chrome.focus();return send('focus-address')
    case 'back':return wc?.navigationHistory.goBack()
    case 'forward':return wc?.navigationHistory.goForward()
    case 'reload':case 'restore':return !wc?select(t):wc.isLoading()?wc.stop():wc.reload()
    case 'zoom-in':case 'zoom-out':case 'zoom-reset':if(wc)wc.setZoomFactor(t.zoom=a==='zoom-reset'?1:Math.min(3,Math.max(.3,wc.getZoomFactor()+(a==='zoom-in'?.1:-.1))));break
    case 'suggest':return send('suggestions',{ticket:v.ticket,items:[...db.bookmarks,...db.history].filter(b=>(b.title+b.url).toLowerCase().includes(v.query.toLowerCase())).slice(0,8)})
    case 'move-tab':case 'move-dial':{
      const list=a==='move-tab'?tabs:db.dial
      const idx=k=>list.findIndex(b=>(b.instanceId||b.url)===k)
      const i=idx(v.from),j=idx(v.to)
      if(i>=0&&j>=0)list.splice(j,0,...list.splice(i,1));break
    }
    case 'home-setting':if(v.key==='reset')db.home={...defaults};else db.home[v.key]=v.choice;break
    case 'add-shortcut':return ask('Website address',s=>{const url=urlFor(s);if(web(url)){db.dial.push({url,title:new URL(url).hostname});render()}})
    case 'new-workspace':return ask('Workspace name',s=>{if(s&&!db.workspaces.includes(s)){db.workspaces.push(s);space=s;open()}})
    case 'workspace':space=db.workspaces[v];return current().length?select(current()[0]):open()
    case 'recent':{const b=closed.shift();if(b)open(b.url,false,b);return}
    case 'bookmark':case 'save-reading':{
      if(!web(t.url)||priv)return
      const list=a==='bookmark'?db.bookmarks:db.reading
      const i=list.findIndex(b=>b.url===t.url)
      if(i<0)list.unshift({title:t.title,url:t.url});else if(a==='bookmark')list.splice(i,1)
      break
    }
    case 'network':return networkPanel()
    case 'panel':return showPanel(v)
    case 'history':case 'downloads':return showPanel(a)
    case 'notes':chrome.focus();return send('tool',{key:'notes',payload:{url:t.url,title:t.title}})
    case 'palette':return panel('Commands',[
      ['Balance panes',()=>{ratio=.5;render()}],['Exit split view',()=>{other=null;render()}],
      ['Copy as Markdown',()=>clipboard.writeText('['+t.title+']('+t.url+')')],
      ['Copy clean link',()=>{const u=new URL(t.url);for(const k of [...u.searchParams.keys()])if(/^(utm_|gclid|fbclid)/i.test(k))u.searchParams.delete(k);clipboard.writeText(u.href)}],
      ...['new','private','tab-switcher','atlas','split','reader','notes','capture-page','find','recent','fullscreen','mute','bookmark','extensions-store','whats-new'].map(k=>[k.replaceAll('-',' '),()=>run(k)]),
      ...['account','settings','downloads','bookmarks','reading','history','performance','workspaces','updates'].map(k=>[k,()=>showPanel(k)]),
      ...tabs.map(b=>[b.title,()=>select(b),b.workspace])],true)
    case 'run-row':if(v.generation===generation)return actions[v.index]?.[v.options?3:1]?.();return
    case 'prompt-result':if(prompt?.id===v.id){const fn=prompt.fn;prompt=null;if(v.answer!==null)return fn(v.answer)}return
    case 'tab-menu':case 'dial-menu':{
      const b=lookup(v.id)
      menus=b?[
        ['Duplicate',()=>open(b.url)],['Copy address',()=>clipboard.writeText(b.url)],['Mute or unmute',()=>toggle(b)],
        [b.pinned?'Unpin':'Pin',()=>{b.pinned=!b.pinned;tabs.splice(tabs.indexOf(b),1);b.pinned?tabs.unshift(b):tabs.push(b);render()}],
        [b.keep?'Allow tab sleep':'Keep running in background',()=>{b.keep=!b.keep;render()}],
        ...['default','saver','performance'].map(mode=>['Resource mode · '+mode,()=>{b.mode=mode;render()},(b.mode||'default')===mode?'✓':'']),
        ['Group',()=>ask('Group name',s=>{b.group=s;render()},b.group||'')],
        ['Open in Split View',()=>run('split',b.instanceId)],['Close others',()=>current().filter(x=>x!==b&&!x.pinned).forEach(close)],
        ...db.workspaces.filter(s=>s!==space).map(s=>['Move to '+s,()=>{b.workspace=s;select(b)}]),['Close',()=>close(b)]
      ]:[['Remove shortcut',()=>{db.dial.splice(v.index,1);render()}]]
      menus.generation=v.generation
      return send('tab-menu',{generation:v.generation,items:menus.map(([title],index)=>({title,index,children:[]}))})
    }
    case 'run-menu':if(v.generation===menus.generation)return menus[v.index]?.[1]();return
    case 'resize-split':
      if(v===0)other=null
      else if(Number.isFinite(v))ratio=Math.max(.2,Math.min(.8,v))
      break
    case 'split':{
      if(other&&!v){active=other;other=t;break}
      const candidates=current().filter(b=>b!==t&&web(b.url))
      if(!web(t.url)||!candidates.length)return panel('Split View',[],false,'Open two websites in this workspace to compare them.')
      if(!v)return panel('Split View',candidates.map(b=>[b.title,()=>run('split',b.instanceId)]))
      other=candidates.find(b=>b.instanceId===v);if(other)attach(other);break
    }
    case 'tab-switcher':chrome.focus();send('switcher-show');return tabList()
    case 'switcher-close':if(!lookup(v)?.pinned)close(lookup(v));return tabList()
    case 'switcher-select':send('switcher-hide');return select(lookup(v))
    case 'atlas':chrome.focus();send('atlas-show',{generation:++atlas});tabList()
      if(!priv)for(const b of current().filter(b=>b.view&&web(b.url)).slice(0,10)){
        const image=await b.view.webContents.capturePage()
        send('atlas-preview',{generation:atlas,id:b.instanceId,image:image.resize({width:320}).toDataURL()})
      }return
    case 'atlas-open':case 'atlas-compare':send('atlas-hide',{generation:atlas});return a==='atlas-open'?select(lookup(v.id)):run('split',v.id)
    case 'atlas-close-tab':close(lookup(v.id));return tabList()
    case 'atlas-move':if(v.destination){
      if(!db.workspaces.includes(v.destination))db.workspaces.push(v.destination)
      for(const b of tabs)if(v.ids.includes(b.instanceId))b.workspace=v.destination
      select(active);tabList()
    }return
    case 'find':if(wc&&web(t.url)){chrome.focus();send('find-show')}return
    case 'find-close':
      send('find-hide')
      if(search.whole&&wc&&web(t.url))await require('./find')(wc,'clear',{})
      search=''
      return wc?.stopFindInPage('clearSelection')
    case 'find-query':case 'find-next':case 'find-prev':
      if(!wc||!web(t.url))return
      if(a==='find-query'){
        if(search.whole&&!v.whole)await require('./find')(wc,'clear',{})
        search=v
      }
      if(search.whole){
        wc.stopFindInPage('clearSelection')
        const result=await require('./find')(wc,a,search)
        if(active===t)send('find-result',result)
        return
      }
      if(search.text)wc.findInPage(search.text,{matchCase:search.matchCase,forward:a!=='find-prev',findNext:a==='find-query'})
      else wc.stopFindInPage('clearSelection')
      return
    case 'reader':if(web(t.url)&&wc){
      const text=await wc.executeJavaScript("(document.querySelector('article,main')||document.body).innerText.slice(0,500000)")
      if(active===t&&typeof text==='string'){chrome.focus();send('reader',{title:t.title,text})}
    }return
    case 'capture-page':if(web(t.url)&&wc){
      const image=await wc.capturePage()
      const png=image.toPNG(),width=png.readUInt32BE(16),height=png.readUInt32BE(20)
      if(width*height>20000000)throw Error('Capture too large')
      chrome.focus();send('mac-capture',{png,width,height,bytes:png.length,id:id(),tab:t.instanceId})
    }return
    case 'capture-export':{
      const pixels=Buffer.from(v.pixels)
      for(let i=0;i<pixels.length;i+=4){const r=pixels[i];pixels[i]=pixels[i+2];pixels[i+2]=r}
      const image=nativeImage.createFromBitmap(pixels,{width:v.width,height:v.height})
      if(v.mode==='copy')clipboard.writeImage(image)
      else {const d=await dialog.showSaveDialog(win,{defaultPath:'Luxi.png'});if(!d.canceled)fs.writeFileSync(d.filePath,image.toPNG())}
      return send('capture-dismiss',{id:v.id})
    }
    case 'downloads-refresh':return transfers()
    case 'downloads-clear':db.downloads=db.downloads.filter(b=>b.running);return transfers()
    case 'downloads-cancel':return jobs.get(v)?.cancel()
    case 'downloads-action':{
      const b=db.downloads.find(b=>b.id===v.id)
      if(!b)return
      if(v.action==='remove'&&!b.running)db.downloads.splice(db.downloads.indexOf(b),1)
      if(v.action==='reveal'&&b.path)fs.existsSync(b.path)?shell.showItemInFolder(b.path):send('transfer-missing',{id:v.id})
      if(v.action==='resume')jobs.get(v.id)?.resume()
      if(v.action==='pause')jobs.get(v.id)?.pause()
      return transfers()
    }
    case 'extensions-store':return open(extensions)
    case 'store-browse':return open('https://chromewebstore.google.com/')
    case 'store-discover':return open('https://chromewebstore.google.com/detail/'+v)
    case 'extension-manage':case 'store-manage':case 'store-import':case 'toolbar-extensions':case 'store-details':case 'toolbar-extension-open':return extension(a,v)
    case 'whats-new':return send('receipt',{version,beta:true,success:false})
    case 'updates':if(!priv)return require('./update')(win,version,save)
   }
   render()
 }
 function run(a,v){dispatch(a,v).catch(err=>{console.error(a,err.message);if(!win.isDestroyed())panel('Luxi',[],false,'Could not complete this action. '+err.message)})}

 function transfers(){send('downloads',{items:db.downloads});save()}
 function download(_,item,source){
   const tab=tabs.find(t=>t.view?.webContents===source)
   if(tab)tab.downloading=(tab.downloading||0)+1
   const b={id:id(),file:item.getFilename(),date:new Date().toLocaleString(),running:true,bytes:0}
   db.downloads.unshift(b);jobs.set(b.id,item)
   item.on('updated',()=>{Object.assign(b,{bytes:item.getReceivedBytes(),total:item.getTotalBytes(),paused:item.isPaused()});transfers()})
   item.once('done',(_,state)=>{if(tab)tab.downloading--;Object.assign(b,{running:false,paused:false,complete:state==='completed',path:item.getSavePath(),reveal:state==='completed',bytes:item.getReceivedBytes()});jobs.delete(b.id);transfers()})
   transfers()
 }
 sites.on('will-download',download)
 for(const b of db.downloads)b.running=false
 sites.setPermissionCheckHandler((wc,p,origin)=>{try{return !!db.permissions[new URL(origin).origin+' '+p]}catch{return false}})
 sites.setPermissionRequestHandler(async(wc,p,reply,details)=>{
   if((priv&&p==='notifications')||!wc||!web(wc.getURL())||wc!==active?.view?.webContents||!['notifications','geolocation','media','fullscreen','clipboard-read','pointerLock'].includes(p))return reply(false)
   const origin=new URL(wc.getURL()).origin
   if(details.isMainFrame===false||!origin.startsWith('https:'))return reply(false)
   const key=origin+' '+p
   if(db.permissions[key]===undefined){
     const result=await dialog.showMessageBox(win,{message:origin+' requests '+p,buttons:['Block','Allow'],cancelId:0})
     db.permissions[key]=result.response===1;save()
   }
   const granted=!wc.isDestroyed()&&web(wc.getURL())&&new URL(wc.getURL()).origin===origin&&db.permissions[key]
   if(granted&&p==='media'){
     const tab=tabs.find(b=>b.view?.webContents===wc)
     if(tab)tab.capturing=true
   }
   reply(!!granted)
 })
 let pendingLogin='',installing=false
 async function extension(a,k){
   if(priv)return send('toolbar-extensions',{items:[]})
   if(k==='omghfjlpggmjjaagoclmmobgdodcjboh'&&a!=='store-details')return networkPanel()
   const api=sites.extensions,all=api.getAllExtensions()
   db.disabledAddons??=[]
   function refresh(){save();run('toolbar-extensions');run('store-manage')}
   if(a==='toolbar-extensions')return send('toolbar-extensions',{items:[...all.map(b=>({id:b.id,name:b.name,enabled:true})),...db.disabledAddons.map(b=>({id:b.id,name:b.name,enabled:false}))]})
   if(a==='store-import'){
     if(!k)return ask('Chrome Web Store listing or extension ID',input=>{
       const key=input.trim().match(/^(?:https:\/\/chromewebstore\.google\.com\/detail\/(?:[^/]+\/)?)?([a-p]{32})\/?(?:[?#].*)?$/)?.[1]
       if(key)run('store-import',key)
       else panel('Extensions',[],false,'Enter a valid Chrome Web Store listing or ID.')
     })
     if(!/^[a-p]{32}$/.test(k)||installing)return
     if(all.some(b=>b.id===k))return extension('store-manage')
     installing=true
     const sender=active.view?.webContents
     const listing=busy=>{if(sender&&!sender.isDestroyed())sender.send('listing',{type:'luxi-listing',busy,installed:!!api.getExtension(k)})}
     listing(true)
     const dir=fs.mkdtempSync(path.join(root,'extension-'))
     try{
       await require('node:util').promisify(require('node:child_process').execFile)(path.join(__dirname,'LuxiStore'),[k,process.versions.chrome,dir],{timeout:60000})
       await load(dir)
     }finally{
       installing=false;listing(false)
       if(!db.addons?.includes(dir))fs.rmSync(dir,{recursive:true,force:true})
     }
     return
   }
   if(a==='load-folder'){
     const pick=await dialog.showOpenDialog(win,{title:'Select a trusted unpacked extension',properties:['openDirectory']})
     if(!pick.canceled)await load(pick.filePaths[0])
     return
   }
   async function load(dir){
     const manifest=JSON.parse(fs.readFileSync(path.join(dir,'manifest.json'),'utf8'))
     const result=await dialog.showMessageBox(win,{message:'Load '+manifest.name+'?',detail:'Only load trusted code. Permissions: '+[...(manifest.permissions||[]),...(manifest.host_permissions||[])].join(', '),buttons:['Cancel','Load'],cancelId:0})
     if(result.response!==1)return
     const loaded=await api.loadExtension(dir)
     db.disabledAddons=db.disabledAddons.filter(x=>x.id!==loaded.id)
     db.addons=[...new Set([...(db.addons||[]),dir])];save();return extension('toolbar-extensions')
   }
   const b=all.find(b=>b.id===k)
   if(b){
     const popup=b.manifest.action?.default_popup||b.manifest.browser_action?.default_popup||b.manifest.options_page
     if(popup){
       const url=new URL(popup,b.url)
       if(url.protocol!=='chrome-extension:'||url.hostname!==b.id)return
       const [left,top,width,height]=layout?.extensionAnchor||[win.getBounds().width-50,50,0,0]
       const frame=win.getContentBounds()
       const w=new BrowserWindow({parent:win,show:false,frame:false,resizable:false,width:410,height:Math.min(560,frame.height-120),
         x:Math.round(frame.x+Math.max(0,left+width-410)),y:Math.round(frame.y+top+height+5),
         webPreferences:{partition,sandbox:true,contextIsolation:true,nodeIntegration:false}})
       w.webContents.setWindowOpenHandler(({url})=>{if(web(url))open(url);return {action:'deny'}})
       w.webContents.on('will-navigate',(e,target)=>{if(!target.startsWith('chrome-extension://'+b.id+'/')){e.preventDefault();if(web(target))open(target)}})
       w.once('ready-to-show',()=>w.show())
       w.on('blur',()=>{if(!w.isDestroyed())w.close()})
       w.webContents.on('before-input-event',(_,key)=>{if(key.key==='Escape')w.close()})
       return w.loadURL(url.href)
     }
   }
   panel('Extensions',[['Add from Chrome Web Store',()=>run('store-import')],['Load unpacked extension',()=>extension('load-folder')],...all.flatMap(b=>[
       ['Disable '+b.name,()=>{api.removeExtension(b.id);db.disabledAddons.push({id:b.id,path:b.path,name:b.name});refresh()}],
       ['Remove '+b.name,()=>{api.removeExtension(b.id);db.addons=(db.addons||[]).filter(dir=>dir!==b.path);refresh()}]
     ]),...db.disabledAddons.flatMap(b=>[
       ['Enable '+b.name,async()=>{await load(b.path);refresh()}],
       ['Remove '+b.name,()=>{db.addons=db.addons.filter(dir=>dir!==b.path);db.disabledAddons=db.disabledAddons.filter(x=>x!==b);refresh()}]
     ])],false,'Only extensions compatible with Electron APIs will work.')
 }
 for(const dir of db.addons||[])if(!db.disabledAddons?.some(b=>b.path===dir))sites.extensions.loadExtension(dir).then(()=>run('toolbar-extensions')).catch(()=>{})
 function ipc(e,msg){
   if(e.senderFrame!==e.sender.mainFrame)return
   if(e.sender===chrome&&e.senderFrame.url===pathToFileURL(ui).href)return run(msg.action,msg.value)
   if(priv||e.senderFrame.url!==pathToFileURL(account).href||!tabs.some(b=>b.url===login&&b.view?.webContents===e.sender))return
   const {op,value,previous}=msg
   let result=null,failed=false
   try{
     if(op==='theme')result=light
     if(op==='read')result=readSession()
     if(op==='write'){
       if(value.length>16384||readSession()!==previous||!safeStorage.isEncryptionAvailable())throw Error()
       write(vault,safeStorage.encryptString(value));result=true
     }
     if(op==='site')result=site
     if(op==='login'){result=pendingLogin;pendingLogin=''}
     if(op==='open'&&web(value))open(value)
     if(op==='library'){
       const links=list=>list.map(b=>({Title:b.title,Url:b.url}))
       result={history:links(db.history),bookmarks:links(db.bookmarks)}
     }
     if(op==='restore'){
       for(const key of ['history','bookmarks']){
         const known=new Set(db[key].map(b=>b.url))
         for(const b of value[key])if(typeof b.Title==='string'&&typeof b.Url==='string'&&web(b.Url)&&!known.has(b.Url)){
           db[key].push({title:b.Title,url:b.Url});known.add(b.Url)
         }
       }
       save()
     }
   }catch{failed=true}
   e.sender.send('model',{id:msg.id,value:result,failed})
 }
 ipcMain.on('luxi',ipc)
 chrome.setWindowOpenHandler(()=>({action:'deny'}))
 chrome.on('will-navigate',e=>e.preventDefault())
 hotkeys(chrome)
 win.on('enter-full-screen',()=>render());win.on('leave-full-screen',()=>render())
 win.on('close',e=>{
   if(!quitting&&!priv&&settings.BackgroundNotifications&&tabs.some(allowsNotifications)){
     e.preventDefault();save();win.hide()
   }
 })
 win.on('closed',()=>{
   clearInterval(sleeper)
   clearTimeout(timer);save();ipcMain.off('luxi',ipc);sites.off('will-download',download)
   for(const b of tabs)b.view?.webContents.close()
   if(!priv)regular=null
 })
 for(const b of db.tabs||[]){
   if(settings.RestoreSession||settings.RestoreProtected&&(b.keep||b.pinned)){
     const t=open(b.url,true,b)
     if(settings.RestoreProtected&&(t?.keep||t?.pinned))attach(t)
   }
 }
 if(tabs.length)select(tabs[db.current]||tabs[0]);else open(settings.Homepage||home)
 chrome.loadFile(ui)
 if(!priv)regular=url=>{win.show();win.focus();if(web(url))open(url)}
 if(smoke)require('./smoke')({chrome,run,app,tabs,win})
}
app.on('open-url',(e,url)=>{e.preventDefault();if(web(url)){if(regular)regular(url);else pendingURL=url}})
if(!app.requestSingleInstanceLock())app.quit()
else {
 app.on('second-instance',()=>regular?.())
 app.whenReady().then(()=>{create();if(pendingURL)regular(pendingURL)})
 app.on('activate',()=>regular?regular():create())
 app.on('window-all-closed',()=>app.quit())
}
