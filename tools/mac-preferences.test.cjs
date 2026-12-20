const {test}=require('node:test')
const assert=require('node:assert/strict')
const prefs=require('../mac/preferences')
test('Windows settings round-trip without importing local paths or session data',()=>{
 const db={home:{}}
 const windows={...prefs.defaults,VerticalTabs:true,SidebarRight:true,DialColumns:8,ClockStyle:'12',GreetingName:'Luxi',IdleSeconds:70,RestoreSession:false}
 prefs.apply(db,{...windows,DialWallpaper:'C:/Users/Name/Pictures/wall.jpg',addons:['bad'],permissions:{malicious:true}})
 assert.equal(db.vertical,'right')
 assert.equal(db.home.name,'Luxi')
 assert.deepEqual(prefs.exportSettings(db),windows)
 assert(!db.addons&&!db.permissions)
})
test('unsafe preferences never reach the live profile',()=>{
 const db={home:{}}
 for(const invalid of [{Version:3},{SearchUrl:'javascript:{query}'},{Homepage:'file:///private'},{SearchUrl:'https://example.org/'},{SidebarWidth:9000},{IdleSeconds:-1},{RestoreSession:'yes'}]){
   assert.throws(()=>prefs.apply(db,{Version:1,...invalid}))
   assert.deepEqual(db,{home:{}})
 }
})
test('sleep honors exemptions, recency and idle limits',()=>{
 const tabs=[{view:true,recent:0,keep:true},{view:true,recent:2000},{view:true,recent:12000},{view:true,recent:17999},{view:false,recent:0}]
 const select=(cap,now)=>prefs.candidates(tabs,now,{LiveCap:cap,IdleSeconds:60},t=>t.keep)
 assert.deepEqual(select(3,18000),[tabs[1]])
 assert.deepEqual(select(1,18000),tabs.slice(1,3))
 assert.deepEqual(select(5,75000),tabs.slice(1,3))
})
