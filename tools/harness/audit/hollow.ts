// docs/1011 §4 package 6, rule 40: a repro that never reached its condition is flagged before it is queued again (test-audit.ts plugin).
//   hollow-risk  a repro (or a job without one) whose last 3 history rows hold 2 or more that never reached their condition: HOLLOW (verdict.ts
//                judge: hollow line, proof counters at 0), N/A that launched, or a verdict line saying so (history.ts UNREACHED)
//   unproven     a repro with no history row at all: the queue should run it first, so a hollow one fails in minutes, not after the long jobs
// Both name the static reach-check WARNs of the repro (reach-check.ts reachProblems: a check right after picker_play with no until-wait),
// so the hollow-risk line says where to look. History: history.ts loadHistory (same index as rules 32/34). Proposals only.
//   node tools/harness/audit/hollow.ts --self-check [--mutants]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { agentOpsFrom, reachProblems } from '../reach-check.ts';
import { loadHistory, reproIds, type HRow } from './history.ts';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return check(ctx, loadHistory(ctx.repo), warns);","return [];"]

export const LAST = 3, HOLLOW_OF_LAST = 2; // docs/1011 §3.1 threshold: 2 of the last 3 rows
const bad = (r: HRow) => r.kind === 'HOLLOW' || r.kind === 'N/A' || !!r.unreached;

// subject of a job: its repro ids, else the job id (rows of a repro-less job are matched by job id)
const subjects = (j: any): { id: string; rows: (rs: HRow[]) => HRow[] }[] => {
  const ids = reproIds(j.run);
  return ids.length ? ids.map(id => ({ id, rows: rs => rs.filter(r => r.repros.includes(id)) })) : [{ id: String(j.id), rows: rs => rs.filter(r => r.job === j.id && !r.repros.length) }];
};

export function check(ctx: AuditCtx, rows: HRow[], warns: (reproId: string) => string[]): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const out: Finding[] = [], told = new Set<string>();
  for (const q of ctx.queues) {
    const jobs: any[] = Array.isArray(q.json) ? q.json : q.json?.jobs ?? [];
    const unproven: string[] = [];
    for (const j of jobs) for (const s of subjects(j)) {
      const mine = s.rows(rows); // rows are sorted by end
      const w = warns(s.id), wTxt = w.length ? `; reach-check: ${w.join('; ')}` : '';
      if (!mine.length) { if (!unproven.includes(j.id)) unproven.push(j.id); continue; }
      const last = mine.slice(-LAST), nb = last.filter(bad);
      if (nb.length < HOLLOW_OF_LAST || told.has(s.id)) continue;
      told.add(s.id);
      out.push({ rule: '40', kind: 'proposal', queue: q.name, msg: `hollow-risk ${s.id}${s.id === j.id ? '' : ` (job ${j.id})`}: ${nb.length} of its last ${last.length} runs never reached the condition (${nb.map(r => `${r.unreached && r.kind !== 'HOLLOW' ? `${r.kind}, not reached` : r.kind} ${r.end.slice(0, 10)} ${r.queue}`).join('; ')})${wTxt} | do: fix the repro (ts3-fail-triage) before it runs again` });
    }
    if (!unproven.length) continue;
    const order = [...jobs.filter(j => unproven.includes(j.id)), ...jobs.filter(j => !unproven.includes(j.id))].map(j => j.id);
    if (order.every((id, i) => id === jobs[i].id)) continue; // already first
    const w = unproven.flatMap(id => subjects(jobs.find(j => j.id === id)).flatMap(s => warns(s.id).map(x => `${s.id}: ${x}`)));
    out.push({ rule: '40', kind: 'proposal', queue: q.name, msg: `unproven ${unproven.join(', ')}: no run in history, run first so a hollow repro fails in minutes${w.length ? ` (reach-check: ${w.join('; ')})` : ''} | do: order ${order.join(', ')}` });
  }
  return out;
}

