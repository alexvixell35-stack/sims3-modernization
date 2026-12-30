// Preloaded into every `pure` self-check by tools/selftest-all.ts (NODE_OPTIONS --import, so node children it spawns are trapped too):
// at the first clock use per process it records a SELFTEST-CLOCK line, so the runner marks the test RED ("pure test used the clock").
// With SELFTEST_CLOCK_FILE set the line is appended there (a child's stderr may be swallowed by its parent test), else printed on stderr.
// Checked by tools/selftest-lock.ts --self-check.
import { appendFileSync } from 'node:fs';
let done = false;
const hit = (api) => {
  if (done) return; done = true;
  const at = (new Error().stack ?? '').split('\n')[3]?.trim() ?? '?', line = `SELFTEST-CLOCK: pure test used the clock: ${api} at ${at}\n`;
  if (process.env.SELFTEST_CLOCK_FILE) try { appendFileSync(process.env.SELFTEST_CLOCK_FILE, line); return; } catch { /* fall back to stderr */ }
  process.stderr.write(line);
};
const wrap = (o, k, name, guard = () => true) => { const f = o[k]; o[k] = function (...a) { if (guard(a)) hit(name); return f.apply(this, a); }; Object.assign(o[k], f); };
wrap(Date, 'now', 'Date.now');
wrap(performance, 'now', 'performance.now');
wrap(process, 'hrtime', 'process.hrtime');
wrap(process.hrtime, 'bigint', 'process.hrtime.bigint');
for (const k of ['setTimeout', 'setInterval']) wrap(globalThis, k, k, a => Number(a[1]) > 0);
wrap(Atomics, 'wait', 'Atomics.wait', a => !(Number(a[3]) <= 0));   // a blocking wait with a timeout (or none) is a sleep
// A child built with a fresh `env` would drop NODE_OPTIONS and escape the trap: re-add the trap (and the hit file) to any explicit env of a spawn.
import cp from 'node:child_process';
import { syncBuiltinESMExports } from 'node:module';
import { promisify } from 'node:util';
const SELF = import.meta.url;
const fixEnv = (args) => {
  for (const o of args) {
    if (!o || typeof o !== 'object' || Array.isArray(o) || !o.env || typeof o.env !== 'object') continue;
    const env = { ...o.env }, key = Object.keys(env).find(k => k.toUpperCase() === 'NODE_OPTIONS') ?? 'NODE_OPTIONS';
    if (!String(env[key] ?? '').includes(SELF)) env[key] = `${env[key] ?? ''} --import=${SELF}`.trim();
    if (process.env.SELFTEST_CLOCK_FILE && !env.SELFTEST_CLOCK_FILE) env.SELFTEST_CLOCK_FILE = process.env.SELFTEST_CLOCK_FILE;
    Object.assign(o, { env });
  }
  return args;
};
// The wrapper keeps the wrapped function's own properties: hide-spawns.ts's preload (maybe loaded first) marks it with ts3Hidden, node with util.promisify.custom.
for (const k of ['spawn', 'spawnSync', 'execFile', 'execFileSync', 'exec', 'execSync', 'fork']) {
  const f = cp[k]; cp[k] = function (...a) { return f.apply(this, fixEnv(a)); };
  const d = Object.getOwnPropertyDescriptors(f); delete d[promisify.custom]; Object.defineProperties(cp[k], d);
  const p = f[promisify.custom]; if (p) Object.defineProperty(cp[k], promisify.custom, { value: (...a) => p(...fixEnv(a)) });
}
syncBuiltinESMExports();
