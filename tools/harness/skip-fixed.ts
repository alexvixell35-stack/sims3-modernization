// Skip jobs whose known failure is already fixed (docs/377 "Skip fixed failures"). queue.ts calls skipFixedGate before each job.
//   node tools/harness/skip-fixed.ts check <queue.json> [--job id]     dry run: what the gate would do per job
//   node tools/harness/skip-fixed.ts deferred <chain>                  chain.ts specs of the jobs skipped in that chain (for the merger's repin)
//   node tools/harness/skip-fixed.ts --self-test
// A fix-ledger row may carry `fixed: FailSig[]` (propagate.ts add --queue --job --fail). A job is SKIPPED only when a hard step (or
// logRequire key) matches a signature in the same world and the fix is provably NOT in the job's pinned build; a soft/optional step
// match runs and marks row.knownFixed; anything else (other world, other args, unknown build commit) runs and is logged.
// Acts only inside a live chain (outside it only logs "would skip"). TS3_SKIP_FIXED=0 turns it off.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { QUEUE_DIR } from './hold.ts';
import { loadDb, type Build } from '../builds.ts';
import { fixBase, needsOf, queuePins, readLedger, type Fix } from './propagate.ts';
import { cleanGitEnv } from '../git-env.ts';

export type FailSig = { job: string; world: string; cmd?: string; args?: unknown; mustMatch?: string; logRe?: string };
export type Tri = 'yes' | 'no' | 'unknown';
export type Decision = { action: 'skip' | 'known' | 'run'; why: string; fix?: Fix; sig?: FailSig; notes: string[] };

