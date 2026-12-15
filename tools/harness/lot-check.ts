// Test-only, read-only repro steps run by the harness, not the game (repro.ts, docs/handoff/save-empty-lot-tests-1212.md): what one lot holds.
//   lot_census {lot, label | same, maxS?}                the live lot (agent lot_objects): total and count per name; polled up to maxS (default 0)
//   save_lot   {name, world, lot, label | same | lost}   the lot's object record in <user>\Saves\<name>.sims3\<world>_*.nhd, no reload needed
//                                                        lot "all": one count per lot id; a label answers "... lots=N empty=M" (M = lots without objects)
//                                                        lot "pairs": per lot the script objects Mailbox* and TrashcanOutside, key "<lot> <class>"; any object
//                                                        with a script name but index -1 lost its script: an error, with or without label / same; more than one of a class on a lot is an error ("more than one"), with or without label / same
// label keeps the counts. same: no name may be fewer than under that label (more is only reported: the game went on). lost (a control): answers
// "lost=yes" when under half of the labelled objects are left, else "lost=no"; the repro judges it with mustMatch.
//   node tools/harness/lot-check.ts --self-test
// mutant: ["a missing object passes", "const miss = fewer(was, now),", "const miss: string[] = [],"]
// mutant: ["an empty lot not counted", "filter(n => !n).length", "filter(n => n < 0).length"]
// mutant: ["a second mailbox on a lot passes", "dup = pairs ? Object.entries(now.names).filter(([, v]) => v > 1) : [];", "dup: [string, number][] = [];"]
// mutant: ["a mailbox without its script passes", "const lost = pairs ? Object.keys(now.names).filter(k => k.endsWith(NO_SCRIPT)) : [];", "const lost: string[] = [];"]
// mutant: ["index -1 counts as a script", "(s.v < 0 ? NO_SCRIPT : '')", "''"]
// mutant: ["an empty reference accepted", "if (a.label && !now.total)", "if (false)"]
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { readIndex, refpack } from '../extract-assemblies.ts';
import { openObjs, T_OBJS, TAG } from '../save-objs.ts';
import { readLot } from '../save-lot-records.ts';

const PAIR_CLASS = /^Sims3\.Gameplay\.Core\.Mailbox\w*$|^Sims3\.Gameplay\.Objects\.Miscellaneous\.TrashcanOutside$/;
const SAVE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]*$/, WORLD = /^[A-Za-z0-9][A-Za-z0-9 ]*$/, LOT = /^0x[0-9A-F]{16}$/, T_LOT = 0x4d1a5589;  // = save-hash.ts (importing it would run its --self-test too)
export type Counts = { total: number; names: Record<string, number> };
export type LotStore = Map<string, Counts>;
type Answer = { ok: boolean; result?: string; error?: string };
type Args = { name?: string; world?: string; lot?: string; label?: string; same?: string; lost?: string; maxS?: number };

const count = (names: string[], total = names.length): Counts => { const n: Record<string, number> = {}; for (const x of names) n[x] = (n[x] ?? 0) + 1; return { total, names: n }; };
const fewer = (was: Counts, now: Counts): string[] => [
  ...Object.entries(was.names).filter(([k, v]) => (now.names[k] ?? 0) < v).map(([k, v]) => `${k} ${v}->${now.names[k] ?? 0}`),
  ...(now.total < was.total ? [`total ${was.total}->${now.total}`] : [])];

const NO_SCRIPT = ' without its script';
// lot "pairs": the key of one object; null = no mailbox or trash can, and its script is there (or it never had one: no name)
export const pairKey = (lot: bigint, s: { name: string; v: number } | null): string | null => s && s.name && (s.v < 0 || PAIR_CLASS.test(s.name)) ? `0x${lot.toString(16).toUpperCase().padStart(16, '0')} ${s.name}` + (s.v < 0 ? NO_SCRIPT : '') : null;

