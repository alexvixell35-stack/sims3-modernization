// Test-only, read-only repro steps run by the harness, not the game (repro.ts, docs/handoff/save-empty-lot-tests-1212.md): what one lot holds.
//   lot_census {lot, label | same, maxS?}                the live lot (agent lot_objects): total and count per name; polled up to maxS (default 0)
//   save_lot   {name, world, lot, label | same | lost}   the lot's object record in <user>\Saves\<name>.sims3\<world>_*.nhd, no reload needed
//                                                        lot "all": one count per lot id; a label answers "... lots=N empty=M" (M = lots without objects)
//                                                        lot "pairs": per lot the script objects Mailbox* and TrashcanOutside, key "<lot> <class>"; any object
//                                                        with a script name but index -1 lost its script: an error, with or without label / same; more than one of a class on a lot is an error ("more than one"), with or without label / same
//                                                        only / except (with lot "all" and same / lost): text, every 0x + 16 hex digits in it is a lot id; the compare
//                                                        keeps only the "only" lots and drops the "except" lots on both sides (repro keep: the pick answer's ids=)
//                                                        randWas / randNow (with lot "all" and same / lost): text with "0x<16 hex>:<n>" pairs (recskip random answer):
//                                                        n random spawns of that lot are taken off the reference / this save, so two games compare fixed objects only
// label keeps the counts. same: no name may be fewer than under that label (more is only reported: the game went on). lost (a control): answers
// "lost=yes" when under half of the labelled objects are left, else "lost=no"; the repro judges it with mustMatch.
//   node tools/harness/lot-check.ts --self-test
// mutant: ["a missing object passes", "const miss = fewer(wasF, nowF),", "const miss: string[] = [],"]
// mutant: ["an empty lot not counted", "filter(n => !n).length", "filter(n => n < 0).length"]
// mutant: ["a second mailbox on a lot passes", "dup = pairs ? Object.entries(now.names).filter(([, v]) => v > 1) : [];", "dup: [string, number][] = [];"]
// mutant: ["a mailbox without its script passes", "const lost = pairs ? Object.keys(now.names).filter(k => k.endsWith(NO_SCRIPT)) : [];", "const lost: string[] = [];"]
// mutant: ["index -1 counts as a script", "(s.v < 0 ? NO_SCRIPT : '')", "''"]
// mutant: ["only does not drop the other lots", "const pick = (x: Counts)", "const pick = (x: Counts) => x; const pick0 = (x: Counts)"]
// mutant: ["random spawns not taken off", "n[k] = Math.max(0, n[k] - Number(v))", "n[k] = n[k]"]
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
type Args = { name?: string; world?: string; lot?: string; label?: string; hollow?: boolean; same?: string; lost?: string; only?: string; except?: string; randWas?: string; randNow?: string; maxS?: number; show?: string; fold?: string };

const count = (names: string[], total = names.length): Counts => { const n: Record<string, number> = {}; for (const x of names) n[x] = (n[x] ?? 0) + 1; return { total, names: n }; };
const fewer = (was: Counts, now: Counts): string[] => [
  ...Object.entries(was.names).filter(([k, v]) => (now.names[k] ?? 0) < v).map(([k, v]) => `${k} ${v}->${now.names[k] ?? 0}`),
  ...(now.total < was.total ? [`total ${was.total}->${now.total}`] : [])];

const NO_SCRIPT = ' without its script';
// lot "pairs": the key of one object; null = no mailbox or trash can, and its script is there (or it never had one: no name)
export const pairKey = (lot: bigint, s: { name: string; v: number } | null): string | null => s && s.name && (s.v < 0 || PAIR_CLASS.test(s.name)) ? `0x${lot.toString(16).toUpperCase().padStart(16, '0')} ${s.name}` + (s.v < 0 ? NO_SCRIPT : '') : null;

