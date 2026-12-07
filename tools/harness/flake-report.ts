// Flake report (docs/270 §51): jobs that both passed and failed on one build, from the committed queue results.
//   node tools/harness/flake-report.ts [--top N] [--since YYYY-MM-DD] [--queue <substring>]
//   node tools/harness/flake-report.ts --self-check
// Reads docs/data/results/<date>-queue-<name>.md. A job key is the queue name without -rerunN / -retryN, the job id without
// -rerunN / -retry / -kc / -flake, and the build of its md section ("## <time> UTC, build <hash>, ..."). A row counts once: md
// sections repeat earlier rows, so (file date, job, start time) is the row's identity. A key with a PASS row and a FAIL or CRASH
// row on one build is a flip; the first non-PASS row's detail names its cause class. rewindRetry rows (<id>-flake) say the same
// per FAIL from one snapshot: "flake triage ... PASSED" (flaky) or "FAILED again" (reproduces).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const DIR = resolve(import.meta.dirname, '..', '..', 'docs', 'data', 'results');
export type Row = { verdict: string; detail: string; file: string; start: string };
export type Key = { queue: string; job: string; build: string };
const SUFFIX_Q = /(-rerun\d*|-retry\d*)(-\d{4}[a-z]?)?$/, SUFFIX_J = /(-rerun\d*|-retry|-kc|-flake)$/;
// cause class of a non-PASS row, first match wins (the noisy-machine and game-start classes are the harness's, not the job's)
export const CAUSES: [string, RegExp][] = [
  ['known cause (VOID)', /^VOID\b|known cause/],
  ['noisy machine', /noisy machine/],
  ['game start or load (cycle.ts / probe server)', /cycle\.ts --(save|restart|switch) exit|probe server exited|crashed during load/],
  ['crash', /game died|^CRASH/],
  ['hang or timeout', /timed out|hang|no answer|clock stuck|still running .* killed/i],
  ['build or content check (harness)', /build check|is not fixesBuild|pinned/],
  ['repro step failed', /step [^ ]+ failed|step failed|repro step|\b[a-z_]+ failed: \{|until \[.*not met/],
  ['expected events not fired', /events not fired/],
  ['log rule', /ts3native\.log (require|forbid)|forbidden line/],
];
export const causeOf = (verdict: string, detail: string) => CAUSES.find(([, re]) => re.test(`${verdict} ${detail}`) || re.test(detail))?.[0] ?? 'other';

export function parseMd(name: string, text: string): { key: Key; row: Row }[] {
  const m = name.match(/^(\d{4}-\d{2}-\d{2})-queue-(.+)\.md$/);
  if (!m) return [];
  const queue = m[2].replace(/\.[a-z0-9-]+$/i, s => /^\.(rerun|retry)/.test(s) ? s : '').replace(SUFFIX_Q, ''), out: { key: Key; row: Row }[] = [];
  let build = '?';
  for (const l of text.split(/\r?\n/)) {
    const b = l.match(/^## .*, build ([0-9a-f]{7,})/);
    if (b) { build = b[1]; continue; }
    const r = l.match(/^\| ([a-z0-9-]+) \| ([0-9:]+) \(.*?\) \| [0-9.]+ \| ([^|]+)\| ([^|]*)\|/);
    if (!r) continue;
    out.push({ key: { queue, job: r[1].replace(SUFFIX_J, ''), build }, row: { verdict: r[3].replace(/\*/g, '').trim().split(/\s/)[0], detail: r[4].trim(), file: name, start: `${m[1]} ${r[2]}` } });
  }
  return out;
}

export function flips(rows: { key: Key; row: Row }[]) {
  const by = new Map<string, { key: Key; rows: Row[]; seen: Set<string> }>();
  for (const { key, row } of rows) {
    const k = `${key.queue}\t${key.job}\t${key.build}`, e = by.get(k) ?? by.set(k, { key, rows: [], seen: new Set() }).get(k)!;
    if (e.seen.has(row.start)) continue; // an earlier section's row, listed again
    e.seen.add(row.start); e.rows.push(row);
  }
  const all = [...by.values()], multi = all.filter(e => e.rows.length >= 2);
  const flip = multi.filter(e => e.rows.some(r => r.verdict === 'PASS') && e.rows.some(r => r.verdict === 'FAIL' || r.verdict === 'CRASH'))
    .map(e => { const bad = e.rows.find(r => r.verdict !== 'PASS')!; return { ...e, cause: causeOf(bad.verdict, bad.detail), bad }; });
  return { keys: all.length, multi: multi.length, flip };
}

// rewindRetry triage rows (queue.ts: "note: flake triage of <id>: ... PASSED, so that FAIL is flaky" / "FAILED again, so it reproduces")
export function triage(rows: { key: Key; row: Row }[]) {
  const t = { flaky: 0, reproduces: 0 };
  for (const { row } of rows) { const m = row.detail.match(/flake triage of [^:]+: .*?(PASSED|FAILED again)/); if (m) t[m[1] === 'PASSED' ? 'flaky' : 'reproduces']++; }
  return t;
}

function selfCheck() {
  const md = ['# Queue q 2026-12-01', '', '## 2026-12-01T10:00 UTC, build abc1234, jobs a', '', '| job | start | min | result | verdict | exit |',
    '| a | 10:00 (18:00) | 5 | **FAIL** | FAIL: game died at 10:03 | 1 |', '',
    '## 2026-12-01T11:00 UTC, build abc1234, jobs a', '',
    '| a | 10:00 (18:00) | 5 | **FAIL** | FAIL: game died at 10:03 | 1 |', '| a-rerun1 | 11:00 (19:00) | 5 | PASS | PASS: x | 0 |',
    '| b | 11:10 (19:10) | 5 | **FAIL** | FAIL: noisy machine early | 0 |', '| b-flake | 11:20 (19:20) | 5 | PASS | note: flake triage of b: the same start from its snapshot PASSED, so that FAIL is flaky | 0 |',
    '## 2026-12-01T12:00 UTC, build def5678, jobs a', '', '| a | 12:00 (20:00) | 5 | **FAIL** | FAIL: game died | 1 |'].join('\n');
  const rows = parseMd('2026-12-01-queue-q-rerun2.md', md);
  assert.equal(rows.length, 6); assert.equal(rows[0].key.queue, 'q'); assert.equal(rows[2].key.job, 'a');
  const f = flips(rows);
  assert.equal(f.keys, 3); assert.equal(f.multi, 2, 'a@abc1234 (the repeated row counts once) and b@abc1234');
  assert.deepEqual(f.flip.map(e => [e.key.job, e.key.build, e.rows.map(r => r.verdict).join(','), e.cause]), [['a', 'abc1234', 'FAIL,PASS', 'crash'], ['b', 'abc1234', 'FAIL,PASS', 'noisy machine']]);
  assert.deepEqual(triage(rows), { flaky: 1, reproduces: 0 });
  assert.equal(causeOf('FAIL', 'cycle.ts --restart exit 1'), 'game start or load (cycle.ts / probe server)');
  assert.equal(causeOf('FAIL', 'FAIL: events not fired: log /x/'), 'expected events not fired');
  assert.equal(causeOf('FAIL', 'FAIL: compat_visit_status failed: {"a":0}'), 'repro step failed');
  console.log('flake-report self-check ok');
}

if (import.meta.main) {
  const a = process.argv.slice(2), opt = (n: string) => { const i = a.indexOf(n); return i >= 0 ? a[i + 1] : undefined; };
  if (a.includes('--self-check')) selfCheck();
  else {
    const top = Number(opt('--top') ?? 25), since = opt('--since') ?? '', qf = opt('--queue') ?? '';
    const rows = readdirSync(DIR).filter(n => n.endsWith('.md') && n.slice(0, 10) >= since).flatMap(n => parseMd(n, readFileSync(join(DIR, n), 'utf8'))).filter(r => r.key.queue.includes(qf));
    const f = flips(rows), t = triage(rows), by = new Map<string, number>();
    for (const e of f.flip) by.set(e.cause, (by.get(e.cause) ?? 0) + 1);
    console.log(`${rows.length} rows, ${f.keys} job+build keys, ${f.multi} run 2+ times on one build, ${f.flip.length} both PASS and FAIL/CRASH on one build`);
    console.log(`flips by the first non-PASS row's cause: ${[...by].sort((x, y) => y[1] - x[1]).map(([c, n]) => `${c} ${n}`).join(', ')}`);
    if (t.flaky + t.reproduces) console.log(`rewindRetry triage: ${t.flaky} flaky, ${t.reproduces} reproduced`);
    for (const e of f.flip.sort((x, y) => y.rows.length - x.rows.length).slice(0, top))
      console.log(`  ${e.key.queue} ${e.key.job} @${e.key.build}: ${e.rows.map(r => r.verdict).join(' ')} | ${e.cause}: ${e.bad.detail.replace(/<br>/g, ' / ').slice(0, 120)}`);
  }
}
