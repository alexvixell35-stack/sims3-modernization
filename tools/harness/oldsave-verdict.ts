// Verdict for queues/oldsave-third-1224.json: does a save made with a released build, Sims asleep in our hooks, load on a new one?
//   node tools/harness/oldsave-verdict.ts                                     reads the queue's rows and job logs in probe-out/queue
//   node tools/harness/oldsave-verdict.ts --gone <old.package> <new.package>  released hook bodies the new build no longer has
//   node tools/harness/oldsave-verdict.ts --self-check
// The gone list is built from the packages the queue jobs pin, so a repinned new build needs nothing regenerated.
// HOLLOW: the load dropped no released hook frame, or no household Sim lost its stack. HOLLOW is never PASS.
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';
import { methodSums } from '../il-checksum.ts';
import { jsonlRowsChecked, classify, queueFile } from './run-verdict.ts';
import { parseLog } from './sim-gone-diff.ts';

const ROOT = resolve(import.meta.dirname, '..', '..'), QUEUE = /^oldsave-[\w-]+$/.test(process.argv[2] ?? '') ? process.argv[2] : 'oldsave-third-rerun2-1224'; // a rerun queue: pass its name
type M = { type: string; method: string; sum: number };
type SimRow = { name: string; interaction: string | null; active_household: boolean; routing?: boolean };

// checksum (8 hex, as the agent writes it) -> released hook methods with a body no method of the new build has
// mutant: ["non-hook methods listed", "/Hook/.test(m.type) && ", ""]
// mutant: ["kept bodies listed as gone", "!have.has(m.sum)", "true"]
export function gone(old: M[], neu: M[]): Map<string, string> {
  const have = new Set(neu.map(m => m.sum)), out = new Map<string, string>();
  for (const m of old) if (/Hook/.test(m.type) && !have.has(m.sum)) {
    const k = m.sum.toString(16).toUpperCase().padStart(8, '0'), n = `${m.type}.${m.method}`;
    out.set(k, out.has(k) ? `${out.get(k)}|${n}` : n);
  }
  return out;
}

function packageSums(pkg: string): M[] {
  const dir = mkdtempSync(join(tmpdir(), 'oldsave-'));
  try {
    execFileSync(process.execPath, [join(ROOT, 'tools', 'extract-assemblies.ts'), dir, pkg], { stdio: 'pipe', windowsHide: true });
    return methodSums(join(dir, 'Ts3Fixes.dll'), 'Ts3Fixes');
  } finally { rmSync(dir, { recursive: true, force: true }); }
}

// every answer of a repro step, in log order
export function answers(log: string, cmd: string): any[] {
  return log.split(/\r?\n/).map(l => new RegExp(`\\bstep ${cmd} \\{[^}]*\\}: (.*)$`).exec(l)?.[1]).filter((x): x is string => x !== undefined).map(x => JSON.parse(x));
}
const household = (s: SimRow[]) => s.filter(x => x.active_household).map(x => x.name).sort().join(', ');
function counts(log: string, at: 'first' | 'last') {
  const pick = (cmd: string) => { const a = answers(log, cmd); if (!a.length) throw new Error(`no ${cmd} answer`); return at === 'first' ? a[0] : a[a.length - 1]; };
  return { household: household(pick('sims_activity')), sims: pick('list_sims').length as number };
}

