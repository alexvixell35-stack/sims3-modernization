// Merges queue files into one queue with fewer game starts (far-stack queues were merged by hand). Writes a queue file
// and a report; it never starts a queue or the game.
//   node tools/harness/queue-merge.ts <in1.json> <in2.json> ... [-o <out.json>] [--budget-min <N>]
//     without -o only the report is printed. Exit 1 when the estimate is over the budget, 2 on input it cannot merge.
//   node tools/harness/queue-merge.ts <in1.json> <in2.json> ... --apply [-o <stem or file>] [--budget-min <N>]
//     --apply: the merged queue goes to a NEW file (<first input>-merged.json, or -merged-2 ... when that exists: an existing or running queue is never
//     touched), then the queue's own dry-run runs and the path is printed.
//   node tools/harness/queue-merge.ts --self-check
// What it does:
//   - Folds profile jobs with a repro (run.profile.repro / repros) that are equal in everything that decides the game start
//     and the run (save, world, ini, asi / iniBase / fixesPackage / fixesBuild and every other build key, fixesOn / fixesOff,
//     gameArgs, seed, ...; in short every key not listed in CARRIED) into one job with run.profile.repros: one window per
//     repro, each with its own minutes, fixesRequire and nativeRequire. logRequire keeps the highest count per regex,
//     logForbid the lowest, regexCases are joined, minCounters takes the highest, scriptErrorsMax the lowest, timeoutMin the sum.
//   - Sets "Interp.Depth128": 1 in the ini of every job that runs our mods.
//   - Keeps exactly one job with ini "Experimental.HouseholdToo": 1 (the one with the most repros); the others are dropped and listed.
//   - Lists every job it did not fold with the reason (another run kind, or the keys in which it differs from the nearest job).
//   - Estimates minutes: a job's "[est N min]" note, else profile minutes + LOAD_MIN, else its timeoutMin; a merged job saves
//     LOAD_MIN per folded job. Compared with --budget-min.
// Queue-level keys (agentPackage, rewind, ...) must be equal in all inputs; note and regexCases are joined.
// Read the report: a log rule that came from one job is judged over the merged job's whole log afterwards (listed per merge).
// Check the result with: node tools/harness/queue.ts <out.json> --dry-run
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { basename, resolve } from 'node:path';
// mutant: ["merge apply ignored","if (apply) {","if (false) {"]
// mutant: ["merged suffix dropped",".replace(/-merged$/, '') + '-merged')",".replace(/-merged$/, ''))"]
import { finish, freshPath, writeNew } from './apply-queue.ts';

const LOAD_MIN = 3; // queue.ts REPRO_LOAD_MIN: load + world ready before a window
const HH = 'Experimental.HouseholdToo', DEPTH = 'Interp.Depth128';
// job keys a merged job carries per repro or joins; everything else must be equal to fold
const CARRIED = new Set(['id', 'note', 'pinReason', 'timeoutMin', 'logRequire', 'logForbid', 'regexCases', 'nativeRequire', 'minCounters', 'scriptErrorsMax', 'rerunOf']);
const CARRIED_PROFILE = new Set(['repro', 'repros', 'minutes', 'fixesRequire', 'fixesReport', 'nativeRequire', 'hitchTasks', 'frameLead']);
const NO_REPROS = ['ab', 'untilCompares', 'travel', 'loopRule']; // queue.ts: run.profile.repros takes none of these
type Job = Record<string, any>;
export type Merged = { queue: Record<string, any>; report: string[]; estMin: number; over: boolean };

