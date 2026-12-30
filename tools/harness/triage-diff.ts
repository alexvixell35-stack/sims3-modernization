// No-AI triage of failed clouded jobs (docs/378, Rodney 2026-12-06 "scripts that do the comparisons"): reads the queue jsonl row
// (verdict lines, build), the job's ts3native.log and the job log slice, builds a per-lot diff table and classifies every failed
// check against docs/data/triage-known-causes.json. READ-ONLY except --append.
//   node tools/harness/triage-diff.ts <queue name | queue .jsonl | job .log> [--job <id>] [--since <utc>] [--lots] [--append] [--last]
//     --job   only rows of this job id        --lots  print every differing lot (default: only lots that are not explained)
//     --since <time> rows from this UTC time on (chain.ts passes the queue start)
//     --last  only the newest failed row      --append also append the output to <queue dir>/triage-<queue>.md (chain.ts does this)
//   node tools/harness/triage-diff.ts --self-check
// Per failed row (<= 10 lines): KNOWN (cause, fixed in commit X, and whether X is in the row's build), EXPECTED (ruled), UNKNOWN (needs
// an agent, followed by the <= 20 most relevant raw lines). Exit 0 when every failed check is KNOWN/EXPECTED, 2 when any is UNKNOWN,
// 1 on a usage or input error.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { findJsonl } from './verdict.ts';
import { explain, IDENT, parseIdentity } from './clouded-objdiff.ts';
import { productNames, type Product } from '../product-names.ts';

export type Cause = { id: string; on: 'verdict' | 'lot'; verdict: 'known' | 'expected' | 'collateral' | 'byLots'; fix?: string[]; class: string;
  match: string; when?: string; lots?: 'rt' | 'differs'; cases?: { match?: string[]; noMatch?: string[]; when?: string[]; whenNoMatch?: string[] } };
const REPO = resolve(import.meta.dirname, '..', '..');
const CATALOG = process.env.TS3_TRIAGE_CATALOG || join(REPO, 'docs', 'data', 'triage-known-causes.json');   // env: self-check fixtures
export const loadCatalog = (f = CATALOG): Cause[] => JSON.parse(readFileSync(f, 'utf8')).causes;

