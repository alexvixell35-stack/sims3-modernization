// Repro far-away-sv: homes are forced out before the gate, and the gate passes only with 3 or more NPCs away (else HOLLOW).
//   node tools/selftest/farawayhomes/run.ts
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const H = resolve(import.meta.dirname, '..', '..', 'harness');
const all = JSON.parse(readFileSync(join(H, 'repros.json'), 'utf8'));
const r = (Array.isArray(all) ? all : all.repros).find((x: any) => x.id === 'far-away-sv');
// recloud_free steps (bc0ec238a) carry the op in args.op and their end regex in args.accept; the gate steps are reflect_call (args.args[0]).
const arg = (s: any) => String(s.args?.op ?? s.args?.args?.[0] ?? '');
const allHomes = r.steps.map((s: any, i: number) => ({ i, list: arg(s).startsWith('recloud:') ? arg(s).slice(8).split(',') : null })).filter((x: any) => x.list);
const gateAt = r.steps.findIndex((s: any) => arg(s) === 'away-arm' && s.until?.hollow);
const offAt = r.steps.findIndex((s: any) => arg(s) === 'away expect broken');
// gap2 rerun4: a later recloud step re-asks the same homes right before the brings (after the off arm); only the forced set before the gate is rotated.
const homes = allHomes.filter((x: any) => x.i < offAt);
for (const x of allHomes.filter((x: any) => x.i > offAt)) assert.deepEqual([...x.list].sort(), [...homes[0].list].sort(), 'the re-ask lists the same homes');

assert.ok(homes.length >= 3, 'three or more forced re-clouds');
assert.equal(new Set(homes.map((x: any) => x.list[0])).size, homes.length, 'every step starts at another home');
for (const x of homes) {
  assert.equal(new Set(x.list).size, homes.length, 'every step lists every home once');
  assert.ok(x.i < gateAt, 'homes go out before the gate');
  assert.ok(!x.list.includes('*'), 'no "*": it picks lots nobody lives on');
}
assert.ok(gateAt > 0 && gateAt < offAt, 'the gate is before the off arm');

const gate = new RegExp(r.steps[gateAt].until.all[0].matches);
for (let t = 0; t < 25; t++) for (let c = 0; c < 25; c++)
  assert.equal(gate.test(`armed: away venue lot=0x0123456789ABCDEF venue=Park want=2 hour=11 away takes=${t} claims=${c} placeholder-pickable=0 away-on=0 (away-arm)`), t + c >= 3, `takes=${t} claims=${c}`);
const h0 = r.steps[homes[0].i];
assert.equal(h0.cmd, 'recloud_free', 're-clouds cancel tied NPCs first (recloud_free)');
const end = new RegExp(h0.args.accept);
assert.ok(end.test('recloud: REFUSED every candidate: x') && end.test('recloud: recloud out lot=0x6C11001C82372890') && !end.test('recloud: running recloud:0x6C11001C82372890'));
console.log('farawayhomes: ok');
