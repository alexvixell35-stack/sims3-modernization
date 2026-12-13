// docs/410 §1: one rewind snapshot per world. A rewind snapshot lives in the running game (rewind-spike serve keeps one Snap in
// memory; a new TS3W.exe has other threads, handles and heap), so a snapshot cannot be kept on disk between game starts. What makes
// "one snapshot per world" is the queue: every job of a world sits in one rewind group (docs/270 §42 menu-prefix key, §51 S1/S2b),
// the group's first job loads the world cold and snapshots it, every later job of that world rewinds (~8 s) instead of a cold load
// (~5-8 min measured, docs/410 §0). A world with no snapshot yet (its first job, or a refused / failed rewind) loads cold.
//   node tools/harness/snapshot-worlds.ts <queue.json> [<queue.json> ...]   per-world plan: jobs, cold loads now and grouped, saving
//   node tools/harness/snapshot-worlds.ts <queue.json> --out <file>          also write the queue with "rewind": "auto",
//                                                                             "rewindGroupBySave": true and "independentJobs": true (not when a
//                                                                             job loads another job's save)
//   ... --repros <repros.json>                                                other branch's repro list (default: this tree's)
//   node tools/harness/snapshot-worlds.ts --self-check
// Several queue files are planned as one list (--out takes one). The plan is static; queue.ts --dry-run prints the real grouping
// (rewindGroupBySave line), including the asi / ini / content parts of the key this helper does not compare.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { playCuts, prefixKey } from './queue-rewind.ts';

const H = (...p: string[]) => join(import.meta.dirname, ...p);
// docs/410 §0 (1208v + 1208x clouded jobs, medians): launch 29 s + menu 47 s + first load 208 s + Play 23 s; the born game adds
// main_menu + second load 150 s + Play 23 s; a rewind plus its settle ~8 s (docs/270 §26)
export const COLD_S = { game1: 29 + 47 + 208 + 23, born: 150 + 23 }, REWIND_S = 8;

export type PlanJob = { id: string; world: string; key: string; cutBorn: boolean };
const worldOf = (j: any, steps: any[] | null) => j.save && j.save !== 'menu' ? String(j.save) : String(steps?.find(s => s?.cmd === 'load_world')?.args?.file ?? '?');
// the job's rewind group key, as far as the repro decides it (queue.ts rwKey adds asi, ini, content and configs)
const jobKey = (j: any, steps: any[] | null) => JSON.stringify([j.asi, j.ini ?? {}, j.save, j.clearUserDirs ?? [], j.content ?? '', steps ? prefixKey(steps) : `run:${Object.keys(j.run ?? {})[0]}`]);

export function planJobs(jobs: any[], repros: Map<string, any>): PlanJob[] {
  return jobs.map(j => {
    const steps = j.run?.repro ? repros.get(j.run.repro)?.steps ?? null : null;
    const groupable = j.rewind !== false && (j.run?.repro ? !!steps && !!prefixKey(steps) : !!j.run?.profile && j.save !== 'menu');
    return { id: j.id, world: worldOf(j, steps), key: groupable ? jobKey(j, steps) : `solo:${j.id}`, cutBorn: !!steps && playCuts(steps).length > 1 };
  });
}
// cold loads in this order: a job starts cold unless the job before it has the same (groupable) key
export const coldOnes = (p: PlanJob[]) => p.filter((x, i) => x.key.startsWith('solo:') || p[i - 1]?.key !== x.key);
export const coldLoads = (p: PlanJob[]) => coldOnes(p).length;
// grouped order: each key's jobs moved up behind its first job (what rewindGroupBySave does, without its barriers)
export function grouped(p: PlanJob[]): PlanJob[] {
  const by = new Map<string, PlanJob[]>();
  for (const x of p) by.set(x.key, [...(by.get(x.key) ?? []), x]);
  return [...by.values()].flat();
}
export function planLines(p: PlanJob[]): string[] {
  const g = grouped(p), worlds = [...new Set(p.map(x => x.world))];
  const out = worlds.map(w => {
    const a = p.filter(x => x.world === w), now = coldOnes(p).filter(x => x.world === w).length, after = coldOnes(g).filter(x => x.world === w).length;
    return `${w}: ${a.length} job(s), ${new Set(a.map(x => x.key)).size} snapshot key(s), cold loads ${now} -> ${after}`;
  });
  const now = coldLoads(p), after = coldLoads(g), saved = now - after;
  const perLoad = p.some(x => x.cutBorn) ? COLD_S.game1 + COLD_S.born : COLD_S.game1;
  out.push(`total: ${p.length} jobs, ${worlds.length} world(s), cold loads ${now} -> ${after} (${saved} rewinds, ~${Math.round(saved * (perLoad - REWIND_S) / 60)} min saved at ${perLoad} s per cold start)`);
  return out;
}
// jobs that load a save another job of the queue writes (and that they did not write themselves before): they need that job's result
// mutant: ["own save before the load counted as a need", " && !writes.has(name(s.args?.file))", ""]
// mutant: ["a job needs its own save", "k !== i && ", ""]
// mutant: ["job start save ignored", "j.save && j.save !== 'menu' ? [", "false ? ["]
// mutant: ["world of a job with a save read from its steps", "j.save && j.save !== 'menu' ? String", "false ? String"]
// mutant: ["save extension kept", ".replace(/\\.sims3$/i, '')", ""]
// mutant: ["save name case matters", ".toLowerCase()", ""]
export function saveDeps(jobs: any[], repros: Map<string, any>): string[] {
  const name = (s: any) => String(s ?? '').replace(/\.sims3$/i, '').toLowerCase();
  const io = jobs.map(j => {
    const writes = new Set<string>(), needs = new Set<string>(j.save && j.save !== 'menu' ? [name(j.save)] : []);
    for (const s of repros.get(j.run?.repro)?.steps ?? []) {
      if (s?.cmd === 'save_game') writes.add(name(s.args?.name));
      else if (s?.cmd === 'load_save' && !writes.has(name(s.args?.file))) needs.add(name(s.args?.file));
    }
    return { id: j.id, writes, needs };
  });
  return io.flatMap((x, i) => [...x.needs].flatMap(n => io.filter((y, k) => k !== i && y.writes.has(n)).map(y => `${x.id} loads ${n} of ${y.id}`)));
}
// a stated queue opt-out ("rewind": "off" + rewindReason) stays; independentJobs only when no job needs another job's save
// mutant: ["opt-out without a reason stays", "o.rewind === 'off' && o.rewindReason", "o.rewind === 'off'"]
// mutant: ["stated opt-out overwritten", "if (!(o.rewind === 'off' && o.rewindReason))", "if (true)"]
// mutant: ["grouping not set", "o.rewindGroupBySave = true;", ""]
// mutant: ["save dependency ignored", "if (saveDeps(o.jobs, repros).length)", "if (false)"]
// mutant: ["independentJobs beside a queue-level stop", "else if (o.stopQueueOnFail !== true)", "else if (true)"]
export function withFlags(q: any, repros = new Map<string, any>()): any {
  const o = Array.isArray(q) ? { jobs: q } : { ...q };
  if (!(o.rewind === 'off' && o.rewindReason)) o.rewind = 'auto';
  o.rewindGroupBySave = true;
  if (saveDeps(o.jobs, repros).length) delete o.independentJobs;
  else if (o.stopQueueOnFail !== true) o.independentJobs = true;
  return o;
}

