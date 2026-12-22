const fs=require('fs'),path=require('path'),os=require('os');const i=JSON.parse(fs.readFileSync(0,'utf8'));let s=null;
try{s=JSON.parse(fs.readFileSync(path.join(os.homedir(),'.claude/sessions',process.env.CLAUDE_PID+'.json'),'utf8'))}catch(e){s=String(e.code)}
fs.appendFileSync(path.join(process.env.CLAUDE_PROJECT_DIR,'hooks.log'),JSON.stringify({t:new Date().toISOString(),ev:i.hook_event_name,env:{pid:process.env.CLAUDE_PID,entry:process.env.CLAUDE_CODE_ENTRYPOINT},ppid:process.ppid,s,i})+'\n');