const flat = (o: any, pre = '', out: Record<string, string> = {}): Record<string, string> => {
  if (o && typeof o === 'object' && !Array.isArray(o)) for (const k of Object.keys(o).sort()) flat(o[k], pre ? `${pre}.${k}` : k, out); else out[pre] = JSON.stringify(o);
  return out;
};
// the part of a job that must be equal to fold, as path -> value
export function foldKey(j: Job): Record<string, string> {
  const rest: Job = Object.fromEntries(Object.entries(j).filter(([k]) => !CARRIED.has(k) && k !== 'run'));
  const p = j.run?.profile ?? {};
  return flat({ ...rest, run: { ...j.run, profile: Object.fromEntries(Object.entries(p).filter(([k]) => !CARRIED_PROFILE.has(k))) } });
}
const foldable = (j: Job): string => {
  const kinds = Object.keys(j.run ?? {}), p = j.run?.profile;
  if (!p || kinds.length !== 1) return `run kind ${kinds.join('+') || 'none'}`;
  if (!p.repro && !p.repros) return 'a profile job without a repro';
  const no = NO_REPROS.filter(k => p[k] !== undefined);
  return no.length ? `run.profile.${no.join(', ')} (profile.repros takes none of these)` : '';
};
const hhOn = (j: Job) => [1, '1', true].includes(j.ini?.[HH]);
const items = (j: Job): Job[] => {
  const p = j.run.profile, own = (r: Job): Job => ({ ...r, minutes: r.minutes ?? p.minutes, ...(r.fixesRequire ?? p.fixesRequire ? { fixesRequire: r.fixesRequire ?? p.fixesRequire } : {}),
    ...(r.nativeRequire ?? p.nativeRequire ?? j.nativeRequire ? { nativeRequire: r.nativeRequire ?? p.nativeRequire ?? j.nativeRequire } : {}),
    ...(r.hitchTasks ?? p.hitchTasks ? { hitchTasks: r.hitchTasks ?? p.hitchTasks } : {}), ...(r.frameLead ?? p.frameLead ? { frameLead: r.frameLead ?? p.frameLead } : {}) });
  return (p.repros ?? [p.repro]).map((r: any) => own(typeof r === 'string' ? { id: r } : r));
};
export const estMin = (j: Job): number => {
  const m = /\[est (\d+(?:\.\d+)?) min\]/.exec(j.note ?? ''), p = j.run?.profile;
  if (m) return +m[1];
  if (p) return (p.repros ? p.repros.reduce((s: number, r: any) => s + Number((typeof r === 'object' && r.minutes) || p.minutes), 0) : Number(p.minutes)) + LOAD_MIN;
  return Number(j.timeoutMin ?? 60);
};
const csvUnion = (xs: (string | undefined)[]) => [...new Set(xs.flatMap(x => (x ?? '').split(',').map(s => s.trim()).filter(Boolean)))].join(',');
const joinCases = (maps: (Record<string, any> | undefined)[]) => {
  const out: Record<string, { match: string[]; noMatch: string[] }> = {};
  for (const m of maps) for (const [re, c] of Object.entries(m ?? {})) out[re] = { match: [...new Set([...(out[re]?.match ?? []), ...(c.match ?? [])])], noMatch: [...new Set([...(out[re]?.noMatch ?? []), ...(c.noMatch ?? [])])] };
  return out;
};