// ini text -> { 'Section.Key': value } (first value of a key wins, as GetPrivateProfile reads it)
export function iniValues(text: string): Map<string, string> {
  const out = new Map<string, string>();
  let s = '';
  for (const l of text.split(/\r?\n/)) {
    const h = /^\s*\[([^\]]+)\]/.exec(l), kv = /^\s*([^;=\s][^=]*?)\s*=\s*(.*?)\s*(?:;.*)?$/.exec(l);
    if (h) s = h[1]; else if (kv && !out.has(`${s}.${kv[1]}`.toLowerCase())) out.set(`${s}.${kv[1]}`.toLowerCase(), kv[2]);
  }
  return out;
}
// common ini block: a job's ini without the entries the base ini already holds (they only split rewind groups), keys sorted
export const commonIni = (ini: Record<string, any> = {}, base: Map<string, string>): Record<string, any> =>
  Object.fromEntries(Object.entries(ini).filter(([k, v]) => base.get(k.toLowerCase()) !== String(v === true ? 1 : v === false ? 0 : v)).sort(([a], [b]) => a < b ? -1 : 1));
// leaver-last order of one group: in-world jobs, then at most one kind of job that leaves the world
export const leaverLast = <T>(jobs: T[], leaves: (j: T) => boolean): T[] => [...jobs.filter(j => !leaves(j)), ...jobs.filter(leaves)];

