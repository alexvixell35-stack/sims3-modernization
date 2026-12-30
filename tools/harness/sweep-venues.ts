// Venue coverage gate for the clouded sweep (opt-in: step args.requireVenues, e.g. ["kBeach","kMisc_NoVisitors"]).
// The sweep prints no venue per lot, so swept lots are joined (by 16-hex lot id) with the venue column of a scan CSV of the same world
// (default docs/data/clouded-holders-store-1205.csv, header world,lot,lot_kind,venue,...; world = args.world without ".world").
// swept = PASS row (clouded, paged in, re-cloud, back in, compared); SKIP (refused, household) and FAIL rows are counted apart.
// A required venue with 0 swept lots is HOLLOW (the step fails with "hollow: ...", repro.ts prints FAIL: hollow repro), never PASS.
//   node tools/harness/sweep-venues.ts --self-test
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import type { LotResult } from './clouded-sweep.ts';

export const VENUE_CSV = fileURLToPath(new URL('../../docs/data/clouded-holders-store-1205.csv', import.meta.url));
export type VenueRes = { ok: boolean; result?: string; error?: string; rows?: LotResult[] };

export function venueMap(csv: string, world: string): Map<string, string> {
  const w = world.replace(/\.world$/, ''), m = new Map<string, string>();
  for (const l of csv.split(/\r?\n/).slice(1)) { const c = l.split(','); if (c[0] === w && /^0x[0-9A-Fa-f]{16}$/.test(c[1] ?? '')) m.set(c[1].slice(2).toUpperCase(), c[3] || '(none)'); }
  return m;
}
// A by-design pin refusal (CloudedRecloud.cs RcObjectsRefusal: urnstone only while kCloudedStableIds is off, rabbit hole); the refusal comes before any drop (clouded-sweep.ts checks it), so the lot is untouched.
export const PIN_REFUSED = /^re-cloud refused \(by design\): recloud refused lot=0x[0-9A-F]{16}: pinned: (urnstone|rabbit hole)$/;
// refusedOk: venues (args.refusedOk, e.g. ["kGraveyard"]) whose lots may ALL be refused by such a pin instead of swept: own line, never counted as swept.
export function venueGate(rows: LotResult[], world: string, csv: string, need: string[], refusedOk: string[] = []): { line: string; missing: string[] } {
  const vm = venueMap(csv, world), t = new Map<string, { swept: number; skipped: number; failed: number; total: number }>();
  for (const v of vm.values()) if (!t.has(v)) t.set(v, { swept: 0, skipped: 0, failed: 0, total: 0 });
  for (const v of need) if (!t.has(v)) t.set(v, { swept: 0, skipped: 0, failed: 0, total: 0 });
  for (const v of vm.values()) t.get(v)!.total++;
  for (const r of rows) { const e = t.get(vm.get(r.hex.toUpperCase()) ?? ''); if (e) { if (r.kind === 'PASS') e.swept++; else if (r.kind === 'SKIP') e.skipped++; else e.failed++; } }
  const pinned = new Map<string, number>(), bad = new Set<string>();
  for (const r of rows) { const v = vm.get(r.hex.toUpperCase()) ?? ''; if (!refusedOk.includes(v) || r.kind === 'PASS') continue; if (r.kind === 'SKIP' && PIN_REFUSED.test(r.detail)) pinned.set(v, (pinned.get(v) ?? 0) + 1); else bad.add(v); }
  const refOk = (v: string) => refusedOk.includes(v) && !(t.get(v)!.swept > 0) && (pinned.get(v) ?? 0) > 0 && !bad.has(v);
  const missing = need.filter(v => !(t.get(v)!.swept > 0) && !refOk(v));
  const refLine = need.filter(refOk).map(v => `sweep venue-refused ${v}: ${pinned.get(v)} lot(s) refused by design (pinned: urnstone or rabbit hole), 0 swept, lots untouched; NOT counted as swept`);
  const line = `sweep venues (${vm.size} lots in scan): ${[...t].filter(([k]) => need.includes(k) || t.get(k)!.swept + t.get(k)!.skipped + t.get(k)!.failed > 0).map(([k, e]) => `${k} swept ${e.swept} skipped ${e.skipped} failed ${e.failed} of ${e.total}`).join('; ')}; required ${need.join(',')}: ${missing.length ? `HOLLOW 0 swept of ${missing.join(',')}` : 'ok'}`;
  return { line: [line, ...refLine].join('\n'), missing };
}
// wraps cloudedSweep's answer; no-op without args.requireVenues
export function venueGated(args: any, res: VenueRes, out: (l: string) => void, csv?: string): VenueRes {
  const need: string[] = args?.requireVenues;
  if (!need?.length || !res.rows) return res;
  const g = venueGate(res.rows, String(args.world ?? ''), csv ?? readFileSync(args.venueCsv ?? VENUE_CSV, 'utf8'), need, args.refusedOk);
  for (const l of g.line.split('\n')) out(l);
  return g.missing.length ? { ...res, ok: false, error: `hollow: no lot of venue ${g.missing.join(', ')} was swept (${g.line.split('required')[0].trim()})` } : res;
}

