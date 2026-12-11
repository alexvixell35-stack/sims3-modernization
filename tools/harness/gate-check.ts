// Build lane quality gate (AGENTS.md "Build lane quality gate", Rodney 2026-12-10): no lane is folded or live-run without it.
//   node tools/harness/gate-check.ts --branch <b> [--base <fold head, default master>] [--json] [--no-stamp]
//   node tools/harness/gate-check.ts --record-mutation <file> --killed N [--survived N] [--equivalent "a,b"]   (after running the file's mutants)
//   node tools/harness/gate-check.ts --self-check
// Exit 0 pass (WARNs allowed), 2 fail. A pass writes probe-out/gate/<branch>.json {sha}; queue.ts reads it for a queue's "gateBranch".
// Checks (diff = base...branch):
//  1 selftest   probe-out/selftest/<head sha>.json written by tools/selftest-all.ts (0 FAIL, full run); no stamp for the head = stale
//  2 mutation   each new/changed core file (mods/*/src/*Core.cs, tools/**/*.ts logic) has a selftest touching it and a stamp
//               probe-out/mutation/<blob sha>.json (record-mutation): killed >= 1, survived 0 unless listed in "equivalent"; a .ts with an inline
//               MUTANTS / mutants list in its --self-check counts as covered
//  3 docs       a changed docs/*.md has "pre-mortem" and "static review"; code changed => PLAN.md and docs/data/fix-ledger.jsonl touched
//  4 build      native/ or mods/ changed => builds.json gains a row naming the lane; each changed queue passes `queue.ts --dry-run` (parse also
//               enforces regexCases for every logRequire/logForbid regex)
//  5 household  WARN only: added line with cap/skip/throttle/teleport/defer in .cs/.cpp, no HhExempt / HouseholdExempt within 30 lines
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';

type Status = 'PASS' | 'FAIL' | 'WARN';
type Row = { check: string; status: Status; detail: string[] };
export type Change = { status: string; path: string };
export type Ctx = {
  head: string; tree: string; slug: string; changes: Change[];
  read: (p: string) => string | undefined;                 // file content at the branch head
  added: (p: string) => { line: number; text: string }[];  // added lines of the diff, new-file numbering
  blob: (p: string) => string;
  stamp: (kind: 'selftest' | 'mutation', key: string) => any | undefined;
  buildsAdded: string[];
  dryRun: (queue: string) => { ok: boolean; out: string };
  selftestText: () => string;                              // all tools/selftest/** text, for "has a selftest touching it"
};