const FAIL_STEP_RE = /repro step (\w+) answer does not match \/(.*?)\/: /, LOG_RE = /events not fired: log \/(.*?)\/ \d+ lines \(want/;
// mutant: ["step FAIL text not parsed", "if (m) return { cmd: m[1], mustMatch: m[2] };", "if (false) return { cmd: m[1], mustMatch: m[2] };"]
export function parseFail(text: string): { cmd: string; mustMatch: string } | { logRe: string } | null {
  const m = FAIL_STEP_RE.exec(text); if (m) return { cmd: m[1], mustMatch: m[2] };
  const l = LOG_RE.exec(text); return l ? { logRe: l[1] } : null;
}
const flat = (steps: any[] = []): any[] => steps.flatMap(s => [s, ...(Array.isArray(s?.steps) ? flat(s.steps) : [])]);
export const worldOf = (repro: any): string | undefined => flat(repro?.steps).find(s => s.cmd === 'load_world')?.args?.file;
export function reproIdsOf(j: any): string[] {
  const p = j?.run?.profile;
  return [j?.run?.repro, p?.repro, ...(Array.isArray(p?.repros) ? p.repros.map((r: any) => typeof r === 'string' ? r : r?.id) : [])].filter((x): x is string => !!x);
}
const reproCache = new Map<string, any[]>();
export const loadRepros = (root: string): any[] => { const f = join(root, 'tools', 'harness', 'repros.json'); if (!reproCache.has(f)) reproCache.set(f, existsSync(f) ? JSON.parse(readFileSync(f, 'utf8')) : []); return reproCache.get(f)!; };
const jsonEq = (a: unknown, b: unknown) => JSON.stringify(a ?? null) === JSON.stringify(b ?? null);

// the record for `propagate.ts add --queue --job --fail`; throws when the FAIL text names no step of the job's repro
// mutant: ["any-world flag ignored", "world: anyWorld ? '*' : worldOf(r) ?? '*', cmd", "world: worldOf(r) ?? '*', cmd"]
export function makeSig(queueFile: string, jobId: string, fail: string, anyWorld: boolean): FailSig {
  const q = JSON.parse(readFileSync(queueFile, 'utf8')), job = (q.jobs ?? []).find((j: any) => j.id === jobId);
  if (!job) throw new Error(`no job ${jobId} in ${queueFile}`);
  const pf = parseFail(fail); if (!pf) throw new Error('FAIL text names neither "repro step <cmd> answer does not match /re/" nor "events not fired: log /re/ N lines (want"');
  const repros = loadRepros(resolve(dirname(queueFile), '..', '..', '..')), cands = reproIdsOf(job).map(id => repros.find(r => r.id === id)).filter(Boolean);
  if (!cands.length) throw new Error(`job ${jobId}: no repro found in the queue's checkout`);
  if ('logRe' in pf) {
    if (job.logRequire?.[pf.logRe] === undefined) throw new Error(`job ${jobId} has no logRequire key /${pf.logRe}/`);
    return { job: jobId, world: anyWorld ? '*' : worldOf(cands[0]) ?? '*', logRe: pf.logRe };
  }
  for (const r of cands) { const st = flat(r.steps).find(s => s.cmd === pf.cmd && s.mustMatch === pf.mustMatch);
    if (st) return { job: jobId, world: anyWorld ? '*' : worldOf(r) ?? '*', cmd: pf.cmd, ...(st.args !== undefined ? { args: st.args } : {}), mustMatch: pf.mustMatch }; }
  throw new Error(`job ${jobId}: no step ${pf.cmd} with that mustMatch in its repro`);
}

// ---------------------------------------------------------------- is the fix in a rev
const git = (cwd: string, ...a: string[]) => spawnSync('git', a, { cwd, encoding: 'utf8', windowsHide: true, timeout: 60000 });
const has = (cwd: string, c: string) => git(cwd, 'cat-file', '-e', `${c}^{commit}`).status === 0;
// mutant: ["cherry-picked fix not seen", "'--right-only', '--cherry-pick', ", "'--right-only', "]
export function containsFix(cwd: string, rev: string, fix: Pick<Fix, 'commit' | 'base'>): Tri {
  if (!has(cwd, rev) || !has(cwd, fix.commit)) return 'unknown';
  if (git(cwd, 'merge-base', '--is-ancestor', fix.commit, rev).status === 0) return 'yes';
  const base = fixBase(fix as Fix, cwd); if (!base) return 'no';
  const r = git(cwd, 'rev-list', '--no-merges', '--right-only', '--cherry-pick', `${rev}...${fix.commit}`, `^${base}`);
  return r.status !== 0 ? 'unknown' : r.stdout.trim() ? 'no' : 'yes';
}
const PIN_OF: Record<string, string> = { native: 'asi', ini: 'iniBase', fixes: 'fixesPackage', agent: 'agentPackage' };
// mutant: ["a part without the fix ignored", "parts.some(p => p.tri === 'no') ? 'no'", "false ? 'no'"]
// mutant: ["pin without a commit trusted", "tri: b?.commit ? containsFix(cwd, b.commit, fix) : 'unknown'", "tri: b?.commit ? containsFix(cwd, b.commit, fix) : 'no'"]
export function fixInJob(cwd: string, job: any, top: any, fix: Fix, db: Build[]): { tri: Tri; why: string } {
  // 12-23 route-dest rerun1: a harness row's base is merge-base with master, on an unmerged line the whole line; every pinned build then "lacked" the fix
  if (fix.kind === 'harness') fix = { ...fix, base: `${fix.commit}^` };
  const base = fixBase(fix, cwd); if (!base || !has(cwd, fix.commit)) return { tri: 'unknown', why: 'fix commit or base not in this repo' };
  const d = git(cwd, 'diff', '--name-only', base, fix.commit); if (d.status !== 0) return { tri: 'unknown', why: 'git diff failed' };
  const changed = d.stdout.split('\n').map(s => s.trim()).filter(Boolean), pins = queuePins(JSON.stringify({ ...(top?.agentPackage ? { agentPackage: top.agentPackage } : {}), jobs: [job] }));
  const needs = needsOf(changed, pins), parts: { part: string; tri: Tri }[] = [];
  for (const [k, pk] of Object.entries(PIN_OF)) if ((needs as any)[k]) {
    const name = String(pins[pk]?.[0] ?? '').split(/[\\/]/).pop(), b: any = db.find(x => x.name === name);
    parts.push({ part: `${pk} ${name}`, tri: b?.commit ? containsFix(cwd, b.commit, fix) : 'unknown' });
  }
  if (changed.some(f => f.startsWith('tools/')) || (!parts.length && fix.kind !== 'game')) parts.push({ part: 'worktree HEAD', tri: containsFix(cwd, 'HEAD', fix) });
  if (!parts.length) return { tri: 'unknown', why: 'fix changes nothing pinned or harness' };
  const tri: Tri = parts.some(p => p.tri === 'no') ? 'no' : parts.some(p => p.tri === 'unknown') ? 'unknown' : 'yes';
  return { tri, why: parts.map(p => `${p.part}=${p.tri}`).join(', ') };
}

// ---------------------------------------------------------------- match
// mutant: ["other args match", "if (!jsonEq(st.args, sig.args)) { other = 'other args'; continue; }", "if (false) { other = 'other args'; continue; }"]
// mutant: ["other world matches", "if (sig.world !== '*' && worldOf(r) !== sig.world) { other =", "if (false) { other ="]
// mutant: ["soft step skipped", "const soft = !!(st.soft || st.optional);", "const soft = false;"]
// mutant: ["unknown build skipped", "if (f.tri !== 'no') {", "if (f.tri === 'yes') {"]
// mutant: ["log key of another world skipped", "if (sig.world === '*' || rs.some(r => worldOf(r) === sig.world)) hit = 'hard';", "if (true) hit = 'hard';"]
export function decideJob(job: any, ctx: { repros: any[]; fixes: Fix[]; inJob: (fix: Fix) => { tri: Tri; why: string } }): Decision {
  const notes: string[] = [], rs = reproIdsOf(job).map(id => ctx.repros.find(r => r.id === id)).filter(Boolean);
  let best: Decision | undefined; const rank = { skip: 2, known: 1, run: 0 };
  for (const fix of ctx.fixes) for (const sig of fix.fixed ?? []) {
    const tag = `${fix.branch} ${fix.commit.slice(0, 9)} (${sig.job})`;
    let hit: 'hard' | 'soft' | undefined, other = '';
    if (sig.logRe !== undefined) { if (job.logRequire?.[sig.logRe] !== undefined) { if (sig.world === '*' || rs.some(r => worldOf(r) === sig.world)) hit = 'hard'; else other = 'other world'; } }
    else for (const r of rs) for (const st of flat(r.steps)) {
      if (st.cmd !== sig.cmd || st.mustMatch !== sig.mustMatch) continue;
      if (!jsonEq(st.args, sig.args)) { other = 'other args'; continue; }
      if (sig.world !== '*' && worldOf(r) !== sig.world) { other = `other world ${worldOf(r) ?? '?'}`; continue; }
      const soft = !!(st.soft || st.optional); if (!hit || (hit === 'soft' && !soft)) hit = soft ? 'soft' : 'hard';
    }
    if (!hit) { if (other) notes.push(`${tag}: ambiguous (${other}), runs`); continue; }
    const f = ctx.inJob(fix);
    if (f.tri !== 'no') { notes.push(`${tag}: matches but fix ${f.tri === 'yes' ? 'is in the build' : 'unknown in build'} (${f.why}), runs`); continue; }
    const d: Decision = hit === 'hard' ? { action: 'skip', why: `${tag} fix ${fix.branch} ${fix.commit.slice(0, 9)} not in build (${f.why})`, fix, sig, notes }
      : { action: 'known', why: `${tag} soft step, fix ${fix.branch} ${fix.commit.slice(0, 9)} not in build`, fix, sig, notes };
    if (!best || rank[d.action] > rank[best.action]) best = d;
  }
  return best ?? { action: 'run', why: 'no record matches', notes };
}

// ---------------------------------------------------------------- live chain + deferred list
const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
// mutant: ["dead chain counted live", "if (!s || s.ended || s.stopped || !isAlive(s.pid)) continue;", "if (!s || s.ended || s.stopped) continue;"]
export function liveChainOf(queueDir: string, file: string, isAlive = alive): string | undefined {
  if (!existsSync(queueDir)) return undefined;
  const want = resolve(file).toLowerCase();
  for (const f of readdirSync(queueDir).filter(x => /^chain-.+\.json$/.test(x))) {
    let s: any; try { s = JSON.parse(readFileSync(join(queueDir, f), 'utf8')); } catch { continue; }
    if (!s || s.ended || s.stopped || !isAlive(s.pid)) continue;
    if ((s.queues ?? []).some((q: any) => q.status === 'run' && resolve(q.cwd, q.queue).toLowerCase() === want)) return s.name;
  }
  return undefined;
}
export type Deferred = { chain: string; jobs: { at: string; cwd: string; queue: string; job: string; fix: { branch: string; commit: string }; sig: FailSig; why: string }[] };
const deferredFile = (dir: string, chain: string) => join(dir, `${chain}-deferred.json`);
export const readDeferred = (dir: string, chain: string): Deferred => { try { return JSON.parse(readFileSync(deferredFile(dir, chain), 'utf8')); } catch { return { chain, jobs: [] }; } };
// mutant: ["deferred job listed twice", "d.jobs = d.jobs.filter(j => !(j.cwd === e.cwd && j.queue === e.queue && j.job === e.job)); ", ""]
export function addDeferred(dir: string, chain: string, e: Deferred['jobs'][number]) {
  const d = readDeferred(dir, chain); d.jobs = d.jobs.filter(j => !(j.cwd === e.cwd && j.queue === e.queue && j.job === e.job)); d.jobs.push(e);
  mkdirSync(dir, { recursive: true }); writeFileSync(deferredFile(dir, chain), JSON.stringify(d, null, 1));
}
export function deferredSpecs(d: Deferred, mainRoot: string): string[] {
  const g = new Map<string, string[]>();
  for (const j of d.jobs) { const r = relative(mainRoot, j.cwd).replace(/\\/g, '/'), k = `${r && !r.startsWith('..') ? r : j.cwd.replace(/\\/g, '/')}:${j.queue.replace(/\\/g, '/')}`; g.set(k, [...(g.get(k) ?? []), j.job]); }
  return [...g].map(([k, jobs]) => `${k}?--only=${jobs.join(',')}`);
}

// ---------------------------------------------------------------- the gate queue.ts calls
// mutant: ["skip outside a live chain", "if (!chain) { log(", "if (false) { log("]
export function skipFixedGate(file: string, top: any, job: any, cwd: string, log: (m: string) => void, o: { queueDir?: string; ledger?: Fix[]; inJob?: (fix: Fix) => { tri: Tri; why: string } } = {}): { skip?: string; known?: string } | null {
  if (process.env.TS3_SKIP_FIXED === '0') return null;
  const fixes = (o.ledger ?? readLedger()).filter(f => f.fixed?.length); if (!fixes.length) return null;
  const db = loadDb(join(cwd, 'docs', 'data', 'builds.json')), dec = decideJob(job, { repros: loadRepros(cwd), fixes, inJob: o.inJob ?? (fix => fixInJob(cwd, job, top, fix, db)) });
  dec.notes.forEach(n => log(`${job.id}: skip-fixed: ${n}`));
  if (dec.action === 'run') return null;
  if (dec.action === 'known') { log(`${job.id}: skip-fixed: known failure, runs: ${dec.why}`); return { known: dec.why }; }
  const dir = o.queueDir ?? QUEUE_DIR, chain = liveChainOf(dir, file);
  if (!chain) { log(`${job.id}: skip-fixed: would skip (no live chain, so it runs): ${dec.why}`); return null; }
  addDeferred(dir, chain, { at: new Date().toISOString(), cwd: resolve(cwd), queue: relative(cwd, resolve(file)).replace(/\\/g, '/'), job: job.id, fix: { branch: dec.fix!.branch, commit: dec.fix!.commit }, sig: dec.sig!, why: dec.why });
  return { skip: `${dec.fix!.branch} ${dec.fix!.commit.slice(0, 9)}: ${dec.why}` };
}

// ---------------------------------------------------------------- CLI
function main(a: string[]) {
  const [cmd, arg] = a, MAIN = (() => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, encoding: 'utf8', timeout: 15000 }).trim()); } catch { return process.cwd(); } })();
  if (cmd === 'deferred' && arg) { const d = readDeferred(QUEUE_DIR, arg); if (!d.jobs.length) console.log(`no deferred jobs for chain ${arg}`); deferredSpecs(d, MAIN).forEach(s => console.log(s)); return; }
  if (cmd === 'check' && arg) {
    const q = JSON.parse(readFileSync(arg, 'utf8')), only = a.includes('--job') ? a[a.indexOf('--job') + 1] : '', root = resolve(dirname(resolve(arg)), '..', '..', '..');
    const fixes = readLedger().filter(f => f.fixed?.length), db = loadDb(join(root, 'docs', 'data', 'builds.json'));
    console.log(`${fixes.length} ledger row(s) with fixed signatures`);
    for (const j of q.jobs.filter((x: any) => !only || x.id === only)) { const d = decideJob(j, { repros: loadRepros(root), fixes, inJob: f => fixInJob(root, j, q, f, db) }); console.log(`${j.id}: ${d.action}${d.action === 'run' ? '' : ` ${d.why}`}`); d.notes.forEach(n => console.log(`  ${n}`)); }
    return;
  }
  console.error('usage: skip-fixed.ts check <queue.json> [--job id] | deferred <chain> | --self-test'); process.exit(2);
}

