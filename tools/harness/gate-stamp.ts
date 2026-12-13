// Gate rule of a queue with "gateBranch" (docs/407; queue.ts asks at its start). No code freeze (Rodney 2026-12-13): the gate stamp belongs to the
// sha the pinned package set was built and gated from, never to the branch tip, so a later commit on the branch changes nothing.
// The gated sha of a set is found, not typed in: gate-check.ts leaves a stamp (probe-out/gate/<branch>.json, plus a git note on the commit) on a PASS,
// and docs/data/builds.json AT that sha must list every pinned file by sha256, built from a commit that is part of that sha.
// A rebuilt set has other hashes, so an older stamp never covers it. Unregistered file, no build commit, no stamp, FAIL stamp: refused.
// Limit: a set is compiled before its registration is committed, so compile commit and gated sha differ; the caller prints source changes between them.
//   node tools/harness/gate-stamp.ts --self-check
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

export type Stamp = { branch?: string; sha?: string; at?: string; pass?: boolean };
export type Row = { name: string; kind: string; sha256: string; commit?: string };
export type Pin = { path: string; sha256: string | null };   // null = file not here
export type GateEnv = { stamps: Stamp[]; rowsAt: (sha: string) => Row[] | null; contains: (sha: string, commit: string) => boolean };
export type GateResult = { sha: string; built: string[]; why?: undefined } | { why: string };
export function gateOf(branch: string, pins: Pin[], e: GateEnv): GateResult {
  if (!pins.length) return { why: 'the queue pins no registered package, so its built sha is unknown' };
  const gone = pins.filter(p => !p.sha256); if (gone.length) return { why: `pinned file missing: ${gone.map(p => p.path).join(', ')}` };
  const seen = new Set<string>(), whys: string[] = [];
  for (const s of e.stamps.filter(s => s?.branch === branch && /^[0-9a-f]{40}$/.test(s.sha ?? '')).sort((a, b) => (b.at ?? '').localeCompare(a.at ?? ''))) {
    const sha = s.sha!, at = sha.slice(0, 10); if (seen.has(sha)) continue; seen.add(sha);   // newest record of a sha counts
    if (s.pass === false) { whys.push(`${at}: the gate FAILED`); continue; }
    const rows = e.rowsAt(sha); if (!rows) { whys.push(`${at}: builds.json not readable there`); continue; }
    const built = new Set<string>(), bad: string[] = [];
    for (const p of pins) {
      const same = rows.filter(r => r.sha256 === p.sha256);   // one file may be registered under several set names
      if (!same.length) { bad.push(`${p.path} is not in builds.json there (rebuilt or never registered)`); continue; }
      if (same.every(r => r.kind === 'ini')) continue;        // an ini is not compiled; older ini rows name no commit
      const known = same.filter(r => r.commit); if (!known.length) { bad.push(`${p.path}: built sha unknown (no commit in builds.json)`); continue; }
      const own = known.find(r => e.contains(sha, r.commit!)); if (own) built.add(own.commit!); else bad.push(`${p.path} was built from ${known[0].commit}, not part of that sha`);
    }
    if (!bad.length) return { sha, built: [...built] };
    whys.push(`${at}: ${bad.join('; ')}`);
  }
  return { why: whys.length ? `stamp ${whys.join(' | stamp ')}` : 'no gate stamp of this branch' };
}

const PINS = ['asi', 'iniBase', 'fixesPackage', 'agentPackage'];
// pinned files of the jobs that run; "none" starts without ours; an iniBase outside game-copy is a file of the repo, not part of a set
export function pinsOf(jobs: Record<string, unknown>[], path: (v: string) => string, queueAgent?: unknown): Pin[] {
  const out = new Map<string, Pin>();
  for (const j of jobs) for (const k of PINS) {
    const v = j[k] ?? (k === 'agentPackage' ? queueAgent : undefined);
    if (typeof v !== 'string' || v === 'none' || out.has(v) || (k === 'iniBase' && !/game-copy[\\/]/.test(v))) continue;
    const f = path(v); out.set(v, { path: v, sha256: existsSync(f) ? createHash('sha256').update(readFileSync(f)).digest('hex') : null });
  }
  return [...out.values()];
}
export function gateEnv(root: string): GateEnv & { changed: (from: string, to: string) => string[] } {
  const git = (...a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, timeout: 60_000, maxBuffer: 1 << 28, stdio: ['ignore', 'pipe', 'ignore'] });
  return { stamps: [], rowsAt: sha => { try { return JSON.parse(git('show', `${sha}:docs/data/builds.json`)).builds; } catch { return null; } },
    contains: (sha, c) => { try { git('merge-base', '--is-ancestor', c, sha); return true; } catch { return false; } },
    changed: (from, to) => git('diff', '--name-only', from, to, '--', 'mods', 'native').split('\n').filter(Boolean) };
}
// the stamp file, and the notes (a later gate pass of the branch replaces the file)
export function readStamps(root: string, branch: string): Stamp[] {
  const git = (...a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, timeout: 60_000, stdio: ['ignore', 'pipe', 'ignore'] }), out: Stamp[] = [];
  try { out.push(JSON.parse(readFileSync(join(dirname(resolve(root, git('rev-parse', '--git-common-dir').trim())), 'probe-out', 'gate', `${branch.replace(/[\\/]/g, '__')}.json`), 'utf8'))); } catch { /* no stamp file */ }
  let list: string[] = []; try { list = git('notes', '--ref=gates', 'list').split('\n').filter(Boolean); } catch { /* no notes */ }
  // a note counts for the commit it is on, whatever sha its text names
  for (const l of list) try { const on = l.split(' ')[1], n = JSON.parse(git('notes', '--ref=gates', 'show', on)); if (n.sha === on) out.push(n); } catch { /* not a gate record */ }
  return out;
}
// A public copy of the repo (no tools/public-strip.json: publish-public.ts always removes it) has none of our stamps or lane branches, and a tester
// pins a build of their own: without any stamp of that branch the rule does not apply there. A stamp that is there is judged as always.
export function queueGate(root: string, branch: string, pins: Pin[]): { ok: boolean; line: string } {
  const e = gateEnv(root); e.stamps = readStamps(root, branch);
  if (!existsSync(join(root, 'tools/public-strip.json')) && !e.stamps.some(s => s?.branch === branch)) return { ok: true, line: `${branch} is a branch of the maintainers, no stamp of it in a public copy: not checked` };
  const r = gateOf(branch, pins, e);
  if (r.why !== undefined) return { ok: false, line: r.why };
  const ch = r.built.flatMap(c => e.changed(c, r.sha));
  return { ok: true, line: `${branch} passed at ${r.sha.slice(0, 10)}, the sha of the pinned set (built at ${r.built.join(', ') || 'no compiled file'})${ch.length ? `; mods/native files changed between build and gate: ${[...new Set(ch)].join(', ')}` : ''}` };
}

