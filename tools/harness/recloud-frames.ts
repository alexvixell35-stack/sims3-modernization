// node tools/harness/recloud-frames.ts <ts3native.log>...  (one log = one arm) | --self-check
// Longest sim frame during each re-cloud walk, statics scan and commit. Needs [HitchAttr] HitchMs: the asi then writes
// "stage-frame: N ms" at the end of every sim frame that logged a "recloud stage=" line, so that line follows its stages.
// A stepped walk's frames between two stage lines have no stage-frame line; only their "hitch:" lines (>= HitchMs) count.
// Per arm (read from the "settings on:" line: release / new = stamp decides / shadow) it also prints the recloud-commit
// laps, the native recloud-write split and the longest commit frame per lot, and a verdict; then release against new.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import assert from 'node:assert';

// mutant: ["ranges of the last walk kept at begin","{ open.clear(); closing = []; }","{ }"]
// mutant: ["hitch line closes a range","if (frame[1] === undefined) continue;",""]
// mutant: ["shadow arm read as release","? 'shadow' : /kCloudedRecloudStampDecide","? 'release' : /kCloudedRecloudStampDecide"]
// mutant: ["disagreement line ignored","stamp.missed ||= 1;",""]
// mutant: ["no commit passes","if (!commits) fail.push","if (false) fail.push"]
// mutant: ["lot without a commit frame passes","if (Object.keys(commit).length < Object.keys(laps).length)","if (false)"]
// mutant: ["missed hit passes","if (stamp.missed) fail.push","if (false) fail.push"]
// mutant: ["slow hash passes","stamp.maxHash >= HASH_LIMIT_MS","stamp.maxHash > 1e9"]
// mutant: ["shadow with nothing compared passes","if (!stamp.ok) fail.push","if (false) fail.push"]
// mutant: ["commit without stamp line passes","if (stamp.ok + stamp.doubt < commits)","if (false)"]
// mutant: ["failed arm exits 0","if (failed) process.exitCode = 1;",""]
type Moment = 'walk' | 'statics' | 'commit';
const RANGES: [Moment, RegExp, RegExp][] = [
  ['walk', /^walk-(route|sliced)$/, /^walk-(house-end|sliced-end)$/],
  ['statics', /^statics-scan$/, /^statics-scan$/],
  ['commit', /^ids-walk$/, /^destroy$/],
];

export function frames(log: string): Record<Moment, number[]> {
  const out: Record<Moment, number[]> = { walk: [], statics: [], commit: [] };
  const open = new Map<Moment, number>(); // range in progress: its longest frame so far
  let closing: Moment[] = []; // its end stage is logged, the frame that holds it is not
  for (const line of log.split(/\r?\n/)) {
    const stage = /recloud stage=([a-z-]+) /.exec(line)?.[1];
    if (stage) {
      if (stage === 'begin') { open.clear(); closing = []; }
      for (const [m, first, last] of RANGES) {
        if (first.test(stage) && !open.has(m)) open.set(m, 0);
        if (last.test(stage) && open.has(m)) closing.push(m);
      }
      continue;
    }
    const frame = /^stage-frame: (\d+) ms|^hitch: frame (\d+) ms/.exec(line);
    if (!frame) continue;
    const ms = Number(frame[1] ?? frame[2]);
    for (const [m, max] of open) open.set(m, Math.max(max, ms));
    if (frame[1] === undefined) continue; // the hitch: line of a frame comes before or after its stage-frame: line
    for (const m of closing) { out[m].push(open.get(m)!); open.delete(m); }
    closing = [];
  }
  return out;
}

type Arm = 'release' | 'new' | 'shadow';
const HASH_LIMIT_MS = 40;

