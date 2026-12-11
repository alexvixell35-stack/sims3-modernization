// DT-2 (docs/921 §8, docs/340 §6.3, docs/345 D7): compare the [Diag] FarTrace hour lines of two runs of one rewind snapshot.
// Line (ts3fixes farsimtrace, FarSimRecord.HourHash): "ts3fixes: fartrace hour=H lines=N trace=X inputs=Y late=L"; each log's
// last shadow session counts (after its last "farsim: shadow on" line: a job after a rewind may carry the job before it).
// Per hour in both runs: equal inputs hash = the machine got the same inputs, so trace and line count must be equal too (else
// the machine is not replayable: FAIL); inputs differ = not compared (EA's own run is timing dependent, docs/341 §0, and from
// that hour on the inputs hash differs for good).
//   FAIL   an hour with equal inputs and another trace or count, a late line, or a gap in a run's hours
//   HOLLOW no hour compared (the inputs differ from the first common hour: the in-game replay mode is needed, docs/921 §8.4)
//   PASS   every compared hour equal
//   node tools/harness/fartrace-pair.ts <run 1 ts3native.log> <run 2 ts3native.log>   exit 0 PASS, 1 FAIL, 2 usage, 3 HOLLOW
//   node tools/harness/fartrace-pair.ts --self-check
import { readFileSync } from 'node:fs';

export const LINE = /fartrace hour=(\d+) lines=(\d+) trace=([0-9a-f]{16}) inputs=([0-9a-f]{16}) late=(\d+)$/;
const START = /farsim: shadow on \(docs\/345\)/;
type Hour = { hour: number; lines: number; trace: string; inputs: string; late: number };

export function hours(text: string): Hour[] {
  const all = text.split(/\r?\n/);
  let from = 0;
  all.forEach((l, i) => { if (START.test(l)) from = i; });
  const out: Hour[] = [];
  for (const l of all.slice(from)) {
    const m = LINE.exec(l);
    if (m) out.push({ hour: +m[1], lines: +m[2], trace: m[3], inputs: m[4], late: +m[5] });
  }
  return out;
}

export function compare(a: Hour[], b: Hour[]): { verdict: 'PASS' | 'FAIL' | 'HOLLOW'; compared: number; notes: string[] } {
  const notes: string[] = [];
  for (const [n, r] of [['run 1', a], ['run 2', b]] as const) {
    r.forEach((h, i) => { if (i && h.hour !== r[i - 1].hour + 1) notes.push(`${n}: hour ${r[i - 1].hour} then ${h.hour} (gap)`); });
    const late = r.find(h => h.late > 0);
    if (late) notes.push(`${n}: late=${late.late} at hour ${late.hour} (a trace line came more than a sim day after its tick)`);
  }
  const bh = new Map(b.map(h => [h.hour, h]));
  let compared = 0, differ = 0, firstDiff = -1;
  for (const x of a) {
    const y = bh.get(x.hour);
    if (!y) continue;
    if (x.inputs !== y.inputs) { differ++; if (firstDiff < 0) firstDiff = x.hour; continue; }
    compared++;
    if (x.trace !== y.trace || x.lines !== y.lines) notes.push(`hour ${x.hour}: same inputs ${x.inputs}, trace ${x.trace} (${x.lines} lines) vs ${y.trace} (${y.lines} lines)`);
  }
  notes.push(`${a.length} / ${b.length} hour lines, ${compared} hours compared, ${differ} with other inputs${firstDiff >= 0 ? ` (first: hour ${firstDiff})` : ''}`);
  return { verdict: notes.length > 1 ? 'FAIL' : compared ? 'PASS' : 'HOLLOW', compared, notes };
}

