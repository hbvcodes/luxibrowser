// Whole-word matching for Chromium hosts without native whole-word find.
function search(command,query){
  const highlights=CSS.highlights
  const key='luxi-whole-word'
  const current=key+'-selected'
  if(command==='clear'||command==='find-query'){
    highlights.delete(key);highlights.delete(current)
    globalThis.luxiMatches=[];globalThis.luxiIndex=-1
    globalThis.luxiStyle?.remove()
    if(command==='clear'||!query.text)return {count:0,index:0}
    const style=document.createElement('style')
    style.textContent='::highlight('+key+'){background:#ffe384;color:#18181b}::highlight('+current+'){background:#ff9d44;color:black}'
    document.head.append(style);globalThis.luxiStyle=style
    const escape=RegExp.escape(query.text)
    const pattern=new RegExp('(?<![\\p{L}\\p{N}_])'+escape+'(?![\\p{L}\\p{N}_])',query.matchCase?'gu':'giu')
    const walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT)
    const marker=new Highlight()
    while(walker.nextNode()&&luxiMatches.length<10000){
      const node=walker.currentNode
      if(!node.parentElement?.checkVisibility()||node.parentElement.closest('script,style,textarea'))continue
      for(const match of node.data.matchAll(pattern)){
        const r=new Range()
        r.setStart(node,match.index);r.setEnd(node,match.index+match[0].length)
        marker.add(r);luxiMatches.push(r)
        if(luxiMatches.length===10000)break
      }
    }
    highlights.set(key,marker)
  }
  const count=globalThis.luxiMatches?.length||0
  if(!count)return {count:0,index:0}
  globalThis.luxiIndex=(luxiIndex+count+(command==='find-prev'?-1:1))%count
  const range=luxiMatches[luxiIndex]
  highlights.set(current,new Highlight(range))
  const rect=range.getBoundingClientRect()
  if(rect.top<0||rect.bottom>innerHeight)window.scrollBy(0,rect.top-innerHeight/2)
  return {count,index:luxiIndex+1}
}
module.exports=(wc,command,query)=>wc.executeJavaScriptInIsolatedWorld(1809,[
 {code:'('+search.toString()+')('+JSON.stringify(command)+','+JSON.stringify(query)+')'}
])