// ---- facts
const LOT = /lot=(0x[0-9A-F]{16})/;
// a check line is judged by itself; events-not-fired / forbidden lines hold one check per `log /re/` part
export function checks(verdict: string[]): string[] {
  const out: string[] = [];
  for (const v of verdict) {
    if (!/FAIL/.test(v) || /^(REPORT|PASS)\b/.test(v) || /: FAIL: \d+ soft step failure/.test(v) || /^\S*\s*soft failures/.test(v)) continue;
    const m = /^FAIL: (events not fired|forbidden log lines): (.*)$/.exec(v);
    if (m) out.push(...m[2].split(/; (?=log \/)/).map(p => `${m[1]}: ${p}`)); else out.push(v);
  }
  return out;
}
export function joinPieces(text: string): string[] {
  const out: string[] = [];
  for (const l of text.split(/\r?\n/)) if (l.startsWith('ts3fixes: + ') && out.length) out[out.length - 1] += l.slice(12); else if (l) out.push(l);
  return out;
}
export type Lot = { lot: string; lines: string[]; judged: string; counts: string; diff: string; rt: boolean; differs: boolean };
const DIFFER = /roundtrip-diff lot=|cloudedborn: differs lot=|reload-in lot=\S+ census=differs|pagein lot=.*census=differs|recloud: FAIL/;
export function lots(native: string[], answer = ''): Lot[] {
  const m = new Map<string, Lot>();
  const get = (lot: string) => { let r = m.get(lot); if (!r) m.set(lot, r = { lot, lines: [], judged: '', counts: '', diff: '', rt: false, differs: false }); return r; };
  for (const l of native) {
    const lot = LOT.exec(l)?.[1]; if (!lot || !/cloudedborn|recloud|clouded-catchup|clouded: (?:born|saveload in)/.test(l)) continue;
    const r = get(lot); r.lines.push(l);
    if (!DIFFER.test(l)) continue;
    const rt = /roundtrip-diff lot=\S+ (?:via=(\w+) )?(.*)$/.exec(l);
    if (rt) { r.rt = true; r.judged = rt[1] ?? 'row'; const c = /^(objects \S+(?: held \S+)?(?: native \S+)?(?: sims \S+)?)/.exec(rt[2]); if (c) r.counts = c[1]; }
    else r.differs = true;
    const d = /diff ((?:missing|extra) [^\n]*?) leveldiff (\S+(?: x\d+)?)/.exec(l) ?? /(census=differs[^\n]*)$/.exec(l);
    if (d && !r.diff) r.diff = d[1] + (d[2] && d[2] !== 'none' && !/^census/.test(d[1]) ? ` [${d[2]}]` : '');
    if (!r.counts) { const c = /objects[= ](\d+\/\d+)/.exec(l); if (c) r.counts = `objects ${c[1]}`; }
  }
  // lots named only in the round trip answer (their roundtrip-diff lines were lost to the log cap)
  for (const e of /\[(0x[^\]]*)\]?/.exec(answer)?.[1].split('; ') ?? []) {
    const lot = /^(0x[0-9A-F]{16}) (.*)$/.exec(e); if (!lot) continue;
    const r = get(lot[1]); if (r.rt) continue;
    r.rt = true; r.judged = /^save /.test(lot[2]) ? 'save' : /^pagein/.test(lot[2]) ? 'pagein' : 'row'; r.counts ||= lot[2].replace(/census \w+\/\w+ ?/, '').trim(); r.lines.push(`answer: ${e}`);
  }
  return [...m.values()].filter(r => r.rt || r.differs);
}

