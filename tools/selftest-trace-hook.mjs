// Preload of tools/selftest-trace.ts (docs/1015 §12): records every repo path this process and its node children read (fs sync +
// promises, module loads, and spawn/exec argument tokens that name an existing repo path, e.g. git ls-files docs, csc a.cs, HEAD:path).
// env TRACE_OUT (append file, one repo-relative path per line), TRACE_ROOT (repo root). Test-only: selftest-trace.ts --self-check runs it.
import fs from 'node:fs';
import cp from 'node:child_process';
import path from 'node:path';
import util from 'node:util';
import { registerHooks, syncBuiltinESMExports } from 'node:module';
import { fileURLToPath } from 'node:url';
const OUT = process.env.TRACE_OUT, ROOT = path.resolve(process.env.TRACE_ROOT).toLowerCase();
const originals = { execFile: cp.execFile, exec: cp.exec };
const append = fs.appendFileSync, exists0 = fs.existsSync, seen = new Set();
const rec = (p, cwd) => {
  try {
    if (typeof p !== 'string' && !(p instanceof URL)) return;
    let s = p instanceof URL ? fileURLToPath(p) : p.startsWith('file:') ? fileURLToPath(p) : p;
    s = path.resolve(cwd ?? process.cwd(), s);
    const l = s.toLowerCase();
    if (!l.startsWith(ROOT)) return;
    const r = s.slice(ROOT.length + 1).replace(/\\/g, '/');
    if (!r || seen.has(r)) return; seen.add(r);
    append(OUT, r + '\n');
  } catch { /* ignore */ }
};
for (const n of ['readFileSync', 'readdirSync', 'existsSync', 'statSync', 'lstatSync', 'openSync', 'createReadStream', 'accessSync', 'readFile', 'readdir', 'stat', 'opendirSync', 'cpSync', 'copyFileSync']) {
  const o = fs[n]; if (typeof o !== 'function') continue;
  fs[n] = function (p, ...a) { rec(p); return o.call(this, p, ...a); };
}
for (const n of ['readFile', 'readdir', 'stat', 'access', 'open', 'opendir']) {
  const o = fs.promises[n]; if (typeof o !== 'function') continue;
  fs.promises[n] = function (p, ...a) { rec(p); return o.call(this, p, ...a); };
}
// spawned commands: every token (also after a 'REV:' prefix) that names an existing repo path, e.g. git ls-files docs, csc a.cs
const argRec = (args, opts) => { for (const a of args ?? []) if (typeof a === 'string') for (const t of a.split(/[\s"'=,;]+/)) for (const c of new Set([t, t.replace(/^[^:\\/]*:(?![\\/])/, '')])) { if (!c || c.startsWith('-')) continue; try { const q = path.resolve(opts?.cwd ?? process.cwd(), c); if (exists0(q)) rec(q); } catch {} } };
for (const n of ['spawn', 'spawnSync', 'execFile', 'execFileSync', 'fork']) {
  const o = cp[n];
  cp[n] = function (file, args, opts, ...r) { const a = Array.isArray(args) ? args : []; const op = Array.isArray(args) ? opts : args; argRec([file, ...a], op); return o.call(this, file, args, opts, ...r); };
}
for (const n of ['exec', 'execSync']) {
  const o = cp[n];
  cp[n] = function (c, opts, ...r) { argRec([c], typeof opts === 'object' ? opts : undefined); return o.call(this, c, opts, ...r); };
}
// promisify(execFile/exec) resolves { stdout, stderr } only through the original's custom symbol: keep it, recording args
for (const n of ['execFile', 'exec']) {
  const w = cp[n], custom = util.promisify.custom, orig = originals[n][custom];
  w[custom] = (file, ...r) => { const a = Array.isArray(r[0]) ? r[0] : []; argRec([file, ...a], Array.isArray(r[0]) ? r[1] : r[0]); return orig(file, ...r); };   // ...r: the original appends its callback
}
syncBuiltinESMExports();
registerHooks({ load(url, ctx, next) { if (url.startsWith('file:')) rec(url); return next(url, ctx); } });