const CODE = /^(mods\/|native\/|tools\/(?!harness\/queues\/|selftest\/))/;
export const isCore = (p: string) => /^mods\/[^/]+\/src\/[^/]*Core\.cs$/.test(p) || (/^tools\/.*\.ts$/.test(p) && !/^tools\/(selftest|harness\/queues)\//.test(p));
const isCode = (p: string) => CODE.test(p) && !/\.(md|json)$/.test(p);
const live = (c: Change) => !c.status.startsWith('D');

export function checkSelftest(c: Ctx): Row {
  const s = c.stamp('selftest', c.tree);
  if (!s) return { check: 'selftest', status: 'FAIL', detail: [`no probe-out/selftest/${c.tree.slice(0, 10)}.json (tree of ${c.head.slice(0, 10)}): run node tools/selftest-all.ts on exactly this content (an older tree = stale)`] };
  if (s.fail || s.timeout || s.unlisted || s.partial) return { check: 'selftest', status: 'FAIL', detail: [`stamp for head: ${JSON.stringify({ fail: s.fail, timeout: s.timeout, unlisted: s.unlisted, partial: s.partial })}`] };
  return { check: 'selftest', status: 'PASS', detail: [`${s.pass} PASS on tree ${c.tree.slice(0, 10)}`] };
}

export function checkMutation(c: Ctx): Row {
  const bad: string[] = [], ok: string[] = [];
  const st = c.selftestText();
  for (const f of c.changes.filter(x => live(x) && isCore(x.path))) {
    const p = f.path, base = p.split('/').pop()!.replace(/\.(cs|ts)$/, ''), src = c.read(p) ?? '';
    const selfTest = p.endsWith('.ts') ? /self-check|self-test|--selftest/.test(src) || st.includes(base) : st.includes(base);
    if (!selfTest) { bad.push(`${p}: no selftest touches it`); continue; }
    const m = c.stamp('mutation', c.blob(p));
    if (!m) { if (p.endsWith('.ts') && /\bMUTANTS\b|\bmutants\b/.test(src)) { ok.push(`${p} (inline mutants)`); continue; } bad.push(`${p}: no mutation record for this version (run its mutants, then --record-mutation ${p} --killed N)`); continue; }
    const surv = (m.survived ?? 0) - (m.equivalent?.length ?? 0);
    if (!(m.killed >= 1)) bad.push(`${p}: 0 killed mutants`);
    else if (surv > 0) bad.push(`${p}: ${surv} surviving mutant(s) not listed as equivalent`);
    else ok.push(`${p} (${m.killed} killed)`);
  }
  if (bad.length) return { check: 'mutation', status: 'FAIL', detail: bad };
  return { check: 'mutation', status: 'PASS', detail: ok.length ? ok : ['no core logic file changed'] };
}

export function checkDocs(c: Ctx): Row {
  const code = c.changes.some(x => live(x) && isCode(x.path));
  const miss: string[] = [];
  const docs = c.changes.filter(x => live(x) && /^docs\/[^/]+\.md$/.test(x.path) && !/^docs\/(index|registry)\.md$/.test(x.path));
  const txt = docs.map(d => c.read(d.path) ?? '').join('\n');
  if (code || docs.length) {
    if (!docs.length) miss.push('no design doc changed');
    if (!/pre-mortem/i.test(txt)) miss.push('no "pre-mortem" entry in the changed docs');
    if (!/static review/i.test(txt)) miss.push('no "static review" entry in the changed docs');
  }
  if (code) {
    if (!c.changes.some(x => x.path === 'PLAN.md')) miss.push('PLAN.md not touched');
    if (!c.changes.some(x => x.path === 'docs/data/fix-ledger.jsonl')) miss.push('docs/data/fix-ledger.jsonl not touched');
  }
  return { check: 'docs', status: miss.length ? 'FAIL' : 'PASS', detail: miss.length ? miss : [code ? 'doc has pre-mortem + static review; PLAN.md + ledger touched' : 'no code changed'] };
}

export function checkBuild(c: Ctx): Row {
  const miss: string[] = [];
  const nat = c.changes.some(x => live(x) && /^(native\/|mods\/)/.test(x.path) && !/\.md$/.test(x.path));
  if (nat && !c.buildsAdded.some(l => l.includes(c.slug))) miss.push(`native/mods changed but docs/data/builds.json gained no row naming "${c.slug}" (<kind>.<lane>-<mmdd>)`);
  const qs = c.changes.filter(x => live(x) && /^tools\/harness\/queues\/[^/]+\.json$/.test(x.path));
  for (const q of qs) { const r = c.dryRun(q.path); if (!r.ok) miss.push(`${q.path}: --dry-run failed: ${r.out.split('\n').filter(Boolean).slice(-2).join(' | ').slice(0, 220)}`); }
  return { check: 'build+queues', status: miss.length ? 'FAIL' : 'PASS', detail: miss.length ? miss : [`${nat ? 'builds.json row ok; ' : ''}${qs.length} queue(s) dry-run ok`] };
}

const RISK = /\b(cap|skip|throttle|teleport|defer)\w*/i, EXEMPT = /HhExempt|HouseholdExempt|householdtoo/i;
export function checkHousehold(c: Ctx): Row {
  const warn: string[] = [];
  for (const f of c.changes.filter(x => live(x) && /^(mods|native)\/.*\.(cs|cpp|h)$/.test(x.path))) {
    const lines = (c.read(f.path) ?? '').split('\n');
    for (const a of c.added(f.path)) {
      if (/^\s*(\/\/|\*|\/\*)/.test(a.text) || !RISK.test(a.text)) continue;
      const w = lines.slice(Math.max(0, a.line - 31), a.line + 30).join('\n');
      if (!EXEMPT.test(w)) warn.push(`${f.path}:${a.line}: ${a.text.trim().slice(0, 90)}`);
    }
  }
  return { check: 'household', status: warn.length ? 'WARN' : 'PASS', detail: warn.length ? warn.slice(0, 12).concat(warn.length > 12 ? [`... ${warn.length - 12} more`] : []) : ['no unexempted cap/skip/throttle/teleport/defer line'] };
}

export const runChecks = (c: Ctx): Row[] => [checkSelftest(c), checkMutation(c), checkDocs(c), checkBuild(c), checkHousehold(c)];

// ---------------------------------------------------------------- real repo wiring
const git = (cwd: string, ...a: string[]) => execFileSync('git', ['-C', cwd, ...a], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 28 });
export const mainRoot = (cwd: string) => dirname(resolve(cwd, git(cwd, 'rev-parse', '--git-common-dir').trim()));
export const slugOf = (b: string) => b.replace(/^[^/]+\//, '');

function worktreeOf(root: string, branch: string): string | undefined {
  let cur = '';
  for (const l of git(root, 'worktree', 'list', '--porcelain').split('\n')) {
    if (l.startsWith('worktree ')) cur = l.slice(9);
    if (l === `branch refs/heads/${branch}`) return cur;
  }
}

function build(root: string, branch: string, base: string): Ctx {
  const main = mainRoot(root), head = git(root, 'rev-parse', branch).trim(), tree = git(root, 'rev-parse', `${branch}^{tree}`).trim();
  const changes = git(root, 'diff', '--name-status', '-M', `${base}...${branch}`).split('\n').filter(Boolean).map(l => { const p = l.split('\t'); return { status: p[0], path: p[p.length - 1] }; });
  const show = (p: string) => { try { return git(root, 'show', `${branch}:${p}`); } catch { return undefined; } };
  const diffCache = new Map<string, { line: number; text: string }[]>();
  const added = (p: string) => {
    if (!diffCache.has(p)) {
      const out: { line: number; text: string }[] = []; let n = 0;
      for (const l of git(root, 'diff', '-U0', `${base}...${branch}`, '--', p).split('\n')) {
        const h = /^@@ -\S+ \+(\d+)/.exec(l); if (h) { n = +h[1]; continue; }
        if (l.startsWith('+') && !l.startsWith('+++')) out.push({ line: n++, text: l.slice(1) });
      }
      diffCache.set(p, out);
    }
    return diffCache.get(p)!;
  };
  let st: string | undefined;
  return {
    head, tree, slug: slugOf(branch), changes, read: show, added,
    blob: p => git(root, 'rev-parse', `${branch}:${p}`).trim(),
    stamp: (kind, key) => { try { return JSON.parse(readFileSync(join(main, 'probe-out', kind, `${key}.json`), 'utf8')); } catch { return undefined; } },
    buildsAdded: added('docs/data/builds.json').map(a => a.text),
    dryRun: q => {
      const wt = worktreeOf(root, branch);
      if (!wt) return { ok: false, out: `no worktree has ${branch} checked out: cannot dry-run ${q}` };
      const r = spawnSync(process.execPath, ['tools/harness/queue.ts', q, '--dry-run'], { cwd: wt, encoding: 'utf8', timeout: 120000, windowsHide: true });
      return { ok: r.status === 0, out: (r.stderr || '') + (r.stdout || '') };
    },
    selftestText: () => st ??= git(root, 'grep', '-h', '-I', '', branch, '--', 'tools/selftest') ,
  };
}

function render(rows: Row[]): string {
  return rows.map(r => `${r.status.padEnd(4)} ${r.check.padEnd(13)} ${r.detail[0]}${r.detail.slice(1).map(d => `\n${' '.repeat(19)}${d}`).join('')}`).join('\n');
}

// ---------------------------------------------------------------- self-check
function selfCheck() {
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const mk = (o: Partial<Ctx> = {}): Ctx => ({
    head: 'abc1234567', tree: 'tree1234567', slug: 'lane-1210', changes: [], read: () => '', added: () => [], blob: p => `blob-${p}`, stamp: () => undefined, buildsAdded: [],
    dryRun: () => ({ ok: true, out: '' }), selftestText: () => 'FooCore selftest', ...o,
  });
  const ch = (...p: string[]): Change[] => p.map(path => ({ status: 'M', path }));
  // 1 selftest
  ok(checkSelftest(mk()).status === 'FAIL', 'no stamp fails');
  ok(checkSelftest(mk({ stamp: () => ({ pass: 90, fail: 1 }) })).status === 'FAIL', 'fail stamp fails');
  ok(checkSelftest(mk({ stamp: (k, key) => key === 'tree1234567' ? { pass: 90, fail: 0 } : undefined })).status === 'PASS', 'green stamp passes');
  // 2 mutation
  ok(isCore('mods/ts3fixes/src/FooCore.cs') && isCore('tools/a.ts') && !isCore('tools/selftest/x/run.ts') && !isCore('mods/ts3fixes/src/Fixes.cs'), 'isCore');
  const core = ch('mods/ts3fixes/src/FooCore.cs');
  ok(checkMutation(mk({ changes: core })).status === 'FAIL', 'core without mutation record fails');
  ok(checkMutation(mk({ changes: core, selftestText: () => '' })).detail[0].includes('no selftest'), 'core without selftest');
  const mut = (m: any) => mk({ changes: core, stamp: (k, key) => k === 'mutation' && key === 'blob-mods/ts3fixes/src/FooCore.cs' ? m : undefined });
  ok(checkMutation(mut({ killed: 3, survived: 0 })).status === 'PASS', 'killed passes');
  ok(checkMutation(mut({ killed: 0, survived: 0 })).status === 'FAIL', '0 killed fails');
  ok(checkMutation(mut({ killed: 3, survived: 1 })).status === 'FAIL', 'survivor fails');
  ok(checkMutation(mut({ killed: 3, survived: 1, equivalent: ['m7'] })).status === 'PASS', 'equivalent survivor passes');
  ok(checkMutation(mk({ changes: ch('tools/x.ts'), read: () => 'const MUTANTS = []; --self-check' })).status === 'PASS', 'inline mutants pass');
  ok(checkMutation(mk({ changes: ch('docs/a.md') })).status === 'PASS', 'no core = pass');
  // 3 docs
  const good = 'Pre-Mortem: x\nStatic review: y';
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md', 'PLAN.md', 'docs/data/fix-ledger.jsonl'), read: p => p.startsWith('docs/') ? good : '' })).status === 'PASS', 'docs ok');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md', 'PLAN.md', 'docs/data/fix-ledger.jsonl'), read: () => 'pre-mortem only' })).detail.join().includes('static review'), 'static review missing');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs', 'docs/400-x.md'), read: () => good })).detail.length === 2, 'PLAN + ledger missing');
  ok(checkDocs(mk({ changes: ch('mods/a/src/B.cs') })).status === 'FAIL', 'no doc fails');
  ok(checkDocs(mk({ changes: ch('README.md') })).status === 'PASS', 'no code, no docs passes');
  // 4 build + queues
  ok(checkBuild(mk({ changes: ch('native/ts3native/a.cpp') })).status === 'FAIL', 'build row missing');
  ok(checkBuild(mk({ changes: ch('native/ts3native/a.cpp'), buildsAdded: ['{"name":"asi.lane-1210"}'] })).status === 'PASS', 'build row present');
  ok(checkBuild(mk({ changes: ch('tools/harness/queues/q.json'), dryRun: () => ({ ok: false, out: 'regexCases has no case for /x/' }) })).status === 'FAIL', 'dry-run fail');
  ok(checkBuild(mk({ changes: ch('tools/harness/queues/q.json') })).status === 'PASS', 'dry-run ok');
  // 5 household
  const hh = (text: string, extra = '') => mk({ changes: ch('mods/a/src/B.cs'), read: () => `${extra}\n${text}`, added: () => [{ line: 2, text }] });
  ok(checkHousehold(hh('int cap = 5;')).status === 'WARN' && checkHousehold(hh('int cap = 5;')).detail[0].startsWith('mods/a/src/B.cs:2'), 'cap without exempt warns');
  ok(checkHousehold(hh('int cap = 5;', 'if (HhExempt(sim)) return;')).status === 'PASS', 'exempt nearby passes');
  ok(checkHousehold(hh('// skip this')).status === 'PASS', 'comment ignored');
  ok(checkHousehold(hh('int x = 1;')).status === 'PASS', 'plain line ok');
  ok(render(runChecks(mk())).split('\n').length >= 5, 'render rows');
  console.log('gate-check self-check ok');
}

