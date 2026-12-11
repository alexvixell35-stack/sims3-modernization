// Repin every not-started queue to a registered build set (AGENTS.md "Token discipline" (4): a script, not an agent).
//   node tools/harness/repin.ts <build-set> [--queues <glob>] [--dry-run]
//   node tools/harness/repin.ts --self-test
// A build set is the tag <set> of docs/data/builds.json entries ts3native.asi.<set> (required), ts3native.ini.<set>,
// ts3fixes.package.<set> and ts3agent.package.<set> (each key is only repinned when its entry exists).
// Per job it sets asi / iniBase / fixesPackage / fixesBuild / agentPackage (game-copy/ts3... paths; "tested" stays) and moves the
// ts3native version read-back: logRequire / logForbid / regexCases keys `^ts3native <ver> ` and their match lines.
// Skipped: queues with results (jsonl rows or a results md: started), a queue-level "repin": false, and jobs with a "pinReason"
// (deliberate release / baseline / old-build pins, queue.ts pinWarnings). All checks of queue.ts parse (regexCases, version
// pin) run as `queue.ts <file> --dry-run` on the new text first; a failing queue is left untouched.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join } from 'node:path';

const ROOT = join(import.meta.dirname, '..', '..');
const mainRoot = (() => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 15000 }).trim()); } catch { return ROOT; } })();

export type Build = { name: string; kind?: string; version?: string };
const KEYS: Record<string, string> = { asi: 'native.asi', iniBase: 'native.ini', fixesPackage: 'fixes.package', fixesBuild: 'fixes.package', agentPackage: 'agent.package' };
const VAL = /^((?:game-copy\/)?ts3(?:native\.asi|native\.ini|fixes\.package|agent\.package)\.)(.+)$/;
const reEsc = (v: string) => v.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const jsonFrag = (s: string) => JSON.stringify(s).slice(1, -1);
const tag = (v: string) => { const m = VAL.exec(v); return m ? m[2] : undefined; };

// glob (* and ?) over the queue file base name, without .json
export const globRe = (g: string) => new RegExp('^' + g.replace(/\.json$/, '').split('*').map(p => p.split('?').map(reEsc).join('.')).join('.*') + '$');

