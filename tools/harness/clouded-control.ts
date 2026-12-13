// Never-clouded control test (docs/2017): compares each lot's time-driven state after the same steps with clouding off (A, vanilla
// load, [Clouded] Born=0) and on (B, born lots held out for sim days, then paged in with catch-up). Reads the `clockstate:` lines
// that Fixes.CloudedControlDump writes (repro clouded-control-sv, queue clouded-control-1213a).
//   node tools/harness/clouded-control.ts <A.log> <B.log> [<A2.log>] [--json]
//   node tools/harness/clouded-control.ts --self-check
// A2 = a second vanilla run: a B-vs-A difference counts only past the A-vs-A2 spread on that lot, so autonomy noise drops out.
// Systematic = one class (or plant growth state) off in the same direction on 3 or more lots: drift from catch-up, not noise.
// Lots out (clouded) at either dump are not compared. Reads only. Exit 1: a log has no `clockstate: done` line.
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';

type Lot = { out: boolean; objs: number; plants: number; water: number; counts: Map<string, number> };
type Dump = { done: boolean; lots: Map<string, Lot> };
type Diff = { lot: string; key: string; a: number; b: number; noise: number };

export function parse(text: string): Dump {
  const lots = new Map<string, Lot>();
  let done = false;
  const get = (id: string) => {
    let l = lots.get(id);
    if (!l) lots.set(id, l = { out: false, objs: 0, plants: 0, water: 0, counts: new Map() });
    return l;
  };
  for (const line of text.split(/\r?\n/)) {
    if (/clockstate: done lots=\d+/.test(line)) done = true;
    const m = /clockstate: lot=(0x[0-9A-F]{16}) (.*)$/.exec(line);
    if (!m) continue;
    const l = get(m[1]), rest = m[2];
    if (rest === 'out=1') { l.out = true; continue; }
    const head = /^objs=(\d+) plants=(\d+) growth=(\S+) water=([\d.]+)$/.exec(rest);
    if (head) {
      l.objs = +head[1]; l.plants = +head[2]; l.water = +head[4];
      if (head[3] !== '-') for (const kv of head[3].split(',')) { const [k, v] = kv.split(':'); l.counts.set('growth:' + k, +v); }
      continue;
    }
    const cls = /^classes\[\d+\]=(\S+)$/.exec(rest);
    if (cls && cls[1] !== '-') for (const kv of cls[1].split(',')) { const [k, v] = kv.split(':'); l.counts.set(k, (l.counts.get(k) ?? 0) + +v); }
  }
  return { done, lots };
}

export function compare(a: Dump, b: Dump, a2?: Dump) {
  const diffs: Diff[] = [];
  let compared = 0, skipped = 0;
  for (const [id, la] of a.lots) {
    const lb = b.lots.get(id), ln = a2?.lots.get(id);
    if (!lb || la.out || lb.out || (ln && ln.out)) { skipped++; continue; }
    compared++;
    const keys = new Set([...la.counts.keys(), ...lb.counts.keys()]);
    for (const k of keys) {
      const va = la.counts.get(k) ?? 0, vb = lb.counts.get(k) ?? 0;
      const noise = ln ? Math.abs((ln.counts.get(k) ?? 0) - va) : 0;
      if (Math.abs(vb - va) > noise) diffs.push({ lot: id, key: k, a: va, b: vb, noise });
    }
    const wn = ln ? Math.abs(ln.water - la.water) : 0;
    if (la.plants > 0 && Math.abs(lb.water - la.water) > Math.max(0.15, wn)) diffs.push({ lot: id, key: 'water(avg)', a: la.water, b: lb.water, noise: wn });
  }
  // per key: lots where B is above A, lots where B is below A
  const byKey = new Map<string, { up: number; down: number; sum: number }>();
  for (const d of diffs) {
    const s = byKey.get(d.key) ?? { up: 0, down: 0, sum: 0 };
    if (d.b > d.a) s.up++; else s.down++;
    s.sum += d.b - d.a;
    byKey.set(d.key, s);
  }
  const systematic = [...byKey].filter(([, s]) => Math.max(s.up, s.down) >= 3 && Math.min(s.up, s.down) <= Math.max(s.up, s.down) / 4)
    .sort((x, y) => Math.max(y[1].up, y[1].down) - Math.max(x[1].up, x[1].down))
    .map(([key, s]) => ({ key, lots: Math.max(s.up, s.down), dir: s.up > s.down ? 'B more' : 'B less', sum: +s.sum.toFixed(2) }));
  return { compared, skipped, diffs, systematic };
}

