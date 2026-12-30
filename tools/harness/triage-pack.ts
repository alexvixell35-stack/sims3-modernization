// One small markdown pack per failed clouded job (docs/378 §6, Rodney 2026-12-09 "triage agents only get the FAILING data"):
// verdict lines, triage-diff class per check, for UNKNOWN only the differing lots / <= 20 raw lines / new script errors, the
// package/asi/ini read-back vs the pinned build, build id + candidate fix commits, "covered by pending branch" flag
// (docs/data/triage-pending-fixes.json), and the paths of the full logs. READ-ONLY except the pack files.
//   node tools/harness/triage-pack.ts <queue | queue.jsonl | job.log> [--job id] [--since utc] [--out file|dir] [--root <checkout>]
//   node tools/harness/triage-pack.ts --chain <name> --since <utc> [--out dir]     every failed queue of a chain, one summary line per job
//   node tools/harness/triage-pack.ts --self-check
// Exit 0 = nothing needs an agent (all KNOWN / EXPECTED / covered-pending, read-back ok), 2 = some job has UNKNOWN or a read-back
// mismatch, 1 = usage or input error. Output: one line per pack `<job> <class> <bytes> B <path>`.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { classifyRun, gitInBuild, loadCatalog, report, resolveInput, roots, runsFrom, type Cause, type InBuild, type Run } from './triage-diff.ts';
import { loadKnown, matchKnown, parseScriptError } from './known-script-errors.ts';
import { IDENT } from './clouded-objdiff.ts';
import { productNames } from '../product-names.ts';
import { isPre } from './precheck.ts';
import { QUEUE_DIR } from './hold.ts';

const REPO = resolve(import.meta.dirname, '..', '..');
const PENDING = process.env.TS3_TRIAGE_PENDING || join(REPO, 'docs', 'data', 'triage-pending-fixes.json');   // env: self-check fixtures
const LEDGER = join(REPO, 'docs', 'data', 'fix-ledger.jsonl');
const MAX = 8192;

// mutant: ["pending tip dropped from the fix list", "fix: [p.tip], class", "fix: [], class"]
// mutant: ["wrong asi build passes", "if (!bc.asiDb.includes(base(row.asi))) bad.push", "if (false) bad.push"]
// mutant: ["wrong fixes package passes", "!bc.fixesDb.includes(base(bc.fixesExpected))", "false"]
// mutant: ["tuning difference passes", "bc.fixesExpectedTuning !== bc.fixesTuning", "false"]
// mutant: ["version difference passes", "bc.version !== bc.logVersion) bad.push", "false) bad.push"]
// mutant: ["ini difference passes", "row.ini?.[k] === undefined || String(row.ini[k]) !== String(v)", "false"]
// mutant: ["stale native log passes", "if (stale) return { ok: false", "if (false) return { ok: false"]
// mutant: ["pre-check abort sent to an agent", "const needsAgent = !pre && (", "const needsAgent = ("]
// mutant: ["bad read-back needs no agent", "(unknown || !rb.ok);", "unknown;"]
// mutant: ["hollow-pre not classed", "const cls = pre ? 'hollow-pre'", "const cls = false ? 'hollow-pre'"]
// mutant: ["fix missing from the build reported as in", "false: 'not in build'", "false: 'IN build'"]
// mutant: ["8 KB cap off", "if (Buffer.byteLength(text) > MAX)", "if (false)"]
// mutant: ["older results picked up", " && dateOf(f) >= sinceDate", ""]
// mutant: ["one --out file for two jobs", "packs.length > 1) for", "packs.length > 2) for"]
// mutant: ["agent need exits 0", "process.exit(packs.some(p => p.needsAgent) ? 2 : 0);", "process.exit(0);"]
// mutant: ["nothing to do exits 2", "packs.some(p => p.needsAgent) ? 2 : 0", "packs.some(p => p.needsAgent) ? 2 : 2"]
// mutant: ["input error exits 0", "(e as Error).message}`); process.exit(1);", "(e as Error).message}`); process.exit(0);"]
// pending branch = a Cause whose fix is the branch tip: KNOWN "fixed in <tip>, not in build X" until the tip is in the build
export type Pending = Cause & { branch: string; tip: string };
export const loadPending = (f = PENDING): Pending[] => (existsSync(f) ? JSON.parse(readFileSync(f, 'utf8')).pending : []).map((p: any) => ({ ...p, id: `pending:${p.id}`, verdict: 'known', fix: [p.tip], class: `pending ${p.branch}@${String(p.tip).slice(0, 9)}: ${p.note ?? ''}` }));