export function judge(cmd: string, a: Args, now: Counts, store: LotStore): Answer {
  if (a.label && !now.total) return { ok: false, error: `${cmd}: the reference lot is empty, nothing to compare with` };
  const pairs = a.lot === 'pairs';
  const lost = pairs ? Object.keys(now.names).filter(k => k.endsWith(NO_SCRIPT)) : [];
  if (lost.length) return { ok: false, error: `${cmd} pairs: ${lost.length} without script: ${lost.slice(0, 12).join(', ')}` };
  const dup = pairs ? Object.entries(now.names).filter(([, v]) => v > 1) : [];
  if (dup.length) return { ok: false, error: `${cmd} pairs: more than one on a lot: ${dup.slice(0, 12).map(([k, v]) => `${k} x${v}`).join(', ')}` };
  const all = pairs ? ` lots=${new Set(Object.keys(now.names).map(k => k.split(' ')[0])).size} mailboxes=${Object.entries(now.names).filter(([k]) => /Mailbox/.test(k)).length} trashcans=${Object.entries(now.names).filter(([k]) => /Trashcan/.test(k)).length}` : a.lot === 'all' ? ` lots=${Object.keys(now.names).length} empty=${Object.values(now.names).filter(n => !n).length}` : '';
  if (a.label) { store.set(`${cmd}/${a.label}`, now); return { ok: true, result: `${cmd} ${a.label} objects=${now.total}${all}` }; }
  const ref = a.same ?? a.lost, was = ref === undefined ? undefined : store.get(`${cmd}/${ref}`);
  if (!was) return { ok: false, error: `${cmd}: no counts under label ${ref}` };
  const miss = fewer(was, now), more = fewer(now, was).length;
  if (a.lost !== undefined) return { ok: true, result: `${cmd} lost=${now.total * 2 < was.total ? 'yes' : 'no'} objects=${now.total} of ${was.total}${all && miss.length ? ` fewer ${miss.length}: ${miss.slice(0, 12).join(', ')}` : ''}` };
  const line = `${cmd} same=${miss.length ? 'NO' : 'yes'} objects=${now.total} of ${was.total} more=${more}`;
  return miss.length ? { ok: false, error: `${line}: fewer ${miss.slice(0, 12).join(', ')}` } : { ok: true, result: line };
}

export function saveLotCounts(user: string, name: string, world: string, lot: string): Counts {
  const dir = join(user, 'Saves', `${name}.sims3`);
  const f = readdirSync(dir).filter(x => x.startsWith(`${world}_`) && x.endsWith('.nhd'));
  if (f.length !== 1) throw new Error(`${f.length} ${world} .nhd files in ${name}.sims3 (want 1)`);
  const pkg = readFileSync(join(dir, f[0])), ix = readIndex(pkg);
  const get = (e: (typeof ix)[number]) => { const raw = pkg.subarray(e.offset, e.offset + e.fileSize); return Buffer.from(e.compressed ? refpack(raw) : raw); };
  const recs = ix.filter(x => x.type === T_LOT && (lot === 'all' || lot === 'pairs' || x.inst === BigInt(lot)));
  if (!recs.length) throw new Error(`no object record of lot ${lot} in ${f[0]}`);
  const O = openObjs(get(ix.find(x => x.type === T_OBJS)!));
  const objs = (e: (typeof ix)[number]) => readLot(get(e), i => i < O.n && O.o[O.off(i)] === TAG.Object ? O.classes[O.o.readInt32LE(O.off(i) + 1)].name : '').objs;
  if (lot === 'pairs') {
    const n: Record<string, number> = {};
    for (const e of recs) for (const o of objs(e)) { const k = pairKey(e.inst, o.script); if (k) n[k] = (n[k] ?? 0) + 1; }
    return { total: Object.values(n).reduce((x, y) => x + y, 0), names: n };
  }
  if (lot !== 'all') return count(objs(recs[0]).map(o => o.script?.name ?? '(no script)'));
  const names: Record<string, number> = {};
  for (const e of recs) names[`0x${e.inst.toString(16).toUpperCase().padStart(16, '0')}`] = objs(e).length;
  return { total: Object.values(names).reduce((x, y) => x + y, 0), names };
}

export function saveLotStep(user: string, a: Args = {}, store: LotStore): Answer {
  if (!SAVE_NAME.test(a.name ?? '') || !WORLD.test(a.world ?? '') || !(a.lot === 'all' || a.lot === 'pairs' || LOT.test(a.lot ?? ''))) return { ok: false, error: `save_lot: bad name, world or lot ${JSON.stringify(a)}` };
  try { return judge('save_lot', a, saveLotCounts(user, a.name!, a.world!, a.lot!), store); } catch (e) { return { ok: false, error: `save_lot: ${(e as Error).message}` }; }
}

