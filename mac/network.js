'use strict'
function endpoint(raw){
 const url=new URL(raw)
 if(!url.hostname||url.username||url.password||url.search||url.hash||(url.pathname&&url.pathname!=='/'))throw Error('Invalid endpoint')
 if(url.protocol==='http:'&&!['localhost','127.0.0.1','[::1]'].includes(url.hostname))throw Error('HTTP requires a local proxy')
 if(!['https:','http:','socks5:'].includes(url.protocol)||url.port==='0'||(url.protocol==='socks5:'&&!url.port))throw Error('Choose HTTPS or SOCKS5 with a port')
 if(!/^[a-z0-9.\[\]:-]+$/i.test(url.hostname))throw Error('Invalid proxy address')
 return url.protocol+'//'+url.host
}
async function configure(sites,route){
 if(route)await sites.setProxy({mode:'fixed_servers',proxyRules:endpoint(route)})
 else await sites.setProxy({mode:'system'})
 await sites.closeAllConnections()
}
module.exports={endpoint,configure}