type Plan = { pairs: [string, string][]; oldTags: string[]; notes: string[] };
// what one unit (job object or the queue's non-job keys) changes: [old, new] string pairs on JSON text fragments
function unitPairs(u: any, set: string, byName: Map<string, Build>, plan: Plan, skipTags: Set<string>) {
  const walk = (o: any) => {
    if (!o || typeof o !== 'object' || o.pinReason) return; // nested pinned objects (a smoke job) stay
    for (const [k, v] of Object.entries(o)) {
      if (typeof v === 'string' && KEYS[k]) {
        const m = VAL.exec(v);
        if (!m || !v.replace(/^game-copy\//, '').startsWith(`ts3${KEYS[k]}.`)) continue;
        if (!byName.has(`ts3${KEYS[k]}.${set}`)) { plan.notes.push(`${k}: no ts3${KEYS[k]}.${set}`); continue; }
        if (m[2] === set) continue;
        plan.pairs.push([JSON.stringify(v), JSON.stringify(m[1] + set)]);
        if (k === 'asi') { skipTags.add(m[2]); plan.oldTags.push(m[2]); }
      } else if (v && typeof v === 'object') walk(v);
    }
  };
  walk(u);
}
// version read-back pairs (regex-escaped form inside keys, plain form in `ts3native <ver> ` lines)
function versionPairs(oldVers: string[], newVer: string): [string, string][] {
  const out: [string, string][] = [];
  for (const o of oldVers) if (o !== newVer) {
    out.push([jsonFrag(reEsc(o)), jsonFrag(reEsc(newVer))]);
    out.push([`ts3native ${jsonFrag(o)} `, `ts3native ${jsonFrag(newVer)} `]);
  }
  return out;
}
const apply = (t: string, pairs: [string, string][]) => pairs.reduce((s, [a, b]) => s.split(a).join(b), t);
const deepMap = (x: any, f: (s: string) => string): any =>
  x && typeof x === 'object' && x.pinReason ? x : typeof x === 'string' ? JSON.parse(f(JSON.stringify(x))) : Array.isArray(x) ? x.map(y => deepMap(y, f))
    : x && typeof x === 'object' ? Object.fromEntries(Object.entries(x).map(([k, v]) => [JSON.parse(f(JSON.stringify(k))), deepMap(v, f)])) : x;

export type Result = { status: 'ok' | 'same' | 'skip' | 'fail'; why: string; text?: string; oldBuild: string };
// new queue text for build set `set`; pure (no file access)
export function repinText(text: string, set: string, builds: Build[]): Result {
  const byName = new Map(builds.map(b => [b.name, b]));
  const asiNew = byName.get(`ts3native.asi.${set}`);
  if (!asiNew) return { status: 'fail', why: `no ts3native.asi.${set} in builds.json`, oldBuild: '-' };
  const json = JSON.parse(text);
  if (json.repin === false) return { status: 'skip', why: 'repin: false', oldBuild: '-' };
  const jobs: any[] = Array.isArray(json) ? json : json.jobs;
  const rest = Array.isArray(json) ? {} : { ...json, jobs: undefined };
  const live = jobs.filter(j => !j.pinReason), pinned = jobs.filter(j => j.pinReason);
  const plan: Plan = { pairs: [], oldTags: [], notes: [] };
  const oldTags = new Set<string>();
  for (const u of [...live, rest]) unitPairs(u, set, byName, plan, oldTags);
  if (!live.length && !plan.pairs.length) return { status: 'skip', why: 'all jobs have pinReason', oldBuild: [...new Set(jobs.map(j => tag(j.asi)))].join(',') };
  const oldVers = [...oldTags].map(t => byName.get(`ts3native.asi.${t}`)?.version).filter((v): v is string => !!v);
  const pairs = [...new Map([...plan.pairs, ...(asiNew.version ? versionPairs(oldVers, asiNew.version) : [])]).entries()];
  const oldBuild = [...oldTags].join(',') || '-';
  if (!pairs.length) return { status: 'same', why: `already on ${set}${plan.notes.length ? ` (${plan.notes.join('; ')})` : ''}`, oldBuild: set };
  const nested: any[] = [];
  JSON.stringify(rest, (_k, v) => { if (v && v.pinReason) nested.push(v); return v; });
  const pinnedText = JSON.stringify(pinned) + JSON.stringify(nested);
  const mixed = pairs.some(([a]) => pinnedText.includes(a));
  let out: string;
  if (!mixed) out = apply(text, pairs);
  else { // a pinned job shares a string: rewrite the live jobs only, needs a format JSON.stringify reproduces
    const nl = text.includes('\r\n') ? '\r\n' : '\n';
    const fmt = [2, 1, 4, '\t'].find(ind => { const s = JSON.stringify(json, null, ind).replace(/\n/g, nl); return s === text || s + nl === text; });
    if (fmt === undefined) return { status: 'skip', why: 'a pinned job shares the old build and the file is not JSON.stringify-formatted: repin by hand', oldBuild };
    const f = (s: string) => apply(s, pairs);
    const j2 = Array.isArray(json) ? json.map(j => j.pinReason ? j : deepMap(j, f))
      : { ...deepMap(rest, f), jobs: json.jobs.map((j: any) => j.pinReason ? j : deepMap(j, f)) };
    if (!Array.isArray(json)) for (const k of Object.keys(json)) if (j2[k] === undefined) delete j2[k];
    out = JSON.stringify(Array.isArray(json) ? j2 : Object.fromEntries(Object.keys(json).map(k => [k, j2[k]])), null, fmt).replace(/\n/g, nl) + (text.endsWith(nl) ? nl : '');
  }
  JSON.parse(out);
  return out === text ? { status: 'same', why: 'no change', oldBuild } : { status: 'ok', why: plan.notes.join('; ') || 'repinned', text: out, oldBuild };
}

// a queue is started when it has results rows or a results md (queue.ts: probe-out/queue/<name>-<date>.jsonl, docs/data/results/<date>-queue-<name>[.machine].md)
export function started(name: string, roots: string[]): string | undefined {
  const j = new RegExp(`^${reEsc(name)}-\\d{4}-\\d\\d-\\d\\d\\.jsonl$`), m = new RegExp(`^\\d{4}-\\d\\d-\\d\\d-queue-${reEsc(name)}(\\.[\\w-]+)?\\.md$`);
  for (const r of roots) {
    for (const [d, re] of [[join(r, 'probe-out', 'queue'), j], [join(r, 'docs', 'data', 'results'), m]] as [string, RegExp][]) {
      if (!existsSync(d)) continue;
      const hit = readdirSync(d).find(f => re.test(f) && (d.endsWith('queue') ? readFileSync(join(d, f), 'utf8').trim() !== '' : true));
      if (hit) return hit;
    }
  }
  return undefined;
}

function main(argv: string[]) {
  const set = argv.find(a => !a.startsWith('--') && argv[argv.indexOf(a) - 1] !== '--queues');
  const gi = argv.indexOf('--queues'), glob = gi >= 0 ? argv[gi + 1] : '*', dry = argv.includes('--dry-run');
  if (!set) { console.error('usage: node tools/harness/repin.ts <build-set> [--queues <glob>] [--dry-run]'); process.exit(2); }
  const builds: Build[] = JSON.parse(readFileSync(join(ROOT, 'docs', 'data', 'builds.json'), 'utf8')).builds;
  const re = globRe(glob), dir = join(ROOT, 'tools', 'harness', 'queues');
  const tmp = mkdtempSync(join(tmpdir(), 'repin-'));
  const rows: string[][] = []; let fails = 0;
  try {
    for (const f of readdirSync(dir).filter(f => f.endsWith('.json') && re.test(basename(f, '.json'))).sort()) {
      const name = basename(f, '.json'), p = join(dir, f), text = readFileSync(p, 'utf8');
      const st = started(name, [...new Set([ROOT, mainRoot])]);
      if (st) { rows.push([name, '-', '-', `skip: started (${st})`]); continue; }
      let r: Result;
      try { r = repinText(text, set, builds); } catch (e) { r = { status: 'fail', why: `parse: ${(e as Error).message}`, oldBuild: '-' }; }
      if (r.status === 'ok') { // queue.ts parse checks (regexCases, version pin, missing files) on a copy first
        const t = join(tmp, f); writeFileSync(t, r.text!);
        try { execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'queue.ts'), t, '--dry-run'], { windowsHide: true, cwd: ROOT, stdio: 'pipe', timeout: 120000 }); }
        catch (e: any) { r = { status: 'fail', why: `queue.ts --dry-run: ${String(e.stderr || e.stdout || e.message).trim().split('\n').filter(Boolean).slice(-1)[0]?.slice(0, 160)}`, oldBuild: r.oldBuild }; }
      }
      if (r.status === 'ok' && !dry) writeFileSync(p, r.text!);
      if (r.status === 'fail') fails++;
      if (r.status === 'same' && r.why === `already on ${set}`) continue; // nothing to say
      rows.push([name, r.oldBuild, r.status === 'skip' || r.status === 'fail' ? '-' : set, r.status === 'ok' ? (dry ? 'OK (dry-run, not written)' : 'OK') : `${r.status === 'fail' ? 'fail' : r.status}: ${r.why}`]);
    }
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  const w = [0, 1, 2].map(i => Math.max(['queue', 'old build', 'new build'][i].length, ...rows.map(r => r[i].length)));
  console.log(['queue', 'old build', 'new build', 'result'].map((h, i) => i < 3 ? h.padEnd(w[i]) : h).join('  '));
  for (const r of rows) console.log(r.map((c, i) => i < 3 ? c.padEnd(w[i]) : c).join('  '));
  console.log(`${rows.filter(r => r[3].startsWith('OK')).length} OK, ${rows.filter(r => r[3].startsWith('skip')).length} skip, ${fails} fail${dry ? ' (dry-run)' : ''}`);
  process.exit(fails ? 1 : 0);
}

