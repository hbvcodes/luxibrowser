const fs=require('node:fs'),path=require('node:path')
const {execFileSync}=require('node:child_process')
const [, ,dir,dmg]=process.argv
const live=path.join(dir,'Luxi.app'),stage=path.join(dir,'new.app')
fs.mkdirSync(live)
fs.writeFileSync(path.join(live,'old'),'previous build')
require('./update').stage(dmg,path.join(dir,'mount'),stage,'v'+require('./package.json').version).then(()=>{
 execFileSync('/bin/bash',['mac/install.sh','99999999',live,stage,'--test'],{stdio:'inherit'})
 if(!fs.existsSync(stage+'.previous/old'))throw Error('Missing fallback')
 console.log('DMG mount, stage, replacement, relaunch and backup passed')
}).catch(err=>{console.error(err);process.exitCode=1})
