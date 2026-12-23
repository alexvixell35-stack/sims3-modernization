// docs/1011 §3 / docs/1014 item 2: J lines. A J line asks the ts3-test-auditor agent for a judgment the rules cannot make; it never blocks (exit 0).
//   J judge <queue>: <what to judge> | agent: ts3-test-auditor
//   hollow-risk   a repro with 2 of its last 3 runs hollow (hollow.ts rule 40 finding)
//   over-budget   the chain's history estimate is over the budget (history.ts rule 34 `budget` finding, only when history gave numbers)
//   last-chain    the queue's last chain (its rows within 12 h of its newest row) holds 2 or more HOLLOW rows or FAILs that never reached the condition
// History has no cause field, so a plain FAIL is not counted as a harness FAIL: only a FAIL whose verdict line says "never reached" is.
//   node tools/harness/audit/judge.ts --self-check [--mutants]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import * as hollow from './hollow.ts';
import * as history from './history.ts';
import type { HRow } from './history.ts';
import type { AuditCtx, Finding } from './types.ts';

export const AGENT = 'ts3-test-auditor', CHAIN_HOURS = 12, BAD_ROWS = 2;
export const rules = [{ id: 'judge', n: 40, moments: 'write, start', source: 'docs/1014 item 2: J lines for ts3-test-auditor' }];
const badRow = (r: HRow) => r.kind === 'HOLLOW' || (r.kind === 'FAIL' && !!r.unreached);
const J = (queue: string | undefined, why: string): Finding => ({ rule: 'judge', kind: 'judge', queue, msg: `${why} | agent: ${AGENT}` });

// base = the findings of hollow.ts and history.ts for this ctx; rows = the history index
export function check(ctx: AuditCtx, base: Finding[], rows: HRow[]): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const out: Finding[] = [];
  for (const f of base) {
    if (f.rule === '40' && /^hollow-risk/.test(f.msg)) out.push(J(f.queue, `hollow-risk repro: is it realistic and should it run first? ${f.msg.split(' | ')[0]}`));
    if (f.rule === '34' && /^budget/.test(f.msg) && /jobs from history/.test(f.msg) && !/\(0 of \d+ jobs from history\)/.test(f.msg)) out.push(J(f.queue, `chain over budget by history estimate: what to cut? ${f.msg.split(' | ')[0]}`));
  }
  for (const q of ctx.queues) {
    const mine = rows.filter(r => r.queue === q.name);
    if (!mine.length) continue;
    const newest = Math.max(...mine.map(r => Date.parse(r.end)).filter(n => !isNaN(n)));
    const chain = mine.filter(r => newest - Date.parse(r.end) <= CHAIN_HOURS * 3600e3), bad = chain.filter(badRow);
    if (bad.length >= BAD_ROWS) out.push(J(q.name, `its last chain had ${bad.length} HOLLOW / never-reached rows (${bad.map(r => r.job).join(', ')}): fix the repros before it runs again`));
  }
  return out;
}
export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const rows = history.loadHistory(ctx.repo);
  return check(ctx, [...hollow.audit(ctx), ...history.check(ctx, rows, history.liveOf(ctx.repo))], rows);
}