function selfTest() {
  const builds: Build[] = [
    { name: 'ts3native.asi.old1', version: '0.36.300-old1' }, { name: 'ts3native.asi.new1', version: '0.36.308-new1' },
    { name: 'ts3native.ini.new1' }, { name: 'ts3fixes.package.new1' },
  ];
  const q = (jobs: any[], extra: any = {}) => JSON.stringify({ note: 'n', ...extra, jobs }, null, 2) + '\n';
  const vre = '^ts3native 0\\.36\\.300-old1 ';
  const job = (id: string, extra: any = {}) => ({
    id, asi: 'game-copy/ts3native.asi.old1', iniBase: 'game-copy/ts3native.ini.old1', fixesPackage: 'game-copy/ts3fixes.package.old1',
    logRequire: { [vre]: 1 }, regexCases: { [vre]: { match: ['ts3native 0.36.300-old1 2026-01-01 00:00:00'], noMatch: ['ts3native 0.36.200-x 2026-01-01 00:00:00'] } }, ...extra,
  });
  // text path: both jobs repinned, keys, paths, match lines
  let r = repinText(q([job('a'), job('b')]), 'new1', builds);
  assert.equal(r.status, 'ok'); assert.equal(r.oldBuild, 'old1');
  let j = JSON.parse(r.text!);
  assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[0].iniBase, 'game-copy/ts3native.ini.new1'); assert.equal(j.jobs[0].fixesPackage, 'game-copy/ts3fixes.package.new1');
  const [k] = Object.keys(j.jobs[0].regexCases), line = 'ts3native 0.36.308-new1 2026-11-18 23:10:00';
  assert.ok(new RegExp(k).test(line)); assert.ok(!new RegExp(k).test('ts3native 0.36.300-old1 2026-01-01 00:00:00')); assert.ok(new RegExp(k).test(j.jobs[0].regexCases[k].match[0]));
  assert.ok(!new RegExp(k).test(j.jobs[0].regexCases[k].noMatch[0])); assert.ok(Object.keys(j.jobs[0].logRequire).includes(k));
  assert.ok(!r.text!.includes('old1'));
  // same set again: nothing to do; missing set: fail; no agent entry: key left alone
  assert.equal(repinText(r.text!, 'new1', builds).status, 'same');
  assert.equal(repinText(q([job('a')]), 'nope', builds).status, 'fail');
  r = repinText(q([job('a', { agentPackage: 'game-copy/ts3agent.package.old1' })]), 'new1', builds);
  assert.equal(JSON.parse(r.text!).jobs[0].agentPackage, 'game-copy/ts3agent.package.old1'); assert.match(r.why, /agentPackage: no ts3agent\.package\.new1/);
  // opt-outs: queue-level repin false; all jobs pinReason; one pinned job (hand-formatted file, text path) keeps its build
  assert.equal(repinText(q([job('a')], { repin: false }), 'new1', builds).status, 'skip');
  assert.equal(repinText(q([job('a', { pinReason: 'baseline' })]), 'new1', builds).status, 'skip');
  const pinnedOther = job('p', { pinReason: 'baseline arm', asi: 'game-copy/ts3native.asi.zzz', iniBase: 'game-copy/ts3native.ini.zzz' });
  r = repinText(q([job('a'), pinnedOther]), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.zzz');
  // a pinned job sharing the old build: JSON path keeps it, repins the live one
  r = repinText(q([job('a'), job('p', { pinReason: 'baseline arm' })]), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.old1');
  assert.ok(Object.keys(j.jobs[1].logRequire)[0].includes('old1')); assert.ok(Object.keys(j.jobs[0].logRequire)[0].includes('new1'));
  // ... but a hand-formatted file with a shared pinned build is refused, not mangled
  r = repinText(q([job('a'), job('p', { pinReason: 'x' })]).replace('"note": "n"', '"note":   "n"'), 'new1', builds);
  assert.equal(r.status, 'skip'); assert.match(r.why, /by hand/);
  // "tested" stays; bare array queues work
  r = repinText(JSON.stringify([{ id: 'a', asi: 'tested' }, job('b')]), 'new1', builds);
  assert.equal(JSON.parse(r.text!)[0].asi, 'tested'); assert.equal(JSON.parse(r.text!)[1].asi, 'game-copy/ts3native.asi.new1');
  // a nested pinned object (smoke job) stays put
  r = repinText(q([job('a')], { smoke: job('s', { pinReason: 'base' }) }), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.smoke.asi, 'game-copy/ts3native.asi.old1'); assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1');
  // glob
  assert.ok(globRe('jit-*-1129').test('jit-yb-time-1129')); assert.ok(!globRe('jit-*-1129').test('xjit-yb-1129')); assert.ok(globRe('a?c.json').test('abc')); assert.ok(!globRe('a.c').test('abc'));
  // started: jsonl rows or results md count, an empty jsonl and other queue names do not
  const t = mkdtempSync(join(tmpdir(), 'repin-st-'));
  try {
    for (const d of ['probe-out/queue', 'docs/data/results']) { rmSync(join(t, d), { recursive: true, force: true }); mkdirSync(join(t, d), { recursive: true }); }
    writeFileSync(join(t, 'probe-out/queue/q1-2026-11-29.jsonl'), '{"job":"a"}\n');
    writeFileSync(join(t, 'probe-out/queue/q2-2026-11-29.jsonl'), '');
    writeFileSync(join(t, 'docs/data/results/2026-11-29-queue-q3.md'), '# x');
    writeFileSync(join(t, 'probe-out/queue/q4-x-2026-11-29.jsonl'), '{"job":"a"}\n');
    assert.ok(started('q1', [t])); assert.equal(started('q2', [t]), undefined); assert.ok(started('q3', [t])); assert.equal(started('q4', [t]), undefined);
  } finally { rmSync(t, { recursive: true, force: true }); }
  console.log('repin self-test: ok');
}

if (import.meta.main) {
  if (process.argv.includes('--self-test')) selfTest(); else main(process.argv.slice(2));
}
