// What a sim-frame jitter buffer would hide of the visible Sim freezes (docs/908). Reads only; never talks to the game.
//   node tools/harness/jitter-sim.ts [--k 2,3,4,6,8] [--d 25,50,100,150,250] [--worlds sv,bp,tbpro,ip] <tag or tag prefix> [...]
//   node tools/harness/jitter-sim.ts --self-check
// Replays each run's sim-to-render publishes against a 60 fps render clock under three rules:
//   today     docs/41 P1/S3: the ring keeps the newest 2 frames, render time += dt clamped to [second newest, newest];
//   fixed D   render time = now - D, never past the newest frame (no extrapolation), ring big enough for D;
//   adaptive K ring of the newest K frames; the clock rate (0.95-1.05) steers the lead over the newest frame to (K - 1.5) x an
//             EWMA of the publish interval (half an interval clear of the oldest kept frame); time stops at the newest frame, a ring overflow pulls it up to the oldest kept one.
// Per 10 min of kept rows: stills (render frames whose drawn time equals the previous one) as runs >= 1/3/6/18 frames, seconds
// still (each hold's repeated frames + its first one), the largest one-frame advance beyond dt (jump), jumps >= 100 ms, mean latency (now - drawn time) and the part added
// over today. Sim time = publish wall time (constant offset; game speed 1, pauses not split out). Today's model is checked
// against docs/162's measured freezes (real gaps >= 100/300 ms; still seconds must sit between sum(gap - prevGap - 1 frame) and
// sum(gap), each as a 60 fps screen shows it: seen()).
// Inputs (freeze-report.ts load/analyze, docs/161 §6 exclusions): <tag>-<secs>-freezes.jsonl gaps >= 50 ms (exact publish
// times) and -seconds.csv publishes per second (the shorter gaps, spread evenly); excluded gaps (render-paced, harness windows)
// are refilled at the local rate, excluded rows leave the minutes. Set TS3_REPO=<checkout with probe-out> from a git worktree.
import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { analyze, load } from './freeze-report.ts';
import { expandTags } from './hitch-ab.ts';

export const DT = 1000 / 60, RUNS = [1, 3, 6, 18], LOG_MS = 50;
export type Pol = { name: string; mode: 'today' | 'fixed' | 'adaptive'; k: number; d: number };
export type Res = { frames: number; still: number; runs: number[]; maxJump: number; jumps100: number; lat: number };

// Publish times: the logged gaps >= 50 ms are exact; between them the publishes of each second (minus the logged gap ends in it)
// are spread evenly over the time the logged gaps leave free. shortcut: the real sub-50 ms jitter is not logged, so 1-2 frame
// stills are a lower bound; log every publish (stutter-profile.js) if they ever matter.
export function publishTimes(rows: { t: number; publishes?: number }[], gaps: { t0: number; t1: number }[]): number[] {
  const g = [...gaps].sort((a, b) => a.t0 - b.t0), S = rows[0].t - 1000, E = rows.at(-1)!.t;
  const ov = (a: number, b: number, c: number, d: number) => Math.max(0, Math.min(b, d) - Math.max(a, c));
  const dens = rows.map((r, i) => {
    const a = r.t - 1000, free = 1000 - g.reduce((s, x) => s + ov(a, r.t, x.t0, x.t1), 0);
    const u = (r.publishes ?? 0) - g.filter(x => x.t1 > a && x.t1 <= r.t).length;
    return free > 0 ? Math.max(0, u) / free : 0;
  });
  const p = [S];
  const fill = (a: number, b: number) => {
    if (b <= a) return;
    let exp = 0; rows.forEach((r, i) => { exp += ov(a, b, r.t - 1000, r.t) * dens[i]; });
    const n = Math.max(Math.round(exp), Math.floor((b - a) / LOG_MS) + 1); // every refilled gap stays under 50 ms
    for (let j = 1; j <= n; j++) p.push(a + (b - a) * j / n);
  };
  let at = S;
  for (const x of g) { if (x.t0 < at) continue; fill(at, x.t0); p.push(x.t1); at = x.t1; }
  fill(at, E);
  return p;
}

