'use strict'
const google='https://www.google.com/search?q={query}'
const defaults={
 Version:1,LowMemory:false,LiveCap:6,IdleSeconds:120,VerticalTabs:false,SidebarRight:false,SidebarWidth:210,DialColumns:4,
 RestoreSession:true,RestoreProtected:false,BackgroundNotifications:true,Homepage:'',SearchUrl:google,
 WallpaperFit:'Fill',Accent:'#FFFFFF',DialScene:'silk',ClockStyle:'24',ClockSeconds:false,SceneMotion:true,ShowShortcuts:true,GreetingName:''
}
const keys={Accent:'accent',DialScene:'scene',ClockStyle:'clock',ClockSeconds:'seconds',SceneMotion:'motion',ShowShortcuts:'shortcuts',GreetingName:'name'}
const ranges={LiveCap:[1,20],IdleSeconds:[5,3600],SidebarWidth:[145,350],DialColumns:[2,8]}
const choices={WallpaperFit:['Fill','Fit','Crop','Center'],ClockStyle:['12','24','off'],DialScene:['plain','silk','orbit']}
function validURL(value){
 try {const u=new URL(value);return ['http:','https:'].includes(u.protocol)&&!u.username&&!u.password}catch{return false}
}
function parse(input){
 if(input?.Version!==1)throw Error('Unsupported settings version')
 const output={...defaults}
 for(const [key,base] of Object.entries(defaults)){
   if(!Object.hasOwn(input,key))continue
   const value=input[key]
   if(typeof value!==typeof base||
     (ranges[key]&&(!Number.isInteger(value)||value<ranges[key][0]||value>ranges[key][1]))||
     (choices[key]&&!choices[key].includes(value))||
     (key==='Accent'&&!/^#[0-9a-f]{6}$/i.test(value))||
     (key==='GreetingName'&&value.length>36)||
     (key==='Homepage'&&value&&!validURL(value))||
     (key==='SearchUrl'&&(!value.includes('{query}')||!validURL(value.replace('{query}','test'))||!value.startsWith('https://'))))
       throw Error('Invalid preference: '+key)
   output[key]=value
 }
 return output
}
function exportSettings(db){
 const output={...defaults,...db.preferences,VerticalTabs:!!db.vertical,SidebarRight:db.vertical==='right'}
 for(const [key,name] of Object.entries(keys))if(db.home[name]!==undefined)output[key]=db.home[name]
 return parse(output)
}
function apply(db,settings){
 const p=parse(settings)
 db.preferences=p
 db.vertical=p.VerticalTabs?(p.SidebarRight?'right':'left'):''
 for(const [key,name] of Object.entries(keys))db.home[name]=p[key]
 return p
}
function candidates(tabs,now,p,protectedTab){
 const live=tabs.filter(t=>t.view)
 const list=live.filter(t=>!protectedTab(t)).sort((a,b)=>a.recent-b.recent)
 const cap=Math.max(0,live.length-p.LiveCap)
 return list.filter((t,i)=>now-t.recent>=(t.mode==='saver'?5000:p.IdleSeconds*1000)||
   (i<cap&&now-t.recent>=5000))
}
module.exports={google,defaults,ranges,choices,parse,apply,exportSettings,candidates}
