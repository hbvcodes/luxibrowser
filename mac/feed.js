'use strict'
const fs=require('node:fs'),path=require('node:path')
const host='https://vsuddqmawnbjmefsbimo.supabase.co'
const credential=path.join(__dirname,'tester.key')
const privateBeta=fs.existsSync(credential)
async function check(name,digest){
 const url=new URL('/functions/v1/luxi-updates',host)
 url.searchParams.set('file',name)
 if(digest)url.searchParams.set('download',digest)
 const response=await fetch(url,{headers:{'x-luxi-access':fs.readFileSync(credential,'utf8').trim()},redirect:'error',signal:AbortSignal.timeout(20000)})
 if(!response.ok)throw Error('Could not check the private tester feed.')
 const asset=await response.json()
 if(asset.name!==name||!/^0\.\d+\.\d+$/.test(asset.version)||!Number.isSafeInteger(asset.size)||asset.size<=0||asset.size>350000000||
   !/^[a-f0-9]{64}$/.test(asset.sha256)||digest&&digest!==asset.sha256)throw Error('Update changed. Check again.')
 return asset
}
async function* download(name,digest){
 const {urls,size}=await check(name,digest)
 if(urls.length!==Math.ceil(size/5242880))throw Error('Missing update parts.')
 let total=0
 for(const url of urls){
   if(!url.startsWith(host+'/storage/v1/object/sign/luxi-beta-updates/'))throw Error('Unexpected download location.')
   const res=await fetch(url,{redirect:'error',signal:AbortSignal.timeout(120000)})
   if(!res.ok)throw Error('Download failed.')
   for await(const chunk of res.body){
     total+=chunk.length
     if(total>size)throw Error('Unexpected size.')
     yield chunk
   }
 }
 if(total!==size)throw Error('Incomplete download.')
}
module.exports={privateBeta,check,download}