export function simulate(p: number[], pol: Pol, from: number, to: number, keep?: { t: number[]; ok: boolean[] }): Res {
  const res: Res = { frames: 0, still: 0, runs: RUNS.map(() => 0), maxJump: 0, jumps100: 0, lat: 0 };
  let n = 0; while (n + 1 < p.length && p[n + 1] <= from) n++;
  let tm = 25, run = 0, ki = 0;
  // start where each rule settles with no gap: today at the second newest frame, the others at their target
  let r = pol.mode === 'fixed' ? Math.min(from - pol.d, p[n]) : pol.mode === 'adaptive' ? p[n] - (pol.k - 1.5) * tm : -Infinity;
  r = Math.max(r, p[Math.max(0, n - pol.k + 1)]);
  // a hold of m repeated frames keeps one picture on screen for m + 1 frames: that is its still time
  const close = () => { RUNS.forEach((m, i) => { if (run >= m) res.runs[i]++; }); if (run) res.still += run + 1; run = 0; };
  for (let w = from + DT; w <= to; w += DT) {
    while (n + 1 < p.length && p[n + 1] <= w) { n++; tm += 0.05 * (Math.min(p[n] - p[n - 1], LOG_MS) - tm); }
    const hi = p[n], lo = p[Math.max(0, n - pol.k + 1)];
    let x = pol.mode === 'today' ? r + DT : pol.mode === 'fixed' ? Math.max(r, w - pol.d)
      : r + DT * (1 + Math.max(-0.05, Math.min(0.05, (hi - r - (pol.k - 1.5) * tm) / 500))); // 25 ms off target = full 5%
    x = Math.max(lo, Math.min(hi, x));
    if (keep) while (ki < keep.t.length - 1 && keep.t[ki] < w) ki++;
    if (!keep || keep.ok[ki]) {
      res.frames++; res.lat += w - x;
      if (x === r) run++;
      else { close(); const j = x - r - DT; if (j > res.maxJump) res.maxJump = j; if (j >= 100) res.jumps100++; }
    } else close();
    r = x;
  }
  close();
  return res;
}

export function policies(ks: number[], ds: number[]): Pol[] {
  return [{ name: 'today', mode: 'today', k: 2, d: 0 },
    ...ds.map(d => ({ name: `fixed ${d}`, mode: 'fixed' as const, k: 1e9, d })),
    ...ks.map(k => ({ name: `adaptive K=${k}`, mode: 'adaptive' as const, k, d: 0 }))];
}

type Acc = { mins: number; res: Res[] };
const add = (a: Res, b: Res): Res => ({ frames: a.frames + b.frames, still: a.still + b.still, runs: a.runs.map((x, i) => x + b.runs[i]),
  maxJump: Math.max(a.maxJump, b.maxJump), jumps100: a.jumps100 + b.jumps100, lat: a.lat + b.lat });
const f1 = (x: number) => x.toFixed(1), f0 = (x: number) => x.toFixed(0);
export const HEAD = `| Scope | Rule | stills >= ${RUNS.join('/')} frames per 10 min | s still per 10 min | max jump ms | jumps >= 100 ms per 10 min | latency ms | added ms |\n|---|---|---|---|---|---|---|---|`;
export function rows(scope: string, acc: Acc, pols: Pol[]) {
  const per = (x: number) => acc.mins ? x * 10 / acc.mins : 0, lat0 = acc.res[0].lat / acc.res[0].frames;
  return pols.map((pl, i) => {
    const s = acc.res[i], lat = s.lat / s.frames;
    return `| ${scope} | ${pl.name} | ${s.runs.map(x => f1(per(x))).join(' / ')} | ${f1(per(s.still / 60))} | ${f0(s.maxJump)} | ${f1(per(s.jumps100))} | ${f0(lat)} | ${f0(lat - lat0)} |`;
  });
}