// ---- classification
export type Hit = { what: string; cause?: Cause; status: 'KNOWN' | 'EXPECTED' | 'UNKNOWN'; note: string };
export type InBuild = (fix: string, build: string) => boolean | undefined;
const fixNote = (c: Cause, build: string, inBuild: InBuild): { status: Hit['status']; note: string } => {
  const st = (c.fix ?? []).map(f => ({ f, in: inBuild(f, build) }));
  const missing = st.filter(s => s.in !== true);
  if (!st.length) return { status: 'KNOWN', note: 'no fix commit listed' };
  if (missing.length) return { status: 'KNOWN', note: `fixed in ${missing.map(s => s.f).join(', ')}${missing.some(s => s.in === undefined) ? ' (build ancestry unknown)' : ', not in build ' + build}` };
  return { status: 'UNKNOWN', note: `fix ${st.map(s => s.f).join(', ')} IS in build ${build}: regression or new cause` };
};
export function classifyLot(l: Lot, cat: Cause[], build: string, inBuild: InBuild): Hit {
  const text = l.lines.join('\n');
  const c = cat.find(c => c.on === 'lot' && new RegExp(c.match).test(text));
  if (!c) return { what: l.lot, status: 'UNKNOWN', note: 'no catalog entry' };
  if (c.verdict === 'expected') return { what: l.lot, cause: c, status: 'EXPECTED', note: 'ruled' };
  return { what: l.lot, cause: c, ...fixNote(c, build, inBuild) };
}
export type Run = { queue: string; job: string; time: string; build: string; checks: string[]; native: string[]; jobLog: string[]; answer: string; row?: any; jobLogFile?: string; nativeFile?: string };
// mutant: ["when ignored", "(!c.when || new RegExp(c.when, 'm').test(facts))", "true"]
// mutant: ["collateral stands alone", "if (h.note === 'collateral' && !primary)", "if (false)"]
// mutant: ["fix in build still known", "if (missing.length) return", "if (true) return"]
// mutant: ["unexplained lots hidden", "bad.length ? 'UNKNOWN' : mine.every", "false ? 'UNKNOWN' : mine.every"]
export function classifyRun(run: Run, cat: Cause[], inBuild: InBuild): { hits: Hit[]; lots: { lot: Lot; hit: Hit }[] } {
  const facts = [...run.checks, ...run.native, ...run.jobLog].join('\n');
  const ls = lots(run.native, run.answer).map(lot => ({ lot, hit: classifyLot(lot, cat, run.build, inBuild) }));
  const hits: Hit[] = run.checks.map(ch => {
    const c = cat.find(c => c.on === 'verdict' && new RegExp(c.match).test(ch) && (!c.when || new RegExp(c.when, 'm').test(facts)));
    if (!c) return { what: ch, status: 'UNKNOWN', note: 'no catalog entry' };
    if (c.verdict === 'expected') return { what: ch, cause: c, status: 'EXPECTED', note: 'ruled' };
    if (c.verdict === 'collateral') return { what: ch, cause: c, status: 'KNOWN', note: 'collateral' };
    if (c.verdict === 'byLots') {
      const mine = ls.filter(x => c.lots === 'rt' ? x.lot.rt : x.lot.differs);
      if (!mine.length) return { what: ch, cause: c, status: 'UNKNOWN', note: 'no differing lot in the log (lines lost?)' };
      const bad = mine.filter(x => x.hit.status === 'UNKNOWN');
      return { what: ch, cause: c, status: bad.length ? 'UNKNOWN' : mine.every(x => x.hit.status === 'EXPECTED') ? 'EXPECTED' : 'KNOWN', note: bad.length ? `${bad.length} of ${mine.length} lots unexplained` : `${mine.length} lots explained` };
    }
    return { what: ch, cause: c, ...fixNote(c, run.build, inBuild) };
  });
  // collateral checks stand only when a primary check of the same run is explained
  const primary = hits.some(h => h.status !== 'UNKNOWN' && h.note !== 'collateral');
  for (const h of hits) if (h.note === 'collateral' && !primary) { h.status = 'UNKNOWN'; h.note = 'collateral of nothing explained'; }
  return { hits, lots: ls };
}

// ---- report
const short = (s: string, n = 150) => s.length > n ? s.slice(0, n - 3) + '...' : s;
// docs/370 §145: each differing page-in's identity diff entries, named (runtime catalog name, else the static product name)
export function identityLines(native: string[], names?: Map<string, Product>, cap = 20): string[] {
  const all = native.map(l => parseIdentity(l)).filter(x => x !== null).flatMap(x => [...x!.entries.map(e => explain(e, names)), ...(x!.total > x!.shown ? [`lot ${x!.lot}: ${x!.total - x!.shown} more entries not logged (cap)`] : []), ...x!.bad.map(b => `unparsed entry: ${b}`)]);
  return all.length > cap ? [...all.slice(0, cap), `... ${all.length - cap} more (clouded-objdiff.ts on the log)`] : all;
}

