// hotcall-join.ts (docs/960, docs/901 B4 step 3): joins a hotcallcensus result (reflect_call Ts3Fixes.Fixes.HotCallCheck
// result, saved to a file) with docs/872's AP table (docs/data/world-loop-scaling.csv) and the docs/356 world-query census
// (docs/data/world-query-census.csv), by Class.Method of the first managed caller (the GlobalFunctions FindGoodLocation*
// helper is the "via" part of the key, not the caller).
//   node tools/harness/hotcall-join.ts <hcc-result.txt> [--top 30] [--md]
// Output: one row per caller (top by total and by max, merged), with: in 872 (row key) | in 356 only | not covered.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const args = process.argv.slice(2);
if (args.includes('--self-check')) {
  const fx = '{"result":"hotcallcensus: x\\nhcc 795 | 15345 | 464 | 97 | 18 | FGL FindGoodLocation | Ts3Fixes.Fixes.SafeSpotBody [visit] < Ts3Fixes.Fixes.SafeSpot\\nhcc 384 | 1206 | 19 | 0 | QGO Sim StuckWatchdog.Simulate\\nhcc 384 | 1206 | 19 | 0 | QGO Sim StuckWatchdog.Simulate"}';
  const r = parseHcc(fx);
  const ok = r.length === 2 && r[0].via === 'FindGoodLocation' && r[0].fails === 18 && r[0].caller2 === 'Ts3Fixes.Fixes.SafeSpot'
    && r[1].kind === 'QGO' && r[1].fails === -1 && r[1].caller === 'StuckWatchdog.Simulate' && r[1].caller2 === ''
    && classMethod('Abstracts.RabbitHole.GetRabbitHolesOfType') === 'RabbitHole.GetRabbitHolesOfType';
  console.log(ok ? 'hotcall-join self-check ok' : 'hotcall-join self-check FAILED ' + JSON.stringify(r));
  process.exit(ok ? 0 : 1);
}
const file = args.find((a) => !a.startsWith('--'));
if (!file) { console.error('usage: hotcall-join.ts <hcc-result.txt> [--top N] [--md]'); process.exit(2); }
const ti = args.indexOf('--top');
const top = ti >= 0 ? Number(args[ti + 1]) : 30;
const md = args.includes('--md');

export interface HccRow { calls: number; totalMs: number; maxMs: number; slow: number; fails: number; key: string; kind: string; via: string; caller: string; caller2: string }

// "hcc calls | total | max | slow | KIND [Type] [via | ]caller < caller2"
export function parseHcc(text: string): HccRow[] {
  const out = new Map<string, HccRow>();
  for (const raw of text.replace(/\\n/g, '\n').split('\n')) {
    const m = raw.replace(/"\}\s*$/, '').match(/^hcc (\d+) \| (\d+) \| (\d+) \| (\d+) \| (?:(\d+) \| )?(.+?)\s*$/);
    if (!m) continue;
    const key = m[6];
    if (out.has(key)) continue;
    const kind = key.startsWith('FGL') ? 'FGL' : 'QGO';
    let rest = key.replace(/^FGL /, '').replace(/^QGO \S+ /, '');
    let via = '';
    const bar = rest.indexOf(' | ');
    if (bar >= 0) { via = rest.slice(0, bar); rest = rest.slice(bar + 3); }
    const [caller, caller2 = ''] = rest.split(' < ');
    out.set(key, { calls: +m[1], totalMs: +m[2], maxMs: +m[3], slow: +m[4], fails: m[5] === undefined ? -1 : +m[5], key, kind, via, caller, caller2 });
  }
  return [...out.values()];
}

// Class.Method of a frame name ("Abstracts.RabbitHole.GetRabbitHolesOfType" -> "RabbitHole.GetRabbitHolesOfType")
export function classMethod(frame: string): string {
  const p = frame.split('.');
  return p.length >= 2 ? p[p.length - 2] + '.' + p[p.length - 1] : frame;
}

function csvKeys(path: string, pick: (cols: string[], head: string[]) => string): Map<string, string> {
  const keys = new Map<string, string>();
  const lines = readFileSync(path, 'utf8').split('\n');
  const head = lines[0].split(',');
  for (const l of lines.slice(1)) {
    if (!l.trim()) continue;
    const cols = l.split(',');
    const k = pick(cols, head);
    if (k && !keys.has(k)) keys.set(k, cols[0]);
  }
  return keys;
}

const ap872 = csvKeys(join(root, 'docs/data/world-loop-scaling.csv'), (c) => c[0].split('|')[0]);
const q356 = csvKeys(join(root, 'docs/data/world-query-census.csv'), (c, h) => c[h.indexOf('class')] + '.' + c[h.indexOf('method')]);

function cover(r: HccRow): string {
  for (const f of [r.caller, r.caller2]) {
    const k = classMethod(f);
    if (ap872.has(k)) return '872: ' + ap872.get(k);
  }
  for (const f of [r.caller, r.caller2]) {
    const k = classMethod(f);
    if (q356.has(k)) return '356 only: ' + k;
  }
  // our pass-through hooks rename the class (CcStatic.GetRabbitHolesOfType is EA's RabbitHole.GetRabbitHolesOfType):
  // a method name that names exactly one docs/872 row counts as that row
  for (const f of [r.caller, r.caller2]) {
    const m = f.split('.').pop() ?? '';
    const hits = [...ap872.keys()].filter((k) => k.endsWith('.' + m));
    if (hits.length === 1) return '872 (by method): ' + ap872.get(hits[0]);
  }
  return 'not covered';
}

const rows = parseHcc(readFileSync(file, 'utf8'));
const byTotal = [...rows].sort((a, b) => b.totalMs - a.totalMs).slice(0, top);
const byMax = [...rows].sort((a, b) => b.maxMs - a.maxMs).slice(0, top);
const merged = [...new Map([...byTotal, ...byMax].map((r) => [r.key, r])).values()].sort((a, b) => b.totalMs - a.totalMs);
if (md) {
  console.log('| # | call | via | caller < caller2 | calls | total ms | max ms | >= 50 ms | failed | docs/872 |');
  console.log('|---:|---|---|---|---:|---:|---:|---:|---:|---|');
} else console.log('# call | via | caller < caller2 | calls | total ms | max ms | >=50ms | failed | coverage');
merged.forEach((r, i) => {
  const kind = r.kind === 'QGO' ? 'GetObjects<' + (r.key.split(' ')[1] ?? '?') + '>' : 'FindGoodLocation';
  const cells = [String(i + 1), kind, r.via || '-', '`' + r.caller + (r.caller2 ? ' < ' + r.caller2 : '') + '`', r.calls, r.totalMs, r.maxMs, r.slow, r.fails < 0 ? '-' : r.fails, cover(r)];
  console.log(md ? '| ' + cells.join(' | ') + ' |' : cells.join(' | '));
});