// expected still time a 60 fps screen shows for a stop of S ms at a random frame phase: under one frame no picture repeats,
// under two frames a repeat (2 frames held) comes with chance S / DT - 1
export const seen = (S: number) => S < DT ? 0 : S < 2 * DT ? 2 * (S - DT) : S;

export function report(tags: string[], pols: Pol[]) {
  const out: string[] = [], check: string[] = [], skipped: string[] = [], groups = new Map<string, Acc>();
  const total: Acc = { mins: 0, res: [] };
  check.push('| Run | min | pub/s | FPS | real gaps >= 100 / >= 300 per 10 min (docs/162) | render-paced gaps out | today stills >= 6 / >= 18 frames per 10 min | today s still per 10 min | docs/162 bounds | main-thread frames > 100 ms per 10 min |',
    '|---|---|---|---|---|---|---|---|---|---|');
  out.push(HEAD);
  for (const tag of tags) {
    let run; try { run = load(tag); } catch (e) { skipped.push(`${tag}: ${(e as Error).message}`); continue; }
    const a = analyze(run);
    if (a.invalid || a.mins < 5 || !a.hasPub) { skipped.push(`${tag}: ${a.invalid ?? (a.hasPub ? `${f1(a.mins)} min kept` : 'no publishes column')}`); continue; }
    const p = publishTimes(run.rows as any, a.real), keep = { t: run.rows.map(x => x.t), ok: a.rowWhy.map(w => !w) };
    const res = pols.map(pl => simulate(p, pl, run.rows[0].t - 1000, run.rows.at(-1)!.t, keep));
    const per = (x: number) => x * 10 / a.mins, today = res[0];
    // the clamp acts once per render frame, so the clock can trail the second newest frame by one frame more than docs/162 §2's prevGap
    const lo = a.real.reduce((s, f) => s + seen(f.gapMs - f.prevGapMs - DT), 0) / 1000, hi = a.real.reduce((s, f) => s + seen(f.gapMs), 0) / 1000;
    const st = per(today.still / 60), ok = st >= per(lo) - 0.5 && st <= per(hi) + 0.5; // 0.5 s: frame rounding and refilled edges
    check.push(`| ${tag} | ${f1(a.mins)} | ${f1(a.pubs / (a.mins * 60))} | ${f1(a.frames.fps)} | ${f1(a.freezes[100])} / ${f1(a.freezes[300])} | ${a.excl.get('render-paced')?.n ?? 0} | ${f1(per(today.runs[2]))} / ${f1(per(today.runs[3]))} | ${f1(st)} | ${f1(per(lo))}-${f1(per(hi))} ${ok ? 'ok' : 'OUT'} | ${f1(a.frames.over[100])} |`);
    const acc = { mins: a.mins, res };
    out.push(...rows(tag, acc, pols));
    const w = (/-\d{4}-\d\d-\d\d-([a-z]+)/.exec(tag)?.[1] ?? '?').slice(0, 2).toUpperCase();
    for (const g of [total, groups.get(w) ?? (groups.set(w, { mins: 0, res: [] }), groups.get(w)!)]) {
      g.mins += acc.mins; g.res = g.res.length ? g.res.map((x, i) => add(x, res[i])) : res;
    }
  }
  const pooled = [HEAD, ...[...groups].sort().flatMap(([w, g]) => rows(`${w} (${f0(g.mins)} min)`, g, pols)), ...(total.res.length ? rows(`all (${f0(total.mins)} min)`, total, pols) : [])];
  return [`### Today's model vs docs/162`, ...check, '', '### Per run', ...out, '', '### Pooled', ...pooled,
    ...(skipped.length ? ['', `Skipped: ${skipped.join('; ')}`] : [])].join('\n');
}