// mutant: ["no dropped frame is not hollow", "if (!hit.length && !kept)", "if (false)"]
// mutant: ["changed household or Sim count passes", "fail ||= !same;", "fail ||= false;"]
// mutant: ["nothing refused passes", "v: fail ? 'FAIL' : 'HOLLOW'", "v: fail ? 'FAIL' : 'PASS'"]
// mutant: ["one moved Sim is enough", "moved.length < refused.length", "moved.length < 1"]
// mutant: ["going idle counts as new", "!/-> null$/.test(e.what)", "true"]
// mutant: ["idle at the end counts as new", "end !== null && ", ""]
// mutant: ["events before the refusal count", "ev.slice(at + 1)", "ev"]
// mutant: ["every Sim is household", "filter(x => x.active_household)", "filter(x => x)"]
export function judge(make: string, load: string, reload: string, lost: Map<string, string>): { v: 'PASS' | 'FAIL' | 'HOLLOW'; lines: string[] } {
  const lines: string[] = [];
  const res = parseLog(load), dropped: string[] = res?.sim_gone_load_methods?.droppedChecksums ?? [];
  const hit = dropped.filter(c => lost.has(c));
  // the other good end (the released body is kept): nothing released dropped, the load pointed saved frames at hooks
  // (savedstack "remapped N"), and the save was made while a household Sim was walking to its interaction
  const walker = (answers(make, 'sims_activity').at(-1) as SimRow[] | undefined)?.find(x => x.active_household && x.routing && x.interaction)?.name;
  const kept = !hit.length && walker && res?.sim_gone_load_methods && /remapped [1-9]\d*, left dropped/.test(load);
  if (!hit.length && !kept) return { v: 'HOLLOW', lines: [res?.sim_gone_load_methods ? `no released hook frame dropped (${dropped.length} dropped, ${lost.size} gone)` : `no method table from the load: ${res?.sim_gone_load_capture_miss ?? 'no sim_gone_load result'}`] };
  if (hit.length) lines.push(`dropped released hook frames: ${hit.map(c => `${c} ${lost.get(c)}`).join(', ')}`);
  let fail = false;
  const want = counts(make, 'first');
  for (const [name, got, exp] of [['load', counts(load, 'first'), want], ['reload', counts(reload, 'first'), counts(load, 'last')]] as const) {
    const same = got.household === exp.household && got.sims === exp.sims;
    fail ||= !same;
    lines.push(`${name}: household [${got.household}], ${got.sims} Sims${same ? ' unchanged' : ` CHANGED, expected [${exp.household}], ${exp.sims}`}`);
  }
  // a Sim whose frame was dropped: a household Sim whose saved stack the load refused
  const ev: { sim: string | null; kind: string; what: string }[] = res.sim_gone_load_events ?? [];
  const refused = [...new Set(ev.filter(e => e.kind === 'stackfail' && e.sim).map(e => e.sim!))];
  if (kept) {
    const lost = refused.length > 0 || ev.some(e => e.sim === walker && e.kind === 'actionend' && /kill=Cancel/.test(e.what));
    return { v: fail || lost ? 'FAIL' : 'PASS', lines: [...lines, `saved frames kept: ${walker} was walking at the save, ${lost ? 'a household action was lost at the load' : 'no household action lost'}`] };
  }
  if (!refused.length) return { v: fail ? 'FAIL' : 'HOLLOW', lines: [...lines, 'no household Sim lost its stack'] };
  const acts = answers(load, 'sims_activity') as SimRow[][];
  const act = (a: SimRow[] | undefined, s: string) => a?.find(x => x.name === s)?.interaction ?? null;
  const moved = refused.filter(s => {
    const at = ev.findIndex(e => e.kind === 'stackfail' && e.sim === s);
    const end = act(acts.at(-1), s);
    return ev.slice(at + 1).some(e => e.sim === s && e.kind === 'interaction' && !/-> null$/.test(e.what)) || (end !== null && end !== act(acts[0], s));
  });
  lines.push(`household Sims refused: ${refused.join(', ')}; did something new: ${moved.join(', ') || 'NONE'}`);
  return { v: fail || moved.length < refused.length ? 'FAIL' : 'PASS', lines };
}

