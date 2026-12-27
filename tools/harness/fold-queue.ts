// Fold tests by world (docs/handoff/fold-tests-by-world-1211.md): queue files -> one queue with world + switch-set groups.
//   node tools/harness/fold-queue.ts <queue.json> [...] --out <queue.json> --repros-out <repros.json> [--cap 8] [--only id,id] [--repros <repros.json>]
//   node tools/harness/fold-queue.ts <queue.json> [...] --apply [--out <stem or file>] [--cap 8] [--only id,id]
//     --apply: the folded queue goes to a NEW file (<first input>-fold.json, or -fold-2 ... when that exists: an existing or running queue is never
//     touched), its repros are appended to repros.json (ids that are there with other content: refused), then the queue's own dry-run runs and the path is printed.
//   node tools/harness/fold-queue.ts --self-check [--mutants]
// A group (job key foldGroup, at most --cap jobs) is one game session: the shared prefix of its world, a rewind before every job that
// stays in the world, then the snapshot is dropped and the jobs that save and reload share one save + reload (rewindAt "Final": a new
// snapshot after it, each job then runs its own checks). Jobs keep their id, verdict and checks; queue.ts reruns a job alone
// (soloRepro) when a shared step failed. Quit-save, old-save and travel jobs, and any other job that leaves the world, stay alone
// (at most one ends a group that has no shared final). verify() throws when an original job, check or step is missing.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
// mutant: ["apply ignored","if (values.apply) {","if (false) {"]
// mutant: ["repros not appended","const added = appendRepros(values.repros ? resolve(values.repros) : H('repros.json'), f.repros);","const added: string[] = [];"]
// mutant: ["fold suffix dropped",".replace(/-fold$/, '') + '-fold', out",".replace(/-fold$/, ''), out"]
import { appendRepros, finish, freshPath, writeNew } from './apply-queue.ts';
import { groupCut, leavesWorld, playCuts, snapCut } from './queue-rewind.ts';
import { commonIni, iniValues, leaverLast } from './snapshot-worlds.ts';

const H = (...p: string[]) => join(import.meta.dirname, ...p), ROOT = H('..', '..');
// means of docs/410 §0: load + quit, checks of one job, one rewind or snapshot with its settle, a save + reload in the session
export const COST_MIN = { load: 8.5, job: 4.5, rewind: 0.6, reload: 4 };
type Repro = { id: string; steps: any[]; [k: string]: any };
const isLoad = (s: any) => /^(load_world|main_menu|load_save|travel_\w+)$/.test(s?.cmd ?? '');
// what makes two steps the same test step: not the note, not a snapshot marker, not a plain wait (the longest is kept)
const stepId = (s: any) => JSON.stringify(s, (k, v) => (k === 'note' || k === 'snapshot' || k === 'waitS' ? undefined : v));
const worldOf = (j: any, r?: Repro) => j.save && j.save !== 'menu' ? String(j.save) : String(r?.steps.find(s => s?.cmd === 'load_world')?.args?.file ?? '?');

