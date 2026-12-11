// docs/384 §7 M0: reads the "pagein-cost" lines of ts3native.log copies (ts3fixes kCloudedPageInCost + [Clouded] PageInCost=1),
// prints a per-lot table (mean and max per step, per path born / recloud) and answers docs/384 §5.4: does the page-in work fit
// in the 5 s edge wait at a per-frame budget of 10 and 35 ms, with the game running (f0 = the live frame from the run's lines).
//   node tools/harness/pagein-cost.ts <log or folder> [...] [--f0 <ms>] [--cap <ms>] [--budgets 10,35]
//   node tools/harness/pagein-cost.ts --self-check
// Folders are searched for ts3native*.log. Model (docs/384 §5.2): sliced work S runs at b ms per frame between live frames of
// f0 ms, so it takes S * (f0 + b) / b ms; the native load call (open + script-read + create + drain) cannot be sliced before
// L1 (docs/384 §0), so it is one frame of f0 + load. work = total + init-work (EA's script init in the frames after the load,
// over f0). fitP1 = load frame + the rest sliced; fitL1 = all of it sliced (native create loop ported).
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

export type CostLine = Record<string, number> & { lot: string; path: string };
const NUM_KEYS = ['objects', 'open', 'script-read', 'create', 'drain', 'init-frames', 'init-ms', 'checks', 'finish', 'census', 'catchup', 'tail',
  'frame-max', 'over16', 'total', 'f0', 'init-work', 'names-scene', 'checks-max', 'passes', 'pagein', 'act', 'act-n'] as const;
const LINE_RE = /pagein-cost lot=(0x[0-9A-F]{16}) (.*)$/;

export function parseLine(s: string): CostLine | null {
  const m = LINE_RE.exec(s);
  if (!m) return null;
  const kv: Record<string, string> = {};
  for (const t of m[2].trim().split(/\s+/)) { const i = t.indexOf('='); if (i > 0) kv[t.slice(0, i)] = t.slice(i + 1); }
  if (kv.path !== 'born' && kv.path !== 'recloud') return null;
  const out = { lot: m[1], path: kv.path } as CostLine;
  for (const k of NUM_KEYS) { const v = Number(kv[k]); (out as any)[k] = kv[k] === undefined || !Number.isFinite(v) ? NaN : v; }
  return out;
}

// the native load call: one indivisible frame before L1 (-1 = native timers off: the whole PageIn call stands in)
export const loadMs = (l: CostLine) => l.open >= 0 && l['script-read'] >= 0 ? l.open + l['script-read'] + l.create + l.drain : l.pagein;
export const workMs = (l: CostLine) => l.total + (Number.isFinite(l['init-work']) ? l['init-work'] : 0);
// wall time of the work at budget b per live frame of f0 ms; sliceAll = every piece sliced (L1), else the load is one frame
export function wallMs(work: number, load: number, f0: number, b: number, sliceAll: boolean): number {
  const sliced = sliceAll ? work : Math.max(0, work - load);
  return (sliceAll ? 0 : f0 + load) + sliced * (f0 + b) / b;
}
const median = (a: number[]) => { const s = a.filter(Number.isFinite).sort((x, y) => x - y); return s.length ? s[s.length >> 1] : NaN; };
const mean = (a: number[]) => { const s = a.filter(Number.isFinite); return s.length ? s.reduce((x, y) => x + y, 0) / s.length : NaN; };
const max = (a: number[]) => { const s = a.filter(Number.isFinite); return s.length ? Math.max(...s) : NaN; };
const f1 = (v: number) => Number.isFinite(v) ? v.toFixed(1) : '-';