export function merge(inputs: { name: string; json: unknown }[], budgetMin?: number): Merged {
  const report: string[] = [], qs = inputs.map(i => ({ name: i.name, top: (Array.isArray(i.json) ? {} : { ...(i.json as object) }) as Record<string, any>, jobs: (Array.isArray(i.json) ? i.json : (i.json as any)?.jobs) as Job[] }));
  for (const q of qs) if (!Array.isArray(q.jobs)) throw new Error(`${q.name}: no job list`);
  // queue-level keys
  const top: Record<string, any> = {};
  for (const k of new Set(qs.flatMap(q => Object.keys(q.top)))) {
    if (k === 'jobs' || k === 'note' || k === 'regexCases') continue;
    const vals = qs.map(q => JSON.stringify(q.top[k]));
    if (new Set(vals).size > 1) throw new Error(`queue-level "${k}" differs (${qs.map((q, i) => `${q.name}: ${vals[i] ?? 'not set'}`).join('; ').slice(0, 300)}): make the inputs agree or merge those by hand`);
    top[k] = qs[0].top[k];
  }
  // jobs: unique ids, Interp.Depth128
  const jobs: Job[] = [], seen = new Map<string, string>();
  for (const q of qs) for (const j0 of q.jobs) {
    const was = seen.get(j0.id);
    if (was !== undefined) { if (was !== JSON.stringify(j0)) throw new Error(`job id "${j0.id}" is in two inputs with different content (second: ${q.name})`); report.push(`  same job twice, kept once: ${j0.id}`); continue; }
    seen.set(j0.id, JSON.stringify(j0));
    const ours = j0.asi !== 'none' && j0.ourMods !== false && top.vanilla !== true;
    jobs.push(ours ? { ...j0, ini: { ...(j0.ini ?? {}), [DEPTH]: 1 } } : j0);
  }
  const depthN = jobs.filter(j => j.ini?.[DEPTH] === 1).length;
  // fold
  const groups: { key: Record<string, string>; jobs: Job[] }[] = [], out: Job[] = [], slot = new Map<object, number>(), unfolded: [Job, string][] = [];
  for (const j of jobs) {
    const why = foldable(j);
    if (why) { out.push(j); unfolded.push([j, why]); continue; }
    const key = foldKey(j), ks = JSON.stringify(key), g = groups.find(x => JSON.stringify(x.key) === ks);
    const dup = g && items(j).find(it => g.jobs.some(o => items(o).some(x => x.id === it.id)));
    if (g && !dup) { g.jobs.push(j); continue; }
    if (dup) { out.push(j); unfolded.push([j, `repro ${dup.id} is already in the job it would fold into (a repro runs once per job)`]); continue; }
    const ng = { key, jobs: [j] }; groups.push(ng); slot.set(ng, out.length); out.push(j);
  }
  const ids = new Set(jobs.map(j => j.id));
  let mergedN = 0;
  for (const g of groups) {
    if (g.jobs.length === 1) continue;
    const [a] = g.jobs, names = g.jobs.map(j => j.id as string);
    let pre = names.reduce((p, n) => { let i = 0; while (i < p.length && p[i] === n[i]) i++; return p.slice(0, i); }).replace(/[^-]*$/, ''), id = `${pre.length >= 3 ? pre : 'jobs-'}merged`;
    for (let n = 2; ids.has(id); n++) id = `${pre.length >= 3 ? pre : 'jobs-'}merged-${n}`;
    ids.add(id);
    const its = g.jobs.flatMap(items), est = g.jobs.reduce((s, j) => s + estMin(j), 0) - LOAD_MIN * (g.jobs.length - 1);
    const rules = (k: 'logRequire' | 'logForbid', pick: (...n: number[]) => number) => { const o: Record<string, number> = {}; for (const j of g.jobs) for (const [re, n] of Object.entries(j[k] ?? {})) o[re] = re in o ? pick(o[re], n as number) : n as number; return o; };
    const req = rules('logRequire', Math.max), forb = rules('logForbid', Math.min), cases = joinCases(g.jobs.map(j => j.regexCases));
    const partial = [...Object.keys(req), ...Object.keys(forb)].filter(re => g.jobs.some(j => !(re in (j.logRequire ?? {})) && !(re in (j.logForbid ?? {}))));
    const num = (k: string, pick: (...n: number[]) => number) => { const v = g.jobs.map(j => j[k]).filter(x => x !== undefined); return v.length ? { [k]: pick(...v) } : {}; };
    const m: Job = { ...Object.fromEntries(Object.entries(a).filter(([k]) => !CARRIED.has(k) && k !== 'run')), id,
      note: `[est ${est} min] merged by queue-merge.ts from ${names.join(', ')}: ${its.length} repros in one game load`,
      ...(a.pinReason ? { pinReason: a.pinReason } : {}), ...num('minCounters', Math.max), ...num('scriptErrorsMax', Math.min), timeoutMin: g.jobs.reduce((s, j) => s + Number(j.timeoutMin ?? 60), 0),
      run: { profile: { ...Object.fromEntries(Object.entries(a.run.profile).filter(([k]) => !CARRIED_PROFILE.has(k))), minutes: Math.max(...its.map(i => Number(i.minutes))),
        ...(g.jobs.some(j => j.run.profile.fixesReport) ? { fixesReport: csvUnion(g.jobs.map(j => j.run.profile.fixesReport)) } : {}), repros: its } },
      ...(Object.keys(req).length ? { logRequire: req } : {}), ...(Object.keys(forb).length ? { logForbid: forb } : {}), ...(Object.keys(cases).length ? { regexCases: cases } : {}) };
    out[slot.get(g)!] = m; mergedN++;
    report.push(`  merged ${id} <- ${names.join(', ')} (${its.length} repros, est ${est} min, timeout ${m.timeoutMin} min)`);
    if (partial.length) report.push(`    ${partial.length} log rule(s) came from only some of these jobs and are now judged over the whole merged log: ${partial.slice(0, 2).map(r => `/${r}/`).join(', ')}${partial.length > 2 ? ', ...' : ''}`);
  }
  // jobs that stayed single: why
  for (const g of groups) if (g.jobs.length === 1) {
    const others = groups.filter(x => x !== g).map(x => ({ id: (out[slot.get(x)!] as Job).id as string, diff: [...new Set([...Object.keys(x.key), ...Object.keys(g.key)])].filter(k => x.key[k] !== g.key[k]) })).sort((x, y) => x.diff.length - y.diff.length)[0];
    unfolded.push([g.jobs[0], others ? `differs from ${others.id} in ${others.diff.slice(0, 5).join(', ')}${others.diff.length > 5 ? `, ... (${others.diff.length})` : ''}` : 'no other profile job with a repro']);
  }
  for (const [j, why] of unfolded) report.push(`  not folded ${j.id}: ${why}`);
  // exactly one HouseholdToo=1 job
  const reproN = (j: Job) => j.run?.profile?.repros?.length ?? 1, hh = out.filter(hhOn), keep = [...hh].sort((x, y) => reproN(y) - reproN(x))[0];
  const final = out.filter(j => !hhOn(j) || j === keep);
  for (const j of hh) if (j !== keep) report.push(`  dropped ${j.id}: ${HH}=1 is kept once, in ${keep.id} (this job differs from it; fold it by hand if its repros are needed there)`);
  report.push(keep ? `  ${HH}=1 job: ${keep.id}` : `  ${HH}=1 job: none in the inputs`);
  const total = final.reduce((s, j) => s + estMin(j), 0), over = budgetMin !== undefined && total > budgetMin;
  report.unshift(`queue-merge: ${qs.length} queue(s), ${qs.reduce((s, q) => s + q.jobs.length, 0)} jobs in, ${final.length} jobs out (${mergedN} merged), "${DEPTH}": 1 on ${depthN}`);
  report.push(`total est ${total} min${budgetMin === undefined ? '' : `, budget ${budgetMin} min: ${over ? `OVER by ${total - budgetMin} min` : `fits (${budgetMin - total} min left)`}`}`);
  const cases = joinCases(qs.map(q => q.top.regexCases));
  return { queue: { note: `merged by queue-merge.ts from ${qs.map(q => q.name).join(' + ')}${qs.some(q => q.top.note) ? `. ${qs.map(q => q.top.note).filter(Boolean).join(' | ')}` : ''}`, ...top, ...(Object.keys(cases).length ? { regexCases: cases } : {}), jobs: final }, report, estMin: total, over };
}