export function arm(log: string) {
  const on = /settings on: ([^\r\n]*)/g;
  const flags = [...log.matchAll(on)].map((m) => m[1]).join(', ');
  const kind: Arm = /kCloudedRecloudStampShadow\b/.test(flags) ? 'shadow' : /kCloudedRecloudStampDecide\b/.test(flags) ? 'new' : 'release';
  const laps: Record<string, Record<string, number>[]> = {}; // lot -> one {part: ms} per commit
  const writes: Record<string, string[]> = {};
  const commit: Record<string, number> = {}; // lot -> longest commit frame
  const stamp = { ok: 0, doubt: 0, decided: 0, missed: 0, extra: 0, maxHash: 0, maxRecord: 0 };
  let lot = '', commits = 0, seen = 0;
  const all = log.split(/\r?\n/);
  for (let i = 0; i < all.length; i++) {
    const line = all[i];
    let m = /recloud-commit: lot=(0x[0-9A-F]+) ms (.*)/.exec(line);
    if (m) {
      lot = m[1]; commits++;
      (laps[lot] ??= []).push(Object.fromEntries([...m[2].matchAll(/([a-z]+)=([\d.]+)/g)].map((x) => [x[1], Number(x[2])])));
    }
    m = /recloud-write lot=(0x[0-9A-F]+) us (.*)/.exec(line);
    if (m) (writes[m[1]] ??= []).push(m[2]);
    m = /recloud-stamp: lot=\S+ result=(ok|decided|doubt)/.exec(line);
    if (m) {
      stamp[m[1] as 'ok']++;
      const num = (k: string) => Number(new RegExp(` ${k}=([\\d.]+)`).exec(line)?.[1] ?? 0);
      stamp.missed += num('missed'); stamp.extra += num('extra');
      stamp.maxHash = Math.max(stamp.maxHash, num('stamp-ms')); stamp.maxRecord = Math.max(stamp.maxRecord, num('record-ms'));
    }
    if (/recloud-stamp: disagreement/.test(line)) stamp.missed ||= 1;
    // each commit frame belongs to the last commit line before it
    const n = frames(all.slice(seen, i + 1).join('\n')).commit;
    if (n.length && lot) { commit[lot] = Math.max(commit[lot] ?? 0, ...n); seen = i + 1; }
  }
  const fail: string[] = [];
  if (!commits) fail.push('no recloud-commit line');
  if (Object.keys(commit).length < Object.keys(laps).length) fail.push('a lot has no commit frame');
  if (stamp.missed) fail.push(`${stamp.missed} missed hit(s)`);
  if (kind !== 'release' && stamp.maxHash >= HASH_LIMIT_MS) fail.push(`hash ${stamp.maxHash} ms >= ${HASH_LIMIT_MS}`);
  if (kind === 'shadow') {
    if (!stamp.ok) fail.push('no compared commit');
    if (stamp.ok + stamp.doubt < commits) fail.push(`${commits - stamp.ok - stamp.doubt} commit(s) without a stamp line`);
  }
  return { kind, commits, laps, writes, commit, stamp, fail };
}

function report(files: string[]) {
  const longest: Record<string, Partial<Record<Arm, number>>> = {};
  let failed = false;
  for (const f of files) {
    const log = readFileSync(f, 'utf8'), a = arm(log);
    console.log(`${f}\n  arm=${a.kind} commits=${a.commits} verdict=${a.fail.length ? 'FAIL: ' + a.fail.join('; ') : 'PASS'}`);
    failed ||= a.fail.length > 0;
    for (const [m, v] of Object.entries(frames(log)))
      console.log(`  ${m}: ${v.length ? `n=${v.length} longest=${Math.max(...v)} ms all=${v.join(',')}` : 'no frame logged'}`);
    for (const [lot, rows] of Object.entries(a.laps)) {
      console.log(`  lot=${lot} commit-frame=${a.commit[lot] ?? '?'} ms`);
      console.log(`    laps max ms: ${Object.keys(rows[0]).map((k) => `${k}=${Math.max(...rows.map((r) => r[k] ?? 0))}`).join(' ')}`);
      for (const w of a.writes[lot] ?? []) console.log(`    write us: ${w}`);
      if (a.commit[lot] !== undefined) (longest[lot] ??= {})[a.kind] = Math.max(longest[lot][a.kind] ?? 0, a.commit[lot]);
    }
    const s = a.stamp;
    if (s.ok + s.doubt + s.decided)
      console.log(`  stamp: compared=${s.ok} doubt=${s.doubt} decided=${s.decided} missed=${s.missed} extra=${s.extra} max-stamp-ms=${s.maxHash} max-record-ms=${s.maxRecord}`);
  }
  console.log('longest commit frame, release against new (ms):');
  for (const [lot, v] of Object.entries(longest)) console.log(`  ${lot} release=${v.release ?? '?'} new=${v.new ?? '?'}`);
  if (failed) process.exitCode = 1;
}

