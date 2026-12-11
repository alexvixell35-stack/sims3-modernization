// Offline digest of one clouded run (docs/370 §37): every difference per lot and class across SV / BP / IP in one table.
//   node tools/harness/clouded-digest.ts <job log dir> [--prefix <queue name>]   reads every *-ts3native.log in the dir
//   node tools/harness/clouded-digest.ts --self-check                           real lines (rerun19 sv, rerun6 ip) + the new §37 lines
// A lot row appears when the page-in check, the round trip, the kept/hidden lines, the twins or the unpaired layer copies show
// anything but "equal". Long diag lines come in "+ " pieces (CloudedCore.DiagPieces): they are joined before parsing.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const P = /^ts3fixes: (cloudedborn: |clouded summary: |routefail |\+ )/;
export function joinPieces(text: string): string[] {
  const out: string[] = [];
  for (const l of text.split(/\r?\n/)) {
    if (l.startsWith('ts3fixes: + ') && out.length) out[out.length - 1] += l.slice('ts3fixes: + '.length);
    else if (P.test(l)) out.push(l);
  }
  return out;
}

export type Row = { lot: string; signals: string[]; classes: string[] };
export type Digest = { rows: Map<string, Row>; summary: string[]; roundtrip: string[]; refused: Map<string, number>; marked: number; routefails: string[] };
const LOT = /lot=(0x[0-9A-F]{16})/;

export function digest(lines: string[]): Digest {
  const d: Digest = { rows: new Map(), summary: [], roundtrip: [], refused: new Map(), marked: 0, routefails: [] };
  const row = (lot: string) => { let r = d.rows.get(lot); if (!r) d.rows.set(lot, r = { lot, signals: [], classes: [] }); return r; };
  const sig = (lot: string, s: string, cls?: string) => { const r = row(lot); if (!r.signals.includes(s)) r.signals.push(s); if (cls) for (const c of cls.split(',')) if (c && !r.classes.includes(c)) r.classes.push(c); };
  const last = new Map<string, string>();
  const paged = new Set<string>(), rfl: string[] = [];   // docs/370 §38 G3: routefail lines naming a lot that was paged in (soft, informational)
  for (const l of lines) {
    const m = l.replace(/^ts3fixes: (cloudedborn: )?/, '');
    const lot = LOT.exec(m)?.[1];
    if (m.startsWith('routefail ')) { rfl.push(m); continue; }
    if (lot && m.startsWith('pagein lot=') && /rc=0 /.test(m)) paged.add(BigInt(lot).toString());
    if (m.startsWith('clouded summary:')) { d.summary.push(m); continue; }
    if (m.startsWith('marked lot=')) { d.marked++; continue; }
    if (m.startsWith('refused lot=')) { for (const r of /rules: ([^|]*)/.exec(m)?.[1].split('; ') ?? []) d.refused.set(r.trim(), (d.refused.get(r.trim()) ?? 0) + 1); continue; }
    if (m.startsWith('roundtrip listed')) { d.roundtrip.push(m); continue; }
    if (!lot) continue;
    if (m.startsWith('pagein lot=')) {
      const census = /census=(\w+)/.exec(m)?.[1], rc = /rc=(-?\d+)/.exec(m)?.[1], objs = /objects=(-?\d+) vanilla=(\d+)/.exec(m);
      last.set(lot, census && census !== 'equal' && census !== 'refill' ? `pagein ${census} rc=${rc} objects ${objs?.[1]}/${objs?.[2]}` : '');   // only a lot's LAST page-in line counts (rc=-21 / retries come first)
    } else if (m.startsWith('differs lot=')) {
      const ld = /leveldiff (.*?) classes /.exec(m)?.[1], df = /diff (.*?)( leveldiff | classes |$)/.exec(m)?.[1];
      sig(lot, `pagein differs objects ${/objects=(-?\d+\/\d+)/.exec(m)?.[1]}: ${ld ?? df}`, ld && ld !== 'none' ? ld.replace(/ x\d+/g, '') : undefined);
    } else if (m.startsWith('roundtrip-diff lot=')) {
      const ld = /leveldiff (.*)$/.exec(m)?.[1], df = /diff (.*?)( leveldiff |$)/.exec(m)?.[1];
      sig(lot, `roundtrip differs objects ${/objects (\d+\/\d+)/.exec(m)?.[1]}: ${ld ?? df}`, ld && ld !== 'none' ? ld.replace(/ x\d+/g, '') : undefined);
    } else if (m.startsWith('kept lot=')) sig(lot, `kept spawns=${/spawns=(\d+)/.exec(m)?.[1]} hidden=${/hidden=(\d+)/.exec(m)?.[1]} ${/classes (.*)$/.exec(m)?.[1] ?? ''}`.trim());
    else if (m.startsWith('kept-settle lot=')) { if (!/twins=0/.test(m)) sig(lot, m.replace(LOT, '').replace(/^kept-settle /, 'kept-settle').trim()); }
    else if (m.startsWith('arch-twins lot=')) { const u = /unpaired (.*)$/.exec(m)?.[1]; if (u || /busy=[1-9]/.test(m)) sig(lot, `arch-twins ${m.replace(LOT, '').replace(/^arch-twins /, '').trim()}`, u?.split(',').map(c => 'unpaired:' + c).join(',')); }
    else if (m.startsWith('foreign lot=')) sig(lot, `foreign ${/objects=(\d+)/.exec(m)?.[1]}`, /classes (.*)$/.exec(m)?.[1]);
  }
  for (const [lot, s] of last) if (s) sig(lot, s);
  for (const l of rfl) for (const h of l.matchAll(/0x([0-9A-Fa-f]{1,16})/g)) if (paged.has(BigInt('0x' + h[1]).toString())) { d.routefails.push(l.slice(0, 300)); break; }
  return d;
}