function selfCheck(): void {
  // jobs shaped like a far-stack queue's (fo8-correct-1204: asi / iniBase / fixesPackage pins, profile + repro + fixesRequire, logForbid)
  const pin = { asi: 'game-copy/s/ts3native.asi', iniBase: 'game-copy/s/ts3native.ini', fixesPackage: 'game-copy/s/ts3fixes.package', pinReason: 'stage s', releaseDefaults: true, gameArgs: ['-disablestoryprogression'], shadowCheck: false, noiseCheck: false, save: 'Baseline-BP-Spring' };
  const job = (id: string, repro: string, est: number, minutes: number, x: Job = {}, p: Job = {}): Job => ({ id, note: `[est ${est} min] repro ${repro}`, ...pin, minCounters: 1, scriptErrorsMax: 0, timeoutMin: est * 2,
    run: { profile: { seed: 12345, minutes, noSamplers: true, fixesOn: 'farobj,farhold', repro, fixesRequire: `${repro.replace(/-/g, '')}>=1`, fixesReport: 'farobj,farHold', ...p } }, logForbid: { '^ts3fixes: farobj: HOUSEHOLD CHECK MISSED': 0 }, ...x });
  const q1 = { note: 'fo8', agentPackage: 'game-copy/s/ts3agent.package', rewind: 'auto', regexCases: { '^a': { match: ['a'], noMatch: ['b'] } }, jobs: [
    job('bp-fo8-park-promote', 'farobj-park-promote', 12, 8, { logRequire: { '^ts3fixes: farobj: park': 2 }, regexCases: { '^ts3fixes: farobj: park': { match: ['ts3fixes: farobj: park 1'], noMatch: ['x'] } } }),
    job('bp-fo8-park-block', 'farobj-park-block', 10, 8, { minCounters: 20, nativeRequire: 'fhPlans>=1', logForbid: { '^ts3fixes: farobj: HOUSEHOLD CHECK MISSED': 0, '^ts3fixes: farobj: late': 3 } }),
    job('bp-fo8-apply', 'farobj-apply-classes', 18, 10, {}, { fixesOn: 'farobj,farobjapply,farhold' }),
    job('bp-fo8-hhtoo', 'farobj-household', 9, 4, { ini: { [HH]: 1 } }),
    { id: 'bp-fo8-idle', asi: 'tested', save: 'Baseline-BP-Spring', timeoutMin: 20, run: { script: ['idle-watch.ts'] } },
    { id: 'bp-fo8-vanilla', asi: 'none', ourMods: false, save: 'Baseline-BP-Spring', run: { profile: { minutes: 5, repro: 'x' } } }] };
  const q2 = { note: 'fo9', agentPackage: 'game-copy/s/ts3agent.package', rewind: 'auto', regexCases: { '^a': { match: ['a2'], noMatch: ['b'] } }, jobs: [
    job('bp-fo9-sidecar', 'farsidecar-save', 14, 6, { logRequire: { '^ts3fixes: farobj: park': 1 } }, { fixesReport: 'farSidecar' }),
    job('bp-fo9-hhtoo', 'farsidecar-household', 9, 4, { ini: { [HH]: 1 } }),
    job('bp-fo9-hhtoo-b', 'farsidecar-household-b', 9, 4, { ini: { [HH]: 1 }, save: 'Baseline-SV' }),
    job('bp-fo9-again', 'farobj-park-block', 10, 8)] };
  const r = merge([{ name: 'fo8.json', json: q1 }, { name: 'fo9.json', json: q2 }], 100), J = (id: string) => r.queue.jobs.find((j: Job) => j.id === id);
  assert.deepEqual(r.queue.jobs.map((j: Job) => j.id), ['bp-merged', 'bp-fo8-apply', 'bp-merged-2', 'bp-fo8-idle', 'bp-fo8-vanilla', 'bp-fo9-again'], 'merged jobs sit where their first job was; one HouseholdToo job');
  const m = J('bp-merged');
  assert.deepEqual(m.run.profile, { seed: 12345, noSamplers: true, fixesOn: 'farobj,farhold', minutes: 8, fixesReport: 'farobj,farHold,farSidecar', repros: [
    { id: 'farobj-park-promote', minutes: 8, fixesRequire: 'farobjparkpromote>=1' }, { id: 'farobj-park-block', minutes: 8, fixesRequire: 'farobjparkblock>=1', nativeRequire: 'fhPlans>=1' }, { id: 'farsidecar-save', minutes: 6, fixesRequire: 'farsidecarsave>=1' }] });
  assert.deepEqual([m.minCounters, m.scriptErrorsMax, m.timeoutMin, m.asi, m.save, m.pinReason, m.nativeRequire], [20, 0, 72, pin.asi, pin.save, 'stage s', undefined]);
  assert.deepEqual(m.logRequire, { '^ts3fixes: farobj: park': 2 }); assert.deepEqual(m.logForbid, { '^ts3fixes: farobj: HOUSEHOLD CHECK MISSED': 0, '^ts3fixes: farobj: late': 3 });
  assert.deepEqual(m.regexCases, q1.jobs[0].regexCases); assert.equal(estMin(m), 12 + 10 + 14 - 2 * LOAD_MIN); assert.equal(m.ini[DEPTH], 1);
  assert.deepEqual(J('bp-merged-2').run.profile.repros.map((x: Job) => x.id), ['farobj-household', 'farsidecar-household'], 'the HouseholdToo jobs of both queues fold into one');
  assert.deepEqual(J('bp-merged-2').ini, { [HH]: 1, [DEPTH]: 1 }); assert.equal(J('bp-fo8-idle').ini[DEPTH], 1); assert.equal(J('bp-fo8-vanilla').ini, undefined, 'no ini on a job without our mods');
  assert.deepEqual(r.queue.regexCases, { '^a': { match: ['a', 'a2'], noMatch: ['b'] } }); assert.deepEqual([r.queue.agentPackage, r.queue.rewind], ['game-copy/s/ts3agent.package', 'auto']);
  const rep = r.report.join('\n');
  assert.match(rep, /^queue-merge: 2 queue\(s\), 10 jobs in, 6 jobs out \(2 merged\), "Interp\.Depth128": 1 on 9$/m);
  assert.match(rep, /merged bp-merged <- bp-fo8-park-promote, bp-fo8-park-block, bp-fo9-sidecar \(3 repros, est 30 min, timeout 72 min\)/);
  assert.match(rep, /2 log rule\(s\) came from only some of these jobs/);
  assert.match(rep, /not folded bp-fo8-apply: differs from bp-merged in run\.profile\.fixesOn$/m); assert.match(rep, /not folded bp-fo8-idle: run kind script$/m);
  assert.match(rep, /not folded bp-fo9-again: repro farobj-park-block is already in the job it would fold into/); assert.match(rep, /not folded bp-fo8-vanilla: differs from /);
  assert.match(rep, /dropped bp-fo9-hhtoo-b: Experimental\.HouseholdToo=1 is kept once, in bp-merged-2/); assert.match(rep, /Experimental\.HouseholdToo=1 job: bp-merged-2$/m);
  assert.equal(r.estMin, 30 + 18 + (9 + 9 - LOAD_MIN) + 20 + (5 + LOAD_MIN) + 10, 'merged, apply, merged HouseholdToo, idle (its timeout), vanilla (minutes + load), again'); assert.equal(r.over, true);
  assert.match(r.report.at(-1)!, /^total est 101 min, budget 100 min: OVER by 1 min$/);
  assert.match(merge([{ name: 'a', json: q1 }, { name: 'b', json: q2 }], 120).report.at(-1)!, /^total est 101 min, budget 120 min: fits \(19 min left\)$/); assert.equal(merge([{ name: 'a', json: q1 }]).over, false, 'no budget given');
  // mutation: one switch more on the sidecar job and it no longer folds
  const q2b = { ...q2, jobs: [{ ...q2.jobs[0], run: { profile: { ...q2.jobs[0].run.profile, fixesOn: 'farobj,farhold,farsidecar' } } }, ...q2.jobs.slice(1)] };
  const rb = merge([{ name: 'a', json: q1 }, { name: 'b', json: q2b }]);
  assert.deepEqual(rb.queue.jobs.find((j: Job) => j.id === 'bp-fo8-park-merged').run.profile.repros.map((x: Job) => x.id), ['farobj-park-promote', 'farobj-park-block']);
  assert.match(rb.report.join('\n'), /not folded bp-fo9-sidecar: differs from bp-fo8-park-merged in run\.profile\.fixesOn$/m);
  // inputs it refuses, and the plain cases
  assert.throws(() => merge([{ name: 'a', json: q1 }, { name: 'b', json: { ...q2, agentPackage: 'other' } }]), /queue-level "agentPackage" differs/);
  assert.throws(() => merge([{ name: 'a', json: q1 }, { name: 'b', json: [{ ...q1.jobs[0], save: 'X' }] }]), /queue-level|two inputs with different content/);
  assert.throws(() => merge([{ name: 'a', json: [q1.jobs[0]] }, { name: 'b', json: [{ ...q1.jobs[0], save: 'X' }] }]), /two inputs with different content/);
  assert.equal(merge([{ name: 'a', json: [q1.jobs[0]] }, { name: 'b', json: [q1.jobs[0]] }]).queue.jobs.length, 1, 'the same job in two inputs is kept once');
  assert.throws(() => merge([{ name: 'a', json: {} }]), /no job list/);
  const none = merge([{ name: 'a', json: [q1.jobs[0], q1.jobs[4]] }]);
  assert.match(none.report.join('\n'), /HouseholdToo=1 job: none in the inputs/); assert.match(none.report.join('\n'), /not folded bp-fo8-park-promote: no other profile job with a repro/);
  assert.equal(estMin({ run: { profile: { minutes: 5, repros: ['a', { id: 'b', minutes: 3 }] } } }), 5 + 3 + LOAD_MIN); assert.equal(estMin({ run: { soak: { minutes: 9 } } }), 60);
  assert.match(foldable({ run: { profile: { minutes: 5, repro: 'x', ab: 'gohome' } } }), /run\.profile\.ab/); assert.equal(foldable({ run: { profile: { minutes: 5 } } }), 'a profile job without a repro');
  console.log('queue-merge self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-check')) selfCheck();
  else {
    const opt = (n: string) => { const i = argv.indexOf(n); return i >= 0 ? argv[i + 1] : undefined; }, out = opt('-o'), budget = opt('--budget-min');
    const apply = argv.includes('--apply'), files = argv.filter((a, i) => !a.startsWith('-') && !['-o', '--budget-min'].includes(argv[i - 1]));
    if (!files.length || (budget !== undefined && !(Number(budget) > 0))) { console.error('usage: node tools/harness/queue-merge.ts <in1.json> <in2.json> ... [-o <out.json>] [--budget-min <N>] [--apply]'); process.exit(2); }
    let r: Merged;
    try { r = merge(files.map(f => ({ name: basename(f), json: JSON.parse(readFileSync(f, 'utf8')) })), budget === undefined ? undefined : Number(budget)); }
    catch (e) { console.error(`queue-merge: ${(e as Error).message}`); process.exit(2); }
    for (const l of r.report) console.log(l);
    if (apply) {
      const newFile = freshPath(resolve(out ?? files[0]).replace(/\.json$/, '').replace(/-merged$/, '') + '-merged');
      writeNew(newFile, JSON.stringify(r.queue, null, 1) + '\n');
      process.exit(finish(newFile) || (r.over ? 1 : 0));
    }
    if (out) { writeFileSync(out, JSON.stringify(r.queue, null, 1) + '\n'); console.log(`wrote ${out} (nothing was run); check it: node tools/harness/queue.ts ${out} --dry-run`); }
    else console.log('no -o: nothing written');
    process.exitCode = r.over ? 1 : 0;
  }
}