function selfTest() {
  cleanGitEnv();
  // real lines (chain-clouded-1207r1f, 12-08)
  const careers = 'FAIL: repro step reflect_call answer does not match /cloudedborn: careers equal [1-9][0-9]* differs 0 missing 0 jobs [1-9][0-9]* held 0/: cloudedborn: careers equal 0 differs 0 missing 67 jobs 0 held 0 regen 88 picks 0 first 0xF87500F61A44F070 Beau Merrick missing';
  const rhhh = 'FAIL: repro step reflect_call answer does not match /cloudedborn: rhhh parked [1-9]\\d* rhout [1-9]\\d* readers ok /: cloudedborn: rhhh parked 0 rhout 0 readers FAIL  guards 0 demand 0 on True';
  const soft = 'SOFT FAIL step 21 reflect_call: FAIL: repro step reflect_call answer does not match /clouded-desim: gohome-check sim=.* paged=True instantiated=True/: clouded-desim: gohome-check none (gone 3)';
  const logf = 'FAIL: events not fired: log /clouded: born manifest-written lots=[1-9]/ 0 lines (want >= 1); log /x/ 0 lines (want >= 1)';
  const cRe = 'cloudedborn: careers equal [1-9][0-9]* differs 0 missing 0 jobs [1-9][0-9]* held 0', hRe = 'cloudedborn: rhhh parked [1-9]\\d* rhout [1-9]\\d* readers ok ';
  assert.deepEqual(parseFail(careers), { cmd: 'reflect_call', mustMatch: cRe }); assert.deepEqual(parseFail(rhhh), { cmd: 'reflect_call', mustMatch: hRe });
  assert.deepEqual(parseFail(soft), { cmd: 'reflect_call', mustMatch: 'clouded-desim: gohome-check sim=.* paged=True instantiated=True' });
  assert.deepEqual(parseFail(logf), { logRe: 'clouded: born manifest-written lots=[1-9]' }); assert.equal(parseFail('FAIL: timeout'), null);
  assert.ok(new RegExp(cRe).test('cloudedborn: careers equal 5 differs 0 missing 0 jobs 3 held 0') && !new RegExp(cRe).test('cloudedborn: careers equal 0 differs 0 missing 67 jobs 0 held 0 regen 88'), 'careers regex: real pass / real fail');
  assert.ok(new RegExp(hRe).test('cloudedborn: rhhh parked 2 rhout 1 readers ok x') && !new RegExp(hRe).test('cloudedborn: rhhh parked 0 rhout 0 readers FAIL  guards 0'), 'rhhh regex: real pass / real fail');

  const step = (args: string, mm: string, extra: object = {}) => ({ cmd: 'reflect_call', args: { path: 'P', args: [args] }, mustMatch: mm, ...extra });
  const repro = (id: string, world: string, steps: any[]) => ({ id, steps: [{ cmd: 'load_world', args: { file: world } }, ...steps] });
  const repros = [repro('proxy-bp', 'Bridgeport.world', [step('careers', cRe), step('desim', 'clouded-desim: gohome-check sim=.* paged=True instantiated=True', { soft: true })]),
    repro('rhhh-bp', 'Bridgeport.world', [step('careers', cRe), step('rhhh', hRe), step('x', 'opt', { optional: true })]),
    repro('rhhh-sv', 'SunLitTides.world', [step('careers', cRe), step('rhhh', hRe)]), repro('proxy-sv', 'SunLitTides.world', [step('careers', cRe)])];
  const job = (id: string, r: string, extra: object = {}) => ({ id, run: { repro: r }, ...extra });
  const fix = (sig: FailSig): Fix => ({ at: 'x', branch: 'bugfix/f', commit: 'a'.repeat(40), kind: 'game', scope: 'all', fixed: [sig] });
  const dec = (j: any, f: Fix, tri: Tri = 'no') => decideJob(j, { repros, fixes: [f], inJob: () => ({ tri, why: 't' }) });
  const careersBp = fix({ job: 'bp-clouded-proxy', world: 'Bridgeport.world', ...(parseFail(careers) as any), args: { path: 'P', args: ['careers'] } });
  assert.equal(dec(job('bp-clouded-rhhh', 'rhhh-bp'), careersBp).action, 'skip', 'careers record skips the same world');
  assert.equal(dec(job('sv-clouded-rhhh', 'rhhh-sv'), careersBp).action, 'run'); assert.match(dec(job('sv-clouded-rhhh', 'rhhh-sv'), careersBp).notes[0], /other world/);
  const argsBp = fix({ ...careersBp.fixed![0], args: { path: 'P', args: ['other'] } }), da = dec(job('bp-clouded-rhhh', 'rhhh-bp'), argsBp);
  assert.equal(da.action, 'run', 'same step, other args: runs'); assert.match(da.notes[0] ?? '', /other args/);
  assert.equal(dec(job('bp-clouded-rhhh', 'rhhh-bp'), careersBp, 'yes').action, 'run', 'fix in the build: runs'); assert.equal(dec(job('bp-clouded-rhhh', 'rhhh-bp'), careersBp, 'unknown').action, 'run', 'unknown: runs');
  const rhhhSv = fix({ job: 'sv-clouded-rhhh', world: 'SunLitTides.world', ...(parseFail(rhhh) as any), args: { path: 'P', args: ['rhhh'] } });
  assert.equal(dec(job('bp-clouded-rhhh', 'rhhh-bp'), rhhhSv).action, 'run'); assert.equal(dec(job('sv-clouded-proxy', 'proxy-sv'), rhhhSv).notes.length, 0, 'no rhhh step: no match');
  assert.equal(dec(job('bp-clouded-rhhh', 'rhhh-bp'), fix({ ...rhhhSv.fixed![0], world: '*' })).action, 'skip', '* world skips');
  const softBp = fix({ job: 'bp-clouded-proxy', world: 'Bridgeport.world', ...(parseFail(soft) as any), args: { path: 'P', args: ['desim'] } });
  assert.equal(dec(job('bp-clouded-proxy', 'proxy-bp'), softBp).action, 'known', 'soft step: known, not skip');
  const opt = fix({ job: 'j', world: '*', cmd: 'reflect_call', mustMatch: 'opt', args: { path: 'P', args: ['x'] } }); assert.equal(dec(job('o', 'rhhh-bp'), opt).action, 'known', 'optional step: known');
  const lg = fix({ job: 'j', world: 'Bridgeport.world', logRe: 'clouded: born manifest-written lots=[1-9]' });
  assert.equal(dec(job('l', 'rhhh-bp', { logRequire: { 'clouded: born manifest-written lots=[1-9]': 1 } }), lg).action, 'skip'); assert.equal(dec(job('l', 'rhhh-bp'), lg).action, 'run');
  assert.equal(dec(job('l', 'rhhh-sv', { logRequire: { 'clouded: born manifest-written lots=[1-9]': 1 } }), lg).action, 'run');
  assert.equal(decideJob(job('z', 'rhhh-bp'), { repros, fixes: [{ ...careersBp, fixed: undefined }], inJob: () => { throw new Error('no'); } }).action, 'run', 'row without fixed: ignored');

  const d = mkdtempSync(join(tmpdir(), 'skipfixed-test-')), env = { ...process.env, GIT_AUTHOR_NAME: 't', GIT_COMMITTER_NAME: 't', GIT_AUTHOR_EMAIL: 't@example.invalid', GIT_COMMITTER_EMAIL: 't@example.invalid' };
  try {
    const g = (cwd: string, ...x: string[]) => execFileSync('git', x, { cwd, env, encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] }).trim();
    const w = (f: string, t: string) => { mkdirSync(dirname(join(d, f)), { recursive: true }); writeFileSync(join(d, f), t); };
    g(d, 'init', '-q', '-b', 'master'); g(d, 'config', 'core.autocrlf', 'false'); w('a.txt', 'a\n'); g(d, 'add', '-A'); g(d, 'commit', '-qm', 'base'); const base = g(d, 'rev-parse', 'HEAD');
    g(d, 'checkout', '-qb', 'fix'); w('mods/ts3fixes/f.cs', 'fix\n'); g(d, 'add', '-A'); g(d, 'commit', '-qm', 'fix'); const fc = g(d, 'rev-parse', 'HEAD');
    g(d, 'checkout', '-q', 'master'); g(d, 'checkout', '-qb', 'pick'); w('b.txt', 'b\n'); g(d, 'add', '-A'); g(d, 'commit', '-qm', 'b'); g(d, 'cherry-pick', '-x', fc); const picked = g(d, 'rev-parse', 'HEAD');
    const fx = { commit: fc, base };
    assert.equal(containsFix(d, fc, fx), 'yes', 'ancestor'); assert.equal(containsFix(d, picked, fx), 'yes', 'cherry-picked'); assert.equal(containsFix(d, base, fx), 'no', 'absent');
    assert.equal(containsFix(d, 'f'.repeat(40), fx), 'unknown', 'missing commit');
    // fixInJob: pinned fixes package commit decides; a pin without a commit is unknown
    const row = (name: string, commit?: string) => ({ name, kind: 'ts3fixes', sha256: '0', created: 'x', ...(commit ? { commit } : {}) }) as unknown as Build;
    const jb = { id: 'j', fixesPackage: 'game-copy/ts3fixes.package.s' }, F = { ...fx, at: 'x', branch: 'fix', kind: 'game', scope: 'all' } as Fix;
    assert.equal(fixInJob(d, jb, {}, F, [row('ts3fixes.package.s', base)]).tri, 'no'); assert.equal(fixInJob(d, jb, {}, F, [row('ts3fixes.package.s', picked)]).tri, 'yes');
    assert.equal(fixInJob(d, jb, {}, F, [row('ts3fixes.package.s')]).tri, 'unknown'); assert.equal(fixInJob(d, jb, {}, F, []).tri, 'unknown');
    g(d, 'checkout', '-q', 'fix'); w('tools/q.json', '{}\n'); g(d, 'add', '-A'); g(d, 'commit', '-qm', 'repro fix');
    const H = { ...F, kind: 'harness', commit: g(d, 'rev-parse', 'HEAD') } as Fix;
    assert.equal(fixInJob(d, jb, {}, H, [row('ts3fixes.package.s', base)]).tri, 'yes', 'harness fix on an unmerged line: pinned builds do not decide');
    g(d, 'checkout', '-q', 'master'); assert.equal(fixInJob(d, jb, {}, H, []).tri, 'no', 'worktree without the harness fix');
    // deferred round trip + liveChainOf + gate
    const qd = join(d, 'qd'); mkdirSync(qd); const qf = join(d, 'tools', 'harness', 'queues', 'q.json'); w('tools/harness/queues/q.json', '{}');
    writeFileSync(join(qd, 'chain-c1.json'), JSON.stringify({ name: 'c1', pid: 4242, queues: [{ status: 'run', cwd: d, queue: 'tools/harness/queues/q.json' }, { status: 'wait', cwd: d, queue: 'other.json' }] }));
    writeFileSync(join(qd, 'chain-c2.json'), JSON.stringify({ name: 'c2', pid: 4242, ended: 'x', queues: [{ status: 'run', cwd: d, queue: 'tools/harness/queues/q.json' }] }));
    assert.equal(liveChainOf(qd, qf, p => p === 4242), 'c1'); assert.equal(liveChainOf(qd, qf, () => false), undefined); assert.equal(liveChainOf(qd, join(d, 'zzz.json'), () => true), undefined);
    w('tools/harness/repros.json', JSON.stringify(repros)); const lines: string[] = [], led = [careersBp];
    const gate = (jb2: any, dir: string) => skipFixedGate(qf, {}, jb2, d, m => lines.push(m), { queueDir: dir, ledger: led, inJob: () => ({ tri: 'no', why: 't' }) });
    assert.equal(gate(job('bp-clouded-rhhh', 'rhhh-bp'), join(d, 'none')), null, 'no live chain: runs'); assert.ok(lines.some(l => /would skip/.test(l)));
    process.env.TS3_SKIP_FIXED = '0'; assert.equal(gate(job('bp-clouded-rhhh', 'rhhh-bp'), qd), null, 'kill switch'); delete process.env.TS3_SKIP_FIXED;
    const alive0 = process.kill; (process as any).kill = (pid: number, s: any) => pid === 4242 ? true : alive0.call(process, pid, s);
    try { const r = gate(job('bp-clouded-rhhh', 'rhhh-bp'), qd); assert.match(r?.skip ?? '', /^bugfix\/f aaaaaaaaa/); gate(job('bp-clouded-rhhh', 'rhhh-bp'), qd); gate(job('bp-clouded-x', 'rhhh-bp'), qd); } finally { (process as any).kill = alive0; }
    const dd = readDeferred(qd, 'c1'); assert.equal(dd.jobs.length, 2, 'deduplicated on cwd|queue|job');
    assert.deepEqual(deferredSpecs(dd, dirname(d)), [`${basename(d)}:tools/harness/queues/q.json?--only=bp-clouded-rhhh,bp-clouded-x`]);
    // makeSig from a real queue + repro
    w('tools/harness/queues/q2.json', JSON.stringify({ jobs: [job('bp-clouded-proxy', 'proxy-bp')] }));
    const sg = makeSig(join(d, 'tools/harness/queues/q2.json'), 'bp-clouded-proxy', careers, false);
    assert.deepEqual(sg, { job: 'bp-clouded-proxy', world: 'Bridgeport.world', cmd: 'reflect_call', args: { path: 'P', args: ['careers'] }, mustMatch: cRe });
    assert.equal(makeSig(join(d, 'tools/harness/queues/q2.json'), 'bp-clouded-proxy', careers, true).world, '*');
    assert.throws(() => makeSig(join(d, 'tools/harness/queues/q2.json'), 'bp-clouded-proxy', rhhh, false), /no step/);
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('skip-fixed self-test ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) { if (process.argv.includes('--self-test')) selfTest(); else main(process.argv.slice(2)); }