function selfCheck() {
  const base = iniValues('[A]\nx=1\ny = 0 ; note\n[B]\nx=2\n[A]\nx=9\n');
  assert.deepEqual(commonIni({ 'A.x': 1, 'B.x': 3, 'A.y': false, 'A.z': 0 }, base), { 'A.z': 0, 'B.x': 3 }, 'only an equal value goes; a key the base does not hold stays');
  assert.deepEqual(leaverLast([1, 2, 3, 4], x => x % 2 === 1), [2, 4, 1, 3]);
  const load = (w: string) => ({ cmd: 'load_world', args: { file: `${w}.world` } }), play = { cmd: 'picker_play' };
  const r = new Map<string, any>([
    ['a-sv', { steps: [load('SV'), play, { cmd: 'reflect_call', args: { x: 1 } }] }],
    ['b-sv', { steps: [load('SV'), play, { cmd: 'reflect_call', args: { x: 2 } }] }],
    ['a-bp', { steps: [load('BP'), play, { cmd: 'set_speed' }] }],
    ['sweep-sv', { steps: [load('SV'), play, { cmd: 'clouded_sweep' }] }],
    ['noplay', { steps: [load('SV'), { cmd: 'reflect_call' }] }]]);
  const job = (id: string, repro: string, x: object = {}) => ({ id, asi: 'a', save: 'menu', run: { repro }, ...x });
  const p = planJobs([job('1', 'a-sv'), job('2', 'a-bp'), job('3', 'b-sv'), job('4', 'sweep-sv', { sweepRewind: true }), job('5', 'noplay'), job('6', 'a-bp')], r);
  assert.deepEqual(p.map(x => x.world), ['SV.world', 'BP.world', 'SV.world', 'SV.world', 'SV.world', 'BP.world']);
  assert.equal(p[0].key, p[2].key, 'same world, same first load: one key');
  assert.notEqual(p[0].key, p[1].key, 'other world: other key');
  assert.ok(p[3].key === p[0].key && p[4].key.startsWith('solo:'), 'a sweep joins its world; a repro without Play stays cold');
  assert.equal(coldLoads(p), 5, 'interleaved: only the sweep follows its world');
  assert.deepEqual(grouped(p).map(x => x.id), ['1', '3', '4', '2', '6', '5']);
  assert.equal(coldLoads(grouped(p)), 3, 'grouped: SV once, BP once, one solo');
  assert.equal(planJobs([job('1', 'a-sv', { ini: { k: 1 } }), job('2', 'b-sv')], r).map(x => x.key).filter((k, i, a) => a.indexOf(k) === i).length, 2, 'mutation: another ini splits the key');
  assert.equal(planJobs([job('1', 'a-sv', { rewind: false })], r)[0].key, 'solo:1', 'job rewind false opts out');
  assert.match(planLines(p).at(-1)!, /^total: 6 jobs, 2 world\(s\), cold loads 5 -> 3 \(2 rewinds, ~10 min saved at 307 s per cold start\)$/);
  assert.match(planLines(p)[0], /^SV\.world: 4 job\(s\), 2 snapshot key\(s\), cold loads 3 -> 2$/);
  assert.deepEqual(withFlags({ jobs: [], stopQueueOnFail: true }), { jobs: [], stopQueueOnFail: true, rewind: 'auto', rewindGroupBySave: true }, 'no independentJobs beside a queue-level stop');
  assert.deepEqual(withFlags([]), { jobs: [], rewind: 'auto', rewindGroupBySave: true, independentJobs: true });
  assert.equal(withFlags({ jobs: [], rewind: 'off', rewindReason: 'repeats' }).rewind, 'off', 'a stated opt-out stays');
  assert.equal(withFlags({ jobs: [], rewind: 'off' }).rewind, 'auto');
  const save = (name: string) => ({ cmd: 'save_game', args: { name } }), ls = (n: string) => ({ cmd: 'load_save', args: { file: `${n}.sims3` } });
  const sr = new Map<string, any>([['w', { steps: [save('A'), ls('A')] }], ['l', { steps: [ls('a')] }], ['late', { steps: [ls('A'), save('A')] }]]);
  assert.deepEqual(saveDeps([job('1', 'w'), job('2', 'l')], sr), ['2 loads a of 1']);
  assert.deepEqual(saveDeps([job('1', 'w'), job('2', 'w')], sr), [], 'each job writes the save before it loads it');
  assert.deepEqual(saveDeps([job('1', 'w'), job('2', 'late')], sr), ['2 loads a of 1'], 'a save after the load does not count');
  assert.equal(worldOf({ save: 'A' }, [{ cmd: 'load_world', args: { file: 'B' } }]), 'A', 'the job start save names the world');
  assert.deepEqual(saveDeps([job('1', 'w'), job('2', 'x', { save: 'A' })], sr), ['2 loads a of 1'], 'the job start save counts');
  assert.deepEqual(saveDeps([job('2', 'late')], sr), [], 'a save no other job writes is a fixture');
  assert.equal('independentJobs' in withFlags({ independentJobs: true, jobs: [job('1', 'w'), job('2', 'l')] }, sr), false);
  assert.equal(withFlags({ jobs: [job('1', 'w'), job('2', 'w')] }, sr).independentJobs, true);
  console.log('snapshot-worlds self-check ok');
}

if (import.meta.main) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { out: { type: 'string' }, repros: { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (values['self-check']) selfCheck();
  else {
    if (!positionals.length || (values.out && positionals.length > 1)) { console.error('usage: snapshot-worlds.ts <queue.json> [...] [--out <file>] | --self-check (--out takes one queue)'); process.exit(2); }
    const repros = new Map<string, any>((JSON.parse(readFileSync(values.repros ? resolve(values.repros) : H('repros.json'), 'utf8')) as any[]).map(x => [x.id, x]));
    const qs = positionals.map(f => JSON.parse(readFileSync(resolve(f), 'utf8')));
    const jobs = qs.flatMap(q => Array.isArray(q) ? q : q.jobs);
    for (const l of planLines(planJobs(jobs, repros))) console.log(l);
    if (values.out) { writeFileSync(resolve(values.out), JSON.stringify(withFlags(qs[0], repros), null, 1) + '\n');
      for (const d of saveDeps(jobs, repros)) console.log(`no independentJobs: ${d}`);
      console.log(`wrote ${values.out}: rewind, rewindGroupBySave, independentJobs where allowed; dry-run it with queue.ts --dry-run`);
    }
  }
}
