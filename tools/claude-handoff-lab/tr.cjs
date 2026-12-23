// tool calls + results for Cron* in a run's transcripts
const fs=require('fs'),path=require('path');const R=fs.readFileSync(process.argv[2]+'/hooks.log','utf8').trim().split('\n').map(JSON.parse);
for(const tp of new Set(R.map(r=>r.i?.transcript_path).filter(Boolean))){ if(!fs.existsSync(tp))continue; console.log(path.basename(tp).slice(0,4), path.basename(path.dirname(tp)).slice(-12));
 const ids={};for(const l of fs.readFileSync(tp,'utf8').split('\n')){let o;try{o=JSON.parse(l)}catch{continue}const c=o.message?.content;if(!Array.isArray(c))continue;
 for(const b of c){if(b.type==='tool_use'&&/Cron|Wake/.test(b.name)){ids[b.id]=b.name;console.log(' call',b.name,JSON.stringify(b.input).slice(0,90))}if(b.type==='tool_result'&&ids[b.tool_use_id])console.log('  res',b.is_error?'ERR':'ok',JSON.stringify(b.content).slice(0,260))}}}