function selfCheck() {
  const m = (type: string, sum: number): M => ({ type, method: 'H', sum });
  const lost = gone([m('AHook', 1), m('BHook', 2), m('Plain', 3)], [m('Other', 2)]);
  assert.deepEqual([...lost.keys()], ['00000001']);
  const census = (n = 2, what: string | null = 'Walk', sims = 3) => `0 step sims_activity {}: ${JSON.stringify([{ name: 'Bo', interaction: what, active_household: true }, { name: 'Gale', interaction: null, active_household: n > 1 }])}\n0 step list_sims {"scope":"world"}: ${JSON.stringify(Array(sims).fill({}))}\n`;
  const result = (dropped: string[], events: object[]) => `1 step sim_gone_load {}: ${JSON.stringify({ sim_gone_load_methods: { droppedChecksums: dropped }, sim_gone_load_events: events })}\n`;
  const fail = { sim: 'Bo', kind: 'stackfail', what: '' }, next = { sim: 'Bo', kind: 'interaction', what: 'null -> Read' };
  const run = (load: string, make = census(), reload = census()) => judge(make, load, reload, lost).v;
  assert.equal(run(census() + result(['00000001'], [fail, next])), 'PASS');
  assert.equal(run(census() + result(['00000009'], [fail, next])), 'HOLLOW'); // nothing of ours dropped
  assert.equal(run(census() + 'no result\n'), 'HOLLOW');
  assert.equal(run(census() + result(['00000001'], [next])), 'HOLLOW'); // no household Sim refused
  assert.equal(run(census() + result(['00000001'], [fail])), 'FAIL'); // refused, then idle
  const gale = { ...fail, sim: 'Gale' };
  assert.equal(run(census() + result(['00000001'], [fail, gale, next])), 'FAIL'); // two refused, Gale stays idle
  assert.equal(run(census() + result(['00000001'], [fail, gale, next, { ...next, sim: 'Gale' }])), 'PASS');
  assert.equal(run(census() + result(['00000001'], [fail]) + census(2, 'Read')), 'PASS'); // other interaction at the end
  assert.equal(run(census(2, 'Walk', 2) + result(['00000001'], [fail, next]) + census()), 'FAIL'); // a Sim lost
  assert.equal(run(census() + result(['00000001'], [fail, next]), census(), census(1)), 'FAIL'); // household changed at reload
  assert.equal(run(census() + result(['00000001'], [fail, { ...next, what: 'Read -> null' }])), 'FAIL'); // only went idle
  assert.equal(run(census() + result(['00000001'], [fail]) + census(2, null)), 'FAIL'); // idle at the end
  assert.equal(run(census() + result(['00000001'], [next, fail])), 'FAIL'); // only acted before the refusal
  const walk = census().replace('"interaction":"Walk"', '"interaction":"Sit","routing":true'), remap = 'savedstack: remapped 2, left dropped 0\n';
  assert.equal(run(census() + result([], []) + remap, walk), 'PASS'); // released body kept
  assert.equal(run(census() + result([], []), walk), 'HOLLOW'); // nothing remapped
  assert.equal(run(census() + result([], []) + remap), 'HOLLOW'); // nobody walking at the save
  assert.equal(run(census() + result([], [fail]) + remap, walk), 'FAIL');
  assert.equal(run(census() + result([], [{ sim: 'Bo', kind: 'actionend', what: 'x kill=Cancel' }]) + remap, walk), 'FAIL');
  assert.equal(run(census() + result([], []) + remap, walk, census(2, 'Walk', 4)), 'FAIL'); // Sim count changed
  console.log('oldsave-verdict self-check OK');
}

function main() {
  const dir = join(ROOT, 'probe-out', 'queue'), file = queueFile(QUEUE, undefined, dir);
  if (!file) { console.log(`no ${QUEUE} results in ${dir}`); process.exit(1); }
  const date = /(\d{4}-\d\d-\d\d)\.jsonl$/.exec(file)![1], rows = jsonlRowsChecked(file).rows;
  const q = JSON.parse(readFileSync(join(ROOT, 'tools', 'harness', 'queues', `${QUEUE}.json`), 'utf8'));
  const log = (id: string) => readFileSync(join(dir, `${QUEUE}-${date}-${id}.log`), 'utf8');
  let ok = true;
  // v0.3.5 is always judged (no row = FAIL); another release only when the queue has its jobs
  for (const r of new Set<string>(['035', ...q.jobs.map((j: any) => j.id.split('-').at(-1))])) {
    const ids = ['make', 'load', 'reload'].map(k => `oldsave-${k}-${r}`);
    // load finished and no script error are the queue's row checks (cycle.ts, scriptErrorsMax 0, logForbid)
    const bad = ids.filter(id => { const row = rows.filter((x: any) => x.job === id).at(-1); return !row || classify(row).v !== 'PASS'; });
    let out: { v: string; lines: string[] };
    try {
      const pkg = (id: string) => resolve(ROOT, q.jobs.find((j: any) => j.id === id).fixesPackage);
      out = judge(log(ids[0]), log(ids[1]), log(ids[2]), gone(packageSums(pkg(ids[0])), packageSums(pkg(ids[1]))));
    } catch (e) { out = { v: 'HOLLOW', lines: [(e as Error).message] }; }
    if (bad.length) out = { v: 'FAIL', lines: [`queue row not PASS: ${bad.join(', ')}`, ...out.lines] };
    console.log(`v0.3.${r.slice(2)}: ${out.v}`);
    for (const l of out.lines) console.log(`  ${l}`);
    ok &&= out.v === 'PASS';
  }
  if (!ok) process.exit(1);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a[0] === '--self-check') selfCheck();
  else if (a[0] === '--gone') for (const [k, n] of gone(packageSums(resolve(a[1])), packageSums(resolve(a[2])))) console.log(k, n);
  else main();
}