// steps 0..cut-1 of a born repro (Play, menu, load, Play), '' shape = no shared prefix. The hard game steps make the shape; any
// other step may differ (the prefix of the group gets them all), except "hold": it changes the born game (no background fill).
export function bornPrefix(steps: any[]): { cut: number; shape: string } | null {
  const c = snapCut(steps, 'S2b');
  if (!c || playCuts(steps)[1] !== c) return null;
  const p = steps.slice(0, c), hold = p.some(s => s?.args?.args?.[0] === 'hold');
  if (p.some(s => /^(travel_\w+|save_game|load_save|test_env|season_settings|set_speed|vacate_home)$/.test(s?.cmd ?? ''))) return null;
  return { cut: c, shape: JSON.stringify([hold, p.filter(s => isLoad(s) || s?.cmd === 'picker_play').map(stepId)]) };
}
// union of prefixes with the same shape: every step once, in order, the longest waitS of equal steps
export function mergePrefix(lists: any[][]): any[] {
  let out: any[] = lists[0].map(s => ({ ...s }));
  for (const l of lists.slice(1)) {
    let at = 0;
    for (const s of l) {
      const k = stepId(s);
      let i = -1;
      // a step of the next stretch is never matched past a game step that must come first
      for (let x = at; x < out.length; x++) { if (stepId(out[x]) === k) { i = x; break; } if ((isLoad(out[x]) || out[x].cmd === 'picker_play') && !(isLoad(s) || s.cmd === 'picker_play')) break; }
      if (i >= 0) { if ((s.waitS ?? 0) > (out[i].waitS ?? 0)) out[i].waitS = s.waitS; at = i + 1; }
      else if (isLoad(s) || s.cmd === 'picker_play') throw new Error(`prefixes of one shape differ at ${k.slice(0, 80)}`);
      else out = [...out.slice(0, at), { ...s }, ...out.slice(at++)];
    }
  }
  return out;
}
// a job's own steps split at one save + menu + reload; null = another way out of the world
export function finalParts(own: any[]): { pre: any[]; save: any; post: any[]; menu: any; load: any } | null {
  const mm = own.findIndex(s => s?.cmd === 'main_menu'), ls = own.findIndex(s => s?.cmd === 'load_save');
  if (ls !== mm + 1 || mm < 1 || own.filter(s => isLoad(s) || s?.cmd === 'clouded_sweep' || s?.cmd === 'delete_scratch').length !== 2) return null;
  const sv = own.slice(0, mm).map(s => s?.cmd).lastIndexOf('save_game');
  if (sv < 0 || own[sv].soft || own[sv].args?.name + '.sims3' !== own[ls].args?.file || own.slice(0, sv).some(s => s?.cmd === 'save_game')) return null;
  return { pre: [...own.slice(0, sv), ...own.slice(sv + 1, mm)], save: own[sv], menu: own[mm], load: own[ls], post: own.slice(ls + 1) };
}
export const alone = (j: any) => /quitsave|quit-save|oldsave/i.test(`${j.id} ${j.run?.repro ?? ''}`) || j.rewind === false || j.quitsGame || j.crashHunt;

export type Fold = { jobs: any[]; repros: Repro[]; groups: string[][] };
export function fold(jobs: any[], repros: Map<string, Repro>, base: (j: any) => Map<string, string>, cap = 8): Fold {
  if (cap < 2) throw new Error('--cap must be at least 2');
  const out: any[] = [], made: Repro[] = [], groups: string[][] = [], ids = new Set<string>();
  const src = jobs.map(o => {
    const j = structuredClone(o);
    for (let n = 2; ids.has(j.id); n++) j.id = `${o.id}-x${n}`; // the same id in two queues: both stay
    ids.add(j.id);
    if (j.ini) j.ini = commonIni(j.ini, base(j));
    delete j.stopQueueOnFail; // independent jobs: a group never stops the queue
    const r = j.run?.repro ? repros.get(j.run.repro) : undefined, b = r && j.save === 'menu' && !alone(j) ? bornPrefix(r.steps) : null;
    return { j, r, b };
  });
  const set = (j: any) => JSON.stringify(Object.entries(j).filter(([k, v]) => !(k === 'ini' && !Object.keys(v as object).length) && !['id', 'note', 'run', 'timeoutMin', 'logRequire', 'logForbid', 'nativeRequire', 'scriptErrorsMax', 'needs', 'sweepRewind', 'rewindRequire', 'noiseCheck'].includes(k)).sort(([a], [b]) => a < b ? -1 : 1));
  const by = new Map<string, typeof src>();
  for (const x of src) { const k = x.b ? `${x.b.shape}|${set(x.j)}` : `alone:${x.j.id}`; by.set(k, [...(by.get(k) ?? []), x]); }
  let g = 0;
  for (const xs of by.values()) {
    const own = (x: typeof src[0]) => x.r!.steps.slice(x.b!.cut);
    const leaves = (x: typeof src[0]) => !!x.j.sweepRewind || (!!x.b && leavesWorld(own(x), 0));
    const inw = xs.filter(x => x.b && !leaves(x)), fins = xs.filter(x => x.b && leaves(x) && !x.j.sweepRewind && finalParts(own(x))).slice(0, cap);
    const shared = fins.length > 1, leavers = xs.filter(x => !x.b || leaves(x));
    const last = shared ? fins : leavers.filter(x => x.b).slice(0, 1);
    const list = leaverLast([...last, ...inw], x => last.includes(x)), chunks: (typeof src)[] = [];
    while (list.length) chunks.unshift(list.splice(Math.max(0, list.length - cap))); // the leavers' group is the full one
    for (const x of leavers) if (!last.includes(x)) chunks.push([x]);
    for (const c of chunks) {
      groups.push(c.map(x => x.j.id));
      if (c.length < 2) { out.push(c[0].j); continue; }
      const id = `g${++g}`, pre = mergePrefix(c.map(x => x.r!.steps.slice(0, x.b!.cut)));
      const f = shared ? c.filter(x => fins.includes(x)) : [], fp = f.map(x => finalParts(own(x))!);
      const mid = fp.length ? [...fp.flatMap(p => p.pre), fp[0].save, fp[0].menu, { ...fp[0].load, waitS: Math.max(...fp.map(p => p.load.waitS ?? 0)), snapshot: 'Final' }] : [];
      for (const x of c) {
        const n = f.indexOf(x), nid = `fold-${id}-${x.j.id}`;
        const steps = n >= 0 ? [...pre, ...mid, ...fp[n].post] : [...pre, ...own(x)];
        made.push({ ...x.r!, id: nid, steps, note: `fold-queue.ts from ${x.r!.id}` });
        out.push({ ...x.j, run: { repro: nid }, foldGroup: id, soloRepro: x.r!.id, ...(n >= 0 ? { rewindAt: 'Final', timeoutMin: Math.max(...f.map(y => y.j.timeoutMin ?? 0)) + 10 * f.length } : {}) });
      }
    }
  }
  return { jobs: out, repros: made, groups };
}