// ---- self-check (PURE: fixtures only)
const R = (o: Partial<HRow>): HRow => ({ src: 'jsonl', queue: 'q-1212', job: 'a', repros: ['r1'], kind: 'PASS', minutes: 10, end: '2026-12-01T00:00:00Z', ...o });
const C = (moment: AuditCtx['moment'] = 'write'): AuditCtx => ({ moment, queues: [{ name: 'q-1212', path: 'q-1212.json', json: { jobs: [] } }], repo: '.', base: 'master' });
const hr: Finding = { rule: '40', kind: 'proposal', queue: 'q-1212', msg: 'hollow-risk r1: 2 of its last 3 runs never reached the condition (x)' };
const bud: Finding = { rule: '34', kind: 'proposal', queue: 'q-1212', msg: 'budget q-1212: ~460 min expected (3 of 4 jobs from history), budget 240 min, over by 220 | do: drop x' };
function selfCheck() {
  const n = (b: Finding[], rows: HRow[] = [], m: AuditCtx['moment'] = 'write') => check(C(m), b, rows);
  assert.equal(n([hr]).length, 1, 'hollow-risk -> J'); assert.equal(n([hr])[0].kind, 'judge'); assert.match(n([hr])[0].msg, /\| agent: ts3-test-auditor$/);
  assert.equal(n([{ ...hr, msg: 'unproven b: no run' }]).length, 0, 'unproven is not a J');
  assert.equal(n([bud]).length, 1, 'budget from history -> J');
  assert.equal(n([{ ...bud, msg: 'budget q: ~460 min expected (0 of 4 jobs from history), budget 240' }]).length, 0, 'no history behind the estimate: no J');
  assert.equal(n([{ ...bud, rule: '38' }]).length, 0, 'other rule');
  assert.equal(n([hr, bud], [], 'gate').length, 0, 'gate moment: nothing'); assert.equal(n([hr], [], 'start').length, 1, 'start moment audits');
  const h = (end: string, o: Partial<HRow> = {}) => R({ kind: 'HOLLOW', end, ...o });
  assert.equal(n([], [h('2026-12-10T01:00:00Z'), h('2026-12-10T02:00:00Z')]).length, 1, '2 HOLLOW in the last chain');
  assert.equal(n([], [h('2026-12-10T01:00:00Z')]).length, 0, 'one is fine');
  assert.equal(n([], [h('2026-12-01T01:00:00Z'), h('2026-12-10T02:00:00Z')]).length, 0, 'old HOLLOW is an earlier chain');
  assert.equal(n([], [h('2026-12-10T01:00:00Z', { kind: 'FAIL', unreached: true }), h('2026-12-10T02:00:00Z')]).length, 1, 'a never-reached FAIL counts');
  assert.equal(n([], [h('2026-12-10T01:00:00Z', { kind: 'FAIL' }), h('2026-12-10T02:00:00Z', { kind: 'FAIL' })]).length, 0, 'a plain FAIL does not');
  assert.equal(n([], [h('2026-12-10T01:00:00Z', { queue: 'other' }), h('2026-12-10T02:00:00Z', { queue: 'other' })]).length, 0, 'other queue');
  console.log('judge self-check ok');
}

// markers for gate-check --run-mutants (same as MUTANTS below; keep both in step)
// mutant: ["no hollow J","f.rule === '40' && /^hollow-risk/.test(f.msg)","false"]
// mutant: ["unproven also J","/^hollow-risk/.test(f.msg)","true"]
// mutant: ["no budget J","f.rule === '34' && /^budget/.test(f.msg)","false"]
// mutant: ["budget without history also J"," && !/\\(0 of \\d+ jobs from history\\)/.test(f.msg)",""]
// mutant: ["threshold 1","BAD_ROWS = 2","BAD_ROWS = 1"]
// mutant: ["whole history is one chain","newest - Date.parse(r.end) <= CHAIN_HOURS * 3600e3","true"]
// mutant: ["plain FAIL counts","(r.kind === 'FAIL' && !!r.unreached)","r.kind === 'FAIL'"]
// mutant: ["other queues counted","r.queue === q.name","true"]
// mutant: ["gate moment audited","if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];",""]
// mutant: ["J blocks","kind: 'judge'","kind: 'violation'"]
// ---- mutants ----
const MUTANTS: [string, string, string][] = [
  ['no hollow J', "f.rule === '40' && /^hollow-risk/.test(f.msg)", 'false'],
  ['unproven also J', "/^hollow-risk/.test(f.msg)", 'true'],
  ['no budget J', "f.rule === '34' && /^budget/.test(f.msg)", 'false'],
  ['budget without history also J', " && !/\\(0 of \\d+ jobs from history\\)/.test(f.msg)", ''],
  ['threshold 1', 'BAD_ROWS = 2', 'BAD_ROWS = 1'],
  ['whole history is one chain', 'newest - Date.parse(r.end) <= CHAIN_HOURS * 3600e3', 'true'],
  ['plain FAIL counts', "(r.kind === 'FAIL' && !!r.unreached)", "r.kind === 'FAIL'"],
  ['other queues counted', 'r.queue === q.name', 'true'],
  ['gate moment audited', "if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];", ''],
  ['J blocks', "kind: 'judge'", "kind: 'violation'"],
];
function mutants() {
  const me = import.meta.filename, text = readFileSync(me, 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  let bad = 0;
  MUTANTS.forEach(([name, from, to], i) => {
    if (!head.includes(from)) { console.log(`MUTANT ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
    const f = join(dirname(me), `.mut-judge-${i + 1}.ts`);
    writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
    let failed = false;
    try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; } finally { rmSync(f, { force: true }); }
    if (!failed) { console.log(`mutant ${i + 1} (${name}) SURVIVED`); bad++; }
  });
  console.log(`judge mutants: ${MUTANTS.length - bad} of ${MUTANTS.length} killed`);
  if (bad) process.exit(1);
}
if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); if (a.includes('--mutants')) mutants(); }
  else console.error('usage: judge.ts --self-check [--mutants]');
}
