// Clouded sweep, household away (2026-12-20, triage cl-night-as-1219): RecloudDecide refuses, by design, any lot within kCldFarM (250 m,
// CloudedCensus.cs, rect distance) of a household Sim. Venue sweeps leave the household home among the venues, so most lots were
// refused ("near a household Sim"). hhAway picks, at run time, the spot (a lot centre of the world, valid land) that is more than
// `minM` from the most target lots (centre to centre; minM default 250 + 64 half-lot margin + 20), moves the household there with
// setup_sims (test-only, harness test save) and reads the distance back. No single spot for all lots: groups (max 3), a move between.
//   node tools/harness/sweep-hhaway.ts --self-test
import assert from 'node:assert/strict';

export type P = { x: number; z: number };
export type Cand = P & { id: string };
export const HH_MIN_M = 334;
const dist = (a: P, b: P) => Math.hypot(a.x - b.x, a.z - b.z);

// greedy cover: the candidate spot far (> minM) from the most still-uncovered targets, up to maxGroups spots; targets no spot reaches are `left`
export function planGroups(targets: (P & { id: string })[], cands: Cand[], minM = HH_MIN_M, maxGroups = 3): { spots: { spot: Cand; ids: string[] }[]; left: string[] } {
  let rest = [...targets];
  const spots: { spot: Cand; ids: string[] }[] = [];
  while (rest.length && spots.length < maxGroups) {
    let best: { spot: Cand; ids: string[] } | null = null;
    for (const c of cands) {
      const ids = rest.filter(t => dist(c, t) > minM).map(t => t.id);
      if (ids.length > (best?.ids.length ?? 0)) best = { spot: c, ids };
    }
    if (!best) break;
    spots.push(best);
    rest = rest.filter(t => !best!.ids.includes(t.id));
  }
  return { spots, left: rest.map(t => t.id) };
}

// every household member in the world must be > minM from every lot of the group
export const farEnough = (members: P[], lots: P[], minM = HH_MIN_M): boolean => members.length > 0 && members.every(m => lots.every(l => dist(m, l) > minM));

// result shapes read by key name, not order (lot_info: result.lot.centre {x,z}; household_where: result.members[].position {x,z}, in_world)
export const centreOf = (r: any): P | null => { const c = r?.lot?.centre; return c && Number.isFinite(Number(c.x)) && Number.isFinite(Number(c.z)) ? { x: Number(c.x), z: Number(c.z) } : null; };
export const membersOf = (r: any): { id: string; pos: P | null }[] => (Array.isArray(r?.members) ? r.members : []).filter((m: any) => m && m.in_world !== false)
  .map((m: any) => ({ id: String(m.id), pos: m.position && Number.isFinite(Number(m.position.x)) ? { x: Number(m.position.x), z: Number(m.position.z) } : null }));

// How many "recloud in ... census=equal" lines the world offers: listed lots minus refusals by design (rows SKIP without a transient `refused`
// reason: household, pins, festival, RecloudDecide), floored at `floor`. Fewer PASS rows = HOLLOW with counts per refusal reason; census=differs is a FAIL row, never here.
export type Row = { kind: 'PASS' | 'FAIL' | 'SKIP'; refused?: string };
export function needCheck(rows: Row[], listed: number, floor: number): { required: number; pass: number; byDesign: number; line: string; hollow?: string } {
  const pass = rows.filter(r => r.kind === 'PASS').length, byDesign = rows.filter(r => r.kind === 'SKIP' && !r.refused).length;
  const required = Math.max(floor, listed - byDesign);
  const m = new Map<string, number>(); for (const r of rows) if (r.refused) m.set(r.refused, (m.get(r.refused) ?? 0) + 1);
  const reasons = [...m].map(([k, n]) => `${k} x ${n}`).join(', ') || 'none';
  const notRun = Math.max(0, listed - rows.length);
  const line = `sweep need: census=equal required ${required} (floor ${floor}, listed ${listed}, refused by design ${byDesign}), got ${pass}; refused other: ${reasons}; failed ${rows.filter(r => r.kind === 'FAIL').length}; not reached ${notRun}`;
  return { required, pass, byDesign, line, hollow: pass < required && !rows.some(r => r.kind === 'FAIL') ? `hollow: ${pass} lot(s) re-cloud census=equal, ${required} required (${line.slice(line.indexOf('floor'))})` : undefined };
}

export const NEED_RE = /^sweep need: census=equal required (\d+) \(floor (\d+), listed (\d+), refused by design (\d+)\), got (\d+); refused other: (.*); failed (\d+); not reached (\d+)$/;

