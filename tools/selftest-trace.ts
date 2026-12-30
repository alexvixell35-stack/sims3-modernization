// Read traces of the TIMING self-checks (docs/1015 §12): runs each TIMING check's self-check once with the preload
// tools/selftest-trace-hook.mjs, which records every repo path the check really reads (fs sync/promises, readdir/stat/exists, module loads,
// git/csc argument paths, node children), and writes tools/selftest-inputs.json: per check its unit hash and its read set (path -> blob hash
// for code files, '' for data and dirs; a path not in git maps to its longest git prefix, none = machine state, dropped).
// selftest-cache.ts planInputs then uses exactly that read set (+ the unit) as the check's inputs, so a scoped TIMING run reruns only the
// checks whose read files changed. Only a PASS run writes an entry. An entry is stale when its unit or one of its code reads changed
// (planInputs then falls back to the import-chain inputs, fail closed); --stale retraces only those and the missing ones (ts3-merger
// after a fold). It takes the shared TIMING lock per check, so it never overlaps a TIMING check of another run.
//   node tools/selftest-trace.ts [--only <check>...] [--stale [--dry]] [--self-check]
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { CODE_READ, traceValid, treeIndex, unitOf, type TraceEntry, type TreeIdx } from './selftest-cache.ts';
import { acquireLock, classOf, loadClasses, sharedDir } from './selftest-lock.ts';
import { cleanGitEnv } from './git-env.ts';

export type Inputs = Record<string, TraceEntry>;
const HOOK = join(import.meta.dirname, 'selftest-trace-hook.mjs');

// the read set of one traced run: each path -> its longest git prefix (none: not in git, dropped), a listed dir covers its files;
// code files carry their blob hash (an edited import may read other files: the entry goes stale), data files and dirs ''
export function readSet(traced: string[], ix: TreeIdx): Record<string, string> {
  const s = new Set<string>();
  for (const p of traced) {
    const segs = p.split('/'); let k = segs.length;
    while (k > 0 && !ix.blob.has(segs.slice(0, k).join('/')) && !ix.trees.has(segs.slice(0, k).join('/'))) k--;
    if (k > 0) s.add(segs.slice(0, k).join('/'));
  }
  // mutant: ["dir does not cover files", "q !== p && p.startsWith(q + '/')", "q !== p && false"]
  // mutant: ["code read carries no hash", "CODE_READ.test(p) ? ix.blob.get(p) ?? '' : ''", "''"]
  // mutant: ["sibling prefix covers", "p.startsWith(q + '/')", "p.startsWith(q)"]
  const l = [...s].sort();
  return Object.fromEntries(l.filter(p => !l.some(q => q !== p && p.startsWith(q + '/'))).map(p => [p, CODE_READ.test(p) ? ix.blob.get(p) ?? '' : '']));
}
const serialize = (db: Inputs) => '{\n' + Object.entries(db).sort().map(([k, v]) => ` ${JSON.stringify(k)}: ${JSON.stringify(v)}`).join(',\n') + '\n}\n';   // one line per check