export function report(run: Run, r: ReturnType<typeof classifyRun>, allLots = false, names?: Map<string, Product>): { text: string; unknown: boolean } {
  const unknown = r.hits.some(h => h.status === 'UNKNOWN');
  const head = `## ${run.queue} ${run.job} ${run.time.slice(11, 16)} build ${run.build}: ${unknown ? 'UNKNOWN (needs agent)' : r.hits.some(h => h.status === 'KNOWN') ? 'KNOWN' : 'EXPECTED'}`;
  const groups = new Map<string, { h: Hit; n: number; lotIds: Set<string> }>();
  const add = (h: Hit, key: string) => { const g = groups.get(key); if (g) g.n++; else groups.set(key, { h, n: 1, lotIds: new Set() }); return groups.get(key)!; };
  for (const h of r.hits) {
    if (h.cause?.verdict === 'byLots' && h.status !== 'UNKNOWN') { for (const x of r.lots.filter(x => h.cause!.lots === 'rt' ? x.lot.rt : x.lot.differs)) add(x.hit, `${x.hit.status}|${x.hit.cause?.id}`).lotIds.add(x.lot.lot); continue; }
    if (h.note === 'collateral') continue;
    add(h, h.status === 'UNKNOWN' ? `U|${h.what}` : `${h.status}|${h.cause!.id}`);
  }
  const lines = [head];
  const order = { UNKNOWN: 0, KNOWN: 1, EXPECTED: 2 } as const;
  for (const g of [...groups.values()].sort((a, b) => order[a.h.status] - order[b.h.status])) {
    const lotsTxt = g.lotIds.size ? ` (${g.lotIds.size} lot${g.lotIds.size > 1 ? 's' : ''})` : g.n > 1 ? ` x${g.n}` : '';
    lines.push(g.h.status === 'UNKNOWN' ? `UNKNOWN  ${short(g.h.what)}${g.h.note !== 'no catalog entry' ? ` [${g.h.note}]` : ''}`
      : `${g.h.status.padEnd(8)} ${g.h.cause!.id}: ${short(g.h.cause!.class, 110)}${lotsTxt}; ${g.h.note}`);
  }
  const coll = r.hits.filter(h => h.note === 'collateral').length;
  if (coll) lines.push(`(+${coll} collateral checks)`);
  if (lines.length > 10) lines.splice(9, lines.length - 9, `... ${lines.length - 9} more groups`);
  // unexplained lots matter only when a check is unexplained (a verdict-level cause such as the row baseline covers its lots)
  const show = r.lots.filter(x => allLots || (unknown && x.hit.status === 'UNKNOWN'));
  if (show.length) {
    lines.push('', '| lot | judged-by | counts | class diff | class |', '|---|---|---|---|---|');
    for (const x of show.slice(0, allLots ? 999 : 12)) lines.push(`| ${x.lot.lot} | ${x.lot.judged || 'page-in'} | ${x.lot.counts} | ${short(x.lot.diff || '-', 90)} | ${x.hit.status === 'UNKNOWN' ? `UNKNOWN${x.hit.note.startsWith('fix') ? ' ' + x.hit.cause!.id + ': ' + x.hit.note : ''}` : `${x.hit.status} ${x.hit.cause!.id}`} |`);
    if (show.length > 12 && !allLots) lines.push(`(${show.length - 12} more unexplained lots: --lots)`);
  }
  const idl = identityLines(run.native, names);
  if (idl.length) lines.push('', 'objdiff (identity, docs/370 §145):', ...idl.map(l => '  ' + l));
  if (unknown) {
    const ids = new Set(r.lots.filter(x => x.hit.status === 'UNKNOWN').map(x => x.lot.lot));
    const raw = [...r.hits.filter(h => h.status === 'UNKNOWN').map(h => `check: ${h.what}`),
      ...run.native.filter(l => { const m = LOT.exec(l); return m && ids.has(m[1]) && DIFFER.test(l); }),
      ...run.jobLog.filter(l => /FAIL|ERROR|until .* not met/.test(l))];
    lines.push('', 'raw:', ...[...new Set(raw)].slice(0, 20).map(l => '  ' + short(l, 300)));
  }
  return { text: lines.join('\n'), unknown };
}