export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  let repros: any[] = [], ops: Set<string> | undefined;
  try { repros = JSON.parse(readFileSync(join(ctx.repo, 'tools', 'harness', 'repros.json'), 'utf8')); } catch { /* no repro steps: no reach text */ }
  const src = join(ctx.repo, 'mods', 'ts3agent', 'src');
  if (existsSync(src)) ops = agentOpsFrom(src);
  // only the step-level WARNs: save, world and agent-op ERRORs are queue.ts --dry-run's own reach check
  const warns = (id: string) => !ops ? [] : reachProblems(undefined, repros.find(r => r.id === id)?.steps, { agentOps: ops, worldOk: () => true, saveOk: () => true })
    .filter(r => r.level === 'WARN').map(r => r.msg);
  return check(ctx, loadHistory(ctx.repo), warns);
}

// run-mutants markers (gate-check.ts --run-mutants; same set as MUTANTS below)
// mutant: ["threshold 1","HOLLOW_OF_LAST = 2","HOLLOW_OF_LAST = 1"]
// mutant: ["whole history, not the last 3","mine.slice(-LAST)","mine"]
// mutant: ["N/A not counted","r.kind === 'HOLLOW' || r.kind === 'N/A' || !!r.unreached","r.kind === 'HOLLOW' || !!r.unreached"]
// mutant: ["unreached not counted","r.kind === 'N/A' || !!r.unreached","r.kind === 'N/A'"]
// mutant: ["repro-less job takes repro rows","r.job === j.id && !r.repros.length","r.job === j.id"]
// mutant: ["unproven always printed","if (order.every((id, i) => id === jobs[i].id)) continue;",""]
// mutant: ["unproven never printed","if (!unproven.length) continue;","continue;"]
// mutant: ["reach WARNs dropped","const w = warns(s.id), wTxt = w.length ? `; reach-check: ${w.join('; ')}` : '';","const wTxt = '';"]
// mutant: ["gate moment audited","if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];",""]
// ---- self-check (PURE: fixtures only)
const R = (o: Partial<HRow>): HRow => ({ src: 'jsonl', queue: 'q0', job: 'a', repros: ['r1'], kind: 'PASS', minutes: 10, end: '2026-12-01T00:00', ...o });
const C = (jobs: any[], moment: AuditCtx['moment'] = 'write'): AuditCtx => ({ moment, queues: [{ name: 'q-1212', path: 'tools/harness/queues/q-1212.json', json: { jobs } }], repo: '.', base: 'master' });
const A = { id: 'a', run: { repro: 'r1' } }, B = { id: 'b', run: { repro: 'r2' } }, N = { id: 'n', run: { profile: { minutes: 5 } } };
const none = () => [] as string[];
function selfCheck() {
  const h = (rs: HRow[], jobs = [A], w = none) => check(C(jobs), rs, w).filter(f => /^hollow-risk/.test(f.msg));
  const u = (rs: HRow[], jobs: any[], w = none) => check(C(jobs), rs, w).filter(f => /^unproven/.test(f.msg));
  // hollow-risk: 2 of the last 3
  assert.equal(h([R({ kind: 'HOLLOW', end: '1' }), R({ kind: 'N/A', end: '2' }), R({ end: '3' })]).length, 1, '2 of last 3');
  assert.equal(h([R({ kind: 'HOLLOW', end: '1' }), R({ end: '2' }), R({ end: '3' }), R({ end: '4' })]).length, 0, 'old hollow row fell out of the last 3');
  assert.equal(h([R({ kind: 'HOLLOW', end: '1' }), R({ end: '2' }), R({ end: '3' })]).length, 0, '1 of 3 is fine');
  assert.equal(h([R({ kind: 'HOLLOW', end: '1' }), R({ kind: 'HOLLOW', end: '2' }), R({ end: '3' }), R({ end: '4' }), R({ end: '5' })]).length, 0, 'two old hollow rows, three clean since');
  assert.equal(h([R({ kind: 'FAIL', unreached: true, end: '1' }), R({ kind: 'HOLLOW', end: '2' })]).length, 1, 'a "never reached" FAIL counts');
  assert.equal(h([R({ kind: 'FAIL', end: '1' }), R({ kind: 'FAIL', end: '2' })]).length, 0, 'a plain FAIL is not hollow');
  assert.equal(h([R({ kind: 'HOLLOW', repros: ['r9'] }), R({ kind: 'HOLLOW', repros: ['r9'] })]).length, 0, 'other repro');
  const f = h([R({ kind: 'HOLLOW', end: '2026-12-10T01', queue: 'qa' }), R({ kind: 'HOLLOW', end: '2026-12-11T01', queue: 'qb' })], [A], () => ['step 2 reflect_call checks right after picker_play']);
  assert.match(f[0].msg, /^hollow-risk r1 \(job a\): 2 of its last 2 runs never reached the condition \(HOLLOW 2026-12-10 qa; HOLLOW 2026-12-11 qb\); reach-check: step 2 reflect_call/);
  assert.equal(h([R({ kind: 'HOLLOW', end: '1' }), R({ kind: 'HOLLOW', end: '2' })], [A, { ...A, id: 'a2' }]).length, 1, 'one line per repro');
  // a repro-less job is matched by its job id, not by repro rows of the same job id
  assert.equal(h([R({ job: 'n', repros: [], kind: 'HOLLOW' }), R({ job: 'n', repros: [], kind: 'HOLLOW' })], [N]).length, 1);
  assert.match(h([R({ job: 'n', repros: [], kind: 'HOLLOW' }), R({ job: 'n', repros: [], kind: 'HOLLOW' })], [N])[0].msg, /^hollow-risk n: /);
  assert.equal(h([R({ job: 'n', kind: 'HOLLOW' }), R({ job: 'n', kind: 'HOLLOW' })], [N]).length, 0);
  // unproven first
  const ua = u([R({})], [A, B]);
  assert.equal(ua.length, 1); assert.match(ua[0].msg, /^unproven b: .* \| do: order b, a$/);
  assert.equal(u([R({})], [B, A]).length, 0, 'already first');
  assert.equal(u([], [A, B]).length, 0, 'all unproven: order stays');
  assert.match(u([R({})], [A, B], id => id === 'r2' ? ['step 2 x'] : [])[0].msg, /\(reach-check: r2: step 2 x\)/);
  assert.match(u([R({ repros: ['r2'], job: 'b' })], [B, { id: 'c', run: { profile: { repros: ['r2', 'r3'] } } }])[0].msg, /^unproven c: .* order c, b$/, 'any unproven repro of a multi-repro job');
  assert.equal(check(C([A, B], 'gate'), [R({})], none).length, 0, 'gate moment: nothing');
  assert.equal(check(C([A, B], 'start'), [R({})], none).length, 1, 'start moment audits too');
  console.log('hollow self-check ok');
}

