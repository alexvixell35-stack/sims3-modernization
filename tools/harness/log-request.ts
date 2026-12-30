// Permission to read raw game-log lines (AGENTS.md Token discipline (7), Rodney 2026-12-13). Agents may not read logs by hand (hook
// .claude/hooks/log-read-guard.ts); when a script cannot answer, an agent asks, Rodney approves.
//   node tools/harness/log-request.ts ask --file <path> --lines <max> --why "<reason>" --tried "<scripts used>"
//   node tools/harness/log-request.ts wait <id> [--minutes 10]    bounded wait (0 from 21:00 to 08:00 PHT, config)
//   node tools/harness/log-request.ts usage <percent>              manual override (main agent), counts only when newer than ~/.claude/usage-latest.json; normally the status line file is used
//   node tools/harness/log-request.ts list                         open requests (agents put them in their report)
//   node tools/harness/log-request.ts approve <id> | deny <id>     ONLY Rodney, typed with `!` (the hook refuses it for every agent)
//   node tools/harness/log-request.ts --self-check
// Store: <main checkout>/probe-out/log-requests/<id>.json. A grant = one file, one agent, a line limit, 10 minutes from the approval.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { ageText, parseUsage, readUsageFile, STALE_MS, usageCap, type Usage } from '../usage-latest.ts';

export type Req = { id: string; agent: string; time: string; file: string; size: number; lines: number; why: string; tried: string; estTokens: number; status: 'open' | 'approved' | 'denied'; expires?: string };
export const NO_PERMISSION = 'no permission: use the scripts (status/verdict/triage-diff/log-lines), take other work, or hand the question to the Lenovo through PR #3.';
export const MIN_WHY = 25, MIN_TRIED = 10;
export const phtHour = (now: Date) => (now.getUTCHours() + 8) % 24;
export type Lim = { nightStartPht: number; nightEndPht: number; usageCapPercent: number };
export const loadLim = (): Lim => JSON.parse(readFileSync(resolve(import.meta.dirname, 'log-guard.config.json'), 'utf8'));
export const isNight = (now: Date, l: Lim) => { const h = phtHour(now); return h >= l.nightStartPht || h < l.nightEndPht; };
export const waitMinutes = (asked: number, now: Date, l: Lim) => (isNight(now, l) ? 0 : Math.min(Math.max(asked, 0), 10));
// Weekly usage (parsing: tools/usage-latest.ts, shared): the status line writes ~/.claude/usage-latest.json (at, rate_limits.seven_day.{used_percentage, resets_at in seconds}).
// The cap counts until the window's own resets_at. Older than usageStaleHours = "unknown": the last value still counts, the text says its age.
// A manual `usage <percent>` (store/usage.json) counts only when newer than the file's `at`. Missing or broken file: no cap, one warning line.
export const usageBlocked = (u: Usage | null | undefined, now: Date, l: Lim) => !!u && now.getTime() < u.resetsAt && u.percent > usageCap(l.usageCapPercent, now.getTime());
export const usageReason = (u: Usage, now: Date, l: Lim) => `usage above ${usageCap(l.usageCapPercent, now.getTime())}%: scripts only (${Math.round(u.percent)}% weekly, value ${ageText(u.at, now)} old${now.getTime() - u.at > STALE_MS ? ', stale but still counts until the weekly reset' : ''}). No raw log reading, also with an approval; use status/verdict/triage-diff/log-lines or other work.`;
export const pickUsage = (file: Usage | null, manual: { percent: number; time: string } | null): Usage | null =>
  manual && (!file || Date.parse(manual.time) > file.at) ? { percent: manual.percent, at: Date.parse(manual.time), resetsAt: file?.resetsAt ?? Date.parse(manual.time) + 7 * 86400e3 } : file;
export function readUsage(dir = storeDir()): Usage | null {
  const { u: f, warn } = readUsageFile(); if (warn) process.stderr.write(`log-guard: ${warn}, no usage cap\n`);
  let m = null; try { m = JSON.parse(readFileSync(resolve(dir, 'usage.json'), 'utf8')); } catch { /* none */ }
  return pickUsage(f, m);
}
// mutant: ["line cap lifted", "a.lines! <= 2000", "a.lines! <= 200000"]
// mutant: ["grant never expires", "new Date(r.expires) > now", "true"]
// mutant: ["manual usage always wins", "Date.parse(manual.time) > file.at", "true"]
export const validate = (a: { file?: string; lines?: number; why?: string; tried?: string }): string | null =>
  !a.file ? '--file missing' : !(a.lines! > 0 && a.lines! <= 2000) ? '--lines must be 1..2000'
  : (a.why ?? '').trim().length < MIN_WHY ? `--why needs >= ${MIN_WHY} characters (say what the scripts could not answer)`
  : (a.tried ?? '').trim().length < MIN_TRIED ? `--tried needs >= ${MIN_TRIED} characters (name the scripts you ran)` : null;