function selfTest() {
  const T = (id: string, x: number, z: number) => ({ id, x, z });
  // one spot covers all
  let p = planGroups([T('a', 0, 0), T('b', 100, 0)], [{ id: 'far', x: 1000, z: 0 }, { id: 'near', x: 50, z: 0 }]);
  assert.deepEqual(p.spots.map(s => [s.spot.id, s.ids]), [['far', ['a', 'b']]]); assert.deepEqual(p.left, []);
  // two groups: A,B in the west and C,D in the east; a spot is far from only one side
  const W = [T('a', 0, 0), T('b', 50, 0)], E = [T('c', 2000, 0), T('d', 2050, 0)];
  p = planGroups([...W, ...E], [{ id: 'w', x: 0, z: 10 }, { id: 'e', x: 2000, z: 10 }]);
  assert.equal(p.spots.length, 2); assert.deepEqual(p.left, []); assert.equal(p.spots[0].ids.length, 2);
  // a lot no candidate is far from stays `left`; the cover is greedy and stops without progress
  p = planGroups([T('a', 0, 0), T('b', 10, 0)], [{ id: 'c', x: 20, z: 0 }]); assert.deepEqual(p.left, ['a', 'b']); assert.equal(p.spots.length, 0);
  // the threshold is strict: exactly minM is near
  assert.deepEqual(planGroups([T('a', 0, 0)], [{ id: 'c', x: 334, z: 0 }]).left, ['a']); assert.deepEqual(planGroups([T('a', 0, 0)], [{ id: 'c', x: 334.5, z: 0 }]).left, []);
  assert.ok(farEnough([{ x: 400, z: 0 }], [{ x: 0, z: 0 }])); assert.ok(!farEnough([{ x: 400, z: 0 }, { x: 100, z: 0 }], [{ x: 0, z: 0 }])); assert.ok(!farEnough([], [{ x: 0, z: 0 }]));
  // real answer shapes (ControlHandlers LotDesc / CasHandlers HouseholdWhere), any key order
  assert.deepEqual(centreOf({ lot: { name: 'X', centre: { z: 3.5, y: 1, x: 2 }, id: '1' } }), { x: 2, z: 3.5 }); assert.equal(centreOf({ lot: {} }), null); assert.equal(centreOf(null), null);
  assert.deepEqual(membersOf({ members: [{ in_world: true, position: { z: 4, x: 3, y: 0 }, id: '9' }, { in_world: false, id: '8', name: 'n' }], household: 'H' }), [{ id: '9', pos: { x: 3, z: 4 } }]);
  // need: world offers 20 listed, 4 by design, 3 refused (near household): required 16, got 13 = hollow, with the reason counts
  const rows: Row[] = [...Array(13).fill({ kind: 'PASS' }), ...Array(4).fill({ kind: 'SKIP' }), ...Array(3).fill({ kind: 'SKIP', refused: 'near a household Sim' })];
  let n = needCheck(rows, 20, 3);
  assert.equal(n.required, 16); assert.match(n.hollow!, /^hollow: 13 lot\(s\) re-cloud census=equal, 16 required/); assert.match(n.line, /refused other: near a household Sim x 3/); assert.match(n.line, NEED_RE);
  // enough lines: no hollow; floor wins over a tiny world; the same counts under any row order
  assert.equal(needCheck([...Array(16).fill({ kind: 'PASS' }), ...Array(4).fill({ kind: 'SKIP' })], 20, 3).hollow, undefined);
  n = needCheck([{ kind: 'PASS' }, { kind: 'SKIP' }, { kind: 'SKIP' }], 3, 3); assert.equal(n.required, 3); assert.match(n.hollow!, /^hollow: 1 lot/);
  assert.equal(needCheck([...rows].reverse(), 20, 3).required, 16);
  // a census=differs / FAIL row is never turned into hollow: the sweep stays a FAIL
  assert.equal(needCheck([{ kind: 'FAIL' }, { kind: 'SKIP' }], 2, 1).hollow, undefined);
  // not-run lots (budget) count against the world: required follows listed
  assert.match(needCheck([{ kind: 'PASS' }], 5, 1).hollow!, /1 lot\(s\) re-cloud census=equal, 5 required/);
  console.log('sweep-hhaway self-test: ok');
}
if (process.argv[1]?.endsWith('sweep-hhaway.ts') && process.argv.includes('--self-test')) selfTest();