export function render(world: string, d: Digest): string {
  const o: string[] = [`== ${world}: marked ${d.marked} lots, ${d.rows.size} lots with a signal`];
  for (const r of [...d.rows.values()].sort((a, b) => a.lot.localeCompare(b.lot))) o.push(`  ${r.lot}  ${r.signals.join(' | ')}`);
  for (const l of d.roundtrip) o.push(`  ${l}`);
  for (const l of d.summary) o.push(`  ${l}`);
  for (const l of d.routefails) o.push(`  routefail on a paged-in lot: ${l}`);
  if (d.refused.size) o.push(`  mark refusals: ${[...d.refused].sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ')}`);
  return o.join('\n');
}

export function classTable(ds: Map<string, Digest>): string {
  const t = new Map<string, Map<string, number>>();
  for (const [w, d] of ds) for (const r of d.rows.values()) for (const c of r.classes) { const m = t.get(c) ?? new Map(); m.set(w, (m.get(w) ?? 0) + 1); t.set(c, m); }
  const o = ['== differing classes (lots per world)'];
  for (const [c, m] of [...t].sort()) o.push(`  ${c.padEnd(40)} ${[...m].map(([w, n]) => `${w} ${n}`).join(', ')}`);
  return o.length > 1 ? o.join('\n') : o[0] + '\n  none named';
}