export const activeGrant = (reqs: Req[], file: string, agent: string, now: Date) =>
  reqs.find(r => r.status === 'approved' && r.file === file && (r.agent === agent || r.agent === 'any') && r.expires && new Date(r.expires) > now);

export function storeDir(): string {
  const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', windowsHide: true }).trim();
  return resolve(dirname(common), 'probe-out', 'log-requests');
}
export function loadAll(dir = storeDir()): Req[] {
  return existsSync(dir) ? readdirSync(dir).filter(f => f.endsWith('.json')).flatMap(f => { try { return [JSON.parse(readFileSync(resolve(dir, f), 'utf8')) as Req].filter(r => r.id); } catch { return []; } }) : [];
}
const norm = (p: string) => resolve(p).replace(/\\/g, '/');
const opt = (a: string[], k: string) => { const i = a.lastIndexOf(k); return i >= 0 ? a[i + 1] : undefined; };

function main(a: string[]) {
  const cmd = a[0], dir = storeDir(), now = new Date(), lim = loadLim();
  mkdirSync(dir, { recursive: true });
  const save = (r: Req) => writeFileSync(resolve(dir, r.id + '.json'), JSON.stringify(r, null, 1));
  const get = (id?: string) => { const f = resolve(dir, `${id ?? ''}.json`); if (!id || !/^[\w-]+$/.test(id) || !existsSync(f)) { console.error('unknown id'); process.exit(1); } return JSON.parse(readFileSync(f, 'utf8')) as Req; };
  if (cmd === 'usage') {
    const pc = Number(a[1]); if (!(pc >= 0 && pc <= 100)) { console.error('usage: usage <percent 0..100> (main agent, when Rodney states it)'); process.exit(1); }
    writeFileSync(resolve(dir, 'usage.json'), JSON.stringify({ percent: pc, time: now.toISOString() }));
    console.log(`weekly usage ${pc}% recorded${pc > usageCap(lim.usageCapPercent) ? ' (above cap: scripts only, asks refused, approvals stop counting)' : ''}; manual override, counts until the status line file is newer`);
  } else if (cmd === 'ask') {
    const us = readUsage(dir); if (usageBlocked(us, now, lim)) { console.error(usageReason(us!, now, lim)); process.exit(1); }
    const v = { file: opt(a, '--file'), lines: Number(opt(a, '--lines')), why: opt(a, '--why'), tried: opt(a, '--tried') };
    const bad = validate(v); if (bad) { console.error('refused: ' + bad); process.exit(1); }
    const file = norm(v.file!), size = existsSync(file) ? statSync(file).size : 0;
    const id = `${now.toISOString().replace(/\D/g, '').slice(2, 14)}-${Math.random().toString(36).slice(2, 6)}`;
    const r: Req = { id, agent: opt(a, '--agent') ?? 'any', time: now.toISOString(), file, size, lines: v.lines, why: v.why!.trim(), tried: v.tried!.trim(), estTokens: v.lines * 25, status: 'open' };
    save(r);
    console.log(`request ${id} written (file ${file}, ${size} bytes, <= ${v.lines} lines, ~${r.estTokens} tokens). Rodney approves with: !node tools/harness/log-request.ts approve ${id}`);
    console.log(`Next: node tools/harness/log-request.ts wait ${id} --minutes 10, or take other work. Name this open request in your final report.`);
  } else if (cmd === 'wait') {
    const r0 = get(a[1]), end = Date.now() + (usageBlocked(readUsage(dir), now, lim) ? 0 : waitMinutes(Number(opt(a, '--minutes') ?? 10), now, lim)) * 60000;
    let r = r0;
    for (;;) { r = get(a[1]); if (r.status !== 'open' || Date.now() >= end) break; Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 5000); }
    console.log(r.status === 'approved' ? `approved: ${r.file}, <= ${r.lines} lines, until ${r.expires}. Use Read with limit<=${r.lines}, or head/tail -n.` : r.status === 'denied' ? 'denied. ' + NO_PERMISSION : (isNight(now, lim) || usageBlocked(readUsage(dir), now, lim) ? 'night or usage cap: no waiting, go on with the scripts. ' : '') + NO_PERMISSION + ` (request ${r.id} stays open)`);
    process.exit(r.status === 'approved' ? 0 : 3);
  } else if (cmd === 'list') {
    const open = loadAll(dir).filter(r => r.status === 'open');
    console.log(open.length ? open.map(r => `${r.id} ${r.agent} ${r.time} ${r.file} <=${r.lines} lines ~${r.estTokens}tok | why: ${r.why.slice(0, 160)} | tried: ${r.tried.slice(0, 80)}`).join('\n') : 'no open requests');
  } else if (cmd === 'approve' || cmd === 'deny') {
    const r = get(a[1]); r.status = cmd === 'approve' ? 'approved' : 'denied';
    if (cmd === 'approve') r.expires = new Date(now.getTime() + 10 * 60000).toISOString();
    save(r); console.log(`${r.id} ${r.status}${r.expires ? ' until ' + r.expires : ''}`);
  } else { console.error('usage: ask|wait|list|approve|deny, see file header'); process.exit(1); }
}

