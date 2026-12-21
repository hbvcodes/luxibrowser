// Run only after uploading to the private GitHub draft. No GitHub credentials go to Storage.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto')
const {execFileSync}=require('node:child_process')
const keyDir=path.resolve('dist/private-0110')
const endpoint='https://vsuddqmawnbjmefsbimo.supabase.co/functions/v1/luxi-updates'
const key=type=>fs.readFileSync(path.join(keyDir,type+'.key'),'utf8').trim()
const hash=data=>crypto.createHash('sha256').update(data).digest('hex')
const version=fs.readFileSync('LuxiBrowser.csproj','utf8').match(/<Version>(\d+\.\d+\.\d+)-beta<\/Version>/)[1]
const cwd=path.resolve('dist/private-'+version.replaceAll('.',''))
const repo='hbvcodes/luxi-test-releases'
const gh=(...args)=>JSON.parse(execFileSync('gh',args,{encoding:'utf8'}))
async function publish(part,body){
 for(let i=0;i<4;i++){
  try{
   const r=await fetch(endpoint+'?part='+encodeURIComponent(part),{method:'POST',headers:{'x-luxi-access':key('publish')},body,redirect:'error',signal:AbortSignal.timeout(100000)})
   if(r.ok&&(await r.json()).ok)return
   throw Error('Upload status '+r.status)
  }catch(e){if(i===3)throw e;await new Promise(r=>setTimeout(r,2000*(i+1)))}
 }
}
async function main(){
 if(gh('repo','view',repo,'--json','visibility').visibility!=='PRIVATE')throw Error('Not a private repo')
 const release=gh('release','view','v'+version+'-beta','--repo',repo,'--json','assets,isPrerelease')
 if(!release.isPrerelease)throw Error('Not a beta')
 const files={}
 const names=['luxi-update-win-x64.zip']
 await publish('init')
 for(const name of names){
   const bytes=fs.readFileSync(path.join(cwd,name))
   const digest=hash(bytes)
   if(!release.assets.some(a=>a.state==='uploaded'&&a.name===name&&a.digest==='sha256:'+digest&&a.size===bytes.length))throw Error('Release mismatch '+name)
   files[name]={size:bytes.length,sha256:digest}
   const size=5242880
   let next=0
   async function worker(){
     while(next*size<bytes.length){
       const n=next++
       await publish(digest+'/'+n,bytes.subarray(size*n,size*(n+1)))
     }
   }
   await Promise.all([worker(),worker(),worker()])
   console.log('Staged '+name)
 }
 await publish('manifest',JSON.stringify({version,files}))
 for(const name of names){
   const r=await fetch(endpoint+'?file='+name+'&download='+files[name].sha256,{headers:{'x-luxi-access':key('test')},redirect:'error'})
   const data=await r.json()
   if(!r.ok||data.sha256!==files[name].sha256||!data.urls.length)throw Error('Signing failed '+name)
   console.log('Verified private feed '+name)
 }
}
main().catch(e=>{console.error(e.message);process.exitCode=1})