export function report(lines: CostLine[], opt: { f0?: number; cap?: number; budgets?: number[] } = {}): string {
  const cap = opt.cap ?? 5000, budgets = opt.budgets ?? [10, 35];
  const f0 = opt.f0 ?? median(lines.map(l => l.f0).filter(v => v > 0));
  const groups = new Map<string, CostLine[]>();
  for (const l of lines) { const k = `${l.lot} ${l.path}`; groups.set(k, [...(groups.get(k) ?? []), l]); }
  const out: string[] = [];
  const steps = ['open', 'script-read', 'create', 'drain', 'init-ms', 'init-work', 'checks', 'finish', 'census', 'catchup', 'tail', 'total', 'frame-max', 'over16'];
  out.push(`pagein-cost: ${lines.length} lines, ${groups.size} lot/path groups, f0 ${f1(f0)} ms${opt.f0 === undefined ? ' (median of the lines)' : ' (--f0)'}, cap ${cap} ms`);
  out.push(['lot', 'path', 'n', 'objects', ...steps.map(s => `${s} mean/max`)].join(' | '));
  for (const [k, g] of groups) {
    const [lot, path] = k.split(' ');
    out.push([lot, path, g.length, String(max(g.map(l => l.objects))), ...steps.map(s => `${f1(mean(g.map(l => l[s])))}/${f1(max(g.map(l => l[s])))}`)].join(' | '));
  }
  out.push('');
  out.push(['lot', 'path', 'work max', 'load max', ...budgets.flatMap(b => [`b=${b} P1 s`, `b=${b} L1 s`, `b=${b} fits`])].join(' | '));
  for (const [k, g] of groups) {
    const [lot, path] = k.split(' ');
    const w = max(g.map(workMs)), ld = max(g.map(loadMs));
    const cells = budgets.flatMap(b => {
      const p1 = wallMs(w, ld, f0, b, false), l1 = wallMs(w, ld, f0, b, true);
      return [(p1 / 1000).toFixed(2), (l1 / 1000).toFixed(2), `P1 ${p1 <= cap ? 'yes' : 'no'}, L1 ${l1 <= cap ? 'yes' : 'no'}`];
    });
    out.push([lot, path, f1(w), f1(ld), ...cells].join(' | '));
  }
  return out.join('\n');
}

// recloud sliced summary (docs/384 §4.1 r2j, LOG ONLY): worst max-slice-ms / max-absorb-ms per log, no pass/fail
export function sliceMax(text: string): { n: number; slice: number; absorb: number } {
  let n = 0, slice = 0, absorb = 0;
  for (const l of text.split(/\r?\n/)) {
    if (!/ts3fixes: recloud: sliced lot=0x[0-9A-F]{16} /.test(l)) continue;
    n++; slice = Math.max(slice, Number(/ max-slice-ms=([0-9.]+)/.exec(l)?.[1] ?? 0)); absorb = Math.max(absorb, Number(/ max-absorb-ms=([0-9.]+)/.exec(l)?.[1] ?? 0));
  }
  return { n, slice, absorb };
}

function logs(p: string): string[] {
  const st = statSync(p);
  if (!st.isDirectory()) return [p];
  return readdirSync(p, { recursive: true, withFileTypes: true })
    .filter(d => d.isFile() && /^ts3native.*\.log$/i.test(d.name)).map(d => join(d.parentPath, d.name));
}