// ---- inputs
const UTC_HMS = (iso: string) => { const m = /T(\d\d):(\d\d):(\d\d)/.exec(iso); return m ? +m[1] * 3600 + +m[2] * 60 + +m[3] : NaN; };
export function sliceJobLog(text: string, from: string, to: string): string[] {
  const a = UTC_HMS(from), b = UTC_HMS(to); const out: string[] = []; let inside = false;
  for (const l of text.split(/\r?\n/)) {
    const m = /^(\d\d):(\d\d):(\d\d) /.exec(l);
    if (m) { const t = +m[1] * 3600 + +m[2] * 60 + +m[3]; inside = b >= a ? t >= a && t <= b : t >= a || t <= b; }
    if (inside && l) out.push(l);
  }
  return out;
}
export const failed = (r: any) => r.pass === false || (r.exitCode ?? 0) !== 0 || (r.verdict ?? []).some((v: string) => /^(SOFT )?FAIL|^[\w-]+: FAIL/.test(v));   // also the job line "<repro-id>: FAIL: n soft step failure(s)"
export const gitInBuild = (cwd: string): InBuild => {
  const memo = new Map<string, boolean | undefined>();
  return (fix, build) => {
    const k = fix + ' ' + build; if (memo.has(k)) return memo.get(k);
    let v: boolean | undefined;
    try { execFileSync('git', ['merge-base', '--is-ancestor', fix, build], { cwd, stdio: 'ignore', windowsHide: true, timeout: 15000 }); v = true; }
    catch (e: any) { v = e.status === 1 ? false : undefined; }
    memo.set(k, v); return v;
  };
};
export function runsFrom(jsonl: string, job?: string, since?: string): Run[] {
  const from = since ? since.replace(' ', 'T') : '';
  const dir = dirname(jsonl), stem = basename(jsonl).replace(/\.jsonl$/, '');
  const rows = readFileSync(jsonl, 'utf8').split(/\r?\n/).filter(Boolean).flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } });
  return rows.filter(r => r.job && (!job || r.job === job) && failed(r) && (!from || String(r.time ?? '') >= from)).map(r => {
    let nf: string = r.nativeLog ?? ''; if (nf && !existsSync(nf)) nf = join(dir, basename(nf.replace(/\\/g, '/')));
    const jf = join(dir, `${stem}-${r.job}.log`);
    const cks = checks(r.verdict ?? []);
    return { queue: r.queue ?? stem.replace(/-\d{4}-\d\d-\d\d$/, ''), job: r.job, time: r.time ?? '', build: String(r.build ?? '?'), checks: cks,
      native: nf && existsSync(nf) ? joinPieces(readFileSync(nf, 'utf8')) : [],
      jobLog: existsSync(jf) && r.time && r.end ? sliceJobLog(readFileSync(jf, 'utf8'), r.time, r.end) : [],
      answer: cks.find(c => /roundtrip listed/.test(c)) ?? '', row: r, jobLogFile: jf, nativeFile: nf };
  });
}
// <queue>-<date>-<job>.log -> the jsonl beside it and the job id
function fromJobLog(f: string): { jsonl: string; job: string } | undefined {
  const dir = dirname(resolve(f)), b = basename(f);
  for (const j of readdirSync(dir).filter(x => /-\d{4}-\d\d-\d\d\.jsonl$/.test(x))) { const stem = j.replace(/\.jsonl$/, ''); if (b.startsWith(stem + '-')) return { jsonl: join(dir, j), job: b.slice(stem.length + 1).replace(/\.log$/, '') }; }
  return undefined;
}
export function roots(): string[] {
  let main = REPO; try { main = dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: REPO, encoding: 'utf8', windowsHide: true, timeout: 15000 }).trim()); } catch { /* keep */ }
  const wt = join(main, '.claude', 'worktrees');
  return [...new Set([process.env.TS3_REPO, process.cwd(), REPO, main, ...(existsSync(wt) ? readdirSync(wt).map(x => join(wt, x)) : [])].filter((x): x is string => !!x).map(x => resolve(x)))];
}
export function resolveInput(arg: string): { jsonl: string; job?: string } {
  if (/\.jsonl$/.test(arg) && existsSync(arg)) return { jsonl: resolve(arg) };
  if (/\.log$/.test(arg) && existsSync(arg)) { const j = fromJobLog(arg); if (j) return j; throw new Error(`no <queue>-<date>.jsonl beside ${arg}`); }
  const r = findJsonl(arg, roots()); if (!r.file) throw new Error(r.problem ?? `no ${arg}-<date>.jsonl in probe-out/queue of any checkout`);
  return { jsonl: r.file };
}

