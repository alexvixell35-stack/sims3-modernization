// Matching lines of one job's logs with a hard cap, so agents need no raw log read (AGENTS.md Token discipline (7)).
//   node tools/harness/log-lines.ts --job <job substring> --match <regex> [--max 40] [--dir probe-out/queue]
// Hard limits: --max <= 40 lines, 300 chars per line, 30 calls per hour (counter in the temp dir). No back door: it prints only matches.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

export const MAX_LINES = 40, MAX_CHARS = 300;
export function matchLines(text: string, re: RegExp, max: number): string[] {
  const out: string[] = [];
  for (const l of text.split(/\r?\n/)) { if (re.test(l)) { out.push(l.slice(0, MAX_CHARS)); if (out.length >= Math.min(max, MAX_LINES)) break; } }
  return out;
}
export const allowCall = (calls: number[], now: number, perHour: number) => { const keep = calls.filter(t => now - t < 3600_000); return keep.length >= perHour ? null : [...keep, now]; };

function main(a: string[]) {
  const o = (k: string) => { const i = a.lastIndexOf(k); return i >= 0 ? a[i + 1] : undefined; };
  const job = o('--job'), pat = o('--match'), max = Math.min(Number(o('--max') ?? 40) || 40, MAX_LINES), dir = resolve(o('--dir') ?? 'probe-out/queue');
  if (!job || !pat) { console.error('usage: --job <substring> --match <regex> [--max 40] [--dir d]'); process.exit(1); }
  const cfgFile = resolve(import.meta.dirname, 'log-guard.config.json'), perHour = JSON.parse(readFileSync(cfgFile, 'utf8')).logLinesPerHour ?? 30;
  const cf = join(tmpdir(), 'ts3-log-lines-calls.json');
  let calls: number[] = []; try { calls = JSON.parse(readFileSync(cf, 'utf8')); } catch { /* first call */ }
  const next = allowCall(calls, Date.now(), perHour);
  if (!next) { console.error(`limit: ${perHour} calls per hour reached; use status.ts/verdict.ts/triage-diff.ts, other work, or log-request.ts ask`); process.exit(2); }
  writeFileSync(cf, JSON.stringify(next));
  const re = new RegExp(pat, 'i');
  const files = existsSync(dir) ? readdirSync(dir).filter(f => f.includes(job) && /\.(log|txt|jsonl)$/.test(f)) : [];
  let left = max;
  for (const f of files) {
    const hits = matchLines(readFileSync(join(dir, f), 'utf8'), re, left);
    if (hits.length) { console.log(`== ${f}`); hits.forEach(h => console.log(h)); left -= hits.length; }
    if (left <= 0) break;
  }
  console.log(`${files.length} file(s), ${max - left} line(s) (cap ${max})`);
}
function selfCheck() {
  const t = 'a\nERR one\n' + 'ERR x'.repeat(100) + '\n' + Array(60).fill('ERR y').join('\n');
  const r = matchLines(t, /ERR/, 99); assert.equal(r.length, 40); assert.ok(r.every(l => l.length <= 300));
  assert.equal(matchLines(t, /ERR/, 3).length, 3); assert.equal(matchLines(t, /nomatch/, 5).length, 0);
  const now = 1e9, calls = Array(30).fill(now - 1000);
  assert.equal(allowCall(calls, now, 30), null); assert.ok(allowCall(calls, now + 3600_001, 30)); assert.ok(allowCall(calls.slice(1), now, 30));
  console.log('log-lines self-check ok');
}
if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) main(process.argv.slice(2));