function selfCheck() {
  const ok = { file: 'a.log', lines: 40, why: 'script output is empty for this job id', tried: 'verdict.ts, triage-diff.ts' };
  assert.equal(validate(ok), null);
  assert.ok(validate({ ...ok, why: 'short' })); assert.ok(validate({ ...ok, tried: 'none' })); assert.ok(validate({ ...ok, lines: 0 })); assert.ok(validate({ ...ok, lines: 99999 })); assert.ok(validate({ ...ok, file: '' }));
  const L = loadLim(), at = (u: string) => new Date(`2026-12-13T${u}Z`); // PHT = UTC+8: 21:00 PHT = 13:00Z, 08:00 PHT = 00:00Z
  assert.equal(waitMinutes(10, at('12:59:00'), L), 10, '20:59'); assert.equal(waitMinutes(10, at('13:00:00'), L), 0, '21:00'); assert.equal(waitMinutes(10, at('23:59:00'), L), 0, '07:59'); assert.equal(waitMinutes(10, at('00:00:00'), L), 10, '08:00');
  const g: Req = { id: 'x', agent: 'a1', time: '', file: '/l/ts3native.log', size: 1, lines: 40, why: '', tried: '', estTokens: 1, status: 'approved', expires: '2026-12-13T05:30:00Z' };
  assert.ok(activeGrant([g], '/l/ts3native.log', 'a1', at('05:00:00')), 'valid');
  assert.ok(!activeGrant([g], '/l/ts3native.log', 'a1', at('05:31:00')), 'expired');
  assert.ok(!activeGrant([g], '/l/other.log', 'a1', at('05:00:00')), 'other file');
  assert.ok(!activeGrant([g], '/l/ts3native.log', 'a2', at('05:00:00')), 'other agent');
  assert.ok(!activeGrant([{ ...g, status: 'open' }], '/l/ts3native.log', 'a1', at('05:00:00')), 'open is not a grant');
  assert.ok(activeGrant([{ ...g, agent: 'any' }], '/l/ts3native.log', 'zz', at('05:00:00')), 'any agent');
  // usage from the status line file: resets_at in seconds, `at` = write time
  const st = (pct: number, at = '2026-12-13T05:00:00Z', resets = Date.parse('2026-12-17T06:00:00Z') / 1000) => parseUsage(JSON.stringify({ at, rate_limits: { seven_day: { used_percentage: pct, resets_at: resets } } }))!;
  assert.ok(!usageBlocked(st(86), at('05:00:00'), L), '86'); assert.ok(!usageBlocked(st(95), at('05:00:00'), L), '95 is not above'); assert.ok(usageBlocked(st(96), at('05:00:00'), L), '96');
  assert.ok(usageBlocked(st(96), new Date('2026-12-17T05:59:59Z'), L), 'before resets_at counts'); assert.ok(!usageBlocked(st(96), new Date('2026-12-17T06:00:00Z'), L), 'at resets_at it stops');
  assert.ok(usageBlocked(st(96, '2026-12-12T01:00:00Z'), at('05:00:00'), L), 'stale (28 h) still counts'); assert.ok(usageReason(st(96, '2026-12-12T01:00:00Z'), at('05:00:00'), L).includes('stale'), 'text says stale');
  assert.ok(!usageReason(st(96), at('05:30:00'), L).includes('stale'), 'fresh'); assert.ok(usageReason(st(96), at('05:30:00'), L).includes('30 min old'), 'age text');
  assert.ok(usageReason(st(96), at('05:30:00'), L).startsWith('usage above 95%: scripts only'));
  const late = (d: string) => usageBlocked(st(99, '2026-12-24T05:00:00Z', Date.parse('2026-12-31T06:00:00Z') / 1000), new Date(d), L);
  assert.ok(!late('2026-12-24T23:59:59+08:00'), 'dated 100% cap (usageCap)'); assert.ok(late('2026-12-25T00:00:00+08:00'), '95% again after it');
  assert.ok(!usageBlocked(null, at('05:00:00'), L), 'no file: no cap');
  assert.equal(parseUsage('{"at":"2026-12-13T05:00:00Z","rate_limits":{}}'), null, 'no seven_day'); assert.throws(() => parseUsage('{broken'), 'broken json throws, readUsage catches');
  const man = { percent: 99, time: '2026-12-13T06:00:00Z' };
  assert.equal(pickUsage(st(50), man)!.percent, 99, 'manual newer than file'); assert.equal(pickUsage(st(50, '2026-12-13T07:00:00Z'), man)!.percent, 50, 'file newer than manual');
  assert.equal(pickUsage(null, man)!.percent, 99); assert.equal(pickUsage(st(50), null)!.percent, 50);
  assert.equal(pickUsage(st(50), man)!.resetsAt, Date.parse('2026-12-17T06:00:00Z'), 'manual uses the file reset');
  console.log('log-request self-check ok');
}
if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) main(process.argv.slice(2));
