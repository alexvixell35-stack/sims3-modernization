// Logs every hook input (and the env Claude Code gives) to hooks.log in the project folder.
const fs = require('fs'), path = require('path');
const t0 = Date.now(), raw = fs.readFileSync(0, 'utf8'); let i = {}; try { i = JSON.parse(raw); } catch {}
const f = path.join(process.env.CLAUDE_PROJECT_DIR, 'hooks.log');
const put = (o) => fs.appendFileSync(f, JSON.stringify({ t: new Date().toISOString(), ...o }) + '\n');
put({ ev: i.hook_event_name, env: { pid: process.env.CLAUDE_PID, entry: process.env.CLAUDE_CODE_ENTRYPOINT }, i });
if (i.hook_event_name === 'SessionEnd' && !fs.existsSync(path.join(process.env.CLAUDE_PROJECT_DIR, 'no-hold'))) { const h = setInterval(() => { put({ ev: 'end-alive', ms: Date.now() - t0 }); if (Date.now() - t0 > 18000) clearInterval(h); }, 250); }
