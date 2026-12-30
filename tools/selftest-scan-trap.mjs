// Preloaded into every non-CORE self-check by tools/selftest-all.ts, like selftest-clock-trap.mjs (node children inherit it): listing a tracked
// repo folder (readdir, glob, cpSync, git ls-files / ls-tree / grep) outside the check's SCANS globs records a SELFTEST-SCAN line, so a second
// scan added to a file that already has an entry turns the check RED. Checked by tools/selftest-all.ts --self-check.
// shortcut: a child spawned with a from-scratch env is not watched; re-add the env like the clock trap if a scan ever hides there.
import fs from 'node:fs';
import cp from 'node:child_process';
import { syncBuiltinESMExports } from 'node:module';
import { isAbsolute, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

// dir (repo-relative, '' = root) is inside what a glob reads: its literal folder prefix, plus the depth the rest of the glob reaches
export const covered = (dir, globs) => globs.some(g => {
  const s = g.split('/'), n = s.findIndex((x, i) => i === s.length - 1 || /[*?{[]/.test(x)), pre = s.slice(0, n).join('/'), rest = s.slice(n);
  if (pre && dir !== pre && !dir.startsWith(`${pre}/`)) return false;
  return rest.includes('**') || (dir === pre ? 0 : dir.slice(pre ? pre.length + 1 : 0).split('/').length) < rest.length;
});

const cfg = process.env.SELFTEST_SCAN && JSON.parse(process.env.SELFTEST_SCAN);
if (cfg) {
  const seen = new Set(), git = cp.execFileSync, hit = fs.appendFileSync;
  // untracked folders (temp, probe-out, game copies, backups, build output) are free; git is asked only for a listing outside the globs
  const check = path => {
    const rel = relative(cfg.root, path).replaceAll('\\', '/');
    if (rel === '..' || rel.startsWith('../') || isAbsolute(rel) || seen.has(rel) || covered(rel, cfg.globs)) return;
    seen.add(rel);
    if (/(^|\/)(\.git|node_modules)(\/|$)|^(probe-out|game-copy|build)(\/|$)/.test(rel)) return;
    try { if (!git('git', ['-C', cfg.root, 'ls-files', '--', rel || '.'], { maxBuffer: 64 << 20, windowsHide: true }).length) return; } catch { return; }
    hit(process.env.SELFTEST_SCAN_FILE, `SELFTEST-SCAN: ${cfg.script} listed folder '${rel || '.'}', outside its SCANS globs (tools/selftest-lock.ts)\n`);
  };
  const path = p => p instanceof URL ? fileURLToPath(p) : resolve(String(p));
  const wrap = (o, k, f) => {
    const orig = o[k]; if (!orig) return;
    o[k] = function (...a) { try { f(a); } catch { /* never break the watched call */ } return orig.apply(this, a); };
    Object.defineProperties(o[k], Object.getOwnPropertyDescriptors(orig));
  };
  const literal = p => String(p).replace(/(^|\/)[^/]*[*?{[].*$/, '') || '.';
  for (const o of [fs, fs.promises]) {
    for (const k of ['readdir', 'readdirSync', 'opendir', 'opendirSync']) wrap(o, k, a => check(path(a[0])));
    for (const k of ['cp', 'cpSync']) wrap(o, k, a => { if (fs.statSync(a[0]).isDirectory()) check(path(a[0])); });
    for (const k of ['glob', 'globSync']) wrap(o, k, a => { for (const p of [a[0]].flat()) check(resolve(a[1]?.cwd ? path(a[1].cwd) : process.cwd(), literal(p))); });
  }
  // git: the folders named by the pathspecs, else the folder git runs in; a single file is not a listing
  const gitCall = (words, opts) => {
    const sub = words.findIndex(w => w === 'ls-files' || w === 'ls-tree' || w === 'grep');
    if (sub < 0) return;
    let cwd = opts?.cwd ? path(opts.cwd) : process.cwd();
    for (let i = 0; i < sub; i++) if (words[i] === '-C') cwd = resolve(cwd, words[i + 1]);
    const rest = words.slice(sub + 1), dd = rest.indexOf('--');
    const specs = (dd < 0 ? rest.filter(w => !w.startsWith('-') && fs.existsSync(resolve(cwd, literal(w)))) : rest.slice(dd + 1)).map(w => resolve(cwd, literal(w)));
    for (const d of specs.length ? specs : [cwd]) if (!fs.existsSync(d) || fs.statSync(d).isDirectory()) check(d);
  };
  const opt = a => a.find(x => x && typeof x === 'object' && !Array.isArray(x));
  for (const k of ['spawn', 'spawnSync', 'execFile', 'execFileSync']) wrap(cp, k, a => { if (/(^|[\\/])git(\.exe)?$/i.test(a[0])) gitCall(a[1] ?? [], opt(a.slice(1))); });
  for (const k of ['exec', 'execSync']) wrap(cp, k, a => { const w = String(a[0]).split(/\s+/).map(x => x.replace(/^["']|["']$/g, '')); if (w[0] === 'git') gitCall(w.slice(1), opt(a.slice(1))); });
  syncBuiltinESMExports();
}