const short = (s: string, n = 200) => (s.length > n ? s.slice(0, n - 3) + '...' : s);

// asi / fixes package / version / ini read back against the pin; any problem = variant collapse (the arm did not run what the queue pinned)
export function readback(row: any, queueJob?: any, nativeHead?: string): { ok: boolean; line: string } {
  const bc = row.buildCheck, bad: string[] = [], info: string[] = [];
  if (!bc) return { ok: true, line: 'readback: no buildCheck in the row' };
  const base = (p: unknown) => basename(String(p ?? '').replace(/\\/g, '/'));
  if (row.asi && Array.isArray(bc.asiDb)) {
    if (!bc.asiDb.includes(base(row.asi))) bad.push(`asi sha ${String(bc.asiSha).slice(0, 12)} is [${bc.asiDb.join(',') || 'unknown build'}], pinned ${base(row.asi)}`);
    else if (bc.asiDb.length > 1) info.push(`asi sha shared by ${bc.asiDb.length} builds`);
  }
  if (bc.fixesExpected && Array.isArray(bc.fixesDb) && !bc.fixesDb.includes(base(bc.fixesExpected))) bad.push(`fixes package is [${bc.fixesDb.join(',') || 'unknown'}], pinned ${base(bc.fixesExpected)}`);
  if (bc.fixesExpectedTuning && bc.fixesTuning && bc.fixesExpectedTuning !== bc.fixesTuning) bad.push('fixes tuning sha differs from the pin');
  if (bc.version && bc.logVersion && bc.version !== bc.logVersion) bad.push(`version ${bc.version} vs log ${bc.logVersion}`);
  // a game that never started leaves the previous game's ts3native.log: no logVersion (queue.ts logVersionGate never ran) or a
  // first line older than the job start = STALE-LOG (gapa2-holidaylights 2026-12-20 read 20:54:36 for a 21:04 job)
  const logAt = /^ts3native \S+ (\d{4}-\d\d-\d\d) (\d\d:\d\d:\d\d)/.exec(nativeHead ?? '');
  const stale = bc.version && !bc.logVersion ? 'no version read back from this start'
    : logAt && row.time && Date.parse(`${logAt[1]}T${logAt[2]}`) < Date.parse(row.time) - 5000 ? `ts3native.log starts ${logAt[1]} ${logAt[2]}, before the job start ${row.time}` : '';
  if (stale) return { ok: false, line: `readback: STALE-LOG ${stale}: game did not start` };
  for (const [k, v] of Object.entries(queueJob?.ini ?? {})) if (row.ini?.[k] === undefined || String(row.ini[k]) !== String(v)) bad.push(`ini ${k}: want ${v}, read ${row.ini?.[k] ?? 'unset'}`);
  return { ok: !bad.length, line: bad.length ? `readback: VARIANT-COLLAPSE ${bad.slice(0, 5).join('; ')}` : `readback: ok (asi ${base(row.asi)}, ver ${bc.version ?? '?'}${info.length ? ', ' + info.join(', ') : ''})` };
}

