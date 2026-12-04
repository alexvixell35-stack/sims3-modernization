// Run-end invariants (docs/918, docs/901 §4.4 / B2): the agent step `invariants` lists stuck, orphaned and dead-held state;
// this file decides which rows are by design and writes one JSON line per violation to <run dir>/invariants.jsonl, plus the
// state digest to <run dir>/state-digest.json. queue.ts calls it at every job end, the slot spool (spool.ts) at its close.
//   node tools/harness/invariants.ts live --out <dir> [--run name] [--baseline]   one call into the running game
//   node tools/harness/invariants.ts scan [--runs ~/dev/ts3-runs] [--since 20261201] [--write] [--json out.json]
//        the same rules over finished phase-* runs (their last sim_health sample, first and last leak_census, etderef lines);
//        --write puts invariants.jsonl (source "offline") into runs that have none
//   node tools/harness/invariants.ts --self-check
// Row: {run, at, check, design, sim?, oid?, scope?, object?, object_id?, lot?, x?, z?, interaction?, what?, n?, n0?, detail?,
// repro?}. design = null for a violation, else the by-design reason. lead-queue.ts reads the rows with design null as kind
// `invariant`, key `<check>: <interaction | object type | what>`.
import { appendFileSync, existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import assert from 'node:assert/strict';
import { homedir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { draftRepro, mayBeStuck } from './stuck-rule.ts';

export type Row = Record<string, any> & { check: string; design?: string | null };
type Agent = (cmd: string, args?: object) => Promise<any>;

// By-design rows, by check (docs/918 §3 lists why each is by design). First match wins.
// Heads that last longer than the 120 sim-minute stuck limit by design while the Sim does not route: a school day, a show, a
// work-out "until fatigued" (EA's own end conditions; a routing Sim on one is still judged)
const LONG_BY_DESIGN = /^(Attend (School|Class|Show)\b.*|Work out until fatigued\b.*|Go to School\b.*)$/;
const DESIGN_OBJECTS: [RegExp, string][] = [
  // Sims inside a rabbit hole or vehicle are held by it while hidden: the building or car is their posture container only
  // while the interaction runs, and the use list lags the hand-off by one tick
  [/^(RabbitHole|.*RabbitHole|CarOwnable|CarNpc|.*Taxi|.*Boat.*|Elevator.*)$/, 'rabbit hole / vehicle use list (hand-off lag)'],
];
const DESIGN_STATICS: [RegExp, string][] = [
  // NRaas ErrorTrap keeps the destroyed objects it found for its own report until its next scan clears them
  [/^NRaas\.ErrorTrapSpace\./, 'ErrorTrap report list (cleared by its next scan)'],
];

export function classify(r: Row): string | null {
  switch (r.check) {
    case 'stuck': return !mayBeStuck(r.interaction, !!r.routing, !!r.uf_hold) ? 'stuck-rule: loops or stands still by design'
      : !r.routing && LONG_BY_DESIGN.test(r.interaction ?? '') ? 'runs for hours by design (school, work-out, show)' : null;
    case 'route_still': return r.uf_hold ? 'ts3fixes walk-time hold' : !mayBeStuck(r.interaction, true) ? 'stuck-rule: re-routes by design (role job)' : null;
    case 'boxed': return r.uf_hold ? 'ts3fixes walk-time hold' : null;
    case 'in_use': if (!/^gone/.test(r.detail ?? '')) for (const [re, why] of DESIGN_OBJECTS) if (re.test(r.object ?? '')) return why; return null;
    // ErrorTrap's load scan of the save: lead-queue.ts reads those lines as kind `etderef` already (one lead per holder)
    case 'etderef': return 'lead-queue kind etderef (ErrorTrap load scan)';
    case 'dead_held': for (const [re, why] of DESIGN_STATICS) if (re.test(r.what ?? '')) return why; return null;
    default: return null;
  }
}

export const rowKey = (r: Row) => [r.check, r.oid ?? '', r.object_id ?? '', r.what ?? '', r.detail ?? ''].join('|');

// key lead-queue.ts files the row under (one lead per check and interaction / object type / field)
export const leadKey = (r: Row) => `${r.check}: ${r.check === 'stuck' || r.check === 'route_still' || r.check === 'boxed' || r.check === 'hidden'
  ? (r.interaction ?? 'no interaction') : r.what ?? r.object ?? '?'}`;

export function finishRows(raw: Row[], run: string, world = ''): Row[] {
  const seen = new Set<string>(), out: Row[] = [];
  for (const r0 of raw) {
    const k = rowKey(r0);
    if (seen.has(k)) continue;
    seen.add(k);
    const r: Row = { run, at: new Date().toISOString(), ...r0, design: classify(r0) };
    if (!r.design && /^(stuck|route_still|boxed)$/.test(r.check) && r.sim && r.x !== undefined) r.repro = draftRepro({ name: r.sim, interaction: r.interaction, lot: r.lot, x: r.x, z: r.z, routing: r.routing }, world);
    out.push(r);
  }
  return out;
}

export function writeRows(dir: string, rows: Row[], prefix = '') {
  writeFileSync(join(dir, `${prefix}invariants.jsonl`), rows.map(r => JSON.stringify(r)).join('\n') + (rows.length ? '\n' : ''));
}

export const summary = (rows: Row[], ms?: number) => {
  const real = rows.filter(r => !r.design), by: Record<string, number> = {};
  for (const r of real) by[r.check] = (by[r.check] ?? 0) + 1;
  return `invariants: ${real.length} violation(s)${real.length ? ` (${Object.entries(by).map(([k, v]) => `${k} ${v}`).join(', ')})` : ''}, ${rows.length - real.length} by design${ms !== undefined ? `, ${ms} ms in game` : ''}`;
};

// The run-start call (job start): remembers alarm / broadcaster / listener numbers and warms the static-field scan.
export async function invariantsBaseline(ag: Agent): Promise<string> {
  const r = await ag('invariants', { baseline: true });
  return r?.ok ? `invariants baseline: ${JSON.stringify(r.result.counts?.['alarms.total'] ?? '?')} alarms, ${r.result.elapsed_ms} ms` : `invariants baseline: ERROR ${r?.error ?? 'no answer'}`;
}

// The run-end call: rows into <dir>/<prefix>invariants.jsonl, the digest into <dir>/<prefix>state-digest.json (queue.ts
// names them after the job in its shared output folder). Never throws: a run must close whatever this finds. Returns the
// one-line summary.
export async function runInvariants(ag: Agent, dir: string, run: string, prefix = ''): Promise<{ line: string; rows: Row[] }> {
  try {
    const t0 = Date.now(), r = await ag('invariants');
    if (!r?.ok) return { line: `invariants: ERROR ${r?.error ?? 'no answer'}`, rows: [] };
    const world = (await ag('game_state'))?.result?.save_name ?? '';
    const rows = finishRows(r.result.rows ?? [], run, world);
    writeRows(dir, rows, prefix);
    const d = await ag('state_digest');
    if (d?.ok) writeFileSync(join(dir, `${prefix}state-digest.json`), JSON.stringify(d.result) + '\n');
    return { line: `${summary(rows, r.result.elapsed_ms)}, ${Date.now() - t0} ms with the digest${r.result.has_baseline ? '' : '; no baseline (counts not compared)'}`, rows };
  } catch (e) { return { line: `invariants: ERROR ${String(e).split('\n')[0]}`, rows: [] }; }
}

// ---- offline: the same rules over a finished phase run (no use-list, line, boxed or static data there)
const jsonOf = (t: string) => { const i = t.indexOf('{'); try { return i < 0 ? null : JSON.parse(t.slice(i)); } catch { return null; } };

export function offlineRows(dir: string): Row[] {
  const rows: Row[] = [];
  const hf = join(dir, 'health.jsonl');
  if (existsSync(hf)) {
    const last = readFileSync(hf, 'utf8').trim().split('\n').map(jsonOf).filter(Boolean).at(-1);
    for (const s of last?.result?.sims ?? []) {
      if (s.error) continue;
      const base = { sim: s.name, oid: s.oid, scope: s.scope, interaction: s.interaction, interaction_min: s.interaction_min, still_min: s.still_min, routing: s.routing, uf_hold: s.uf_hold, lot: s.lot, x: s.x, z: s.z, posture: s.posture };
      if (s.interaction_min >= 120) rows.push({ check: 'stuck', ...base });
      if (s.routing && s.still_min >= 3) rows.push({ check: 'route_still', ...base });
      if (s.hidden_room && s.trapped === true) rows.push({ check: 'hidden', ...base, detail: `hidden room ${s.room} it cannot leave` });
    }
  }
  const leaks = existsSync(dir) ? readdirSync(dir).filter(f => /^leak-\d+\.json$/.test(f)).sort((a, b) => +a.slice(5, -5) - +b.slice(5, -5)) : [];
  if (leaks.length >= 2) {
    const [a, b] = [leaks[0], leaks.at(-1)!].map(f => jsonOf(readFileSync(join(dir, f), 'utf8'))?.result);
    const dead: [string, string, string][] = [['dead_alarm', 'alarms', 'gone_owner_types'], ['dead_broadcaster', 'broadcasters', 'gone_by_object_type'],
      ['dead_listener', 'events', 'gone_by_event'], ['dead_listener_target', 'events', 'target_holds_gone_by_delegate']];
    for (const [check, sec, key] of dead) for (const [what, n] of Object.entries<any>(b?.[sec]?.[key] ?? {})) {
      const n0 = Number(a?.[sec]?.[key]?.[what] ?? 0);
      if (what !== '(other)' && typeof n === 'number' && n > n0) rows.push({ check, what, n, n0 });
    }
    for (const [what, sec] of [['alarms', 'alarms'], ['broadcasters', 'broadcasters'], ['listeners', 'events']]) {
      const n0 = Number(a?.[sec]?.total ?? 0), n = Number(b?.[sec]?.total ?? 0);
      if (n0 && n - n0 >= 200 && n >= n0 * 1.25) rows.push({ check: 'growth', what, n, n0 });
    }
  }
  for (const lf of ['ts3native-full.log', 'ts3native.log']) {
    const f = join(dir, lf);
    if (!existsSync(f)) continue;
    for (const l of readFileSync(f, 'latin1').split('\n')) {
      const m = /etderef: destroyed (\w+) 0x\w+, held by (\S+)\.(\w+)(?=[ ;,]|$)/.exec(l);
      if (m) rows.push({ check: 'etderef', object: m[1], what: `${m[1]} held by ${m[2].split('.').at(-1)}.${m[3]}`, detail: l.trim().slice(0, 300) });
    }
    break;
  }
  return rows.map(r => ({ ...r, source: 'offline' }));
}

function scan(runsDir: string, since: string, write: boolean, jsonOut?: string) {
  const dirs = readdirSync(runsDir).filter(d => /^phase-\d{8}-\d{4}$/.test(d) && d.slice(6, 14) >= since).sort();
  const agg = new Map<string, { key: string; check: string; runs: Set<string>; n: number; example: Row }>();
  let used = 0;
  for (const d of dirs) {
    const dir = join(runsDir, d), f = join(dir, 'invariants.jsonl');
    const live = existsSync(f) && !/"source":"offline"/.test(readFileSync(f, 'utf8').split('\n')[0]);  // offline rows are redone
    const rows = live ? readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map(l => JSON.parse(l) as Row)
      : finishRows(offlineRows(dir), d);
    if (!rows.length) continue;
    used++;
    if (write && !live) writeRows(dir, rows);
    for (const r of rows.filter(x => !x.design)) {
      const k = leadKey(r);
      const a = agg.get(k) ?? { key: k, check: r.check, runs: new Set<string>(), n: 0, example: r };
      a.runs.add(d); a.n++; agg.set(k, a);
    }
  }
  const list = [...agg.values()].sort((x, y) => y.runs.size - x.runs.size || y.n - x.n);
  console.log(`${dirs.length} phase runs since ${since}, ${used} with invariant data; ${list.length} distinct violation keys`);
  for (const a of list.slice(0, 60)) console.log(`  ${String(a.runs.size).padStart(4)} runs ${String(a.n).padStart(5)} rows  ${a.key}  e.g. ${[...a.runs].at(-1)} ${a.example.sim ?? ''}${a.example.detail ? ' ' + String(a.example.detail).slice(0, 120) : ''}`);
  if (jsonOut) writeFileSync(jsonOut, JSON.stringify(list.map(a => ({ key: a.key, check: a.check, runs: a.runs.size, rows: a.n, lastRun: [...a.runs].at(-1), example: a.example })), null, 1));
}

function selfCheck() {
  const raw: Row[] = [
    { check: 'stuck', sim: 'A B', oid: '1', interaction: 'Sleep', routing: false, x: 1, z: 2 },
    { check: 'stuck', sim: 'C D', oid: '2', interaction: 'Go Home', routing: false, x: 1, z: 2, lot: 'x' },
    { check: 'stuck', sim: 'C D', oid: '2', interaction: 'Go Home', routing: false, x: 1, z: 2, lot: 'x' },
    { check: 'in_use', oid: '3', object: 'RabbitHole', object_id: '9', detail: 'Sim elsewhere, no interaction on it, in ActorsUsingMe' },
    { check: 'in_use', oid: '3', object: 'RabbitHole', object_id: '9', detail: 'gone Sim in ActorsUsingMe' },
    { check: 'dead_held', what: 'Ts3Agent.Handlers.sHeldSims', n: 1 },
    { check: 'dead_held', what: 'NRaas.ErrorTrapSpace.Foo.sList', n: 1 },
    { check: 'line', oid: '4', object: 'Fridge', object_id: '8', detail: 'Sim with no interaction on it in Line (place 1 of 1)' },
  ];
  const rows = finishRows(raw, 'self');
  assert.equal(rows.length, 7, 'the duplicate stuck row is reported once');
  assert.deepEqual(rows.map(r => !!r.design), [true, false, true, false, false, true, false]);
  assert.ok(finishRows([{ check: 'etderef', what: 'Door held by X.y' }], 'self')[0].design);
  assert.equal((rows[1].repro as any).steps[1].cmd, 'sim_go_home');
  assert.equal(leadKey(rows[1]), 'stuck: Go Home');
  assert.equal(leadKey(rows[3]), 'in_use: RabbitHole');
  assert.match(summary(rows), /^invariants: 4 violation\(s\) \(stuck 1, in_use 1, dead_held 1, line 1\), 3 by design$/);
  console.log('invariants self-check ok');
}

const isMain = !!process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, out: { type: 'string' }, run: { type: 'string' }, baseline: { type: 'boolean' },
    port: { type: 'string', default: '47891' }, runs: { type: 'string' }, since: { type: 'string', default: '20261101' }, write: { type: 'boolean' }, json: { type: 'string' } } });
  const ag: Agent = async (cmd, args) => {
    const q = new URLSearchParams({ cmd, timeout: '15000' }); if (args) q.set('args', JSON.stringify(args));
    try { return await (await fetch(`http://127.0.0.1:${values.port}/agent?${q}`, { signal: AbortSignal.timeout(30000) })).json(); } catch (e) { return { ok: false, error: String(e) }; }
  };
  if (values['self-check']) selfCheck();
  else if (positionals[0] === 'live' && values.baseline) console.log(await invariantsBaseline(ag));
  else if (positionals[0] === 'live' && values.out) {
    const r = await runInvariants(ag, values.out, values.run ?? basename(values.out));
    console.log(r.line);
    for (const x of r.rows.filter(x => !x.design)) console.log(`  ${x.check}: ${x.sim ?? ''} ${x.object ?? ''} ${x.what ?? ''} ${x.interaction ?? ''} ${x.detail ?? ''}`.replace(/\s+/g, ' '));
    appendFileSync(join(values.out, 'invariants.log'), `${new Date().toISOString()} ${r.line}\n`);
  } else if (positionals[0] === 'scan') scan(values.runs ?? join(homedir(), 'dev', 'ts3-runs'), values.since!, !!values.write, values.json);
  else { console.error('usage: invariants.ts live --out <dir> [--run name] | live --baseline | scan [--runs dir] [--since YYYYMMDD] [--write] [--json f] | --self-check'); process.exit(2); }
}