// mutant: ["FAIL stamp accepted", "if (s.pass === false) {", "if (false) {"]
// mutant: ["stamp of another branch accepted", "s?.branch === branch && ", ""]
// mutant: ["short or missing sha accepted", "/^[0-9a-f]{40}$/.test(s.sha ?? '')", "true"]
// mutant: ["older PASS beats a newer FAIL", "(b.at ?? '').localeCompare(a.at ?? '')", "(a.at ?? '').localeCompare(b.at ?? '')"]
// mutant: ["older record of a sha counted", "if (seen.has(sha)) continue; ", ""]
// mutant: ["rebuilt set accepted", "r.sha256 === p.sha256", "true"]
// mutant: ["unregistered pin ignored", "if (!same.length) { bad.push(", "if (!same.length) { void ("]
// mutant: ["unknown built sha accepted", "if (!known.length) { bad.push(", "if (!known.length) { void ("]
// mutant: ["foreign build accepted", "e.contains(sha, r.commit!)", "true"]
// mutant: ["no pins accepted", "if (!pins.length) return", "if (false) return"]
// mutant: ["missing file accepted", "if (gone.length) return", "if (false) return"]
// mutant: ["unreadable builds.json accepted", "if (!rows) { whys.push(", "if (false) { whys.push("]
// mutant: ["ini row without commit refused", "if (same.every(r => r.kind === 'ini')) continue;", ""]
// mutant: ["only the newest stamp read", "whys.push(`${at}: ${bad.join('; ')}`);", "return { why: bad.join() };"]
// mutant: ["queue-level agent not checked", "(k === 'agentPackage' ? queueAgent : undefined)", "undefined"]
// mutant: ["asi none looked up", "v === 'none' || ", ""]
// mutant: ["private repo skips the gate", "if (!existsSync(join(root, 'tools/public-strip.json')) && ", "if ("]
// mutant: ["public copy skips a stamp that is there", " && !e.stamps.some(s => s?.branch === branch)) return", ") return"]
// mutant: ["tester refused", "return { ok: true, line: `${branch} is a branch", "return { ok: false, line: `${branch} is a branch"]
// mutant: ["note text trusted over its commit", "if (n.sha === on) out.push(n);", "out.push(n);"]
function selfCheck() {
  const S = 'a'.repeat(40), S2 = 'b'.repeat(40), B = 'merge/x', h = (c: string) => c.repeat(64);
  const rows: Row[] = [{ name: 'asi.x', kind: 'asi', sha256: h('1'), commit: 'c1' }, { name: 'fix.x', kind: 'ts3fixes', sha256: h('2'), commit: 'c1' }, { name: 'ini.x', kind: 'ini', sha256: h('3') },
    { name: 'old', kind: 'asi', sha256: h('4') }, { name: 'lane', kind: 'asi', sha256: h('5'), commit: 'lane1' }];
  const pin = (c: string): Pin => ({ path: `p${c}`, sha256: h(c) }), set = [pin('1'), pin('2'), pin('3')], ok: Stamp = { branch: B, sha: S, at: '2026-12-13T01:00:00Z' };
  const run = (stamps: Stamp[], pins = set, at: Record<string, Row[]> = { [S]: rows }) => gateOf(B, pins, { stamps, rowsAt: s => at[s] ?? null, contains: (_s, c) => c === 'c1' });
  const no = (r: GateResult, re: RegExp) => assert.match(r.why ?? `accepted ${(r as { sha: string }).sha}`, re);
  assert.deepEqual(run([ok]), { sha: S, built: ['c1'] }, 'valid stamp: the branch tip is not even asked for');
  no(run([]), /^no gate stamp/); no(run([{ ...ok, branch: 'merge/y' }]), /^no gate stamp/); no(run([{ ...ok, sha: undefined }]), /^no gate stamp/);
  no(run([{ ...ok, pass: false }]), /FAILED/); no(run([ok, { ...ok, pass: false, at: '2026-12-13T02:00:00Z' }]), /FAILED/);
  // a later gate pass with a rebuilt set: the older set still has its own stamp; the rebuilt one is not covered by the older stamp
  const later = { ...ok, sha: S2, at: '2026-12-13T03:00:00Z' }, rebuilt = [{ ...rows[0], sha256: h('9') }, rows[1], rows[2]];
  assert.equal((run([later, ok], set, { [S]: rows, [S2]: rebuilt }) as { sha: string }).sha, S); no(run([ok], [pin('9')]), /not in builds\.json there/);
  no(run([ok], [pin('1'), pin('4')]), /built sha unknown/); no(run([ok], [pin('5')]), /built from lane1, not part of that sha/);
  no(run([ok], []), /built sha is unknown/); no(run([ok], [{ path: 'gone', sha256: null }]), /^pinned file missing: gone/); no(run([ok], set, {}), /builds\.json not readable/);
  const me = import.meta.filename;
  assert.deepEqual(pinsOf([{ asi: 'none', iniBase: 'native/a.ini', fixesPackage: me }, { asi: 'x', iniBase: 'game-copy/b.ini' }], v => v, 'agent').map(p => [p.path, !!p.sha256]),
    [[me, true], ['agent', false], ['x', false], ['game-copy/b.ini', false]]);
  // real repo in a temp folder: gated commit, then the branch moves on
  const d = mkdtempSync(join(tmpdir(), 'gate-stamp-')), g = (...a: string[]) => execFileSync('git', ['-C', d, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8', windowsHide: true, timeout: 30_000, stdio: ['ignore', 'pipe', 'ignore'] }).trim();
  try {
    const put = (f: string, t: string) => { mkdirSync(dirname(join(d, f)), { recursive: true }); writeFileSync(join(d, f), t); }, commit = (m: string) => { g('add', 'mods', 'docs'); g('commit', '-qm', m); return g('rev-parse', 'HEAD'); };
    g('init', '-q', '-b', 'b'); put('mods/a.cs', '1'); put('docs/x', '1'); put('tools/public-strip.json', '{}'); put('game-copy/asi', 'one'); const pins = () => pinsOf([{ asi: 'game-copy/asi' }], v => join(d, v));
    const c = commit('source'); put('docs/data/builds.json', JSON.stringify({ builds: [{ name: 'asi', kind: 'asi', sha256: pins()[0].sha256, commit: c }] })); const gated = commit('registered');
    assert.deepEqual([queueGate(d, 'b', pins()).ok, queueGate(d, 'b', pins()).line], [false, 'no gate stamp of this branch'], 'the private repo refuses without a stamp');
    rmSync(join(d, 'tools/public-strip.json')); assert.ok(queueGate(d, 'b', pins()).ok && /public copy: not checked/.test(queueGate(d, 'b', pins()).line), 'a tester starts');
    put('probe-out/gate/b.json', JSON.stringify({ branch: 'b', sha: 'f'.repeat(40), pass: false })); assert.ok(!queueGate(d, 'b', pins()).ok, 'public copy with a stamp: judged'); put('tools/public-strip.json', '{}');
    put('probe-out/gate/b.json', JSON.stringify({ branch: 'b', sha: gated, at: '1' })); assert.ok(queueGate(d, 'b', pins()).ok, 'tip = gated sha');
    put('mods/a.cs', '2'); const tip = commit('later work'); const moved = queueGate(d, 'b', pins());
    assert.ok(moved.ok && moved.line.includes(gated.slice(0, 10)) && !/changed between/.test(moved.line), 'tip moved on: still the gated sha');
    put('probe-out/gate/b.json', JSON.stringify({ branch: 'b', sha: tip, at: '2' })); assert.match(queueGate(d, 'b', pins()).line, /changed between build and gate: mods\/a\.cs/);
    put('probe-out/gate/b.json', '{}'); g('notes', '--ref=gates', 'add', '-m', JSON.stringify({ branch: 'b', sha: gated, at: '1' }), tip);
    assert.ok(!queueGate(d, 'b', pins()).ok, 'a note on another commit does not count');
    g('notes', '--ref=gates', 'add', '-m', JSON.stringify({ branch: 'b', sha: gated, at: '1' }), gated); assert.ok(queueGate(d, 'b', pins()).ok, 'stamp file replaced: the note still counts');
    put('game-copy/asi', 'two'); assert.match(queueGate(d, 'b', pins()).line, /not in builds\.json there/);
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('gate-stamp self-check ok');
}
if (process.argv.includes('--self-check') && process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) selfCheck();