// the job's NEW script errors, known EA ignored, grouped by exception + top 5 frames
export function scriptErrorGroups(names: string[], dir: string, stem: string, job: string): string[] {
  const known = loadKnown(), groups = new Map<string, number>(); let ignored = 0, missing = 0;
  const files = dir !== '.' && existsSync(dir) ? readdirSync(dir) : []; // '.' = dirname(''): no log recorded, not the cwd
  for (const n of names) {
    const f = files.find(x => x.endsWith('-' + n) && x.startsWith(stem) && x.includes(job)) ?? files.find(x => x.endsWith('-' + n));
    if (!f) { missing++; continue; }
    const xml = readFileSync(join(dir, f), 'utf8');
    if (matchKnown(xml, known)) { ignored++; continue; }
    const e = parseScriptError(xml), k = `${e.exception || 'no exception'} | ${e.frames.slice(0, 5).join(' < ') || 'no frames'}`;
    groups.set(k, (groups.get(k) ?? 0) + 1);
  }
  return [...groups].map(([k, n]) => `x${n} ${short(k, 400)}`).concat(ignored || missing ? [`(${ignored} known EA ignored${missing ? `, ${missing} xml not kept` : ''})`] : []);
}

type Ledger = { commit: string; branch: string; note?: string; fixed?: { job: string }[] };
const readLedger = (f = LEDGER): Ledger[] => (existsSync(f) ? readFileSync(f, 'utf8').split(/\r?\n/).filter(Boolean).flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } }) : []);

export type Pack = { job: string; cls: string; needsAgent: boolean; text: string; file: string };
export function packOf(run: Run, cat: Cause[], pending: Pending[], inBuild: InBuild, ledger: Ledger[], names?: ReturnType<typeof productNames>): Pack {
  const row = run.row ?? {}, r = classifyRun(run, [...cat, ...pending], inBuild), rep = report(run, r, false, names);
  const queueFile = run.nativeFile || row.nativeLog ? resolve(dirname(run.nativeFile || row.nativeLog), '..', '..', 'tools', 'harness', 'queues', `${row.queue ?? run.queue}.json`) : '';
  let qjob: any; try { qjob = existsSync(queueFile) ? JSON.parse(readFileSync(queueFile, 'utf8')).jobs?.find((j: any) => j.id === run.job) : undefined; } catch { /* no queue file */ }
  const nf = run.nativeFile || row.nativeLog; let head = ''; try { head = nf && existsSync(nf) ? readFileSync(nf, 'latin1').slice(0, 200) : ''; } catch { /* no log kept */ }
  const rb = readback(row, qjob, head);
  const unknown = rep.unknown, ids = new Set(r.hits.map(h => h.cause?.id).filter(Boolean) as string[]);
  // docs/400: the world could not test the job (precheck.ts HOLLOW-PRE): hollow/harness, never an agent, ahead of every other class
  const pre = isPre(row.verdict);
  const cls = pre ? 'hollow-pre' : unknown ? 'UNKNOWN' : !rb.ok ? 'variant-collapse' : [...ids].some(i => i.startsWith('pending:')) ? 'covered-pending' : r.hits.some(h => h.status === 'KNOWN') ? 'known' : 'expected';
  const needsAgent = !pre && (unknown || !rb.ok);
  const [classBlock, ...detail] = rep.text.split('\n\n');
  const L: string[] = [`# pack ${run.queue} ${run.job}`, `class: ${cls}${needsAgent ? ' (AGENT NEEDED)' : ' (no agent needed)'}`,
    `time ${run.time} -> ${row.end ?? '?'} (${row.minutes ?? '?'} min) exit ${row.exitCode ?? '?'} build ${run.build} ver ${row.buildCheck?.logVersion ?? '?'} repro ${row.run?.repro ?? '-'} noise ${row.noise ?? '-'}${row.crashed ? ' CRASHED' : ''}${row.timedOut ? ' TIMEDOUT' : ''}`,
    '', '## verdict', ...(row.verdict ?? []).filter((v: string) => /FAIL/.test(v) && !/^REPORT/.test(v)).slice(0, 8).map((v: string) => '- ' + short(v, 220)), '', '## triage-diff', classBlock, '', '## ' + rb.line];
  if (unknown) {
    const det = detail.join('\n\n').split('\n').filter(l => !/^  (check|FAIL): /.test(l)); if (det.at(-1) === 'raw:') det.pop();
    if (det.some(l => l.trim())) L.push('', '## unexplained (UNKNOWN only; matches removed)', ...det);
    const se = scriptErrorGroups(row.scriptErrors ?? [], dirname(run.jobLogFile ?? run.nativeFile ?? ''), basename(run.jobLogFile ?? '').replace(new RegExp(`-${run.job}\\.log$`), ''), run.job);
    if (se.length) L.push('', '## new script errors (exception | top 5 frames)', ...se);
  }
  const fixes = new Map<string, string>();
  for (const h of r.hits) for (const f of h.cause?.fix ?? []) fixes.set(f, h.cause!.id);
  for (const l of ledger) if (l.fixed?.some(s => s.job === run.job)) fixes.set(l.commit, `ledger ${l.branch}`);
  if (fixes.size) L.push('', '## candidate fixes vs build ' + run.build, ...[...fixes].slice(0, 8).map(([c, why]) => `- ${c.slice(0, 9)} (${short(why, 60)}): ${{ true: 'IN build', false: 'not in build', undefined: 'unknown' }[String(inBuild(c, run.build)) as 'true']}`));
  L.push('', '## full logs (open only for a named gap: grep -n, slice <= 200 lines)', ...[run.jobLogFile, run.nativeFile, row.machineLog, row.autshadowLog].filter((p): p is string => !!p && existsSync(p)).map(p => '- ' + p));
  let text = L.join('\n') + '\n';
  if (Buffer.byteLength(text) > MAX) { const cut = text.slice(0, MAX - 120).replace(/\n[^\n]*$/, ''); text = cut + '\n... pack cut at 8 KB; full logs below not shown, use triage-diff.ts --lots\n'; }
  return { job: run.job, cls, needsAgent, text, file: '' };
}

