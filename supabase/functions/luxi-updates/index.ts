// The tester capability only signs downloads from the current private manifest.
// Deployment substitutes the two SHA-256 values. No publisher secret ships with Luxi.
const tester='__TEST_HASH__', publisher='__PUBLISH_HASH__'
const origin=Deno.env.get('SUPABASE_URL')!
const service=Deno.env.get('SUPABASE_SERVICE_ROLE_KEY')!
const bucket='luxi-beta-updates'
const valid=/^(Luxi-(arm64|x64)\.dmg|luxi-update-win-x64\.zip)$/
const digest=async (s:string)=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(s))),x=>x.toString(16).padStart(2,'0')).join('')
async function storage(path:string,method='GET',body?:BodyInit,type='application/json'){
 const r=await fetch(origin+'/storage/v1/'+path,{method,body,headers:{Authorization:'Bearer '+service,apikey:service,'Content-Type':type,'x-upsert':'true'}})
 if(!r.ok)throw Error('Storage status '+r.status)
 return r.json()
}
const json=(value:unknown,status=200)=>Response.json(value,{status,headers:{'Cache-Control':'no-store'}})
Deno.serve(async req=>{
 const key=req.headers.get('x-luxi-access')||''
 if(!/^[a-fA-F0-9]{64}$/.test(key))return json({},401)
 const hash=await digest(key)
 const params=new URL(req.url).searchParams
 const file=params.get('file')||''
 try{
  if(hash===publisher&&req.method==='POST'){
    const part=params.get('part')||''
    if(part==='init'){
      const buckets=await storage('bucket')
      const found=buckets.find((b:{id:string})=>b.id===bucket)
      if(found?.public)throw Error('Public bucket')
      if(!found)await storage('bucket','POST',JSON.stringify({name:bucket,id:bucket,public:false,file_size_limit:6291456}))
      return json({ok:true})
    }
    if(part==='manifest'){
      const m=await req.json()
      if(!/^0\.\d+\.\d+$/.test(m.version)||Object.keys(m.files).length!==3)throw Error('Manifest')
      for(const [name,a] of Object.entries<any>(m.files)){
        if(!valid.test(name)||!/^([0-9a-f]{64})$/.test(a.sha256)||!Number.isSafeInteger(a.size)||a.size<=0||a.size>350000000)throw Error('Asset')
      }
      await storage('object/'+bucket+'/current.json','POST',JSON.stringify(m))
      return json({ok:true})
    }
    if(!/^[0-9a-f]{64}\/\d{1,3}$/.test(part))return json({},400)
    const body=await req.arrayBuffer()
    if(body.byteLength>5242880||!body.byteLength)return json({},413)
    await storage('object/'+bucket+'/'+part,'POST',body,'application/octet-stream')
    return json({ok:true})
  }
  if(hash!==tester||req.method!=='GET'||!valid.test(file))return json({},403)
  const m=await storage('object/authenticated/'+bucket+'/current.json')
  const asset=m.files[file]
  if(!asset)throw Error('Missing file')
  const urls:string[]=[]
  if(params.get('download')===asset.sha256){
   const paths=Array.from({length:Math.ceil(asset.size/5242880)},(_,i)=>asset.sha256+'/'+i)
   const links=await storage('object/sign/'+bucket,'POST',JSON.stringify({expiresIn:1800,paths}))
   for(const p of paths){
    const url=links.find((l:{path:string})=>l.path===p)?.signedURL
    if(!url?.startsWith('/object/sign/'+bucket+'/'))throw Error('Signing failed')
    urls.push(origin+'/storage/v1'+url)
   }
  }
  return json({version:m.version,name:file,size:asset.size,sha256:asset.sha256,urls})
 }catch(e){console.error(e.message);return json({error:'Update feed unavailable'},503)}
})
