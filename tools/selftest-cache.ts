// Scoped self-test cache (docs/407 §"Scoped self-tests", 2026-12-12): a self-check's PASS is reused only when the hash of ALL its
// inputs matches exactly. FAIL and TIMEOUT are never stored. selftest-all.ts --cache reuses, every run stores its fresh PASSes.
// On master only planInputs is used, by selftest-all.ts --carry (docs/1015 F1); the --cache reuse stays on the parked bugfix/selftest-scope-1212.
// Inputs of a check (planInputs), fail closed:
//   - its unit (the script, or the whole tools/selftest/<n>/ dir) and every relative import, recursively;
//   - every repo path it names: quoted literals ('docs/x.json'), literal join chains (join(ROOT, 'mods', 'm', 'src', 'X.cs')), unquoted
//     path tokens in data files; the longest prefix that git knows is hashed (a dir = its git tree hash); named files are scanned in turn;
//   - a bare top-level name in code ('docs', mods|native in a regex) = that whole top-level entry;
//   - no tools/-wide net (12-12 trial: a net over all of tools/ made every key differ between a lane branch and the seed, 0 reused);
//     a check that names the bare dir `tools` hashes the whole tools tree, lane churn included;
//   - node version, platform, csc.exe stamp, args, timeout, PURE trap, --ci, CACHE_VERSION.
// never-cache (always runs): machine state (game-copy, probe-out, Documents, Steam, registry, process lists), a path that exists on disk
// but not in git (ignored build output, except the csc runners' own build/selftest output), a bare or computed import, an import that
// does not resolve, clock use that is not timeout-only (selftest-lock.ts timingHits), or a FLAKY entry.
// Entries: <main checkout>/probe-out/selftest-cache/<key>.json, written to a temp name and renamed (a killed run leaves no half entry).
//   node tools/selftest-cache.ts --self-check
//   node tools/selftest-cache.ts --plan <check> [--root <dir>]     inputs of one check (or its never-cache reason)
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { isBuiltin } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join, posix, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { carrySelect, timingHits } from './selftest-lock.ts';
import { cleanGitEnv } from './git-env.ts';