// every original job with every check it had, and every step of its repro in order; returns what is missing
const FREE = new Set(['id', 'run', 'ini', 'foldGroup', 'soloRepro', 'rewindAt', 'timeoutMin', 'stopQueueOnFail']);
export function verify(orig: any[], f: Fold, repros: Map<string, Repro>, base: (j: any) => Map<string, string>, cap = 8): string[] {
  const bad: string[] = [], all = new Map([...repros, ...f.repros.map(r => [r.id, r] as const)]), left = [...f.jobs];
  for (const o of orig) {
    const i = left.findIndex(j => (j.id === o.id || j.id.startsWith(`${o.id}-x`)) && (j.soloRepro ?? j.run?.repro) === o.run?.repro && JSON.stringify(j.note) === JSON.stringify(o.note));
    if (i < 0) { bad.push(`${o.id}: job missing`); continue; }
    const j = left.splice(i, 1)[0];
    for (const k of new Set([...Object.keys(o), ...Object.keys(j)])) if (!FREE.has(k) && JSON.stringify(o[k]) !== JSON.stringify(j[k])) bad.push(`${o.id}: ${k} changed or lost`);
    if ((j.timeoutMin ?? 0) < (o.timeoutMin ?? 0)) bad.push(`${o.id}: timeoutMin lowered`);
    for (const k of new Set([...Object.keys(o.ini ?? {}), ...Object.keys(j.ini ?? {})])) {
      const eff = (x: any) => String(x.ini?.[k] ?? base(o).get(k.toLowerCase()));
      if (eff(o) !== eff(j)) bad.push(`${o.id}: ini ${k} changed`);
    }
    if (!j.soloRepro) { if (JSON.stringify(o.run) !== JSON.stringify(j.run)) bad.push(`${o.id}: run changed`); continue; }
    const steps = all.get(j.run.repro)?.steps ?? [], cut = j.rewindAt ? snapCut(steps, j.rewindAt) : -1;
    if (j.rewindAt && !cut) bad.push(`${o.id}: no ${j.rewindAt} marker`);
    let at = 0;
    const own = repros.get(o.run.repro)!.steps, reload = own.map(s => s?.cmd).lastIndexOf('load_save');
    for (const [n, s] of own.entries()) {
      const moved = j.rewindAt === 'Final' && (s.cmd === 'save_game' && n < reload || s.cmd === 'load_save'); // the shared save has one name
      const hit = steps.findIndex((x, p) => p >= at && (stepId(x) === stepId(s) || moved && x.cmd === s.cmd) && (x.waitS ?? 0) >= (s.waitS ?? 0));
      if (hit < 0) {
        // a step between the save and the menu runs before the shared save
        const any = j.rewindAt === 'Final' && n < reload && steps.slice(0, cut).some(x => stepId(x) === stepId(s));
        if (!any) bad.push(`${o.id}: step ${n} (${s.cmd}) missing`);
      } else if (!(j.rewindAt === 'Final' && moved && s.cmd === 'save_game')) at = hit + 1;
    }
  }
  for (const j of left) bad.push(`${j.id}: not an original job`);
  // the groups: size, and no job after one that leaves the world except a shared final's next member
  const by = new Map<string, any[]>();
  for (const j of f.jobs) if (j.foldGroup) by.set(j.foldGroup, [...(by.get(j.foldGroup) ?? []), j]);
  for (const [g, js] of by) {
    if (js.length > cap) bad.push(`${g}: ${js.length} jobs, cap ${cap}`);
    if (f.jobs.indexOf(js.at(-1)) - f.jobs.indexOf(js[0]) !== js.length - 1) bad.push(`${g}: its jobs are not next to each other`);
    const st = (j: any) => all.get(j.run.repro)!.steps, c = groupCut(js.map(st));
    if (!c) bad.push(`${g}: no shared prefix`);
    js.forEach((j, i) => { if (i < js.length - 1 && leavesWorld(st(j), j.rewindAt ? snapCut(st(j), j.rewindAt) : c)) bad.push(`${g}: ${j.id} leaves the world with the snapshot held for ${js[i + 1].id}`); });
    js.forEach((j, i) => { if (i && js[i - 1].rewindAt === 'Final' && j.rewindAt !== 'Final') bad.push(`${g}: ${j.id} after the shared final`); });
  }
  return bad;
}
export function cost(f: Fold) {
  const n = f.jobs.length;
  let loads = 0, min = n * COST_MIN.job;
  f.jobs.forEach((j, i) => {
    const p = f.jobs[i - 1], same = j.foldGroup && p?.foldGroup === j.foldGroup;
    if (!same) { loads++; min += COST_MIN.load; } else min += COST_MIN.rewind;
    if (j.rewindAt === 'Final' && !(same && p.rewindAt === 'Final')) min += COST_MIN.reload; // one shared save + reload
  });
  return { jobs: n, loads, hours: min / 60 };
}
const before = (jobs: any[]) => ({ jobs: jobs.length, loads: jobs.length, hours: jobs.length * (COST_MIN.load + COST_MIN.job) / 60 });
const show = (t: string, c: ReturnType<typeof cost>) => `${t}: ${c.jobs} jobs, ${c.loads} game loads, ${c.hours.toFixed(1)} h (estimate)`;