export function judge(cmd: string, a: Args, now: Counts, store: LotStore): Answer {
  if (a.label && !now.total) return { ok: false, error: `${a.hollow ? 'hollow repro: ' : ''}${cmd}: the reference lot is empty, nothing to compare with` };
  const pairs = a.lot === 'pairs';
  const lost = pairs ? Object.keys(now.names).filter(k => k.endsWith(NO_SCRIPT)) : [];
  if (lost.length) return { ok: false, error: `${cmd} pairs: ${lost.length} without script: ${lost.slice(0, 12).join(', ')}` };
  const dup = pairs ? Object.entries(now.names).filter(([, v]) => v > 1) : [];
  if (dup.length) return { ok: false, error: `${cmd} pairs: more than one on a lot: ${dup.slice(0, 12).map(([k, v]) => `${k} x${v}`).join(', ')}` };
  const all = pairs ? ` lots=${new Set(Object.keys(now.names).map(k => k.split(' ')[0])).size} mailboxes=${Object.entries(now.names).filter(([k]) => /Mailbox/.test(k)).length} trashcans=${Object.entries(now.names).filter(([k]) => /Trashcan/.test(k)).length}` : a.lot === 'all' ? ` lots=${Object.keys(now.names).length} empty=${Object.values(now.names).filter(n => !n).length}` : '';
  // show (regex): counts of the matching names in a label answer, so a later loss shows whether the save file still held them
  const shown = a.show ? ` ${a.show}: ${Object.entries(now.names).filter(([k]) => new RegExp(a.show!).test(k)).map(([k, v]) => `${k}=${v}`).join(',') || 'none'}` : '';
  if (a.label) { store.set(`${cmd}/${a.label}`, now); return { ok: true, result: `${cmd} ${a.label} objects=${now.total}${all}${shown}` }; }
  const ref = a.same ?? a.lost;
  let was = ref === undefined ? undefined : store.get(`${cmd}/${ref}`);
  if (!was) return { ok: false, error: `${cmd}: no counts under label ${ref}` };
  const ids = (t?: string) => t === undefined ? undefined : new Set(t.match(/0x[0-9A-F]{16}/g) ?? []), only = ids(a.only), except = ids(a.except);
  const pick = (x: Counts): Counts => { if (!only && !except) return x; const n = Object.fromEntries(Object.entries(x.names).filter(([k]) => (!only || only.has(k)) && !except?.has(k))); return { total: Object.values(n).reduce((p, q) => p + q, 0), names: n }; };
  if (only && !only.size) return { ok: false, error: `${cmd}: only names no lot id` };
  const rand = (x: Counts, t?: string): Counts => { if (t === undefined) return x; const n = { ...x.names }; for (const [, k, v] of t.matchAll(/(0x[0-9A-F]{16}):(\d+)/g)) if (k in n) n[k] = Math.max(0, n[k] - Number(v)); return { total: Object.values(n).reduce((p, q) => p + q, 0), names: n }; };
  if ((a.randWas === undefined) !== (a.randNow === undefined)) return { ok: false, error: `${cmd}: randWas and randNow go together` };
  [was, now] = [rand(pick(was), a.randWas), rand(pick(now), a.randNow)];
  // fold (regex, same only): names matching it count as ONE class on both sides (at load the live names of planted HarvestPlant become Big Ol' Tree / Ground Vines; the script classes in the file stay the same, rerun11); the sum may not shrink
  const folded = (c: Counts): Counts => { if (!a.fold || a.same === undefined) return c; const re = new RegExp(a.fold), n: Record<string, number> = {}; for (const [k, v] of Object.entries(c.names)) { const key = re.test(k) ? '<folded>' : k; n[key] = (n[key] ?? 0) + v; } return { total: c.total, names: n }; };
  const [wasF, nowF] = [folded(was), folded(now)];
  const miss = fewer(wasF, nowF), more = fewer(nowF, wasF).length;
  if (a.lost !== undefined) return { ok: true, result: `${cmd} lost=${now.total * 2 < was.total ? 'yes' : 'no'} objects=${now.total} of ${was.total}${all && miss.length ? ` fewer ${miss.length}: ${miss.slice(0, 12).join(', ')}` : ''}` };
  const line = `${cmd} same=${miss.length ? 'NO' : 'yes'} objects=${now.total} of ${was.total} more=${more}`;
  const gained = Object.entries(nowF.names).filter(([k, v]) => v > (wasF.names[k] ?? 0)).map(([k, v]) => `${k} ${wasF.names[k] ?? 0}->${v}`);
  return miss.length ? { ok: false, error: `${line}: fewer ${miss.slice(0, 12).join(', ')}${gained.length ? `; more ${gained.slice(0, 12).join(', ')}` : ''}` } : { ok: true, result: line };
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
// lot_routes {lot, sim, label | same}: the Sim (an NPC, placed on the lot's first corner) plans a route to each of up to 12 of the lot's
// objects. label: at least 3 routes must go around something, else hollow. same: routes to the label's coordinates again; a plan type that
// differs or a length more than 2 m and 20% off = the routing data is wrong although the objects are there.
export type Routes = Record<string, { plan: string; len: number; x?: number; z?: number }>;
export function routeDiff(was: Routes, now: Routes): string[] {
  return Object.entries(was).filter(([k, w]) => { const n = now[k]; return !n || n.plan !== w.plan || Math.abs(n.len - w.len) > Math.max(2, 0.2 * w.len); })
    .map(([k, w]) => `${k} ${w.plan} ${w.len.toFixed(1)}m->${now[k] ? `${now[k].plan} ${now[k].len.toFixed(1)}m` : 'no target'}`);
}
// successful routes longer than the straight corner-to-target line by routeDiff's margin; a shorter one only stopped short of the object
export function detours(now: Routes, start: { x: number; z: number }): number {
  return Object.entries(now).filter(([k, v]) => {
    const straight = Math.hypot(v.x! - start.x, v.z! - start.z);
    return v.plan.startsWith('Succeeded') && v.len > straight && routeDiff({ [k]: { plan: v.plan, len: straight } }, { [k]: v }).length > 0;
  }).length;
}
export async function lotRoutesStep(a: { lot?: string; sim?: string; label?: string; same?: string }, store: Map<string, Routes>, ag: (c: string, a?: object) => Promise<any>): Promise<Answer> {
  if (!LOT.test(a.lot ?? '') || !a.sim) return { ok: false, error: 'lot_routes: bad lot or sim' };
  const x = await ag('lot_objects', { lot: `lot:${BigInt(a.lot!)}`, samples: 100 });
  if (!x?.ok) return { ok: false, error: `lot_routes: ${x?.error}` };
  const all = (x.result.samples ?? []).slice().sort((p: any, q: any) => p.pos.x - q.pos.x || p.pos.z - q.pos.z);
  const was = a.label ? undefined : store.get(a.same ?? '');
  if (!a.label && !was) return { ok: false, error: `lot_routes: no routes under label ${a.same}` };
  // same: the label call's points again, so an added or removed object cannot shift the targets
  const targets: { k: string; x: number; z: number }[] = was ? Object.entries(was).map(([k, v]) => ({ k, x: v.x!, z: v.z! }))
    : all.filter((_: unknown, i: number) => i % Math.max(1, Math.ceil(all.length / 12)) === 0)
      .map((o: any) => ({ k: `${o.name}@${Math.round(o.pos.x * 10) / 10},${Math.round(o.pos.z * 10) / 10}`, x: o.pos.x, z: o.pos.z }));
  const start = x.result.corners[0], now: Routes = {};
  const put = await ag('place_sim', { sim: a.sim, x: start.x, z: start.z });
  if (!put?.ok) return { ok: false, error: `lot_routes: place_sim: ${put?.error}` };
  for (const o of targets) {
    const r = await ag('sim_route_to', { sim: a.sim, x: o.x, z: o.z });
    if (!r?.ok) return { ok: false, error: `lot_routes: sim_route_to: ${r?.error}` };
    const p = await ag('route_points', { step: 1 });
    now[o.k] = { plan: String(r.result.plan), len: p?.ok ? Number(p.result.length) : -1, x: o.x, z: o.z };
  }
  const list = Object.entries(now).map(([k, v]) => `${k}=${v.plan}/${v.len.toFixed(1)}`).join('; ');
  if (a.label) {
    const around = detours(now, start);
    if (around < 3) return { ok: false, error: `hollow repro: lot_routes only ${around} of ${targets.length} reference routes go around something: ${list}` };
    store.set(a.label, now); return { ok: true, result: `lot_routes ${a.label} around=${around} of ${targets.length}: ${list}` };
  }
  const diff = routeDiff(was!, now);
  return diff.length ? { ok: false, error: `lot_routes ROUTING WRONG (objects there, routes differ) ${diff.length} of ${Object.keys(was!).length}: ${diff.join('; ')}` } : { ok: true, result: `lot_routes same=yes ${list}` };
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
  const r0 = { a: { plan: 'Succeeded', len: 10 } };
  assert.deepEqual(routeDiff(r0, { a: { plan: 'Succeeded', len: 11 } }), []);
  assert.equal(routeDiff(r0, { a: { plan: 'Succeeded', len: 6 } }).length, 1, 'a route through a wall');
  assert.equal(routeDiff(r0, { a: { plan: 'FailedPlanning', len: -1 } }).length, 1);
  assert.match(judge('save_lot', { label: 'ref' }, c({}), st).error!, /reference lot is empty/);
  assert.match(judge('save_lot', { label: 'ref', hollow: true }, c({}), st).error!, /^hollow repro: /);
  assert.equal(judge('save_lot', { label: 'ref' }, full, st).result, 'save_lot ref objects=8');
  assert.equal(judge('save_lot', { same: 'ref' }, full, st).result, 'save_lot same=yes objects=8 of 8 more=0');
  assert.equal(judge('save_lot', { same: 'ref' }, c({ Bed: 2, Sofa: 1, Lamp: 5, Leaf: 1 }), st).result, 'save_lot same=yes objects=9 of 8 more=2');
  assert.equal(judge('save_lot', { same: 'ref' }, c({ Bed: 1, Sofa: 1, Lamp: 6 }), st).error, 'save_lot same=NO objects=8 of 8 more=1: fewer Bed 2->1; more Lamp 5->6', 'a swap keeps the total, the name shows it');
  assert.match(judge('save_lot', { same: 'ref' }, c({}), st).error!, /same=NO objects=0 of 8/);
  assert.equal(judge('save_lot', { lost: 'ref' }, c({}), st).result, 'save_lot lost=yes objects=0 of 8');
  assert.equal(judge('save_lot', { lost: 'ref' }, c({ Lamp: 4 }), st).result, 'save_lot lost=no objects=4 of 8');
  // lot "all": the names are lot ids; a lot without objects shows in the label line, a shorter one in the lost line
  const lots = c({ '0x01': 5, '0x02': 3, '0x03': 0 });
  assert.equal(judge('save_lot', { lot: 'all', label: 'w' }, lots, st).result, 'save_lot w objects=8 lots=3 empty=1');
  assert.equal(judge('save_lot', { lot: 'all', lost: 'w' }, c({ '0x01': 5, '0x02': 0, '0x03': 0 }), st).result, 'save_lot lost=no objects=5 of 8 fewer 2: 0x02 3->0, total 8->5');
  assert.equal(judge('save_lot', { lot: 'all', lost: 'w' }, lots, st).result, 'save_lot lost=no objects=8 of 8');
  // only / except: a picked-lots-only compare (ids from the pick answer); a lot outside "only" or in "except" never fails
  const L1 = '0x090800218A79BDF0', L2 = '0x7D6F0014C9E07310', L3 = '0x0908001F824947A0';
  judge('save_lot', { lot: 'all', label: 'pk' }, c({ [L1]: 41, [L2]: 7, [L3]: 67 }), st);
  const pickLine = `recskip: pick lots=2 skips=12 rabbithole=True written=12 ids=${L1},${L2}`;
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine }, c({ [L1]: 41, [L2]: 7, [L3]: 56 }), st).result, 'save_lot same=yes objects=48 of 48 more=0', 'drift on an unpicked lot is dropped');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine }, c({ [L1]: 34, [L2]: 7, [L3]: 67 }), st).error, `save_lot same=NO objects=41 of 48 more=0: fewer ${L1} 41->34, total 48->41`, 'a picked lot that lost objects still fails');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: `recskip: playdelete lot=${L2} obj=0x09080021A3070F20 class Chair` }, c({ [L1]: 41, [L2]: 6, [L3]: 67 }), st).error, `save_lot same=NO objects=6 of 7 more=0: fewer ${L2} 7->6, total 7->6`, 'the play-deleted lot alone');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine, except: `recskip: playdelete lot=${L2} obj=0x09080021A3070F20 class Chair` }, c({ [L1]: 41, [L2]: 6, [L3]: 67 }), st).result, 'save_lot same=yes objects=41 of 41 more=0', 'the picked lots without the deleted one');
  // randWas / randNow: random spawns taken off both sides; 41 (15 random) -> 34 (8 random) is 26 -> 26, a fixed loss still fails
  const rw = `recskip: random lots=2 ${L1}:15,${L2}:0`;
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine, randWas: rw, randNow: `recskip: random lots=2 ${L1}:8,${L2}:0` }, c({ [L1]: 34, [L2]: 7, [L3]: 67 }), st).result, 'save_lot same=yes objects=33 of 33 more=0', 'fewer random spawns in game 2 pass');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine, randWas: rw, randNow: `recskip: random lots=2 ${L1}:12,${L2}:0` }, c({ [L1]: 34, [L2]: 7, [L3]: 67 }), st).error, `save_lot same=NO objects=29 of 33 more=0: fewer ${L1} 26->22, total 33->29`, 'a fixed-object loss on a picked lot fails');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: pickLine, randWas: rw }, c({ [L1]: 41 }), st).error, 'save_lot: randWas and randNow go together');
  assert.equal(judge('save_lot', { lot: 'all', same: 'pk', only: 'recskip: pick lots=0' }, c({ [L1]: 41 }), st).error, 'save_lot: only names no lot id');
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
  // show lists the matching names (or none); a loss names what came instead
  assert.equal(judge('lot_census', { label: 'h', show: '^Harvest' }, c({ HarvestPlant: 6, HarvestPlantFrostable: 14, Bed: 1 }), st).result, 'lot_census h objects=21 ^Harvest: HarvestPlant=6,HarvestPlantFrostable=14');
  assert.equal(judge('save_lot', { label: 'h2', show: '^Harvest' }, c({ Bed: 1 }), st).result, 'save_lot h2 objects=1 ^Harvest: none');
  assert.equal(judge('lot_census', { same: 'h' }, c({ Bed: 1, SoilAutoPlant: 20 }), st).error, 'lot_census same=NO objects=21 of 21 more=1: fewer HarvestPlant 6->0, HarvestPlantFrostable 14->0; more SoilAutoPlant 0->20');
  // rerun10 of save-matrix-recloud-slot, 694 objects: the real FAIL line; the names that grew are taken from the vanilla control (rerun10 did not print them); the same swap in the class check (save_lot, no fold) also fails
  judge('lot_census', { label: 'r10' }, c({ HarvestPlant: 6, HarvestPlantFrostable: 14, Other: 674 }), st); judge('save_lot', { label: 'r10' }, c({ HarvestPlant: 6, HarvestPlantFrostable: 14, Other: 674 }), st);
  for (const cmd of ['lot_census', 'save_lot']) assert.equal(judge(cmd, { same: 'r10' }, c({ "Big Ol' Tree": 6, 'Ground Vines': 14, Other: 674 }), st).error, `${cmd} same=NO objects=694 of 694 more=2: fewer HarvestPlant 6->0, HarvestPlantFrostable 14->0; more Big Ol' Tree 0->6, Ground Vines 0->14`);
  const fold = "^(HarvestPlant|HarvestPlantFrostable|Big Ol' Tree|Ground Vines)$";
  assert.equal(judge('lot_census', { same: 'h', fold }, c({ Bed: 1, "Big Ol' Tree": 6, 'Ground Vines': 14 }), st).ok, true, 'live names changed at load, same plant count');
  assert.equal(judge('lot_census', { same: 'h', fold }, c({ Bed: 1, "Big Ol' Tree": 6, 'Ground Vines': 13 }), st).error, "lot_census same=NO objects=20 of 21 more=0: fewer <folded> 20->19, total 21->20", 'a real plant loss still fails');
  assert.equal(judge('lot_census', { same: 'h', fold }, c({ Bed: 0, "Big Ol' Tree": 6, 'Ground Vines': 14 }), st).ok, false, 'other names still checked');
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
  // lot_routes on a fake agent: walls = route length over the straight line
  let objsAt = [1, 2, 3, 4].map(n => ({ name: `O${n}`, pos: { x: n * 10, z: 0 } })), extra = 8, sent = 0;
  const asks: number[] = [];
  const rag = async (cmd: string, p: any = {}) => {
    if (cmd === 'sim_route_to') { sent = p.x; asks.push(p.x); }
    return { ok: true, result: cmd === 'lot_objects' ? { corners: [{ x: 0, z: 0 }], samples: objsAt } : cmd === 'sim_route_to' ? { plan: 'Succeeded' } : { length: sent + extra } };
  };
  const rs = new Map<string, Routes>(), run = (q: object) => lotRoutesStep({ lot, sim: 'S', ...q }, rs, rag);
  extra = 0;
  assert.match((await run({ label: 'x' })).error!, /^hollow repro: .* only 0 of 4/, 'straight routes only');
  extra = -8;
  assert.match((await run({ label: 'x' })).error!, /^hollow repro: /, 'stopping short is no detour');
  extra = 12;
  assert.match((await run({ label: 'live' })).result!, /around=4 of 4/);
  objsAt = objsAt.slice(1); asks.length = 0;
  assert.equal((await run({ same: 'live' })).ok, true);
  assert.deepEqual(asks, [10, 20, 30, 40], 'one object fewer does not shift the targets');
  extra = 0;
  assert.match((await run({ same: 'live' })).error!, /ROUTING WRONG .* 4 of 4/);
  console.log('lot-check self-test ok');
}
