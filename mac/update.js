const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto')
const {execFile,spawn}=require('node:child_process')
const exec=require('node:util').promisify(execFile)
const {pipeline}=require('node:stream/promises')
const feed=require('./feed')
let busy=false
module.exports=async function update(win,version,save){
 const {app,dialog}=require('electron')
 if(busy)return
 busy=true
 try{
  const name='Luxi-'+process.arch+'.dmg'
  let releases
  if(feed.privateBeta){
    const item=await feed.check(name)
    releases=[{tag_name:'v'+item.version+'-beta',prerelease:true,assets:[{name,digest:'sha256:'+item.sha256}]}]
  }else{
  const response=await fetch('https://api.github.com/repos/hbvcodes/luxibrowser/releases?per_page=50',{signal:AbortSignal.timeout(20000)})
  if(!response.ok)throw Error('Cannot reach GitHub releases.')
  releases=await response.json()
  }
  const compare=(a,b)=>a.localeCompare(b,'en',{numeric:true})
  const latest=releases.filter(r=>!r.draft&&r.prerelease&&/^v\d+\.\d+\.\d+-beta$/.test(r.tag_name)).sort((a,b)=>compare(b.tag_name,a.tag_name))[0]
  if(!latest)throw Error('No beta feed found.')
  if(compare(latest.tag_name,'v'+version+'-beta')<=0)return dialog.showMessageBox(win,{message:'Luxi Beta '+version+' is up to date.'})
  const asset=latest.assets.find(a=>a.name===name)
  const url='https://github.com/hbvcodes/luxibrowser/releases/download/'+latest.tag_name+'/'+name
  if(!asset||(!feed.privateBeta&&asset.browser_download_url!==url)||!/^sha256:[a-f0-9]{64}$/.test(asset.digest))throw Error('No verified Mac update is available yet.')
  const live=path.resolve(process.execPath,'../../..')
  if(!app.isPackaged||path.basename(live)!=='Luxi.app'||live.startsWith('/Volumes/')||live.includes('/AppTranslocation/'))throw Error('Move Luxi.app to Applications and reopen it first.')
  const result=await dialog.showMessageBox(win,{message:'Install Luxi '+latest.tag_name+'?',detail:'Luxi will verify the download and restart. Save unfinished work first.',buttons:['Later','Update and restart'],cancelId:0})
  if(!result.response)return
  const dir=fs.mkdtempSync(path.join(path.dirname(live),'.luxi-update-'))
  const image=path.join(dir,name),mount=path.join(dir,'volume'),stage=path.join(dir,'Luxi.app')
  const res=feed.privateBeta?{ok:true,body:feed.download(name,asset.digest.slice(7))}:await fetch(url,{signal:AbortSignal.timeout(600000)})
  if(!res.ok)throw Error('Download failed.')
  const hash=crypto.createHash('sha256')
  await pipeline(res.body,async function*(stream){for await(const bytes of stream){hash.update(bytes);yield bytes}},fs.createWriteStream(image))
  if('sha256:'+hash.digest('hex')!==asset.digest)throw Error('Download verification failed.')
  await module.exports.stage(image,mount,stage,latest.tag_name)
  fs.unlinkSync(image)
  save()
  const script=path.join(dir,'install.sh')
  fs.copyFileSync(path.join(__dirname,'install.sh'),script)
  const job=spawn('/bin/bash',[script,String(process.pid),live,stage],{detached:true,stdio:'ignore'})
  await require('node:events').once(job,'spawn')
  job.unref();app.quit()
 }finally{busy=false}
}
module.exports.stage=async function(image,mount,stage,tag){
  await exec('/usr/bin/hdiutil',['attach',image,'-readonly','-nobrowse','-mountpoint',mount])
  try{await exec('/usr/bin/ditto',[path.join(mount,'Luxi.app'),stage])}
  finally{await exec('/usr/bin/hdiutil',['detach',mount])}
  await exec('/usr/bin/codesign',['--verify','--deep','--strict',stage])
  const teamFile=path.join(__dirname,'team.txt')
  if(fs.existsSync(teamFile)){
    const team=fs.readFileSync(teamFile,'utf8').trim()
    if(!/^[A-Z0-9]{10}$/.test(team))throw Error('Unknown signing team.')
    const requirement='anchor apple generic and identifier "dev.hsbweb.luxi.beta" and certificate leaf[subject.OU] = "'+team+'"'
    await exec('/usr/bin/codesign',['--verify','-R='+requirement,stage])
    await exec('/usr/sbin/spctl',['--assess','--type','execute',stage])
  }
  const pkg=JSON.parse(fs.readFileSync(path.join(stage,'Contents/Resources/app/package.json'),'utf8'))
  if('v'+pkg.version!==tag||pkg.name!=='luxi-browser')throw Error('Wrong application version.')
}