function selfCheck(): number {
  const line = (h: number, n: number, tr: bigint, inp: bigint, late = 0) =>
    `ts3fixes: fartrace hour=${h} lines=${n} trace=${tr.toString(16).padStart(16, '0')} inputs=${inp.toString(16).padStart(16, '0')} late=${late}`;
  const head = 'ts3fixes: farsim: shadow on (docs/345), model v1, seed 2aebc8589dd9f080, work 1 venue 1 visit 1 drift 1, R_live 150 R_far 450 m, pass 5 min; compare only, nothing is parked, moved, held or written';
  const run = (f: (h: number) => string) => [head, ...Array.from({ length: 12 }, (_, i) => f(400 + i))].join('\r\n');
  const base = (h: number) => line(h, h % 5, 0x5b19bf2ce8828ce4n ^ BigInt(h), 0xabcn * BigInt(h));
  let fail = 0;
  const ok = (c: boolean, what: string) => { if (!c) { fail++; console.log(`FAIL ${what}`); } };
  const v = (a: string, b: string) => compare(hours(a), hours(b));
  // regex against the exact format string of FarSimRecord.HourHash.Next (and lines it must not take)
  ok(LINE.test(base(1)) && LINE.test('[12:00:01] ts3fixes: fartrace hour=0 lines=0 trace=0000000000000000 inputs=e220a8397b1dcdaf late=0'), 'regex matches the HourHash line');
  for (const bad of ['ts3fixes: fartrace hour=x lines=0 trace=0000000000000000 inputs=0000000000000000 late=0', 'ts3fixes: fartrace hour=1 lines=0 trace=00000000 inputs=0000000000000000 late=0',
    'ts3fixes: farrec E 1834100 7215113988226514 40 5 2 0', 'ts3fixes: fartrace hour=1 lines=2 trace=0000000000000000 inputs=0000000000000000 late=0 extra'])
    ok(!LINE.test(bad), `regex refuses: ${bad}`);
  const A = run(base);
  ok(v(A, A).verdict === 'PASS' && v(A, A).compared === 12, 'same lines: PASS, 12 hours compared');
  // mutation: one hour's trace hash changes while its inputs stay (an order- or time-dependent machine)
  const mut = run(h => h === 405 ? base(h).replace(/trace=\w+/, 'trace=0000000000000001') : base(h));
  ok(v(A, mut).verdict === 'FAIL' && v(A, mut).notes.some(n => /^hour 405: same inputs/.test(n)), 'mutant: another trace with the same inputs is a FAIL at hour 405');
  ok(v(A, run(h => h === 407 ? base(h).replace(/lines=\d+/, 'lines=99') : base(h))).verdict === 'FAIL', 'another line count with the same inputs is a FAIL');
  const late = v(A, run(h => base(h).replace(/late=0/, h >= 409 ? 'late=1' : 'late=0')));
  ok(late.verdict === 'FAIL' && late.notes.some(n => /late=1 at hour 409/.test(n)), 'a late line is a FAIL');
  const tail = v(A, run(h => h >= 407 ? line(h, 7, 1n, 0xfeedn + BigInt(h)) : base(h)));
  ok(tail.verdict === 'PASS' && tail.compared === 7, `inputs differ from hour 407: hours 400-406 compared, PASS (${tail.compared})`);
  const hollow = v(A, run(h => line(h, h % 5, 1n, 0xfeedn + BigInt(h))));
  ok(hollow.verdict === 'HOLLOW' && hollow.compared === 0, 'inputs differ from the first hour: HOLLOW');
  ok(v(A, run(h => h === 404 ? 'ts3fixes: something else' : base(h))).verdict === 'FAIL', 'a gap in run 2 is a FAIL');
  const two = [run(h => line(h, 1, 9n, 9n)), A].join('\r\n');
  ok(v(two, A).verdict === 'PASS' && hours(two).length === 12, 'a log with two shadow sessions: the last one counts');
  ok(v(A, A.split('\r\n').slice(0, 7).join('\n')).compared === 6, 'run 2 shorter (LF lines): only common hours compared');
  console.log(`fartrace-pair self-check: ${fail ? `${fail} FAIL` : 'PASS'}`);
  return fail ? 1 : 0;
}

const args = process.argv.slice(2);
if (args[0] === '--self-check') process.exit(selfCheck());
if (args.length !== 2) { console.log('usage: node tools/harness/fartrace-pair.ts <run 1 ts3native.log> <run 2 ts3native.log> | --self-check'); process.exit(2); }
let r;
try { r = compare(hours(readFileSync(args[0], 'latin1')), hours(readFileSync(args[1], 'latin1'))); } catch (e: any) { console.log(`fartrace-pair: ${e.message}`); process.exit(2); }
for (const n of r.notes) console.log(`fartrace-pair: ${n}`);
console.log(`fartrace-pair: ${r.verdict}`);
process.exit(r.verdict === 'PASS' ? 0 : r.verdict === 'FAIL' ? 1 : 3);