function selfTest() {
  const csv = 'world,lot,lot_kind,venue,x\nW,0x00000000000000A1,community,kBeach,1\nW,0x00000000000000A2,community,kBeach,1\nW,0x00000000000000B1,rabbit hole,kMisc_NoVisitors,1\nW,0x00000000000000C1,residential,,1\nOther,0x00000000000000A3,community,kBeach,1\n';
  const row = (h: string, kind: LotResult['kind']): LotResult => ({ id: String(parseInt(h, 16)), hex: '00000000000000' + h, kind, detail: '', na: 0, flags: [] });
  const need = ['kBeach', 'kMisc_NoVisitors'], run = (rows: LotResult[], a: any = { world: 'W.world', requireVenues: need }) => { const o: string[] = []; return { r: venueGated(a, { ok: true, result: 's', rows }, l => o.push(l), csv), o }; };
  assert.equal(venueMap(csv, 'W.world').size, 4);                                   // other worlds' lots are not joined
  // PASS: one swept lot of each required venue (a skipped Beach lot and an unrelated lot do not matter)
  const p = run([row('A1', 'PASS'), row('A2', 'SKIP'), row('B1', 'PASS'), row('C1', 'PASS')]);
  assert.ok(p.r.ok && !p.r.error); assert.match(p.o[0], /kBeach swept 1 skipped 1 failed 0 of 2; kMisc_NoVisitors swept 1 skipped 0 failed 0 of 1;.* required kBeach,kMisc_NoVisitors: ok$/);
  // zero lots of a required venue (no Beach row at all): HOLLOW
  const z = run([row('B1', 'PASS'), row('C1', 'PASS')]);
  assert.ok(!z.r.ok); assert.match(z.r.error!, /^hollow: no lot of venue kBeach was swept/); assert.match(z.o[0], /kBeach swept 0 skipped 0 failed 0 of 2.*HOLLOW 0 swept of kBeach$/);
  // all lots of the venue skipped (refused): HOLLOW, a FAIL row is not a swept lot either
  const s = run([row('A1', 'SKIP'), row('A2', 'FAIL'), row('B1', 'PASS')]);
  assert.ok(!s.r.ok); assert.match(s.r.error!, /kBeach/); assert.doesNotMatch(s.r.error!, /kMisc_NoVisitors was/);
  // a required venue absent from the scan is HOLLOW too, not a crash
  assert.ok(!run([row('A1', 'PASS')], { world: 'W.world', requireVenues: ['kBeach', 'kNope'] }).r.ok);
  // refusedOk kGraveyard: all graveyard lots refused by a pin = own line, not swept, not hollow; any other refusal, a FAIL, or no row stays HOLLOW
  const csvG = csv + 'W,0x00000000000000D1,community,kGraveyard,1\n', pin = 're-cloud refused (by design): recloud refused lot=0x00000000000000D1: pinned: urnstone';
  const gr = (rows: LotResult[], ok = ['kGraveyard']) => { const o: string[] = []; return { r: venueGated({ world: 'W.world', requireVenues: ['kGraveyard'], refusedOk: ok }, { ok: true, result: 's', rows }, l => o.push(l), csvG), o }; };
  const g1 = gr([{ ...row('D1', 'SKIP'), detail: pin }]); assert.ok(g1.r.ok); assert.match(g1.o[1], /^sweep venue-refused kGraveyard: 1 lot\(s\) refused by design .* NOT counted as swept$/); assert.match(g1.o[0], /kGraveyard swept 0 skipped 1 failed 0 of 1; required kGraveyard: ok$/);
  assert.ok(!gr([{ ...row('D1', 'SKIP'), detail: pin }], []).r.ok);                     // not opted in
  assert.ok(!gr([{ ...row('D1', 'SKIP'), detail: 're-cloud refused twice (retried once): recloud refused lot=0x00000000000000D1: an object on the lot is in use' }]).r.ok);   // other reason
  assert.ok(!gr([{ ...row('D1', 'SKIP'), detail: pin }, row('D1', 'FAIL')]).r.ok);        // a FAIL row too
  assert.ok(!gr([]).r.ok);                                                              // no row at all
  assert.ok(!PIN_REFUSED.test('re-cloud refused (by design): recloud refused lot=0x00000000000000D1: pinned: unknown'));
  assert.ok(gr([row('D1', 'PASS')]).r.ok && gr([row('D1', 'PASS')]).o.length === 1);    // swept: normal line only
  // opt-in: no requireVenues = answer untouched, no output
  const n = run([], { world: 'W.world' }); assert.ok(n.r.ok && n.o.length === 0);
  console.log('sweep-venues self-test ok');
}
if (process.argv.includes('--self-test') && import.meta.main) selfTest();