function main(argv: string[]) {
  if (argv.includes('--self-check')) return selfCheck();
  const files = argv.filter(x => !x.startsWith('--'));
  if (files.length < 2) { console.error('usage: clouded-control.ts <A.log> <B.log> [<A2.log>] [--json]'); return 2; }
  const dumps = files.map(f => parse(readFileSync(f, 'utf8')));
  const bad = files.filter((_, i) => !dumps[i].done);
  if (bad.length) { console.error('no clockstate dump in: ' + bad.join(', ')); return 1; }
  const r = compare(dumps[0], dumps[1], dumps[2]);
  if (argv.includes('--json')) { console.log(JSON.stringify(r, null, 1)); return 0; }
  console.log(`clouded-control: lots compared=${r.compared} skipped=${r.skipped} diffs=${r.diffs.length}${dumps[2] ? ' (past the A-vs-A2 spread)' : ' (no A2: no noise floor)'}`);
  console.log(r.systematic.length ? 'systematic (same direction on 3+ lots):' : 'systematic: none');
  for (const s of r.systematic) console.log(`  ${s.key}: ${s.dir} on ${s.lots} lots, total ${s.sum}`);
  for (const d of r.diffs) console.log(`  lot=${d.lot} ${d.key} A=${d.a} B=${d.b} noise=${d.noise}`);
  return 0;
}

function selfCheck() {
  const lot = (id: string, objs: number, growth: string, water: string, classes: string) =>
    `ts3fixes: clockstate: lot=${id} objs=${objs} plants=1 growth=${growth} water=${water}\nts3fixes: clockstate: lot=${id} classes[0]=${classes}\n`;
  const ids = ['0x00000000000000A1', '0x00000000000000A2', '0x00000000000000A3', '0x00000000000000A4'];
  const A = ids.map(i => lot(i, 5, 'Growing:1', '0.50', 'Chair:2,Plant:1,TrashPile:1')).join('') + 'clockstate: done lots=4 out=0 lines=8\n';
  const B = ids.map((i, n) => lot(i, 4, n < 3 ? 'Mature:1' : 'Growing:1', '0.52', 'Chair:2,Plant:1')).join('') + 'clockstate: done lots=4 out=0 lines=8\n';
  const a = parse(A), b = parse(B);
  assert.ok(a.done && a.lots.size === 4 && a.lots.get(ids[0])!.counts.get('TrashPile') === 1);
  const r = compare(a, b);
  assert.equal(r.compared, 4);
  assert.deepEqual(r.systematic.map(s => s.key).sort(), ['TrashPile', 'growth:Growing', 'growth:Mature'], 'TrashPile gone on 4 lots, 3 plants ahead');
  assert.ok(!r.diffs.some(d => d.key === 'water(avg)'), 'water within 0.15');
  // A2 with the same TrashPile spread: no longer a difference
  const A2 = B.replace(/Mature:1/g, 'Growing:1');
  const r2 = compare(a, b, parse(A2));
  assert.ok(!r2.diffs.some(d => d.key === 'TrashPile'), 'vanilla spread covers it');
  assert.ok(r2.systematic.some(s => s.key === 'growth:Mature'), 'growth still past the spread');
  // an out lot is skipped; a log without the done line is not a dump
  const out = parse(A.replace(`clockstate: lot=${ids[0]} objs=5`, `clockstate: lot=${ids[0]} out=1\nx objs=5`));
  assert.equal(compare(out, b).skipped, 1);
  assert.equal(parse('nothing').done, false);
  assert.equal(parse(`clockstate: lot=${ids[0]} classes[0]=-\n`).lots.get(ids[0])!.counts.size, 0);
  console.log('clouded-control self-check ok');
  return 0;
}

if (import.meta.main) process.exitCode = main(process.argv.slice(2));