// lot_objects lists walls only as a number; every other object has a name
export function liveCounts(r: any): Counts {
  const c = count((r.samples ?? []).map((s: any) => String(s.name)), r.objects);
  if (r.wall_objects) c.names['(wall objects)'] = r.wall_objects;
  return c;
}
export async function lotCensusStep(a: Args = {}, store: LotStore, d: { ag: (c: string, a?: object) => Promise<any>; sleep: (ms: number) => Promise<unknown>; now: () => number }): Promise<Answer> {
  if (!LOT.test(a.lot ?? '')) return { ok: false, error: `lot_census: bad lot ${a.lot}` };
  for (const t0 = d.now(); ;) {
    const x = await d.ag('lot_objects', { lot: `lot:${BigInt(a.lot!)}`, samples: 5000 });
    const r: Answer = x?.ok ? judge('lot_census', a, liveCounts(x.result), store) : { ok: false, error: `lot_census: ${x?.error}` };
    if (r.ok || d.now() - t0 >= (a.maxS ?? 0) * 1000) return r;
    await d.sleep(3000); // selftest-pure-ok: clock and sleep come from the caller, the self-test passes fakes
  }
}

if (process.argv[1]?.endsWith('lot-check.ts') && process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const st: LotStore = new Map(), c = (o: Record<string, number>): Counts => ({ total: Object.values(o).reduce((x, y) => x + y, 0), names: o });
  const full = c({ Bed: 2, Sofa: 1, Lamp: 5 });
  assert.match(judge('save_lot', { label: 'ref' }, c({}), st).error!, /reference lot is empty/);
  assert.equal(judge('save_lot', { label: 'ref' }, full, st).result, 'save_lot ref objects=8');
  assert.equal(judge('save_lot', { same: 'ref' }, full, st).result, 'save_lot same=yes objects=8 of 8 more=0');
  assert.equal(judge('save_lot', { same: 'ref' }, c({ Bed: 2, Sofa: 1, Lamp: 5, Leaf: 1 }), st).result, 'save_lot same=yes objects=9 of 8 more=2');
  assert.equal(judge('save_lot', { same: 'ref' }, c({ Bed: 1, Sofa: 1, Lamp: 6 }), st).error, 'save_lot same=NO objects=8 of 8 more=1: fewer Bed 2->1', 'a swap keeps the total, the name shows it');
  assert.match(judge('save_lot', { same: 'ref' }, c({}), st).error!, /same=NO objects=0 of 8/);
  assert.equal(judge('save_lot', { lost: 'ref' }, c({}), st).result, 'save_lot lost=yes objects=0 of 8');
  assert.equal(judge('save_lot', { lost: 'ref' }, c({ Lamp: 4 }), st).result, 'save_lot lost=no objects=4 of 8');
  // lot "all": the names are lot ids; a lot without objects shows in the label line, a shorter one in the lost line
  const lots = c({ '0x01': 5, '0x02': 3, '0x03': 0 });
  assert.equal(judge('save_lot', { lot: 'all', label: 'w' }, lots, st).result, 'save_lot w objects=8 lots=3 empty=1');
  assert.equal(judge('save_lot', { lot: 'all', lost: 'w' }, c({ '0x01': 5, '0x02': 0, '0x03': 0 }), st).result, 'save_lot lost=no objects=5 of 8 fewer 2: 0x02 3->0, total 8->5');
  assert.equal(judge('save_lot', { lot: 'all', lost: 'w' }, lots, st).result, 'save_lot lost=no objects=8 of 8');
  // lot "pairs": keys "<lot> <class>"; two of a class on one lot fail, with or without a label; a lost mailbox shows under same
  const M = 'Sims3.Gameplay.Core.Mailbox', T = 'Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside';
  const pr = c({ [`0x01 ${M}`]: 1, [`0x01 ${T}`]: 1, [`0x02 ${M}`]: 1, [`0x02 ${T}`]: 1 });
  assert.equal(judge('save_lot', { lot: 'pairs', label: 'p' }, pr, st).result, 'save_lot p objects=4 lots=2 mailboxes=2 trashcans=2');
  assert.equal(judge('save_lot', { lot: 'pairs', same: 'p' }, pr, st).result, 'save_lot same=yes objects=4 of 4 more=0');
  assert.match(judge('save_lot', { lot: 'pairs', same: 'p' }, c({ [`0x01 ${M}`]: 1, [`0x01 ${T}`]: 1, [`0x02 ${M}`]: 1 }), st).error!, /same=NO .*fewer .*0x02 .*TrashcanOutside 1->0/);
  assert.equal(judge('save_lot', { lot: 'pairs', same: 'p' }, c({ [`0x01 ${M}`]: 2, [`0x01 ${T}`]: 1, [`0x02 ${M}`]: 1, [`0x02 ${T}`]: 1 }), st).error, `save_lot pairs: more than one on a lot: 0x01 ${M} x2`);
  assert.match(judge('save_lot', { lot: 'pairs', label: 'q' }, c({ [`0x01 ${T}`]: 3 }), st).error!, /more than one on a lot: 0x01 .* x3/);
  // script index -1 (the object came back without its saved script): fails as a label and against one; -1 without a name is no mailbox
  assert.equal(pairKey(1n, { name: M, v: 7 }), `0x0000000000000001 ${M}`);
  assert.equal(pairKey(1n, { name: '', v: -1 }), null);
  assert.equal(pairKey(1n, { name: 'Bed', v: 3 }), null);
  assert.equal(pairKey(1n, { name: 'Bed', v: -1 }), '0x0000000000000001 Bed without its script', 'any class');
  const bad1 = c({ [`0x01 ${M}`]: 1, [pairKey(2n, { name: M, v: -1 })!]: 1 });
  for (const a of [{ lot: 'pairs', label: 'z' }, { lot: 'pairs', same: 'p' }]) assert.equal(judge('save_lot', a, bad1, st).error, `save_lot pairs: 1 without script: 0x0000000000000002 ${M} without its script`);
  assert.equal(judge('save_lot', { lot: 'all', label: 'r' }, c({ '0x01': 2 }), st).ok, true, 'only "pairs" has the limit');
  assert.equal(judge('save_lot', { same: 'nolabel' }, full, st).ok, false);
  assert.equal(judge('lot_census', { same: 'ref' }, full, st).ok, false, 'labels of the two steps do not mix');
  for (const bad of [{ name: '../x', world: 'W', lot: '0x6C11001CBF267060' }, { name: 'x', world: '..', lot: '0x6C11001CBF267060' }, { name: 'x', world: 'W', lot: '6C' }]) assert.match(saveLotStep('none', bad, st).error!, /bad name, world or lot/);
  assert.equal(saveLotStep('none', { name: 'x', world: 'W', lot: '0x6C11001CBF267060', label: 'a' }, st).ok, false, 'no save');
  // lot_census: polled until the page-in filled the lot; a silent agent is an error, not an empty lot
  let t = 0; const asked: any[] = [], ans = [{ objects: 2, wall_objects: 0, samples: [{ name: 'Bed' }, { name: 'Bed' }] }, { objects: 1, wall_objects: 0, samples: [{ name: 'Bed' }] }, { objects: 2, wall_objects: 0, samples: [{ name: 'Bed' }, { name: 'Bed' }] }];
  const d = { ag: async (_: string, a?: object) => { asked.push(a); const r = ans.shift(); return r ? { ok: true, result: r } : { ok: false, error: 'silent' }; }, sleep: async (ms: number) => { t += ms; }, now: () => t };
  const lot = '0x6C11001CBF267060';
  assert.equal((await lotCensusStep({ lot, label: 'a' }, st, d)).result, 'lot_census a objects=2');
  assert.equal((await lotCensusStep({ lot, same: 'a', maxS: 60 }, st, d)).result, 'lot_census same=yes objects=2 of 2 more=0');
  assert.equal(asked[0].lot, 'lot:7787005354166349920');
  assert.equal((await lotCensusStep({ lot, same: 'a', maxS: 6 }, st, d)).error, 'lot_census: silent');
  assert.deepEqual(liveCounts({ objects: 3, wall_objects: 2, samples: [{ name: 'Bed' }] }), { total: 3, names: { Bed: 1, '(wall objects)': 2 } });
  console.log('lot-check self-test ok');
}