function selfCheck(mutants = false) {
  const load = (w: string) => ({ cmd: 'load_world', args: { file: `${w}.world` } }), play = { cmd: 'picker_play' }, mm = { cmd: 'main_menu' };
  const rc = (a: string, x: object = {}) => ({ cmd: 'reflect_call', args: { path: 'C', args: [a] }, ...x });
  const born = (w: string, own: any[], x: { mid?: any[]; hold?: boolean; wait?: number } = {}) => [load(w), play, rc('status'), ...(x.mid ?? []), mm, load(w), ...(x.hold ? [rc('hold')] : []), { ...play, ...(x.wait ? { waitS: x.wait } : {}) }, ...own];
  const reload = (n: string) => [{ cmd: 'save_game', args: { name: n } }, mm, { cmd: 'load_save', args: { file: `${n}.sims3` } }];
  const R = new Map<string, Repro>(Object.entries({
    a: born('SV', [rc('a')], { hold: true }), b: born('SV', [rc('b')], { hold: true, mid: [rc('careers')], wait: 20 }), free: born('SV', [rc('free')]),
    s1: born('SV', [rc('p1'), ...reload('S1'), rc('q1')], { hold: true }), s2: born('SV', [rc('p2'), ...reload('S2'), rc('q2')], { hold: true }),
    trav: born('SV', [{ cmd: 'travel_vacation' }], { hold: true }), sweep: born('SV', [{ cmd: 'clouded_sweep' }], { hold: true }), bp: born('BP', [rc('bp')], { hold: true }),
    quitsave: born('SV', [...reload('Q'), rc('q')], { hold: true }) }).map(([id, steps]) => [id, { id, steps }]));
  const J = (id: string, repro: string, x: object = {}) => ({ id, asi: 'x', save: 'menu', run: { repro }, logRequire: [`need ${id}`], timeoutMin: 20, ...x });
  const orig = [J('j-s1', 's1'), J('j-a', 'a', { ini: { 'A.x': 1 } }), J('j-trav', 'trav'), J('j-b', 'b', { stopQueueOnFail: true }), J('j-free', 'free'), J('j-sweep', 'sweep', { sweepRewind: true }), J('j-s2', 's2'), J('j-bp', 'bp'), J('j-quitsave', 'quitsave'), J('j-k', 'a', { ini: { 'A.x': 2 } })];
  const base = () => iniValues('[A]\nx=1\n'), run = (cap = 8) => fold(orig, R, base, cap);
  const f = run();
  assert.deepEqual(verify(orig, f, R, base), []);
  assert.deepEqual(f.groups, [['j-a', 'j-b', 'j-s1', 'j-s2'], ['j-trav'], ['j-sweep'], ['j-free'], ['j-bp'], ['j-quitsave'], ['j-k']], 'in world first, the shared final last; travel, sweep, quit-save, other set and other world apart');
  const at = (id: string, x = f) => x.jobs.find(j => j.id === id), st = (id: string, x = f) => x.repros.find(r => r.id === at(id, x).run.repro)!.steps;
  assert.equal(groupCut(f.repros.map(r => r.steps)), 8, 'one prefix: the careers step of j-b runs for all');
  assert.equal(st('j-a')[7].waitS, 20, 'the longest wait is kept');
  assert.deepEqual([at('j-s1').rewindAt, at('j-s2').rewindAt, at('j-a').rewindAt, at('j-s1').soloRepro], ['Final', 'Final', undefined, 's1']);
  assert.deepEqual(st('j-s2').slice(8).map(s => s.args?.args?.[0] ?? s.cmd), ['p1', 'p2', 'save_game', 'main_menu', 'load_save', 'q2'], 'own checks only after the shared reload');
  assert.equal(snapCut(st('j-s1'), 'Final'), snapCut(st('j-s2'), 'Final'));
  assert.deepEqual(at('j-a').ini, {}); assert.deepEqual(at('j-k').ini, { 'A.x': 2 });
  assert.deepEqual([cost(f).jobs, cost(f).loads], [10, 7]);
  for (let cap = 2; cap < 5; cap++) { const x = run(cap); assert.deepEqual(verify(orig, x, R, base, cap), [], `cap ${cap}`); assert.ok(x.groups.every(g => g.length <= cap)); }
  const dup = [J('d', 'a', { note: '1' }), J('d', 'b', { note: '2' })];
  assert.deepEqual(fold(dup, R, base).jobs.map(j => j.id), ['d', 'd-x2']); assert.deepEqual(verify(dup, fold(dup, R, base), R, base), []);
  assert.equal(finalParts([rc('x'), mm, { cmd: 'load_save', args: { file: 'Z.sims3' } }]), null, 'no save: no shared final');
  assert.equal(finalParts([...reload('A'), ...reload('B')]), null, 'two reloads: not shared');
  // each mutant must be named by verify: a lost job, a lost check, a lost step, a snapshot held over a load, a check after the final
  const muts: [string, (x: Fold) => void, RegExp][] = [
    ['lost job', x => { x.jobs.splice(1, 1); }, /j-b: job missing/],
    ['lost check', x => { delete at('j-s1', x).logRequire; }, /j-s1: logRequire changed or lost/],
    ['lost step', x => { st('j-s2', x).pop(); }, /j-s2: step \d+ \(reflect_call\) missing/],
    ['lost prefix step', x => { st('j-b', x).splice(3, 1); }, /j-b: step 3 \(reflect_call\) missing/],
    ['ini changed', x => { at('j-k', x).ini = {}; }, /j-k: ini A.x changed/],
    ['shorter wait', x => { delete st('j-b', x)[7].waitS; }, /j-b: step \d+ \(picker_play\) missing/],
    ['snapshot held over a load', x => { at('j-s1', x).rewindAt = undefined; }, /j-s1 leaves the world with the snapshot held for j-s2/],
    ['leaver before an in-world job', x => { x.jobs.splice(0, 0, ...x.jobs.splice(3, 1)); }, /after the shared final/],
    ['over the cap', x => { x.jobs.splice(1, 0, ...Array.from({ length: 5 }, () => ({ ...at('j-a', x) }))); }, /cap 8/],
  ];
  let killed = 0;
  for (const [n, m, re] of muts) { const x = structuredClone(f); m(x); const b = verify(orig, x, R, base).join('\n'); assert.match(b, re, `mutant ${n} survived: ${b}`); killed++; }
  if (mutants) console.log(`fold-queue mutants: ${killed} of ${muts.length} killed`);
  console.log('fold-queue self-check ok');
}