// ---- mutants ----
const MUTANTS: [string, string, string][] = [
  ['threshold 1', 'HOLLOW_OF_LAST = 2', 'HOLLOW_OF_LAST = 1'],
  ['whole history, not the last 3', 'mine.slice(-LAST)', 'mine'],
  ['N/A not counted', "r.kind === 'HOLLOW' || r.kind === 'N/A' || !!r.unreached", "r.kind === 'HOLLOW' || !!r.unreached"],
  ['unreached not counted', "r.kind === 'N/A' || !!r.unreached", "r.kind === 'N/A'"],
  ['repro-less job takes repro rows', 'r.job === j.id && !r.repros.length', 'r.job === j.id'],
  ['unproven always printed', "if (order.every((id, i) => id === jobs[i].id)) continue;", ''],
  ['unproven never printed', 'if (!unproven.length) continue;', 'continue;'],
  ['reach WARNs dropped', "const w = warns(s.id), wTxt = w.length ? `; reach-check: ${w.join('; ')}` : '';", "const wTxt = '';"],
  ['gate moment audited', "if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];\n  const out", "const out"],
];
function mutants() {
  const me = import.meta.filename, text = readFileSync(me, 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  let bad = 0;
  MUTANTS.forEach(([name, from, to], i) => {
    if (!head.includes(from)) { console.log(`MUTANT ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
    const f = join(dirname(me), `.mut-hollow-${i + 1}.ts`);
    writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
    let failed = false;
    try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; } finally { rmSync(f, { force: true }); }
    if (!failed) { console.log(`mutant ${i + 1} (${name}) SURVIVED`); bad++; }
  });
  console.log(`hollow mutants: ${MUTANTS.length - bad} of ${MUTANTS.length} killed`);
  if (bad) process.exit(1);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); if (a.includes('--mutants')) mutants(); }
  else { console.error('usage: hollow.ts --self-check [--mutants] (library for test-audit.ts)'); process.exit(2); }
}
