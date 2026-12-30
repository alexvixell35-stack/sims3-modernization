// Repin the queues to one final build set (docs/handoff/clouding-continue-1231.md): node tools/harness/final-repin-1231.js <repo root> <tag ending -ea169>
const fs=require('fs'),[root,tag]=process.argv.slice(2);if(!tag)throw'usage: root tag';
const Q=["spawnclear-proof-merged1-1230-ea","pair-mismatch-1230-ea","release-1-matrix-ea","release-2-famswitch-ea","release-3-lotrepair-ea","release-4-saveown-ea","release-5-misc-ea","release-resortstaff-ea","release-4b-saveown-control-ea","release-0-trip-smoke-rerun4-1230-ea","clouding-on-proof-1230-ea","grave-save-1231-ea","reload-world-1229-ea","lot-page-copy-1228-ea169","lot-repair-page-1228-ea169","recloud-walk-stale-forced-1231-ea","epvenue-second-newgame-1231-ea","proof-errortrap-1231-ea","proof-firedamp-1231-ea","proof-fireparty-1231-ea","proof-npccancel-1231-ea","proof-shopstock-1231-ea","proof-j3-1231-ea","proof-j4-clouding-1231-ea","proof-j5-1231-ea","proof-j6-1231-ea"];
const SPECIAL=/proof-errortrap|firedamp|fireparty|proof-npccancel|proof-shopstock/;
for(const n of Q){const f=root+'/tools/harness/queues/'+n+'.json';let t=fs.readFileSync(f,'utf8');
t=t.replace(/("(asi|iniBase|fixesPackage|agentPackage)"\s*:\s*")(game-copy\/ts3(?:native\.asi|native\.ini|fixes\.package|agent\.package)\.)([^"]+)"/g,(m,a,k,p,v)=>(n.startsWith('pair-mismatch')&&(k==='asi'||k==='iniBase'))||(k==='fixesPackage'&&SPECIAL.test(v))?m:a+p+tag+'"');
const ver=(j=>j.builds||j)(JSON.parse(fs.readFileSync(root+'/docs/data/builds.json','utf8'))).find(b=>b.name==='ts3native.asi.'+tag)?.version;if(!ver)throw'no version for '+tag;
// spawnclear and lot-repair-page require the version line: follow the FINAL asi (plain, and regex-escaped as JSON text)
t=t.split('0.36.381-clfinal1231b').join(ver).split('0\\\\.36\\\\.381-clfinal1231b').join(ver.replace(/\./g,'\\\\.'));
t=t.replace(/("gateBranch"\s*:\s*")[^"]+"/,'$1merge/clouding-final-1231"');JSON.parse(t);fs.writeFileSync(f,t);console.log('ok',n)}