if (process.argv[2] === '--self-check') {
  const s = (n: string) => `ts3fixes: recloud stage=${n} ms=1.0`;
  const log = [s('begin'), 'hitch: frame 900 ms (#1), cause gc', s('walk-route'), 'stage-frame: 40 ms', 'hitch: frame 300 ms (#2), x',
    s('walk-house-end'), 'stage-frame: 20 ms', s('statics-scan'), s('ids-walk'), 'stage-frame: 506 ms', s('destroy'), 'stage-frame: 7 ms'].join('\n');
  assert.deepStrictEqual(frames(log), { walk: [300], statics: [506], commit: [506] });
  const run = (on: string, missed: number, hash: number) => arm([`ts3fixes: settings on: kCloudedRecloud, ${on}`, s('begin'),
    s('ids-walk'), `ts3fixes: recloud-stamp: lot=0xA result=ok nodes=5 changed=0 stamp-ms=${hash} record-ms=1.0 walk-ms=200.0 missed=${missed} extra=0`,
    'clouded: recloud-write lot=0xA us lotsave=5 rest=1', 'ts3fixes: recloud-commit: lot=0xA ms census=1.5 nativewrite=200.0',
    s('destroy'), 'stage-frame: 700 ms'].join('\n'));
  const ok = run('kCloudedRecloudStampShadow', 0, 2);
  assert.deepStrictEqual([ok.kind, ok.fail, ok.commit, ok.laps['0xA'][0].nativewrite, ok.writes['0xA']], ['shadow', [], { '0xA': 700 }, 200, ['lotsave=5 rest=1']]);
  assert.deepStrictEqual(run('kCloudedRecloudStampShadow', 1, 41).fail, ['1 missed hit(s)', 'hash 41 ms >= 40']);
  assert.strictEqual(run('kCloudedRecloudStampDecide', 0, 2).kind, 'new');
  assert.deepStrictEqual(frames([s('walk-route'), 'stage-frame: 900 ms', s('begin'), s('walk-route'), s('walk-house-end'), 'stage-frame: 5 ms'].join('\n')).walk, [5]);
  const commitLine = 'ts3fixes: recloud-commit: lot=0xA ms census=1.0', on = 'ts3fixes: settings on: kCloudedRecloudStampShadow';
  assert.ok(arm('').fail.includes('no recloud-commit line'));
  assert.deepStrictEqual(arm([on, s('ids-walk'), commitLine].join('\n')).fail, ['a lot has no commit frame', 'no compared commit', '1 commit(s) without a stamp line']);
  assert.deepStrictEqual(arm([s('ids-walk'), commitLine, 'recloud-stamp: disagreement', s('destroy'), 'stage-frame: 1 ms'].join('\n')).fail, ['1 missed hit(s)']);
  const tmp = join(mkdtempSync(join(tmpdir(), 'recloud-frames-')), 'empty.log'); writeFileSync(tmp, '');
  try { assert.strictEqual(spawnSync(process.execPath, [import.meta.filename, tmp], { windowsHide: true, timeout: 60000 }).status, 1); }   // selftest-pure-ok: only the limit of a child run, no timing is judged
  finally { rmSync(dirname(tmp), { recursive: true, force: true }); }
  console.log('recloud-frames self-check ok');
} else if (process.argv.length > 2) {
  report(process.argv.slice(2));
} else console.error('usage: recloud-frames.ts <ts3native.log>... | --self-check');