// ---------------------------------------------------------------- main
function main() {
  const { values: v } = parseArgs({ options: { branch: { type: 'string' }, base: { type: 'string' }, json: { type: 'boolean' }, 'no-stamp': { type: 'boolean' }, 'self-check': { type: 'boolean' }, 'record-mutation': { type: 'string' }, killed: { type: 'string' }, survived: { type: 'string' }, equivalent: { type: 'string' } } });
  if (v['self-check']) return selfCheck();
  const root = process.cwd();
  if (v['record-mutation']) {
    const p = v['record-mutation'], blob = git(root, 'hash-object', p).trim(), dir = join(mainRoot(root), 'probe-out', 'mutation');
    mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, `${blob}.json`), JSON.stringify({ file: p, killed: +(v.killed ?? 0), survived: +(v.survived ?? 0), equivalent: (v.equivalent ?? '').split(',').filter(Boolean), at: new Date().toISOString() }));
    console.log(`mutation record for ${p} (${blob.slice(0, 10)}): killed ${v.killed ?? 0}, survived ${v.survived ?? 0}`);
    return;
  }
  if (!v.branch) { console.error('usage: gate-check.ts --branch <b> [--base <ref>] [--json] | --record-mutation <file> --killed N | --self-check'); process.exit(2); }
  const base = v.base ?? 'master';
  const c = build(root, v.branch, base), rows = runChecks(c), fail = rows.some(r => r.status === 'FAIL');
  if (v.json) console.log(JSON.stringify({ branch: v.branch, base, sha: c.head, pass: !fail, rows }, null, 1));
  else console.log(`gate-check ${v.branch} (${c.head.slice(0, 10)}) vs ${base}: ${c.changes.length} changed files\n${render(rows)}\nGATE ${fail ? 'FAIL' : 'PASS'}`);
  if (!fail && !v['no-stamp']) {
    const dir = join(mainRoot(root), 'probe-out', 'gate'); mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, `${v.branch.replace(/[\\/]/g, '__')}.json`), JSON.stringify({ branch: v.branch, sha: c.head, base, at: new Date().toISOString() }));
  }
  process.exit(fail ? 2 : 0);
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url))) main();