if (import.meta.url === `file:///${process.argv[1]?.replace(/\\/g, '/').replace(/^\//, '')}`) {
  if (process.argv.includes('--self-check')) {
    const sv = ['ts3fixes: cloudedborn: pagein lot=0x0908001F397A8970 why=fill rc=-7 ms=8.5 objects=-1 vanilla=16 worth=0 vanilla-worth=5377 census=none',
      'ts3fixes: cloudedborn: kept lot=0x0908001F397A8970 spawns=1 hidden=2 classes WeatherStone',
      'ts3fixes: cloudedborn: kept-settle lot=0x090800218A79BDF0 moved=1 stuck=0 twins=0',
      'ts3fixes: cloudedborn: pagein lot=0xF57B0023FE0B9190 why=must-load: near a household Sim rc=0 ms=13.4 passes=3 objects=2 vanilla=2 random=0 worth=5640 vanilla-worth=5640 census=equal',
      'ts3fixes: cloudedborn: roundtrip listed 17 equal 16 differs 1 pending 0 [0x0908001F397A8970 objects 15/16 census ab3f6ad7/ab3f6ad7]'];
    const d1 = digest(joinPieces(sv.join('\n')));
    assert.deepEqual([...d1.rows.keys()], ['0x0908001F397A8970'], 'only the lots with a signal get a row (equal pagein, twins=0 settle: none)');
    assert.match(d1.rows.get('0x0908001F397A8970')!.signals.join('|'), /kept spawns=1 hidden=2 WeatherStone.*pagein none rc=-7/);
    assert.match(d1.roundtrip[0], /differs 1 pending 0/);
    const ip = ['ts3fixes: cloudedborn: arch-twins lot=0x08F3005343EB3F30 arch=2 layer=5 dropped=2 busy=0',
      'ts3fixes: cloudedborn: arch-twins lot=0x08F30052D7B71A60 arch=3 layer=4 dropped=3 busy=0 unpaired Stairs@L1',   // §37 unpaired shape
      'ts3fixes: cloudedborn: mark blockers world IslaParadiso (every failing rule, lots) houseboat 10, a Sim is on the lot 25,',
      'ts3fixes: + ouseboat 10, pinned object Gangway 8',   // a continuation piece joins the line before it
      'ts3fixes: cloudedborn: refused lot=0x08F30052CF70AD60 objects=46 rules: pinned object | pins: rabbit hole,BikeRack',
      'ts3fixes: cloudedborn: refused lot=0x08F300519EC0E5D0 objects=0 rules: no objects',
      // new §37 lines (shape from CloudedBorn.cs; not yet in a game log)
      'ts3fixes: cloudedborn: roundtrip-diff lot=0x08F3005343EB3F30 objects 113/105 diff extra Stairsx2 leveldiff +Stairs@L1 x2,-Mailbox@L0',
      'ts3fixes: cloudedborn: differs lot=0x08F30052956C2A80 rc=0 objects=56/57 census 29a6b994/29a6b994 worth 1/1 random=0 diff none leveldiff +WeatherStone@L0 classes A,B',
      'ts3fixes: clouded summary: world=IslaParadiso lots=24 equal=22 differs=2 pending=0 kept=1 hidden=2 twins=0 unpaired=1 classes=+Stairs@L1 x2,-Mailbox@L0 x1'];
    const lines = joinPieces(ip.join('\n'));
    assert.equal(lines.filter(x => x.includes('mark blockers'))[0].endsWith('ouseboat 10, pinned object Gangway 8'), true);
    const d2 = digest(lines);
    assert.deepEqual([...d2.rows.keys()].sort(), ['0x08F30052956C2A80', '0x08F30052D7B71A60', '0x08F3005343EB3F30'], 'the plain arch-twins line (no unpaired, busy=0) gets no row');
    assert.deepEqual(d2.rows.get('0x08F3005343EB3F30')!.classes, ['+Stairs@L1', '-Mailbox@L0']);
    assert.equal(d2.marked, 0); assert.equal(d2.refused.get('pinned object'), 1); assert.equal(d2.refused.get('no objects'), 1);
    assert.match(d2.summary[0], /^clouded summary: world=IslaParadiso lots=24 /);
    const d3 = digest(joinPieces(['ts3fixes: cloudedborn: pagein lot=0x0908001F397A8970 why=fill rc=0 ms=1 objects=3 vanilla=3 census=equal', 'ts3fixes: routefail job: lot 0x908001F397A8970 Sim x', 'ts3fixes: routefail job: lot 0x1 Sim y'].join('\n')));
    assert.equal(d3.routefails.length, 1); assert.match(render('x', d3), /routefail on a paged-in lot: routefail job: lot 0x908001F397A8970/);
    const t = classTable(new Map([['sv', d1], ['ip', d2]]));
    assert.match(t, /\+Stairs@L1 +ip 1/); assert.match(render('ip', d2), /== ip: marked 0 lots, 3 lots with a signal/);
    assert.match(classTable(new Map([['sv', d1]])), /none named/);
    console.log('clouded-digest self-check: PASS');
    process.exit(0);
  }
  const dir = process.argv[2], pfx = process.argv[process.argv.indexOf('--prefix') + 1];
  if (!dir || dir.startsWith('--')) { console.error('usage: clouded-digest.ts <job log dir> [--prefix <queue>] | --self-check'); process.exit(2); }
  const ds = new Map<string, Digest>();
  for (const f of readdirSync(dir).filter(x => x.endsWith('ts3native.log') && (!pfx || x.startsWith(pfx))).sort()) {
    const w = /-(sv|bp|ip)-clouded/.exec(f)?.[1] ?? f;
    ds.set(w, digest(joinPieces(readFileSync(join(dir, f), 'utf8'))));
    console.log(render(w, ds.get(w)!));
  }
  console.log(classTable(ds));
}
