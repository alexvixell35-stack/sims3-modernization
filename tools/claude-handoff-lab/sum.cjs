const fs=require('fs');const R=fs.readFileSync(process.argv[2]+'/hooks.log','utf8').trim().split('\n').map(JSON.parse);
const cut=(v)=>JSON.stringify(v,(k,x)=>typeof x==='string'&&x.length>130?x.slice(0,60)+'~'+x.length+'~'+x.slice(-40):x);
let alive=0;
for(const r of R){ if(r.ev==='end-alive'){alive=r.ms;continue;} if(alive){console.log('   SessionEnd hook alive until',alive);alive=0;}
 const {transcript_path,cwd,permission_mode,hook_event_name,session_id,last_assistant_message,effort,prompt_id,...i}=r.i; console.log(r.t.slice(14,23),r.ev,r.env.pid,r.env.entry,session_id.slice(0,4),cut(i));}
if(alive)console.log('   SessionEnd hook alive until',alive);