export const CACHE_VERSION = 1;   // bump when selftest-all.ts changes what PASS means
const MUT = process.env.SELFTEST_CACHE_MUTANT ?? '';   // self-check mutants only
export const MUTANTS = ['key-skips-unit', 'reuse-fail', 'never-ignored', 'trace-ignores-unit', 'trace-ignores-code'];
// mutant: ["key-skips-unit","if (MUT === 'key-skips-unit')","if (true)"]
// mutant: ["reuse-fail","(e.status === 'PASS' || MUT === 'reuse-fail')","true"]
// mutant: ["never-ignored","fx.never.find(w => !(MUT === 'never-ignored' && /^(clock|machine)/.test(w)))","fx.never.find(w => !/^(clock|machine)/.test(w))"]
// mutant: ["trace-ignores-unit","if (e.unit !== hashOf(ix, unitOf(f))","if (false"]
// mutant: ["trace-ignores-code","Object.entries(e.reads).every(","[].every("]
// known flaky (Windows counters, process toys, timing builds): always run
export const FLAKY = new Set(['tools/harness/machine-load.ts', 'tools/harness/night-run.ts', 'tools/harness/rewind-census.ts', 'tools/harness/rewind-smoke.ts', 'tools/selftest/kitbench/run.ts', 'tools/proctree.ts']);
const CODE = /\.(ts|mts|cts|js|mjs|cjs|cs)$/, NODE = /\.(ts|mts|cts|js|mjs|cjs)$/;
const TEXT = /\.(ts|mts|cts|js|mjs|cjs|cs|json|txt|md|ini|xml|cmd|ps1|py|csv|tsv|ya?ml|h|hpp|c|cpp)$/i;
const MACHINE = /game-copy|probe-out|Electronic Arts|steamapps|\bSteam\b|TS3W\.exe|Sims3Launcher|\bHKLM\b|HKEY_|Get-CimInstance|Win32_Process|\btasklist\b|Get-Process|Documents['"`\\/]/i;
const IGNORED = /^(game-copy|probe-out|captures|bin-copy|rea-out|build|out)$/;
const CHURN: [string, RegExp][] = [['tools/selftest/', /\bselftest\b/], ['tools/selftest-all.ts', /\bselftest\b/], ['tools/selftest-pure.txt', /\bselftest\b/], ['tools/harness/queues/', /\bqueues\b/]];

// ---- the git view of the working copy (index + untracked, minus ignored): path -> blob, dir -> tree
let idxN = 0;
export type TreeIdx = { tree: string; blob: Map<string, string>; trees: Map<string, string>; top: string[] };
export function treeIndex(root: string): TreeIdx {
  const idx = join(tmpdir(), `selftest-cache-idx-${process.pid}-${++idxN}`);
  const g = (a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', env: { ...process.env, GIT_INDEX_FILE: idx }, windowsHide: true, maxBuffer: 256 << 20, stdio: ['ignore', 'pipe', 'pipe'] });
  try {
    g(['read-tree', 'HEAD']); g(['add', '-A']);
    const tree = g(['write-tree']).trim(), blob = new Map<string, string>(), trees = new Map<string, string>();
    for (const e of g(['ls-tree', '-r', '-t', '-z', tree]).split('\0')) {
      const m = /^\d+ (blob|tree|commit) ([0-9a-f]+)\t(.+)$/s.exec(e); if (!m) continue;
      (m[1] === 'tree' ? trees : blob).set(m[3], m[2]);
    }
    return { tree, blob, trees, top: [...new Set([...blob.keys(), ...trees.keys()].map(p => p.split('/')[0]))] };
  } finally { rmSync(idx, { force: true }); rmSync(idx + '.lock', { force: true }); }
}

const stripComments = (s: string) => s.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:'"`\\])\/\/.*$/gm, '$1');
const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
// the hash of a path in the index ('' = not in git); a dir hashes as its tree, tools/ (the net) as its non-churn files
const hashOf = (ix: TreeIdx, p: string) => ix.blob.get(p) ?? ix.trees.get(p.replace(/\/$/, '')) ?? '';

export type Plan = { never?: string; inputs: [string, string][]; traced?: boolean };   // [path, hash], sorted; traced = inputs are a read trace
type Facts = { never: string[]; adds: [string, boolean][]; churn: string[] };
// per-file facts depend only on the file and the index, so they are shared by every check of a run
const memo = new WeakMap<TreeIdx, { facts: Map<string, Facts>; dirs: Map<string, string[]>; tops: string[]; bare: [string, RegExp][]; tokens: RegExp; traced?: Record<string, TraceEntry> | null }>();
function view(ix: TreeIdx) {
  let v = memo.get(ix);
  if (!v) {
    const tops = ix.top.filter(t => t.length >= 3);
    v = { facts: new Map(), dirs: new Map(), tops, bare: tops.map(n => [n, new RegExp(`(^|[^\\w.-])${esc(n)}($|[^\\w-])`, 'm')]),
      tokens: new RegExp(`(?:^|[\\s(\\[|])((?:${tops.map(esc).join('|')})/[\\w./-]+)`, 'gm') };
    memo.set(ix, v);
  }
  return v;
}
function factsOf(root: string, p: string, ix: TreeIdx, read: (p: string) => string | undefined): Facts {
  const v = view(ix), hit = v.facts.get(p); if (hit) return hit;
  const fx: Facts = { never: [], adds: [], churn: [] }; v.facts.set(p, fx);
  const no = (why: string) => fx.never.push(why), add = (q: string) => fx.adds.push([q, true]);
  const raw = TEXT.test(p) ? read(p) : undefined; if (raw === undefined) return fx;
  const tops = v.tops;
  // a candidate path: repo-rooted (first segment is a top-level entry; longest prefix git knows), an ignored top-level dir, or
  // relative to the naming file (exact match only)
  const resolveRef = (rawRef: string): boolean => {
    const q = rawRef.replace(/\\/g, '/').replace(/^\.\//, '').replace(/\/+$/, ''), segs = q.split('/');
    if (tops.includes(segs[0])) {
      if (ix.blob.has(q) || ix.trees.has(q)) { add(q); return true; }
      if (existsSync(join(root, q))) { no(`reads ${q} (on disk, not in git: ignored build output)`); return true; }
      let k = segs.length - 1;
      while (k > 1 && !ix.trees.has(segs.slice(0, k).join('/'))) k--;
      add(segs.slice(0, k).join('/')); return true;
    }
    if (segs[0] && segs[0] !== '..' && segs[0] !== '.' && (segs.length > 1 || IGNORED.test(segs[0])) && !segs[0].includes(':') && existsSync(join(root, segs[0]))) {
      if (/^build\/selftest(\/|$)/.test(q)) return true;   // the csc runners' own output (written, then run)
      no(`reads ${q} (not in git: machine state or build output)`); return true;
    }
    const r = posix.normalize(posix.join(posix.dirname(p), q));
    if (r.startsWith('..')) return false;
    if (ix.blob.has(r) || ix.trees.has(r)) { add(r); return true; }
    try { if (statSync(join(root, r)).isFile()) { no(`reads ${r} (on disk, not in git)`); return true; } } catch { /* not there */ }
    return false;
  };
  const code = CODE.test(p), t = code ? stripComments(raw) : raw;
  if (NODE.test(p) && MACHINE.test(t)) no(`machine state in ${p}: ${MACHINE.exec(t)![0]}`);
  if (code) { const h = timingHits(raw); if (h.length) no(`clock in ${p}:${h[0].line} ${h[0].api}`); }
  let rest = t;
  if (NODE.test(p)) {
    for (const im of t.matchAll(/(?:\bfrom\s*|\bimport\s*\(\s*|\brequire\s*\(\s*|^\s*import\s+)(['"`])([^'"`]+)\1/gm)) {
      const spec = im[2];
      if (isBuiltin(spec)) continue;
      if (!spec.startsWith('.')) { no(`bare import ${spec} in ${p}`); continue; }
      const r = posix.normalize(posix.join(posix.dirname(p), spec));
      if (!ix.blob.has(r)) { no(`import ${spec} in ${p} does not resolve in git`); continue; }
      add(r);
    }
    if (/\b(?:import|require)\s*\(\s*[^'"`\s)]/.test(t)) no(`computed import in ${p}`);
  }
  // literal join chains, then single quoted literals; resolved spans are cut so the bare-name rule sees only the rest
  for (const c of t.matchAll(/(?:(['"`])[\w.\-/]+\1\s*,\s*)+(['"`])[\w.\-/]+\2/g)) {
    const segs = c[0].split(/['"`]\s*,\s*['"`]/).map(x => x.replace(/^['"`]|['"`]$/g, ''));
    const i = segs.findIndex(x => tops.includes(x.split('/')[0]) || x === 'build');
    if (i >= 0 && resolveRef(segs.slice(i).join('/'))) rest = rest.replace(c[0], ' ');
  }
  for (const q of [...rest.matchAll(/(['"`])([^'"`\s$<>*?|]+)\1/g)]) if ((q[2].includes('/') || tops.includes(q[2]) || /\.\w{1,5}$/.test(q[2])) && resolveRef(q[2])) rest = rest.replace(q[0], ' ');
  if (!code) for (const u of t.matchAll(v.tokens)) resolveRef(u[1].replace(/[.)]+$/, ''));
  if (code) {
    for (const [n, re] of v.bare) if (re.test(rest)) fx.adds.push([n, n !== 'tools' && n !== 'docs']);
    const nb = rest.replace(/['"`]build['"`]\s*,\s*['"`]selftest['"`]|build\/selftest/g, '');
    for (const [c, re] of CHURN) if (re.test(nb)) fx.churn.push(c);
  }
  return fx;
}
// unit = the files that are the check itself (tools/selftest/<n>/ = the dir)
export const unitOf = (f: string) => /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f)?.[1] ?? f;
// Traced inputs (docs/1015 §12, tools/selftest-trace.ts): a check with a valid trace entry has as inputs exactly the repo paths its traced
// PASS run read (fs, module loads, git/csc arguments; mapped to the longest git prefix) plus its unit, in place of the import-chain inputs.
// Valid = the unit hash and the hash of every code file it read are the ones recorded at trace time (an edited import may read new
// files: stale until retraced, fail closed to the static inputs). Data reads are listed without a hash: their change reruns the check.
export const INPUTS_FILE = 'tools/selftest-inputs.json';
export type TraceEntry = { unit: string; reads: Record<string, string> };   // path -> blob hash at trace time (code files), '' (data)
export const CODE_READ = CODE;
export function traceValid(e: TraceEntry | undefined, f: string, ix: TreeIdx): e is TraceEntry {
  if (!e || typeof e.reads !== 'object') return false;
  if (e.unit !== hashOf(ix, unitOf(f)) && MUT !== 'trace-ignores-unit') return false;
  return MUT === 'trace-ignores-code' || Object.entries(e.reads).every(([p, h]) => !h || hashOf(ix, p) === h);
}
function traceOf(f: string, ix: TreeIdx, read: (p: string) => string | undefined): TraceEntry | undefined {
  const v = view(ix);
  if (v.traced === undefined) { try { v.traced = JSON.parse(read(INPUTS_FILE) ?? 'null'); } catch { v.traced = null; } }
  const e = v.traced?.[f];
  return traceValid(e, f, ix) ? e : undefined;
}
// Inputs of one check. traced = false: the static inputs only (selftest-trace.ts reads which top-level dirs to narrow)
export function planInputs(root: string, f: string, ix: TreeIdx, read = (p: string) => { try { return readFileSync(join(root, p), 'utf8'); } catch { return undefined; } }, traced = true): Plan {
  const m = /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f), v = view(ix);
  const inc = new Set<string>(), churn = new Set<string>(), queue: string[] = [], scanned = new Set<string>(), scanReq = new Set<string>();
  let never: string | undefined = FLAKY.has(f) ? 'known flaky' : undefined;
  const addPath = (p: string, scan: boolean) => {
    if (scanReq.has(p) || (!scan && inc.has(p))) return;   // a path first added unscanned still scans on a later scanning add
    inc.add(p);
    if (!scan) return;
    scanReq.add(p);
    if (ix.blob.has(p)) queue.push(p);
    // shortcut: a whole dir scans only its node scripts (could be spawned), not its C# or data; named files are scanned whole
    else if (ix.trees.has(p)) {
      let d = v.dirs.get(p); if (!d) v.dirs.set(p, d = [...ix.blob.keys()].filter(q => q.startsWith(p + '/') && NODE.test(q)));
      queue.push(...d);
    }
  };
  addPath(m ? m[1] : f, true);
  while (queue.length) {
    const p = queue.pop()!; if (scanned.has(p)) continue; scanned.add(p);
    const fx = factsOf(root, p, ix, read);
    never ??= fx.never.find(w => !(MUT === 'never-ignored' && /^(clock|machine)/.test(w)));
    for (const [q, s] of fx.adds) addPath(q, s);
    for (const c of fx.churn) churn.add(c);
  }
  // the inputs are listed even for a never-cache check: selftest-all.ts --carry reruns it only when one of them changed (docs/1015 F1)
  const inputs: [string, string][] = [...inc].map(p => [p, hashOf(ix, p)] as [string, string]);
  // a valid trace replaces the static inputs; the static never-cache reason stays (carrySelect still reruns an unlistable check)
  const tr = traced ? traceOf(f, ix, read) : undefined;
  if (tr) {
    const u = m ? m[1] : f, t = [...new Set([u, ...Object.keys(tr.reads)])].map(p => [p, hashOf(ix, p)] as [string, string]);
    return { ...(never ? { never } : {}), inputs: t.sort((a, b) => a[0] < b[0] ? -1 : 1), traced: true };
  }
  if (never) return { never, inputs: inputs.sort((a, b) => a[0] < b[0] ? -1 : 1) };
  if (MUT === 'key-skips-unit') return { inputs: inputs.filter(([p]) => p !== f && p !== m?.[1]).sort() };
  return { inputs: inputs.sort((a, b) => a[0] < b[0] ? -1 : 1) };
}

function toolchain(): string {
  let csc = '';
  try { const s = statSync('C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe'); csc = `${s.size}:${s.mtimeMs}`; } catch { /* none */ }
  return `${process.version} ${process.platform} ${process.arch} csc=${csc}`;
}
export function keyOf(f: string, plan: Plan, o: { args: string[]; timeoutS: number; pure: boolean; ci: boolean }): string {
  return createHash('sha256').update(JSON.stringify({ v: CACHE_VERSION, tool: toolchain(), f, ...o, inputs: plan.inputs })).digest('hex');
}

// ---- entries
export type Entry = { check: string; key: string; status: 'PASS'; ms: number; at: string; inputs: number };
export const cacheDir = (shared: string) => join(dirname(shared), 'selftest-cache');
export function lookup(dir: string, check: string, key: string): Entry | undefined {
  try {
    const e = JSON.parse(readFileSync(join(dir, `${key}.json`), 'utf8'));
    return e && e.key === key && e.check === check && (e.status === 'PASS' || MUT === 'reuse-fail') ? e : undefined;
  } catch { return undefined; }
}
export function put(dir: string, e: Omit<Entry, 'status'> & { status: string }): boolean {
  if (e.status !== 'PASS' && MUT !== 'reuse-fail') return false;
  mkdirSync(dir, { recursive: true });
  const tmp = join(dir, `.${e.key}.${process.pid}.tmp`);
  try { writeFileSync(tmp, JSON.stringify(e)); renameSync(tmp, join(dir, `${e.key}.json`)); return true; }
  catch { rmSync(tmp, { force: true }); return false; }
}

// ---------------------------------------------------------------- self-check
async function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const tmp = mkdtempSync(join(tmpdir(), 'selftest-cache-sc-'));
  try {
    const g = (...a: string[]) => execFileSync('git', ['-C', tmp, '-c', 'core.autocrlf=false', '-c', 'core.safecrlf=false', '-c', 'user.email=a@b', '-c', 'user.name=t', ...a], { encoding: 'utf8', windowsHide: true });
    const w = (p: string, s: string) => { mkdirSync(dirname(join(tmp, p)), { recursive: true }); writeFileSync(join(tmp, p), s); };
    g('init', '-q', '-b', 'main');
    w('.gitignore', 'build/\ngame-copy/\n*.dll\n');
    w('tools/a.ts', "import { b } from './b.ts';\nimport { join } from 'node:path';\nconst d = JSON.parse(readFileSync(join(ROOT, 'docs', 'data', 'x.json'), 'utf8'));\n");
    w('tools/b.ts', 'export const b = 1;\n');
    w('tools/c.ts', 'export const c = 1;\n');
    w('tools/sel.ts', "const all = readdirSync(join(ROOT, 'tools', 'selftest'));\n");
    w('docs/data/x.json', '{"list": ["mods/m/src/Listed.cs"]}');
    w('docs/other.md', 'text');
    w('mods/m/src/Core.cs', 'class Core {}');
    w('mods/m/src/Other.cs', 'class Other {}');
    w('mods/m/src/Listed.cs', 'class Listed {}');
    w('tools/selftest/x/run.ts', "const exe = join(ROOT, 'build', 'selftest', 'x.exe');\nexecFileSync(CSC, [join(import.meta.dirname, 'XTest.cs'), join(ROOT, 'mods', 'm', 'src', 'Core.cs')]);\n");
    w('tools/selftest/x/XTest.cs', 'class XTest {}');
    w('tools/game.ts', "const p = join(ROOT, 'game-copy', 'assemblies', 'ScriptCore.dll');\n");
    w('tools/clock.ts', "const t0 = Date.now();\nwork();\nconsole.assert(Date.now() - t0 < 50);\n");
    w('tools/timeout.ts', "execFileSync('x', [], { windowsHide: true, timeout: 5000 });\n");
    w('tools/bare.ts', "import x from 'left-pad';\n");
    w('tools/dyn.ts', 'const m = await import(name);\n');
    w('tools/missing.ts', "import { q } from './nope.ts';\n");
    w('tools/rx.ts', 'const re = /^(mods|native)\\//;\n');
    w('tools/art.ts', "const dll = join(ROOT, 'tools', 'bin', 'x.dll');\n");
    w('tools/bin/x.dll', 'MZ');
    g('add', '-A'); g('commit', '-q', '-m', 'one');
    w('tools/untracked.ts', 'export const u = 1;\n');   // untracked, not ignored: still in the index view
    const key = (f: string) => { const ix = treeIndex(tmp), p = planInputs(tmp, f, ix); return p.never ? `never:${p.never}` : keyOf(f, p, { args: [], timeoutS: 60, pure: false, ci: false }); };
    const plan = (f: string) => planInputs(tmp, f, treeIndex(tmp));
    ok(treeIndex(tmp).blob.has('tools/untracked.ts') && !treeIndex(tmp).blob.has('tools/bin/x.dll'), 'index: untracked in, ignored out');
    const pa = plan('tools/a.ts');
    ok(!pa.never && ['tools/a.ts', 'tools/b.ts', 'docs/data/x.json', 'mods/m/src/Listed.cs'].every(p => pa.inputs.some(([q]) => q === p)), `a.ts: import, data ref, path named in data: ${JSON.stringify(pa)}`);
    ok(!pa.inputs.some(([q]) => q === 'mods/m/src/Core.cs' || q === 'docs'), 'a.ts: no unrelated inputs');
    const px = plan('tools/selftest/x/run.ts');
    ok(!px.never && px.inputs.some(([q]) => q === 'tools/selftest/x') && px.inputs.some(([q]) => q === 'mods/m/src/Core.cs') && !px.inputs.some(([q]) => q === 'mods/m/src/Other.cs'), `x: unit dir + join chain, build/selftest output allowed: ${JSON.stringify(px)}`);
    for (const [f, re] of [['tools/game.ts', /game-copy/], ['tools/clock.ts', /clock/], ['tools/bare.ts', /bare import/], ['tools/dyn.ts', /computed import/], ['tools/missing.ts', /does not resolve/], ['tools/art.ts', /not in git/], ['tools/proctree.ts', /flaky/]] as const) {
      ok(re.test(plan(f).never ?? ''), `never-cache ${f}: ${plan(f).never}`);
    }
    ok(!plan('tools/timeout.ts').never, 'a timeout option alone is not clock use');
    ok(plan('tools/rx.ts').inputs.some(([q]) => q === 'mods') && plan('tools/rx.ts').inputs.some(([q]) => q === 'native') === false, 'bare name in a regex = whole top-level dir (native not in this repo)');
    // key: every input invalidates, unrelated changes do not
    const k0 = key('tools/a.ts'), x0 = key('tools/selftest/x/run.ts'), s0 = key('tools/sel.ts');
    w('tools/b.ts', 'export const b = 2;\n'); const k1 = key('tools/a.ts'); ok(k1 !== k0, 'changed import invalidates');
    w('mods/m/src/Listed.cs', 'class Listed { int i; }'); const k2 = key('tools/a.ts'); ok(k2 !== k1, 'changed file named in a data file invalidates');
    w('docs/data/x.json', '{"list": ["mods/m/src/Listed.cs"], "n": 1}'); const k3 = key('tools/a.ts'); ok(k3 !== k2, 'changed data file invalidates');
    w('tools/c.ts', 'export const c = 2;\n'); const k4 = key('tools/a.ts'); ok(k4 === k3, 'an unrelated tools/ file does not invalidate (no tools-wide net)');
    w('tools/a.ts', readFileSync(join(tmp, 'tools/a.ts'), 'utf8') + '// edit\n'); const k5 = key('tools/a.ts'); ok(k5 !== k4, 'changed unit invalidates');
    w('mods/m/src/Other.cs', 'class Other { int j; }'); w('docs/other.md', 'text 2'); w('tools/selftest/y/run.ts', '//\n'); w('tools/harness/queues/q.json', '{}');
    ok(key('tools/a.ts') === k5, 'unrelated mods/docs files, a new selftest dir and a new queue do not invalidate');
    ok(key('tools/selftest/x/run.ts') === x0, 'x: an unrelated tools/ file (c.ts) does not invalidate');
    const x1 = key('tools/selftest/x/run.ts');
    w('tools/selftest/x/XTest.cs', 'class XTest { int k; }'); ok(key('tools/selftest/x/run.ts') !== x1, 'x: changed unit-dir file invalidates');
    const x2 = key('tools/selftest/x/run.ts');
    w('mods/m/src/Core.cs', 'class Core { int c; }'); ok(key('tools/selftest/x/run.ts') !== x2, 'x: changed compiled source invalidates');
    const s1 = key('tools/sel.ts'); ok(s1 !== s0, 'sel: names tools/selftest, a new selftest dir invalidates');
    ok(keyOf('tools/a.ts', plan('tools/a.ts'), { args: [], timeoutS: 60, pure: false, ci: false }) !== keyOf('tools/a.ts', plan('tools/a.ts'), { args: ['--x'], timeoutS: 60, pure: false, ci: false }), 'args in the key');
    // entries: PASS only, atomic, exact key + check
    const dir = join(tmp, 'cache'), e = { check: 'tools/a.ts', key: k5, ms: 1, at: 't', inputs: 3 };
    ok(!put(dir, { ...e, status: 'FAIL' }) && !lookup(dir, 'tools/a.ts', k5), 'FAIL is never stored or reused');
    ok(!put(dir, { ...e, key: 'k-timeout', status: 'TIMEOUT' }) && !lookup(dir, 'tools/a.ts', 'k-timeout'), 'TIMEOUT is never stored');
    mkdirSync(dir, { recursive: true }); writeFileSync(join(dir, `${k0}.json`), JSON.stringify({ ...e, key: k0, status: 'FAIL' }));
    ok(!lookup(dir, 'tools/a.ts', k0), 'a FAIL entry on disk is not reused');
    ok(put(dir, { ...e, status: 'PASS' }) && lookup(dir, 'tools/a.ts', k5)?.status === 'PASS', 'PASS stored and reused');
    ok(!lookup(dir, 'tools/b.ts', k5) && !lookup(dir, 'tools/a.ts', k4), 'other check or other key: no reuse');
    ok(!readdirSync(dir).some(n => n.endsWith('.tmp')), 'no temp file left');
    writeFileSync(join(dir, `.${k4}.999.tmp`), '{"check":"tools/a.ts"'); writeFileSync(join(dir, `${k3}.json`), '{"check":"tools/a.ts","key":"');
    ok(!lookup(dir, 'tools/a.ts', k4) && !lookup(dir, 'tools/a.ts', k3), 'a half-written (killed) entry is never reused');
    // traced inputs (docs/1015 §12): a valid trace = exactly the read paths + the unit; unit or a code read edited -> static inputs again
    const nSrc = "import './b.ts';\nconst all = 'docs';\nconst x = /mods\\//;\n", has = (f: string, q: string) => plan(f).inputs.some(([p]) => p === q);
    w('tools/n.ts', nSrc);
    ok(has('tools/n.ts', 'docs') && has('tools/n.ts', 'mods') && !plan('tools/n.ts').traced, 'n: bare docs + mods = whole dirs without a trace entry');
    const ixn = treeIndex(tmp);
    w(INPUTS_FILE, JSON.stringify({ 'tools/n.ts': { unit: ixn.blob.get('tools/n.ts'), reads: { 'tools/b.ts': ixn.blob.get('tools/b.ts'), 'docs/other.md': '', 'mods/m/src/Core.cs': '' } } }));
    const pn = plan('tools/n.ts');
    ok(pn.traced === true && JSON.stringify(pn.inputs.map(([p]) => p)) === JSON.stringify(['docs/other.md', 'mods/m/src/Core.cs', 'tools/b.ts', 'tools/n.ts']), `n: traced reads + unit replace the static inputs: ${JSON.stringify(pn)}`);
    ok(planInputs(tmp, 'tools/n.ts', treeIndex(tmp), undefined, false).inputs.some(([p]) => p === 'docs'), 'traced=false: static inputs only');
    ok(plan('tools/dyn.ts').never && !plan('tools/dyn.ts').traced, 'dyn: no entry, never reason kept');
    w('tools/n.ts', nSrc + '// edit\n');
    ok(has('tools/n.ts', 'docs') && has('tools/n.ts', 'mods') && !plan('tools/n.ts').traced, 'n: unit edited since the trace -> static inputs again');
    w('tools/n.ts', nSrc); w('docs/other.md', 'text 3');
    ok(plan('tools/n.ts').traced === true, 'n: a data read edited -> trace still valid (the diff reruns the check)');
    w('tools/b.ts', 'export const b = 3;\n');
    ok(has('tools/n.ts', 'docs') && !plan('tools/n.ts').traced, 'n: a code read edited since the trace -> static inputs again');
    w(INPUTS_FILE, '{ broken'); ok(has('tools/n.ts', 'docs'), 'n: unreadable inputs file -> whole dirs');
    // carry selection: a traced check reruns only on a changed read, not on a changed file its source merely names
    { const plans: Record<string, { inputs: string[]; traced?: boolean }> = { 'tools/t1.ts': { inputs: ['tools/t1.ts', 'docs/r.md'], traced: true }, 'tools/s1.ts': { inputs: ['tools/s1.ts'] } };
      const src = () => "import x from './harness/queue.ts'; 'docs/x-long-name.md'";
      ok(carrySelect(Object.keys(plans), ['docs/x-long-name.md'], src, f => plans[f]).join() === 'tools/s1.ts', 'carrySelect: traced check not picked by a name in its source');
      ok(carrySelect(Object.keys(plans), ['docs/r.md'], src, f => plans[f]).join() === 'tools/t1.ts', 'carrySelect: traced check picked by a changed read');
      ok(carrySelect(['tools/harness/queue.ts'], [], src, () => ({ inputs: [], traced: true })).join() === 'tools/harness/queue.ts', 'carrySelect: a CORE check still always reruns'); }
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  console.log('selftest-cache self-check ok');
}

// the mutants each self-check must kill (gate-check --record-mutation)
async function mutants() {
  let killed = 0; const survived: string[] = [];
  for (const m of MUTANTS) {
    try { execFileSync(process.execPath, [import.meta.filename, '--self-check'], { env: { ...process.env, SELFTEST_CACHE_MUTANT: m }, stdio: 'pipe', windowsHide: true, timeout: 120_000 }); survived.push(m); }
    catch { killed++; }
  }
  console.log(`mutants: ${killed} killed, ${survived.length} survived${survived.length ? ': ' + survived.join(', ') : ''}`);
  if (survived.length) process.exit(1);
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  const { values } = parseArgs({ options: { 'self-check': { type: 'boolean' }, mutants: { type: 'boolean' }, plan: { type: 'string' }, root: { type: 'string' } } });
  if (values['self-check']) await selfCheck();
  else if (values.mutants) await mutants();
  else if (values.plan) { const root = resolve(values.root ?? join(import.meta.dirname, '..')); console.log(JSON.stringify(planInputs(root, values.plan, treeIndex(root)), null, 1)); }
  else console.log('usage: node tools/selftest-cache.ts --self-check | --mutants | --plan <check> [--root <dir>]');
}