// ---- self-check
function selfCheck() {
  const cat = loadCatalog(); let cases = 0;
  const ids = new Set<string>();
  const never: InBuild = () => false;
  for (const c of cat) {
    assert.ok(!ids.has(c.id), `duplicate id ${c.id}`); ids.add(c.id);
    assert.ok(c.cases?.match?.length, `${c.id}: needs at least one real line`);
    assert.ok(c.verdict !== 'known' || c.fix?.length, `${c.id}: known needs a fix commit`);
    for (const line of c.cases!.match!) {
      cases++;
      const run: Run = { queue: 'q', job: 'j', time: '2026-12-05T00:00:00Z', build: 'b', checks: c.on === 'verdict' ? [line] : [], native: c.on === 'lot' ? [line] : [...(c.cases!.when ?? [])], jobLog: [], answer: '' };
      if (c.on === 'lot') { const l = lots([line])[0] ?? { lot: '0x0', lines: [line], judged: '', counts: '', diff: '', rt: true, differs: false }; assert.equal(classifyLot(l, cat, 'b', never).cause?.id, c.id, `lot case of ${c.id}: ${line}`); continue; }
      if (c.verdict === 'byLots') { assert.equal(cat.find(x => x.on === 'verdict' && new RegExp(x.match).test(line))?.id, c.id, `verdict case of ${c.id}`); continue; }
      const h = classifyRun(c.verdict === 'collateral' ? { ...run, checks: [line, 'FAIL: rewindRequire snapshot: skipped: rewind-spike.exe older than x'] } : run, cat, never).hits[0];
      assert.equal(h.cause?.id, c.id, `verdict case of ${c.id}: ${line}`);
      if (c.when) { const noWhen = classifyRun({ ...run, native: [] }, cat, never).hits[0]; assert.notEqual(noWhen.cause?.id, c.id, `${c.id} must need its when line`); }
    }
    for (const line of c.cases?.noMatch ?? []) { cases++; assert.ok(!new RegExp(c.match).test(line), `${c.id} must not match: ${line}`); }
    // whenNoMatch: native-line sets (joined by newlines) the `when` must reject, e.g. the same FAIL with other classes or another lot
    for (const w of c.cases?.whenNoMatch ?? []) { cases++; assert.ok(c.when && !new RegExp(c.when, 'm').test(w), `${c.id} when must not match: ${w}`); const h = classifyRun({ queue: 'q', job: 'j', time: '2026-12-05T00:00:00Z', build: 'b', checks: [c.cases!.match![0]], native: w.split('\n'), jobLog: [], answer: '' }, cat, never).hits[0]; assert.notEqual(h?.cause?.id, c.id, `${c.id} must stay UNKNOWN for: ${w}`); }
  }
  // a novel diff is UNKNOWN, and exit-code logic follows
  const novel: Run = { queue: 'q', job: 'j', time: '2026-12-05T00:00:00Z', build: 'b', answer: 'cloudedborn: roundtrip listed 3 equal 2 differs 1 pending 0 ruled 0 via save 3 pagein 0 row 0 [0x1111222233334444 save objects 9/8 census aa/bb inv 0/0]',
    checks: ['SOFT FAIL step 27 reflect_call: FAIL: x: cloudedborn: roundtrip listed 3 equal 2 differs 1 pending 0 ruled 0 via save 3 pagein 0 row 0 [0x1111222233334444 save objects 9/8 census aa/bb inv 0/0]', 'forbidden log lines: log /cloudedborn: roundtrip .* differs [1-9]/ 1 lines (want <= 0)'],
    native: ['ts3fixes: cloudedborn: roundtrip-diff lot=0x1111222233334444 via=save objects 9/8 held 0/0 native 9/8 sims 0/0 diff extra Spaceship leveldiff +Spaceship@L0 invdiff none'], jobLog: [] };
  let r = classifyRun(novel, cat, never); assert.equal(r.hits[0].status, 'UNKNOWN'); assert.equal(r.hits[1].status, 'UNKNOWN', 'collateral of an unknown stays unknown');
  assert.ok(report(novel, r).unknown); assert.match(report(novel, r).text, /\| 0x1111222233334444 \| save \| objects 9\/8 held 0\/0 native 9\/8 sims 0\/0 \| extra Spaceship \[\+Spaceship@L0\] \| UNKNOWN \|/);
  // the same lot with a known diff: KNOWN while the fix is not in the build, UNKNOWN (regression) when it is
  const known = { ...novel, native: [novel.native[0].replace('diff extra Spaceship leveldiff +Spaceship@L0', 'diff missing PhoneSmart leveldiff -PhoneSmart@L0')] };
  r = classifyRun(known, cat, never); assert.deepEqual(r.hits.map(h => h.status), ['KNOWN', 'KNOWN']); assert.ok(!report(known, r).unknown);
  assert.match(report(known, r).text, /KNOWN +sim-phone-census: .*\(1 lot\); fixed in 92ed4b5fe, not in build b/);
  r = classifyRun(known, cat, () => true); assert.equal(r.hits[0].status, 'UNKNOWN', 'fix in build = regression');
  // mutation: drop the entry, the known line turns UNKNOWN
  assert.equal(classifyRun(known, cat.filter(c => c.id !== 'sim-phone-census'), never).hits[0].status, 'UNKNOWN', 'mutation: catalog without the entry');
  // byLots with no lot lines (log cap) is UNKNOWN, a lot from the answer alone is listed as row-judged
  assert.equal(classifyRun({ ...novel, native: [] }, cat, never).hits[0].note, '1 of 1 lots unexplained');
  assert.equal(lots([], novel.answer)[0].judged, 'save');
  // checks(): split parts, drop summaries and REPORT lines
  assert.deepEqual(checks(['FAIL: forbidden log lines: log /a; b/ 1 lines (want <= 0); log /c/ 2 lines (want <= 0)', 'REPORT: FAIL-ish', 'clouded-born-sv: FAIL: 1 soft step failure(s): x', 'PASS: y']),
    ['forbidden log lines: log /a; b/ 1 lines (want <= 0)', 'forbidden log lines: log /c/ 2 lines (want <= 0)']);
  // job log slice by UTC time, untimed lines follow the last timed one
  assert.ok(failed({ pass: true, verdict: ['clouded-sweep-ip: FAIL: 1 soft step failure(s): step 15'] }), 'job-level soft FAIL line counts as failed');
  assert.ok(!failed({ pass: true, verdict: ['sweep 0x08F3: PASS census=equal', 'clouded-sweep-ip: PASS: steps done'] }));
  assert.deepEqual(sliceJobLog('20:11:00 a\n20:16:50 b\nFAIL: step failed\n20:17:00 c', '2026-12-05T20:11:30Z', '2026-12-05T20:16:53Z'), ['20:16:50 b', 'FAIL: step failed']);
  assert.deepEqual(joinPieces('ts3fixes: a\nts3fixes: + b\nx'), ['ts3fixes: ab', 'x']);
  {   // docs/370 §145: identity entries named in the report (static name when the game logged none); cap with a more line
    const il = 'ts3fixes: cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=3 shown=1 missing=0[] extra=1[id=0x000000000000001F class=Phone key=0x319E4F1D-0x00000000-0x000000000000000D src=script inv=sim:Sim:0x0000000000000077 lot=this level=0 pos=0.4,0,0] moved=0[] nativeonly=0[]';
    const nm = new Map([['000000000000000d', { name: 'PhoneCell' }]]);
    assert.deepEqual(identityLines(joinPieces(il), nm), ["extra: PhoneCell (Phone) in Sim 0x0000000000000077's inventory at lot 0x0000000000000ABC [script] id 0x000000000000001F", 'lot 0x0000000000000ABC: 2 more entries not logged (cap)']);
    assert.equal(identityLines([il, il, il], nm, 4).at(-1), '... 2 more (clouded-objdiff.ts on the log)');
    assert.deepEqual(identityLines(['cloudedborn: objdiff lot=0x0000000000000ABC via=pagein none - basis=classcount']), []);
  }
  // end to end on a temp queue dir: exit 2 for the novel row, 0 for the known one
  const t = mkdtempSync(join(tmpdir(), 'triage-diff-'));
  try {
    const mk = (name: string, native: string[]) => {
      writeFileSync(join(t, `${name}-n.log`), native.join('\n'));
      writeFileSync(join(t, `${name}-2026-12-05.jsonl`), JSON.stringify({ queue: name, job: 'j', time: '2026-12-05T00:00:00Z', end: '2026-12-05T00:10:00Z', build: 'no-such-commit', exitCode: 1, nativeLog: join(t, `${name}-n.log`), verdict: ['SOFT FAIL step 27 reflect_call: ' + novel.answer] }) + '\n');
      return join(t, `${name}-2026-12-05.jsonl`);
    };
    const exit = (f: string) => { try { execFileSync(process.execPath, [import.meta.filename, f], { stdio: 'pipe', windowsHide: true, timeout: 60000 }); return 0; } catch (e: any) { return e.status; } };
    assert.equal(exit(mk('qa', novel.native)), 2); assert.equal(exit(mk('qb', known.native)), 0);
    assert.equal(runsFrom(mk('qc', known.native))[0].native.length, 1);
    assert.equal(runsFrom(mk('qd', known.native), undefined, '2026-12-05 00:00:01').length, 0, '--since drops older rows');
  } finally { rmSync(t, { recursive: true, force: true }); }
  console.log(`triage-diff self-check: ${cat.length} catalog entries, ${cases} real-line cases, end-to-end ok`);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); process.exit(0); }
  const opt = (k: string) => { const i = a.indexOf(k); return i >= 0 ? a.splice(i, 2)[1] : undefined; };
  const flag = (k: string) => { const i = a.indexOf(k); if (i >= 0) a.splice(i, 1); return i >= 0; };
  const job = opt('--job'), since = opt('--since'), allLots = flag('--lots'), append = flag('--append'), last = flag('--last');
  if (a.length !== 1) { console.error('usage: node tools/harness/triage-diff.ts <queue | queue.jsonl | job.log> [--job id] [--lots] [--last] [--append] | --self-check'); process.exit(1); }
  let src: { jsonl: string; job?: string };
  try { src = resolveInput(a[0]); } catch (e) { console.error(`triage-diff: ${(e as Error).message}`); process.exit(1); }
  let runs = runsFrom(src.jsonl, job ?? src.job, since); if (last) runs = runs.slice(-1);
  const cat = loadCatalog(), inBuild = gitInBuild(REPO);
  const names = runs.some(run => run.native.some(l => IDENT.test(l))) ? productNames() : undefined;   // only when a run has identity lines
  const out = runs.map(run => report(run, classifyRun(run, cat, inBuild), allLots, names));
  const text = runs.length ? out.map(o => o.text).join('\n\n') : `no failed row in ${src.jsonl}${job ? ` for job ${job}` : ''}`;
  console.log(text);
  if (append) { const q = runs[0]?.queue ?? basename(src.jsonl).replace(/-\d{4}-\d\d-\d\d\.jsonl$/, ''); appendFileSync(join(dirname(src.jsonl), `triage-${q}.md`), `\n<!-- triage-diff ${new Date().toISOString()} -->\n${text}\n`); }
  process.exit(out.some(o => o.unknown) ? 2 : 0);
}