const dateOf = (f: string) => /(\d{4}-\d\d-\d\d)\.jsonl$/.exec(f)?.[1] ?? '';
// every results jsonl of a queue name in a checkout from `sinceDate` on (a queue can run past midnight)
export function jsonlsFrom(root: string, name: string, sinceDate: string): string[] {
  const d = join(root, 'probe-out', 'queue'); if (!existsSync(d)) return [];
  const re = new RegExp(`^${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}-\\d{4}-\\d\\d-\\d\\d\\.jsonl$`);
  return readdirSync(d).filter(f => re.test(f) && dateOf(f) >= sinceDate).sort().map(f => join(d, f));
}

function packsFor(jsonls: string[], job: string | undefined, since: string | undefined, out: string | undefined): Pack[] {
  const cat = loadCatalog(), pending = loadPending(), inBuild = gitInBuild(REPO), ledger = readLedger(), packs: Pack[] = [];
  for (const jsonl of jsonls) {
    const runs = runsFrom(jsonl, job, since);
    const names = runs.some(run => run.native.some(l => IDENT.test(l))) ? productNames() : undefined;
    for (const run of runs) {
      const p = packOf(run, cat, pending, inBuild, ledger, names);
      const hhmm = run.time.slice(11, 16).replace(':', ''), stem = basename(jsonl).replace(/\.jsonl$/, '');
      const name = `triage-pack-${stem}-${run.job}-${hhmm}.md`;
      const dir = out && !/\.md$/.test(out) ? resolve(out) : dirname(jsonl);
      p.file = out && /\.md$/.test(out) ? resolve(out) : join(dir, name);
      packs.push(p);
    }
  }
  if (out && /\.md$/.test(out) && packs.length > 1) for (const p of packs) p.file = p.file.replace(/\.md$/, `-${p.job}.md`);
  for (const p of packs) { mkdirSync(dirname(p.file), { recursive: true }); writeFileSync(p.file, p.text); }
  return packs;
}
export const summaryLine = (p: Pack) => `${p.job} ${p.cls} ${Buffer.byteLength(p.text)} B ${p.file}`;