if (import.meta.main) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { out: { type: 'string' }, 'repros-out': { type: 'string' }, repros: { type: 'string' }, cap: { type: 'string', default: '8' }, only: { type: 'string' }, 'self-check': { type: 'boolean' }, mutants: { type: 'boolean' }, apply: { type: 'boolean' } } });
  if (values['self-check']) selfCheck(values.mutants);
  else {
    if (!positionals.length || (!values.apply && !!values.out !== !!values['repros-out']) || (values.apply && values['repros-out'])) { console.error('usage: fold-queue.ts <queue.json> [...] [--out <queue.json> --repros-out <repros.json>] [--cap 8] [--only id,id] | <queue.json> [...] --apply [--out <stem>] | --self-check'); process.exit(2); }
    const list = JSON.parse(readFileSync(values.repros ? resolve(values.repros) : H('repros.json'), 'utf8')) as Repro[], R = new Map(list.map(r => [r.id, r]));
    const qs = positionals.map(p => JSON.parse(readFileSync(resolve(p), 'utf8')));
    const only = values.only?.split(','), regexCases: Record<string, { match: string[]; noMatch: string[] }> = {};
    const jobs = qs.flatMap(q => q.jobs.map((j: any) => ({ ...j, ...(q.agentPackage && !j.agentPackage ? { agentPackage: q.agentPackage } : {}) }))).filter(j => !only || only.includes(j.id));
    if (only && jobs.length < only.length) { console.error(`--only: not every id was found (${jobs.map(j => j.id).join(', ')})`); process.exit(2); }
    for (const q of qs) for (const [k, v] of Object.entries(q.regexCases ?? {}) as any) { const r = regexCases[k] ??= { match: [], noMatch: [] }; for (const m of ['match', 'noMatch'] as const) r[m] = [...new Set([...r[m], ...(v[m] ?? [])])]; }
    const inis = new Map<string, Map<string, string>>();
    const base = (j: any) => { const p = j.iniBase; if (!p) return new Map<string, string>(); if (!inis.has(p)) inis.set(p, iniValues(readFileSync(resolve(ROOT, p), 'utf8'))); return inis.get(p)!; };
    const cap = Number(values.cap), f = fold(jobs, R, base, cap), bad = verify(jobs, f, R, base, cap);
    if (bad.length) { for (const b of bad) console.error(`FAIL ${b}`); process.exit(1); }
    for (const g of f.groups) if (g.length > 1) { const j = f.jobs.find(x => x.id === g[0]); console.log(`${j.foldGroup} ${worldOf(j, R.get(j.soloRepro))}: ${f.jobs.filter(x => g.includes(x.id)).map(x => x.id + (x.rewindAt ? ' (final)' : '')).join(', ')}`); }
    console.log(`${f.groups.filter(g => g.length === 1).length} job(s) in their own session; every job and check present`);
    console.log(show('before (one load per job)', before(jobs)));
    console.log(show('after', cost(f)));
    if (values.apply) {
      const stem = resolve(values.out ?? positionals[0]).replace(/\.json$/, '').replace(/-fold$/, '') + '-fold', out = freshPath(stem);
      const added = appendRepros(values.repros ? resolve(values.repros) : H('repros.json'), f.repros);
      writeNew(out, JSON.stringify({ note: `fold-queue.ts --apply from ${positionals.length} queue file(s)`, rewind: 'auto', rewindGroupBySave: false, independentJobs: true, stopQueueOnFail: false, regexCases, jobs: f.jobs }, null, 1) + '\n');
      console.log(`appended ${added.length} repro(s) to repros.json`);
      process.exit(finish(out));
    }
    if (values.out) {
      const kept = list.filter(r => !f.repros.some(x => x.id === r.id));
      writeFileSync(resolve(values.out), JSON.stringify({ note: `fold-queue.ts from ${positionals.length} queue file(s)`, rewind: 'auto', rewindGroupBySave: false, independentJobs: true, stopQueueOnFail: false, regexCases, jobs: f.jobs }, null, 1) + '\n');
      writeFileSync(resolve(values['repros-out']!), JSON.stringify([...kept, ...f.repros], null, 2) + '\n');
      console.log(`wrote ${values.out} and ${values['repros-out']}; dry-run: queue.ts ${values.out} --dry-run`);
    }
  }
}
