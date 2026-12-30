// Shared reader of ~/.claude/usage-latest.json (written by the status line from Claude Code's `rate_limits`): weekly percent,
// its own reset time and the age of the reading. Used by tools/ai-usage.ts (--now, --max), tools/harness/propagate.ts, status.ts
// and the log-read-guard (tools/harness/log-request.ts). One parser, no second copy.
//   node tools/usage-latest.ts --self-check
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join, resolve } from 'node:path';

export type Usage = { percent: number; at: number; resetsAt: number; fiveHour?: number };
export const USAGE_FILE = join(homedir(), '.claude', 'usage-latest.json');
export const STALE_MS = 3 * 3600e3;
// Every own usage cap goes through usageCap: 100% from 2026-12-22 to the end of 2026-12-24 PHT (Rodney 2026-12-22, free reset until December 24 midnight), then the normal value again.
const CAP_100_FROM = Date.parse('2026-12-22T00:00:00+08:00'), CAP_100_UNTIL = Date.parse('2026-12-25T00:00:00+08:00');
export const usageCap = (normal: number, now = Date.now()) => (now >= CAP_100_FROM && now < CAP_100_UNTIL ? 100 : normal);

// seven_day only; null when the value, its resets_at or `at` is missing. Throws on broken JSON.
export function parseUsage(json: string): Usage | null {
  const j = JSON.parse(json), w = j.rate_limits?.seven_day, at = Date.parse(j.at);
  return typeof w?.used_percentage === 'number' && typeof w?.resets_at === 'number' && at > 0
    ? { percent: w.used_percentage, at, resetsAt: w.resets_at * 1000, fiveHour: j.rate_limits?.five_hour?.used_percentage } : null;
}
// Never throws: a missing or broken file gives { u: null, warn }.
export function readUsageFile(file = process.env.USAGE_FILE ?? USAGE_FILE): { u: Usage | null; warn?: string } {
  try { const u = parseUsage(readFileSync(file, 'utf8')); return u ? { u } : { u: null, warn: 'no seven_day value in the usage file' }; }
  catch (e) { return { u: null, warn: `usage file unusable (${(e as Error).message.slice(0, 60)})` }; }
}
export const ageText = (at: number, now: number) => { const m = Math.max(0, Math.round((now - at) / 60000)); return m < 120 ? `${m} min` : `${Math.round(m / 60)} h`; };
const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
export const resetText = (resetsAt: number) => { const d = new Date(resetsAt + 8 * 3600e3); return `${DAYS[d.getUTCDay()]} ${d.toISOString().slice(11, 16)} PHT`; };
export const usageLine = (u: Usage | null, now = Date.now(), warn?: string) =>
  u ? `weekly ${Math.round(u.percent)}%, reset ${resetText(u.resetsAt)}, read ${ageText(u.at, now)} ago${now - u.at > STALE_MS ? ' (stale, last value kept until the reset)' : ''}${now >= u.resetsAt ? ' (window already reset: value outdated)' : ''}`
    : `weekly usage unknown (${warn ?? 'no data'})`;
// Above max and the window has not reset yet; unknown = false (no cap).
export const overMax = (u: Usage | null, max: number, now = Date.now()) => !!u && now < u.resetsAt && u.percent > max;

// CLI used by tools/ai-usage.ts: --now prints one line; --max <percent> also exits 1 above it. Writes nothing.
export function cli(args: string[], now = Date.now()): number {
  const { u, warn } = readUsageFile(), mi = args.indexOf('--max');
  console.log(usageLine(u, now, warn));
  if (mi < 0) return 0;
  const max = Number(args[mi + 1]);
  if (!(max >= 0 && max <= 100)) { console.error('--max needs a percent 0..100'); return 2; }
  if (!u) { console.error(`warning: ${warn}; treated as below ${max}%`); return 0; }
  return overMax(u, max, now) ? 1 : 0;
}

function selfCheck() {
  const T = (s: string) => Date.parse(s), reset = T('2026-12-17T06:00:00Z'); // Thu 14:00 PHT
  const mk = (pct: number, at = '2026-12-13T05:00:00Z') => parseUsage(JSON.stringify({ at, rate_limits: { five_hour: { used_percentage: 10 }, seven_day: { used_percentage: pct, resets_at: reset / 1000 } } }))!;
  assert.equal(mk(85).resetsAt, reset); assert.equal(mk(85).fiveHour, 10);
  assert.equal(parseUsage('{"at":"2026-12-13T05:00:00Z","rate_limits":{}}'), null); assert.equal(parseUsage('{"rate_limits":{"seven_day":{"used_percentage":1,"resets_at":5}}}'), null, 'no at');
  assert.throws(() => parseUsage('{broken'));
  assert.equal(readUsageFile('Z:/no/such/file.json').u, null); assert.ok(readUsageFile('Z:/no/such/file.json').warn);
  assert.equal(resetText(reset), 'Thu 14:00 PHT');
  const now = T('2026-12-13T05:03:00Z');
  assert.equal(usageLine(mk(85), now), 'weekly 85%, reset Thu 14:00 PHT, read 3 min ago');
  assert.ok(usageLine(mk(85, '2026-12-13T01:00:00Z'), now).includes('4 h ago') && usageLine(mk(85, '2026-12-13T01:00:00Z'), now).includes('stale'));
  assert.ok(!usageLine(mk(85, '2026-12-13T02:03:00Z'), now).includes('stale'), 'exactly 3 h is not stale');
  assert.ok(usageLine(null, now, 'x').startsWith('weekly usage unknown'));
  // overMax edges + mutants (each mutant must fail at least one case)
  const cases: [Usage | null, number, number, boolean][] = [[mk(95), 95, now, false], [mk(96), 95, now, true], [mk(90.5), 90, now, true], [mk(90), 90, now, false], [null, 90, now, false],
    [mk(96), 95, reset - 1, true], [mk(96), 95, reset, false], [mk(96, '2026-12-10T00:00:00Z'), 95, now, true]];
  const impls: Record<string, typeof overMax> = { real: overMax, ge: (u, m, n = 0) => !!u && n < u.resetsAt && u.percent >= m, noReset: (u, m) => !!u && u.percent > m, staleUnknown: (u, m, n = 0) => !!u && n < u.resetsAt && n - u.at < STALE_MS && u.percent > m, unknownCaps: (u, m, n = 0) => !u || (n < u.resetsAt && u.percent > m) };
  for (const [name, f] of Object.entries(impls)) { const fails = cases.filter(([u, m, n, e]) => f(u, m, n) !== e).length; assert.equal(fails === 0, name === 'real', `${name}: ${fails} failing cases`); }
  for (const c of [80, 90, 95]) for (const [t, want] of [['2026-12-21T23:59:59', c], ['2026-12-22T00:00:00', 100], ['2026-12-24T23:59:59', 100], ['2026-12-25T00:00:00', c]] as const) assert.equal(usageCap(c, T(t + '+08:00')), want, `usageCap(${c}) at ${t} PHT`);
  assert.equal(cli(['--now'], now) >= 0, true);
  console.log('usage-latest self-check ok');
}
if (process.argv.includes('--self-check') && process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) selfCheck();