// ---- self-check, fixtures are real lines of the 2026-12-09 clouded-cost-1208 chain
const REAL_VERDICT = 'FAIL: repro step reflect_call answer does not match /clouded-ids: deadrel dead [1-9][0-9]* new [0-9]+ equal [0-9]+ differs 0 disposed 0 lost 0 urns [0-9]+ ghost [0-9]+ ghost-lost 0 /: clouded-ids: deadrel dead 5 new 0 equal 5 differs 0 disposed 0 lost 0 urns 4 ghost 4 ghost-lost 1 hash 6F9C6401';
const REAL_BC = { asiSha: '4f5c9cd76c8612115337dfee5192bdb97107303626af37aec5b668444dde7980', asiDb: ['ts3native.asi.clouded-cost-1208o'], version: '0.36.323-csl1209', fixesDb: ['ts3fixes.package.clouded-cost-1208o'], fixesExpected: 'game-copy/ts3fixes.package.clouded-cost-1208o', fixesTuning: 'aa', fixesExpectedTuning: 'aa', logVersion: '0.36.323-csl1209' };
function selfCheck() {
  const never: InBuild = () => false, cat = loadCatalog().filter(c => c.id !== 'ghost-lost-deadrel');   // the fixture is a ghost-lost line: keep it unexplained here
  const pend = JSON.parse(readFileSync(PENDING, 'utf8')).pending as any[];
  for (const p of pend) { assert.ok(p.cases?.match?.length && p.branch && p.tip, `pending ${p.id}: needs branch, tip, a real line`); for (const l of p.cases.match) assert.match(l, new RegExp(p.match)); for (const l of p.cases.noMatch ?? []) assert.doesNotMatch(l, new RegExp(p.match)); }
  const row = { time: '2026-12-09T06:13:47.256Z', end: '2026-12-09T06:13:55Z', queue: 'q', job: 'j', build: 'abc', asi: 'game-copy/ts3native.asi.clouded-cost-1208o', buildCheck: REAL_BC, exitCode: 1, verdict: [REAL_VERDICT, 'PASS: x'], scriptErrors: [], ini: { 'Clouded.Born': 1 }, run: { repro: 'clouded-ids-bp' } };
  const run: Run = { queue: 'q', job: 'j', time: row.time, build: 'abc', checks: [REAL_VERDICT], native: [], jobLog: [], answer: '', row };
  // readback: ok, then each mutation flips it
  assert.ok(readback(row).ok); assert.match(readback(row).line, /^readback: ok/);
  // stale log: no logVersion, or a first line older than the job start (local time of this machine)
  const { logVersion: _lv, ...noLv } = REAL_BC as any;
  assert.match(readback({ ...row, buildCheck: noLv }).line, /^readback: STALE-LOG no version read back/);
  const at = (ms: number) => { const d = new Date(Date.parse(row.time) + ms), p = (n: number) => String(n).padStart(2, '0'); return `ts3native 0.36.1 ${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}\nhost x`; };
  assert.match(readback(row, undefined, at(-600000)).line, /^readback: STALE-LOG ts3native.log starts .* game did not start$/);
  assert.ok(readback(row, undefined, at(20000)).ok); assert.ok(readback(row, undefined, 'garbage').ok);
  assert.ok(!readback({ ...row, asi: 'game-copy/ts3native.asi.other' }).ok, 'pinned asi not in db = collapse');
  assert.ok(!readback({ ...row, buildCheck: { ...REAL_BC, fixesDb: [] } }).ok); assert.ok(!readback({ ...row, buildCheck: { ...REAL_BC, logVersion: '0.1' } }).ok);
  assert.ok(!readback({ ...row, buildCheck: { ...REAL_BC, fixesTuning: 'bb' } }).ok, 'tuning differs');
  assert.ok(!readback(row, { ini: { 'Clouded.Born': 2 } }).ok, 'ini value differs');
  assert.ok(!readback(row, { ini: { 'Clouded.Born': 1, 'Clouded.Verbose': 1 } }).ok, 'ini key missing in the row'); assert.ok(readback(row, { ini: { 'Clouded.Born': '1' } }).ok);
  // an unexplained check: UNKNOWN, agent needed; a pending entry for it turns it covered-pending (no agent) until its tip is in the build
  let p = packOf(run, cat, [], never, []); assert.equal(p.cls, 'UNKNOWN'); assert.ok(p.needsAgent); assert.match(p.text, /UNKNOWN +FAIL: repro step/); assert.ok(Buffer.byteLength(p.text) < MAX);
  const pc: Pending = { id: 'pending:t', on: 'verdict', verdict: 'known', fix: ['deadbeef1'], class: 'pending feature/x@deadbeef1: ids deadrel ghost-lost', match: 'clouded-ids: deadrel dead [1-9]\\d* new', branch: 'feature/x', tip: 'deadbeef1' };
  p = packOf(run, cat, [pc], never, []); assert.equal(p.cls, 'covered-pending'); assert.ok(!p.needsAgent); assert.doesNotMatch(p.text, /## unexplained/); assert.ok(p.text.includes("deadbeef1 (pending:t): not in build"));
  p = packOf(run, cat, [pc], () => true, []); assert.equal(p.cls, 'UNKNOWN', 'tip already in the build = regression, agent');
  p = packOf({ ...run, row: { ...row, asi: 'game-copy/ts3native.asi.zzz' } }, cat, [pc], never, []); assert.equal(p.cls, 'variant-collapse'); assert.ok(p.needsAgent);
  assert.equal(packOf(run, cat, [{ ...pc, match: 'nothing' }], never, []).cls, 'UNKNOWN', 'mutation: pending regex that does not match');
  // docs/400: a pre-check abort is hollow-pre, no agent, even with an unexplained check or a read-back problem next to it
  p = packOf({ ...run, row: { ...row, verdict: ['FAIL: HOLLOW-PRE deferrableHomes>=1: got 0 (cloudedsaveload: mark source=save lots=0 vacant=0); child stopped'] } }, cat, [], never, []);
  assert.equal(p.cls, 'hollow-pre'); assert.ok(!p.needsAgent); assert.match(p.text, /class: hollow-pre [(]no agent needed[)]/);
  // size cap
  const big = { ...run, checks: Array.from({ length: 60 }, (_, i) => `FAIL: forbidden log lines: log /x${i} ${'y'.repeat(150)}/ 1 lines (want <= 0)`), row: { ...row, verdict: [REAL_VERDICT] } };
  const bigText = packOf({ ...big, queue: 'q'.repeat(9000) }, cat, [], never, []).text;   // the header is the one uncapped field
  assert.ok(Buffer.byteLength(bigText) <= MAX); assert.match(bigText, /pack cut at 8 KB/);
  // end to end on a temp queue dir: exit codes, file name, summary line
  const t = mkdtempSync(join(tmpdir(), 'triage-pack-'));
  try {
    writeFileSync(join(t, 'cat.json'), JSON.stringify({ causes: cat })); writeFileSync(join(t, 'pend.json'), JSON.stringify({ pending: [] }));   // the fixture line stays unexplained
    writeFileSync(join(t, 'qa-2026-12-09.jsonl'), JSON.stringify({ ...row, queue: 'qa', nativeLog: join(t, 'x-ts3native.log') }) + '\n');
    const go = (...a: string[]) => { try { return { code: 0, out: execFileSync(process.execPath, [import.meta.filename, ...a], { stdio: 'pipe', encoding: 'utf8', windowsHide: true, timeout: 60000, env: { ...process.env, TS3_TRIAGE_CATALOG: join(t, 'cat.json'), TS3_TRIAGE_PENDING: join(t, 'pend.json') } }) }; } catch (e: any) { return { code: e.status as number, out: String(e.stdout) }; } };
    const r = go(join(t, 'qa-2026-12-09.jsonl')); assert.equal(r.code, 2); assert.match(r.out, /^j UNKNOWN \d+ B .*triage-pack-qa-2026-12-09-j-0613\.md/m);
    const f = readdirSync(t).find(x => x.endsWith('.md'))!; assert.match(readFileSync(join(t, f), 'utf8'), /^# pack qa j\nclass: UNKNOWN/);
    assert.equal(go(join(t, 'nonexistent.jsonl')).code, 1);
    assert.deepEqual(jsonlsFrom(t, 'qa', '2026-12-10'), []);
    writeFileSync(join(t, 'one.json'), JSON.stringify({ pending: [{ id: 'z', branch: 'b', tip: 'abc', match: 'x' }] }));
    assert.deepEqual(loadPending(join(t, 'one.json'))[0].fix, ['abc']);
    const preRow = { ...row, queue: 'qb', verdict: ['FAIL: HOLLOW-PRE x: child stopped'] };
    writeFileSync(join(t, 'qb-2026-12-09.jsonl'), JSON.stringify(preRow) + '\n' + JSON.stringify({ ...preRow, job: 'k' }) + '\n');
    const two = go(join(t, 'qb-2026-12-09.jsonl'), '--out', join(t, 'one.md')); assert.equal(two.code, 0);
    assert.ok(existsSync(join(t, 'one-j.md')) && existsSync(join(t, 'one-k.md')), '--out x.md: one file per job');
  } finally { rmSync(t, { recursive: true, force: true }); }
  console.log(`triage-pack self-check: ${pend.length} pending entries, readback + class + size + end-to-end ok`);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); process.exit(0); }
  const opt = (k: string) => { const i = a.indexOf(k); return i >= 0 ? a.splice(i, 2)[1] : undefined; };
  const job = opt('--job'), since = opt('--since'), out = opt('--out'), chain = opt('--chain'), root = opt('--root');
  const usage = () => { console.error('usage: node tools/harness/triage-pack.ts <queue | queue.jsonl | job.log> [--job id] [--since utc] [--out file|dir] [--root checkout] | --chain <name> --since <utc> [--out dir] | --self-check'); process.exit(1); };
  let packs: Pack[] = [];
  try {
    if (chain) {
      if (!since) usage();
      const st = JSON.parse(readFileSync(join(QUEUE_DIR, `chain-${chain}.json`), 'utf8')) as { queues: { cwd: string; queue: string; start?: string; exit?: number }[] };
      const sinceIso = since!.replace(' ', 'T');
      for (const q of st.queues) {
        if (!q.start || (q.exit ?? 0) === 0 || q.start.replace(' ', 'T') < sinceIso) continue;
        const name = basename(q.queue).replace(/\.json$/, '');
        packs.push(...packsFor(jsonlsFrom(q.cwd, name, q.start.slice(0, 10)), undefined, q.start, out));
      }
    } else {
      if (a.length !== 1) usage();
      const arg = a[0];
      if (root && !/\.(jsonl|log)$/.test(arg)) { const day = since ? since.slice(0, 10) : '0000-00-00'; packs = packsFor(jsonlsFrom(resolve(root), arg, day), job, since, out); }
      else { const src = resolveInput(arg); packs = packsFor([src.jsonl], job ?? src.job, since, out); }
    }
  } catch (e) { console.error(`triage-pack: ${(e as Error).message}`); process.exit(1); }
  if (!packs.length) console.log(since ? `no failed row at or after --since ${since} (row times are UTC, not PHT)` : 'no failed row');
  for (const p of packs) console.log(summaryLine(p));
  void roots;
  process.exit(packs.some(p => p.needsAgent) ? 2 : 0);
}
