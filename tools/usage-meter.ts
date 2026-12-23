// Price-weighted token meter over Claude Code transcripts (docs/1023 section 6, task U5). Aggregates only; never prints transcript text.
// W = input + 1.25*cache-write + 0.1*cache-read + 5*output, one scale for every model (same as the 12-17 audit).
// Usage: node tools/usage-meter.ts [--week] [--day YYYY-MM-DD] [--json] [--calibrate <percent>] [--dir <projects dir>] [--now <iso>] [--self-check]
//   default: today (PHT) + by model; --week adds the week since Thu 14:00 PHT; --json is for the hook (U4); --calibrate stores a reading.
import { readFileSync, writeFileSync, readdirSync, statSync, mkdirSync, appendFileSync, existsSync, mkdtempSync, rmSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { join, dirname, resolve } from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

export const PCT_PER_M = 0.105; // weekly quota % per million W (measured 0.100 to 0.110, docs/1023)
export const DAILY_BUDGET_M = 135; // M W a day (14 %)
export const WARN_FRACTION = 0.7;
const PHT_MS = 8 * 3600e3;

export type Row = [ts: number, model: string, w: number]; // one deduped assistant message

export const weigh = (u: any): number =>
  (u.input_tokens || 0) + 1.25 * (u.cache_creation_input_tokens || 0) + 0.1 * (u.cache_read_input_tokens || 0) + 5 * (u.output_tokens || 0);

export const family = (m: string): string => {
  const s = (m || '').toLowerCase();
  for (const f of ['opus', 'sonnet', 'fable', 'haiku']) if (s.includes(f)) return f;
  return 'other';
};

// PHT calendar day of an epoch ms, YYYY-MM-DD.
export const phtDay = (ts: number): string => new Date(ts + PHT_MS).toISOString().slice(0, 10);
export const dayStart = (day: string): number => Date.parse(day + 'T00:00:00Z') - PHT_MS;

// Start of the weekly window: the latest Thursday 14:00 PHT (= 06:00 UTC) at or before now.
export const weekStart = (now: number): number => {
  const p = new Date(now + PHT_MS); // fields read in UTC are PHT wall clock
  let back = (p.getUTCDay() - 4 + 7) % 7;
  if (back === 0 && p.getUTCHours() < 14) back = 7;
  return Date.UTC(p.getUTCFullYear(), p.getUTCMonth(), p.getUTCDate() - back, 14) - PHT_MS;
};

// Parse one transcript text into deduped rows: assistant messages by message id, the larger output wins (streamed duplicates).
export const parseTranscript = (text: string): Row[] => {
  const byId = new Map<string, { row: Row; o: number }>();
  let n = 0;
  for (const line of text.split('\n')) {
    if (!line.includes('"usage"')) continue;
    let o: any;
    try { o = JSON.parse(line); } catch { continue; }
    const u = o?.message?.usage;
    const ts = Date.parse(o?.timestamp || '');
    if (o?.type !== 'assistant' || !u || !ts) continue;
    const id = o.message.id || o.uuid || 'n' + n++;
    const out = u.output_tokens || 0;
    const prev = byId.get(id);
    if (!prev || out >= prev.o) byId.set(id, { row: [ts, family(o.message.model), weigh(u)], o: out });
  }
  return [...byId.values()].map((v) => v.row);
};

type Cache = Record<string, { mtime: number; rows: Row[] }>;

export const listTranscripts = (dir: string, sinceMtime: number): string[] => {
  const out: string[] = [];
  const add = (p: string) => { try { if (statSync(p).mtimeMs >= sinceMtime) out.push(p); } catch { /* vanished */ } };
  for (const f of readdirSync(dir, { withFileTypes: true })) {
    if (f.isFile() && f.name.endsWith('.jsonl')) add(join(dir, f.name));
    else if (f.isDirectory()) {
      const sd = join(dir, f.name, 'subagents');
      if (existsSync(sd)) for (const g of readdirSync(sd)) if (g.endsWith('.jsonl')) add(join(sd, g));
    }
  }
  return out;
};

// Rows in [from, to) from files modified at or after `from`, parsed once per (file, mtime) through the cache.
export const collect = (dir: string, from: number, to: number, cachePath?: string): Row[] => {
  let cache: Cache = {};
  if (cachePath) try { cache = JSON.parse(readFileSync(cachePath, 'utf8')); } catch { /* cold */ }
  let dirty = false;
  const rows: Row[] = [];
  for (const p of listTranscripts(dir, from)) {
    const mtime = statSync(p).mtimeMs;
    let c = cache[p];
    if (!c || c.mtime !== mtime) {
      c = { mtime, rows: parseTranscript(readFileSync(p, 'utf8')) };
      cache[p] = c;
      dirty = true;
    }
    for (const r of c.rows) if (r[0] >= from && r[0] < to) rows.push(r);
  }
  if (cachePath && dirty) { mkdirSync(dirname(cachePath), { recursive: true }); writeFileSync(cachePath, JSON.stringify(cache)); }
  return rows;
};

export const summarize = (rows: Row[]) => {
  const byModel: Record<string, number> = {};
  let w = 0;
  for (const [, m, x] of rows) { byModel[m] = (byModel[m] || 0) + x; w += x; }
  const mw = w / 1e6;
  return { w_m: +mw.toFixed(2), pct: +(mw * PCT_PER_M).toFixed(2), by_model_m: Object.fromEntries(Object.entries(byModel).map(([k, v]) => [k, +(v / 1e6).toFixed(2)])) };
};

export const dayStatus = (dayWm: number) => {
  const frac = dayWm / DAILY_BUDGET_M;
  return { budget_m: DAILY_BUDGET_M, fraction: +frac.toFixed(3), warn: frac >= WARN_FRACTION, over: frac >= 1 };
};

const repoRoot = (): string => {
  try {
    const g = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', timeout: 15000, windowsHide: true }).trim();
    return dirname(g);
  } catch { return process.cwd(); }
};
export const slug = (p: string): string => p.replace(/[^A-Za-z0-9]/g, '-');

const selfCheck = () => {
  let fail = 0;
  const eq = (a: unknown, b: unknown, what: string) => { if (JSON.stringify(a) !== JSON.stringify(b)) { fail++; console.error(`FAIL ${what}: got ${JSON.stringify(a)} want ${JSON.stringify(b)}`); } };
  eq(weigh({ input_tokens: 10, cache_creation_input_tokens: 100, cache_read_input_tokens: 1000, output_tokens: 2 }), 10 + 125 + 100 + 10, 'weigh');
  eq(weigh({}), 0, 'weigh empty');
  eq([family('claude-opus-5'), family('claude-sonnet-5-5'), family('fable-1'), family('claude-haiku'), family('x'), family('')], ['opus', 'sonnet', 'fable', 'haiku', 'other', 'other'], 'family');
  // 2026-12-12 16:30Z = 12-13 00:30 PHT; 15:59Z = 12-11 23:59 PHT
  eq([phtDay(Date.parse('2026-12-12T16:00:00Z')), phtDay(Date.parse('2026-12-12T15:59:59Z'))], ['2026-12-13', '2026-12-12'], 'phtDay');
  eq(new Date(dayStart('2026-12-13')).toISOString(), '2026-12-12T16:00:00.000Z', 'dayStart');
  // Thu 2026-12-17 (PHT) : before 14:00 -> previous Thu 12-10 14:00 PHT; at 14:00 -> 12-17 14:00 PHT
  eq(new Date(weekStart(Date.parse('2026-12-17T05:59:00Z'))).toISOString(), '2026-12-10T06:00:00.000Z', 'week before reset');
  eq(new Date(weekStart(Date.parse('2026-12-17T06:00:00Z'))).toISOString(), '2026-12-17T06:00:00.000Z', 'week at reset');
  eq(new Date(weekStart(Date.parse('2026-12-19T02:00:00Z'))).toISOString(), '2026-12-17T06:00:00.000Z', 'week Saturday');
  eq(new Date(weekStart(Date.parse('2026-12-16T20:00:00Z'))).toISOString(), '2026-12-10T06:00:00.000Z', 'week Wed night (Thu 04:00 PHT)');
  eq(dayStatus(94.5), { budget_m: 135, fraction: 0.7, warn: true, over: false }, 'warn at 70%');
  eq(dayStatus(94.4).warn, false, 'below warn');
  eq(dayStatus(135).over, true, 'over at 100%');
  eq(dayStatus(134.9).over, false, 'not over below 100%');
  eq(summarize([[0, 'opus', 2e6], [0, 'sonnet', 1e6]]), { w_m: 3, pct: 0.32, by_model_m: { opus: 2, sonnet: 1 } }, 'summarize');
  const ln = (id: string, ts: string, out: number, model = 'claude-opus-5') =>
    JSON.stringify({ type: 'assistant', timestamp: ts, message: { id, model, usage: { input_tokens: 1, output_tokens: out } } });
  const text = [ln('a', '2026-12-12T01:00:00Z', 1), ln('a', '2026-12-12T01:00:01Z', 9), ln('a', '2026-12-12T01:00:02Z', 3), ln('b', '2026-12-12T02:00:00Z', 2, 'claude-sonnet-5-5'),
    'not json "usage"', JSON.stringify({ type: 'user', timestamp: '2026-12-12T03:00:00Z', message: { usage: { output_tokens: 99 } } }), JSON.stringify({ type: 'assistant', message: { id: 'c', usage: { output_tokens: 5 } } })].join('\n');
  eq(parseTranscript(text).map((r) => [r[1], r[2]]), [['opus', 46], ['sonnet', 11]], 'dedupe keeps max output, skips junk');
  // directory scan + cache + subagents + mtime filter
  const d = mkdtempSync(join(tmpdir(), 'usage-meter-'));
  try {
    mkdirSync(join(d, 's1', 'subagents'), { recursive: true });
    writeFileSync(join(d, 's1.jsonl'), text);
    writeFileSync(join(d, 's1', 'subagents', 'agent-x.jsonl'), ln('z', '2026-12-12T04:00:00Z', 1));
    const cp = join(d, 'cache.json');
    const from = Date.parse('2026-12-12T00:00:00Z'), to = Date.parse('2026-12-12T03:00:00Z');
    eq(collect(d, 0, to, cp).length, 2, 'window end exclusive (subagent row at 04:00 out)');
    eq(Object.keys(JSON.parse(readFileSync(cp, 'utf8'))).length, 2, 'cache has both files');
    eq(collect(d, 0, to, cp).length, 2, 'collect from cache');
    eq(collect(d, from, to + 3600e3 * 2).length, 3, 'subagent row included when in window');
    eq(listTranscripts(d, Date.now() + 1e6).length, 0, 'mtime filter');
  } finally { rmSync(d, { recursive: true, force: true }); }
  eq(slug('D:\\data\\a b\\x'), 'D--data-a-b-x', 'slug');
  if (fail) { console.error(`${fail} self-check(s) failed`); process.exit(1); }
  console.log('usage-meter self-check ok');
};

const main = () => {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) return selfCheck();
  const opt = (k: string) => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; };
  const now = opt('--now') ? Date.parse(opt('--now')!) : Date.now();
  const root = repoRoot();
  const dir = resolve(opt('--dir') || join(homedir(), '.claude', 'projects', slug(root)));
  const cachePath = join(root, 'probe-out', 'usage', 'cache.json');
  const day = opt('--day') || phtDay(now);
  const d0 = dayStart(day);
  const todayRows = collect(dir, d0, d0 + 86400e3, cachePath);
  const today = { day, ...summarize(todayRows), ...dayStatus(summarize(todayRows).w_m) };
  const out: any = { today };
  if (a.includes('--week') || opt('--calibrate')) {
    const ws = weekStart(now);
    out.week = { start_pht: new Date(ws + PHT_MS).toISOString().slice(0, 16).replace('T', ' '), ...summarize(collect(dir, ws, now + 1, cachePath)) };
  }
  const cal = opt('--calibrate');
  if (cal) {
    const pct = Number(cal);
    if (!(pct >= 0 && pct <= 100)) { console.error('--calibrate needs a percent 0..100'); process.exit(2); }
    const f = join(root, 'probe-out', 'usage', 'calibration.jsonl');
    mkdirSync(dirname(f), { recursive: true });
    const w = out.week;
    const share = Object.fromEntries(Object.entries<number>(w.by_model_m).map(([k, v]) => [k, +(v / (w.w_m || 1)).toFixed(3)]));
    appendFileSync(f, JSON.stringify({ at: new Date(now).toISOString(), reported_pct: pct, week_w_m: w.w_m, pct_per_m: w.w_m ? +(pct / w.w_m).toFixed(4) : null, model_share: share }) + '\n');
    out.calibration = { stored: true, pct_per_m: w.w_m ? +(pct / w.w_m).toFixed(4) : null };
  }
  if (a.includes('--json')) return console.log(JSON.stringify(out));
  const fmt = (s: any) => `${s.w_m} M W, ~${s.pct} % weekly; ` + Object.entries(s.by_model_m).map(([k, v]) => `${k} ${v}`).join(', ');
  console.log(`${today.day}: ${fmt(today)} | day ${(today.fraction * 100).toFixed(0)} % of ${DAILY_BUDGET_M} M${today.over ? ' OVER' : today.warn ? ' WARN' : ''}`);
  if (out.week) console.log(`week from ${out.week.start_pht} PHT: ${fmt(out.week)}`);
  if (out.calibration) console.log(`calibration stored: ${out.calibration.pct_per_m} % per M W`);
};

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