function selfCheck(): void {
  const mk = (lot: string, path: string, extra = '') => `ts3fixes: pagein-cost lot=${lot} objects=726 path=${path} open=1.00 script-read=50.00 create=100.00 drain=30.00 init-frames=3 init-ms=90.00 checks=10.00 finish=40.00 census=20.00 catchup=5.00 tail=1.00 frame-max=200.00 over16=4 total=400.00 f0=25.00 init-work=100.00 names-scene=3.00 ea-script=170.00 checks-max=5.00 passes=4 pagein=320.00 act=9.00 act-n=700${extra}`;
  const a = parseLine(mk('0x7D6F001A00D62480', 'recloud'))!;
  console.assert(a && a.lot === '0x7D6F001A00D62480' && a.path === 'recloud' && a.create === 100 && a['init-work'] === 100 && a['act-n'] === 700, 'parse');
  console.assert(parseLine(mk('0x7D6F001A00D62480', 'other')) === null, 'unknown path refused');
  console.assert(parseLine('ts3fixes: recloud in lot=0x7D6F001A00D62480 census=equal') === null, 'other lines refused');
  console.assert(parseLine('ts3fixes: pagein-cost: act lot=0x7D6F001A00D62480 threw X') === null, 'act error line refused');
  console.assert(loadMs(a) === 181 && workMs(a) === 500, 'load and work');
  const off = parseLine(mk('0x37020057BB38CB80', 'born').replace('open=1.00 script-read=50.00', 'open=-1.00 script-read=-1.00'))!;
  console.assert(loadMs(off) === 320, 'native timers off: the PageIn call stands in');
  // 500 ms of work, load 181: P1 at b=35, f0=25 -> 206 + 319 * 60/35 = 752.86 ms; L1 -> 500 * 60/35 = 857.14 ms
  console.assert(Math.abs(wallMs(500, 181, 25, 35, false) - 752.857) < 0.01, 'P1 wall');
  console.assert(Math.abs(wallMs(500, 181, 25, 35, true) - 857.143) < 0.01, 'L1 wall');
  console.assert(Math.abs(wallMs(500, 181, 25, 10, false) - 1322.5) < 0.01, 'P1 wall b=10');
  // L1 - P1 = f0 * (load / b - 1): with the load longer than b, slicing it too costs wall time (it buys short frames, not speed)
  const r = report([a, parseLine(mk('0x7D6F001A00D62480', 'recloud').replace('total=400.00', 'total=9000.00'))!, off]);
  console.assert(/f0 25\.0 ms \(median/.test(r), 'f0 from the lines');
  console.assert(/0x7D6F001A00D62480 \| recloud \| 2 \| 726 /.test(r), 'group row with n');
  console.assert(/0x7D6F001A00D62480 \| recloud \| 9100\.0 \| 181\.0 \| .* \| P1 no, L1 no /.test(r), 'too much work: no');
  console.assert(/0x37020057BB38CB80 \| born \| 500\.0 \| 320\.0 \| [0-9.]+ \| [0-9.]+ \| P1 yes, L1 yes/.test(r), 'small lot fits at b=10');
  console.assert(/f0 16\.0 ms \(--f0\)/.test(report([a], { f0: 16 })), 'f0 override');
  const sm = sliceMax('ts3fixes: recloud: sliced lot=0x7D6F001A00D62480 ticks=9 max-slice-ms=16.4 max-absorb-ms=15.1 budget-ms=10\nts3fixes: recloud: sliced lot=0x7D6F001A00D62480 ticks=2 max-slice-ms=9.6 budget-ms=10\nother');
  console.assert(sm.n === 2 && sm.slice === 16.4 && sm.absorb === 15.1, 'sliceMax');
  console.log('pagein-cost self-check ok');
}

if (import.meta.main ?? process.argv[1]?.endsWith('pagein-cost.ts')) {
  const args = process.argv.slice(2);
  if (args.includes('--self-check')) { selfCheck(); process.exit(0); }
  const opt: { f0?: number; cap?: number; budgets?: number[] } = {};
  const files: string[] = [];
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--f0') opt.f0 = Number(args[++i]);
    else if (args[i] === '--cap') opt.cap = Number(args[++i]);
    else if (args[i] === '--budgets') opt.budgets = args[++i].split(',').map(Number);
    else files.push(...logs(args[i]));
  }
  if (!files.length) { console.error('usage: node tools/harness/pagein-cost.ts <log or folder> [...] [--f0 ms] [--cap ms] [--budgets 10,35] | --self-check'); process.exit(2); }
  for (const f of files) { const s = sliceMax(readFileSync(f, 'utf8')); if (s.n) console.log(`sliced: ${f}: ${s.n} summaries, max-slice-ms ${s.slice.toFixed(1)}, max-absorb-ms ${s.absorb.toFixed(1)} (log only)`); }
  const lines = files.flatMap(f => readFileSync(f, 'utf8').split(/\r?\n/).map(parseLine).filter((l): l is CostLine => l !== null));
  if (!lines.length) { console.error(`pagein-cost: no pagein-cost lines in ${files.length} log(s)`); process.exit(1); }
  console.log(report(lines, opt));
}