function selfCheck() {
  // 3 s at 40 publishes/s with one logged 300 ms gap 1200-1500: refilled gaps are 25 ms, the logged one exact
  const p = publishTimes([{ t: 1000, publishes: 40 }, { t: 2000, publishes: 29 }, { t: 3000, publishes: 40 }], [{ t0: 1200, t1: 1500 }]);
  const gaps = p.slice(1).map((x, i) => x - p[i]);
  assert.equal(Math.max(...gaps), 300); assert.ok(gaps.filter(g => g !== 300).every(g => Math.abs(g - 25) < 1e-9));
  assert.equal(p.filter(x => x > 1000 && x <= 2000).length, 29);
  assert.equal(seen(10), 0); assert.ok(Math.abs(seen(DT * 1.5) - DT) < 1e-9); assert.equal(seen(100), 100);
  // 20 s of publishes every 25 ms with one 300 ms gap at 10 s (a catch-up publish: the next frame's time jumps 300 ms)
  const q: number[] = []; for (let t = 0; t <= 10_000; t += 25) q.push(t); for (let t = 10_300; t <= 20_000; t += 25) q.push(t);
  const run = (pl: Pol) => simulate(q, pl, 1000, 19_000);
  const today = run({ name: '', mode: 'today', k: 2, d: 0 });
  // today: the screen holds for the gap minus the 25-42 ms lead (15-17 frames), then jumps about the gap
  assert.ok(today.still >= 16 && today.still <= 18, `today still ${today.still}`); assert.deepEqual(today.runs, [1, 1, 1, 0]);
  assert.ok(today.maxJump > 230 && today.maxJump < 300, `today jump ${today.maxJump}`); assert.ok(today.lat / today.frames > 20 && today.lat / today.frames < 45);
  const d100 = run({ name: '', mode: 'fixed', k: 1e9, d: 100 });
  assert.ok(d100.still >= 12 && d100.still <= 14, `d100 still ${d100.still}`); assert.ok(Math.abs(d100.maxJump - 200) < DT + 1, `d100 jump ${d100.maxJump}`);
  const d400 = run({ name: '', mode: 'fixed', k: 1e9, d: 400 });
  assert.equal(d400.still, 0); assert.ok(d400.maxJump < 1e-6); assert.ok(Math.abs(d400.lat / d400.frames - 400) < 1e-6);
  // adaptive: a ring spanning more than the gap hides it with no jump; K=2 still freezes, and its ring overflow jumps
  const a16 = run({ name: '', mode: 'adaptive', k: 16, d: 0 });
  assert.equal(a16.still, 0); assert.ok(a16.maxJump < 2, `a16 jump ${a16.maxJump}`);
  const a2 = run({ name: '', mode: 'adaptive', k: 2, d: 0 });
  assert.ok(a2.still >= 15 && a2.jumps100 === 1, `a2 ${a2.still} ${a2.jumps100}`);
  // no gap: nothing still under any rule
  const even = Array.from({ length: 801 }, (_, i) => i * 25);
  for (const pl of policies([2, 8], [25, 250])) assert.equal(simulate(even, pl, 1000, 19_000).still, 0, pl.name);
  // kept rows: frames in a dropped second count nowhere
  const kept = simulate(q, { name: '', mode: 'today', k: 2, d: 0 }, 1000, 19_000, { t: [9000, 11_000, 19_000], ok: [true, false, true] });
  assert.equal(kept.still, 0); assert.ok(Math.abs(kept.frames - 16 * 60) <= 1);
  console.log('jitter-sim self-check ok');
}

if (resolve(process.argv[1] ?? '') === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2), opt = (k: string) => { const i = args.indexOf(k); return i < 0 ? undefined : args.splice(i, 2)[1]; };
  const nums = (s: string) => s.split(',').map(Number);
  if (args.includes('--self-check')) selfCheck();
  else {
    const ks = nums(opt('--k') ?? '2,3,4,6,8'), ds = nums(opt('--d') ?? '25,50,100,150,250'), worlds = opt('--worlds')?.split(',');
    const tags = expandTags(args).filter(t => !worlds || worlds.includes(/-\d{4}-\d\d-\d\d-([a-z0-9]+)-/.exec(t)?.[1] ?? ''));
    if (!tags.length) { console.error('no runs: give tags or tag prefixes (TS3_REPO=<checkout with probe-out> from a worktree)'); process.exit(1); }
    console.log(report(tags, policies(ks, ds)));
  }
}