const LIST_LINE = /^(\S+)\s+self-check: node (\S+)(.*?)(?:\s+\[local-only:.*)?$/;   // the [local-only:] suffix is a note, not args

// the TIMING set and each check's self-check args, from selftest-all.ts --list + the class file (TIMEOUT_S scripts are TIMING)
function timingChecks(root: string): Map<string, string[]> {
  const list = execFileSync(process.execPath, [join(root, 'tools/selftest-all.ts'), '--list'], { cwd: root, encoding: 'utf8', windowsHide: true, maxBuffer: 64 << 20, timeout: 300_000 });
  const all = readFileSync(join(root, 'tools/selftest-all.ts'), 'utf8'), i = all.indexOf('const TIMEOUT_S');
  const heavy = new Set([...all.slice(i, all.indexOf('\n};', i)).matchAll(/^\s*'([^']+)':/gm)].map(m => m[1]));
  const classes = loadClasses(join(root, 'tools/selftest-pure.txt')), out = new Map<string, string[]>();
  for (const l of list.split(/\r?\n/)) {
    const m = LIST_LINE.exec(l);
    if (m && classOf(m[1], classes, { heavy: heavy.has(m[1]) }) === 'TIMING') out.set(m[1], m[3].trim() ? m[3].trim().split(/\s+/) : []);
  }
  return out;
}

async function generate(root: string, only: string[], staleOnly: boolean, dry: boolean) {
  const file = join(root, 'tools/selftest-inputs.json');
  let db: Inputs = {}; try { db = JSON.parse(readFileSync(file, 'utf8')); } catch { /* first run */ }
  const checks = timingChecks(root), ix = treeIndex(root), scratch = mkdtempSync(join(tmpdir(), 'selftest-trace-'));
  const todo = only.length ? only : staleOnly ? [...checks.keys()].filter(c => !traceValid(db[c], c, ix)) : [...checks.keys()];
  // entries of checks that are no longer TIMING self-checks
  for (const c of Object.keys(db)) if (!checks.has(c)) { delete db[c]; console.log(`drop ${c}: not a TIMING self-check`); }
  if (staleOnly) console.log(`${todo.length} of ${checks.size} TIMING checks stale or untraced${todo.length ? ': ' + todo.join(' ') : ''}`);
  if (dry) return;
  let n = 0;
  const save = () => writeFileSync(file, serialize(db));   // after every check: a killed run keeps what it traced
  try {
    for (const c of todo) {
      const args = checks.get(c); if (!args) { console.log(`skip ${c}: not a TIMING self-check`); continue; }
      const out = join(scratch, `${++n}.txt`); writeFileSync(out, '');
      const rel = await acquireLock({ file: join(sharedDir(root), 'lock'), worktree: root.replaceAll('\\', '/').split('/').pop()!, timeoutMs: 3_600_000, check: `selftest-trace ${c}` });
      let r;
      try {
        r = spawnSync(process.execPath, [join(root, c), ...args], { cwd: root, encoding: 'utf8', timeout: 600_000, maxBuffer: 256 << 20, windowsHide: true,
          env: { ...process.env, NODE_OPTIONS: `--import ${pathToFileURL(HOOK).href}`, TRACE_OUT: out, TRACE_ROOT: root } });
      } finally { rel(); }
      if (r.status !== 0) { delete db[c]; console.log(`FAIL ${c} (exit ${r.status ?? r.signal}): no entry, static inputs\n${`${r.stdout}\n${r.stderr}`.trim().split(/\r?\n/).slice(-15).join("\n").slice(-3000)}`); continue; }
      const traced = [...new Set(readFileSync(out, 'utf8').split(/\r?\n/).filter(Boolean))];
      const rs = readSet(traced, ix);
      db[c] = { unit: ix.blob.get(unitOf(c)) ?? ix.trees.get(unitOf(c)) ?? '', reads: rs };
      console.log(`ok ${c}: ${Object.keys(rs).length} reads${Object.keys(rs).filter(p => !p.includes('/')).map(p => ' [whole ' + p + ']').join('')}`);
      save();
    }
  } finally { rmSync(scratch, { recursive: true, force: true }); }
  save();
  console.log(`wrote ${file}: ${Object.keys(db).length} entries`);
}

// ---------------------------------------------------------------- self-check
async function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  ok(LIST_LINE.exec('a.ts  self-check: node a.ts --self-check  [local-only: x]')?.[3].trim() === '--self-check', 'list note is not an arg');
  ok(!LIST_LINE.test('a.ts  no self-check listed'), 'non-list line does not match');
  const tmp = mkdtempSync(join(tmpdir(), 'selftest-trace-sc-'));
  try {
    const g = (...a: string[]) => execFileSync('git', ['-C', tmp, '-c', 'core.autocrlf=false', '-c', 'user.email=a@b', '-c', 'user.name=t', ...a], { encoding: 'utf8', windowsHide: true });
    const w = (p: string, s: string) => { mkdirSync(dirname(join(tmp, p)), { recursive: true }); writeFileSync(join(tmp, p), s); };
    g('init', '-q', '-b', 'main');
    for (const p of ['docs/a.md', 'docs/b.md', 'docs/sub/c.md', 'docs/sub/d.md', 'docs/p.md', 'docs/q.md', 'docs/sub2.md', 'docs/gl/e.md', 'tools/lib.mjs']) w(p, '// x\n');
    w('tools/kid.mjs', "import fs from 'node:fs'; fs.readFileSync('docs/b.md');\n");
    w('tools/t.mjs', [
      "import fs from 'node:fs'; import { execFileSync } from 'node:child_process'; import './lib.mjs';",
      "fs.readFileSync('docs/a.md'); await fs.promises.readFile('docs/p.md'); fs.readdirSync('docs/sub');",
      "execFileSync('git', ['ls-files', 'docs/gl']); execFileSync('git', ['show', 'HEAD:docs/q.md']);", // hide-ok: fixture text for the trace hook
      "execFileSync(process.execPath, ['tools/kid.mjs']);", // hide-ok: fixture text for the trace hook
      "const { promisify } = await import('node:util'), cp = await import('node:child_process'); if (!(await promisify(cp.execFile)(process.execPath, ['-v'])).stdout || !(await promisify(cp.exec)('git --version')).stdout) process.exit(3);",
    ].join('\n'));
    g('add', '-A'); g('commit', '-q', '-m', 'one');
    const out = join(tmp, 'trace.out'); writeFileSync(out, '');
    const r = spawnSync(process.execPath, ['tools/t.mjs'], { cwd: tmp, encoding: 'utf8', windowsHide: true, timeout: 60_000, env: { ...process.env, NODE_OPTIONS: `--import ${pathToFileURL(HOOK).href}`, TRACE_OUT: out, TRACE_ROOT: tmp } });
    ok(r.status === 0, `traced script runs: ${r.stderr}`);
    const tr = new Set(readFileSync(out, 'utf8').split(/\r?\n/).filter(Boolean));
    for (const p of ['docs/a.md', 'docs/p.md', 'docs/sub', 'docs/gl', 'docs/q.md', 'tools/lib.mjs', 'tools/t.mjs', 'docs/b.md']) ok(tr.has(p), `hook records ${p} (sync, promises, readdir, git args, HEAD:path, module load, node child): ${[...tr].join(' ')}`);
    ok(!tr.has('docs/sub/d.md') && !tr.has('docs'), 'hook records nothing it did not read');
    const ix = treeIndex(tmp);
    const rs = readSet(['docs/a.md', 'docs/sub', 'docs/sub/c.md', 'tools/t.mjs', 'docs/sub/zz.md', 'docs/sub2.md', 'build/x.dll', 'docsx/q.md'], ix);
    ok(JSON.stringify(Object.keys(rs)) === JSON.stringify(['docs/a.md', 'docs/sub', 'docs/sub2.md', 'tools/t.mjs']), `readSet: a listed dir covers its files, a missing file maps to its git dir, no git prefix dropped: ${JSON.stringify(rs)}`);
    ok(rs['tools/t.mjs'] === ix.blob.get('tools/t.mjs') && rs['docs/a.md'] === '' && rs['docs/sub'] === '', 'readSet: code reads carry their hash, data and dirs none');
    ok(JSON.stringify(Object.keys(readSet(['docs/a.md', 'docs'], ix))) === '["docs"]', 'readSet: the top itself read -> whole top');
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  console.log('selftest-trace self-check ok');
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  const { values } = parseArgs({ options: { 'self-check': { type: 'boolean' }, stale: { type: 'boolean' }, dry: { type: 'boolean' }, only: { type: 'string', multiple: true }, root: { type: 'string' } } });
  const root = resolve(values.root ?? join(import.meta.dirname, '..'));
  if (values['self-check']) await selfCheck();
  else if (!existsSync(HOOK)) { console.error(`missing ${HOOK}`); process.exit(1); }
  else await generate(root, values.only ?? [], !!values.stale, !!values.dry);
}
