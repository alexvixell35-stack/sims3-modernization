// A frame saved by a released Ts3Fixes must not resume in a wrong or incompatible body of the working tree (tools/old-frames.ts,
// docs/handoff/hookframes-review-1224.md). Builds each released base and the tree. A FAIL row passes only with its own allow.txt
// line, which pins the exact difference; an unused line FAILs. Without the game assemblies and call graph (TS3_REF_DIR, else
// game-copy/assemblies) or, in CI, without the release tags: SKIP after the self-check.
//   node tools/selftest/oldframes/run.ts [--self-check] [--print]   (--print: each unallowed row as an allow.txt line to fill in)
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { buildRef, compareFrames, INDEX, methodsOf, REF_DIR, refusedSums, type Frames, type M } from '../../old-frames.ts';
import { methodSums } from '../../il-checksum.ts';
import type { Index } from '../../managed-callgraph.ts';

const BASES = ['v0.3.5', 'v0.3.6', 'v0.3.7'];  // the releases players have saves from: every difference is checked
// older releases: a refused frame there is accepted, so only a frame resuming in another method is checked (allow.txt `@old`)
const OLD = [...[5, 6, 7, 8, 9, 10, 11, 12].map(n => `v0.2.${n}`), ...[0, 1, 2, 3, 4].map(n => `v0.3.${n}`)];

// mutant: ["wrong landing of an old release not seen", "r.diff.startsWith('resumes ')", "false"]
export function landings(rows: Frames['fail']): Frames['fail'] {
  const plain = (s: string) => s.replace(/b__[0-9a-f]+/g, 'b__');  // a lambda's number differs per release
  return rows.filter(r => r.diff.startsWith('resumes ')).map(r => ({ ...r, key: plain(r.key), diff: plain(r.diff.split('; ')[0]) }));
}

// A refused sum has no SsRemap fallback: a saved frame of a present method with it comes back only by the name it is saved under.
// A hook is saved as (hook class, GAME method) (SwapMethod keeps the target's name), so the class needs that method with this sum,
// or inherits the hooked target itself. A lambda is saved as <Method> and Read takes no one of two.
// Lambdas that share that name but are on no saved stack [inferred]: FcTick runs from CbStep (plain CbTask) and agent commands.
const NEVER_SAVED = ['<FcTick>b__'];
type Sum = { type: string; method: string; sum: number };
// mutant: ["hook saved under its own name", "if (!hooked.length) {", "if (true) {"]
// mutant: ["any checksum will do", "x.method === game && x.sum === m.sum", "x.method === game"]
// mutant: ["twin lambdas pass", "if (twins > 1", "if (false"]
// mutant: ["installed method not named Hook passes", "|| named(m.method)", ""]
export function unresolved(refused: number[], sums: Sum[], src: string): string[] {
  const patches = [...src.matchAll(/\bPatch\(\s*(?:typeof\(([\w.]+)\)|\w+),\s*"(\w+)",[^;]*?typeof\((\w+)\),\s*"(\w+)",\s*"\w+"\)/g)];
  const bad: string[] = [];
  for (const m of sums.filter(x => refused.includes(x.sum))) {
    const cls = m.type.split(/[.+]/).pop()!, hooked = patches.filter(p => p[3] === cls && p[4] === m.method), at = `0x${m.sum.toString(16)} ${cls}.${m.method}`;
    if (!hooked.length) {
      const lambda = /^<\w+>b__/.exec(m.method)?.[0];
      const twins = lambda ? sums.filter(x => x.type === m.type && x.method.startsWith(lambda)).length : 1;
      // installed = named Hook, or named in a string or nameof (a patch form the regex misses); a game-named copy is what a hook is saved as
      const named = (n: string) => src.includes(`"${n}"`) || new RegExp(`nameof\\([\\w.]*\\b${n}\\)`).test(src);
      if (!lambda && (/Hook$/.test(m.method) || named(m.method)) && !patches.some(p => p[3] === cls && p[2] === m.method)) bad.push(`${at}: no Patch call found, saved name unknown`);
      else if (twins > 1 && !NEVER_SAVED.includes(lambda!)) bad.push(`${at}: ${twins} lambdas saved as ${lambda}`);
    }
    for (const [, target, game] of hooked) {
      const own = sums.some(x => x.type === m.type && x.method === game && x.sum === m.sum);
      const inherits = !!target && new RegExp(`class ${cls}\\s*:\\s*${target.replace(/\./g, '\\.')}\\b`).test(src);
      if (!own && !inherits) bad.push(`${at}: saved as ${cls}.${game}, no such method with this checksum`);
    }
  }
  return bad;
}

// a release tag newer than every base: its players' saves would go unchecked (v0.3.7 was missed, docs/1021 §6)
// mutant: ["newer release not noticed", "return newest && !bases.includes(newest) ? newest : null;", "return null;"]
export function unlisted(tags: string[], bases: string[]): string | null {
  const newest = tags.filter(t => /^v\d+\.\d+\.\d+$/.test(t)).sort((a, b) => a.localeCompare(b, 'en', { numeric: true })).at(-1);
  return newest && !bases.includes(newest) ? newest : null;
}

// allow.txt: `Class.Method@<base>` TAB difference TAB reason
export function check(rows: Frames['fail'], base: string, allow: string): { bad: Frames['fail']; unused: string[] } {
  const lines = allow.split(/\r?\n/).filter(l => l.trim() && !l.startsWith('#')).map(l => {
    const f = l.split('\t');
    if (f.length !== 3 || !f.every(x => x.trim()) || ![...BASES, 'old'].includes(f[0].split('@')[1])) throw new Error(`allow.txt: need "Class.Method@<base>\\tdifference\\treason": ${l}`);
    return f;
  }).filter(f => f[0].endsWith('@' + base));
  const used = new Set<string[]>();
  const bad = rows.filter(r => { const hit = lines.find(f => f[0] === `${r.key}@${base}` && f[1] === r.diff); if (hit) used.add(hit); return !hit; });
  return { bad, unused: lines.filter(f => !used.has(f)).map(f => `${f[0]}\t${f[1]}`) };
}

function selfCheck(): void {
  // the pair that was real: v0.3.6 LsfGhostHook.GhostHook had the checksum of BfxSingedHook.AddHook
  const m = (type: string, name: string, sig: string, locals: string): M =>
    ({ id: `${type}::${name}`, key: `${type}.${name}`, type, name, sig, sum: 7, sleep: 'yes', locals, stack: '', callees: 'Orig:void' });
  const rows = compareFrames([m('LsfGhostHook', 'GhostHook', 'static (Urnstone) bool', 'bool')], [m('BfxSingedHook', 'AddHook', 'static (Sim) void', 'int')]).fail;
  assert.equal(rows.length, 1, 'same checksum, other method and types: caught');
  const cut = compareFrames([m('LsfGhostHook', 'GhostHook', 'static (Urnstone) bool', 'bool')], [m('BfxSingedHook', 'AddHook', 'static (Sim) void', 'int')], [7]);
  assert.deepEqual([cut.fail.length, cut.dropped.length, cut.refused], [0, 1, [7]], 'a refused sum drops instead of resuming elsewhere');
  const own = m('C', 'F', 'static () void', 'int');
  assert.equal(compareFrames([own], [own], [7]).same, 1, 'the same method is not refused');
  assert.deepEqual(refusedSums('uint[] Refused = {\n  0x0a,  // 0xff\n  0x0b,\n};'), [10, 11], 'comments are not entries');
  assert.equal(rows[0].diff, 'resumes BfxSingedHook::AddHook; locals bool>int x1');
  const a = m('C', 'F', 'static () void', 'int,bool'), one = (b: M, ...head: M[]) => compareFrames([b], head);
  const twin = m('C', 'G', 'static () void', 'int,bool');
  assert.equal(one(a, a, twin).same, 1, 'own name wins over a twin');
  assert.equal(one(a, { ...a, sum: 8 }).dropped.length, 1, 'own name, other checksum: the frame drops');
  assert.equal(one(a, twin, { ...twin, id: 'C::H', name: 'H' }).dropped.length, 1, 'two twins: the frame drops');
  assert.equal(one({ ...a, sleep: 'no' }, { ...a, locals: 'x' }).fail.length, 0, 'never on a saved stack');
  assert.equal(one(a, { ...a, id: 'C::F_v036', name: 'F_v036' }).same, 1, 'the kept release body');
  const lam = (n: string) => m('C+D', n, 'this () void', 'int');
  assert.equal(one(lam('<F>b__1'), lam('<F_v036>b__2')).same, 1, 'a lambda of the kept release body');
  for (const k of ['locals', 'stack', 'callees'] as const) assert.equal(one(a, { ...a, [k]: 'zz' }).fail.length, 1, `changed ${k}`);
  assert.equal(one(a, { ...a, locals: 'int' }).fail[0].diff, 'locals [int,bool]>[int]');
  const line = `LsfGhostHook.GhostHook@v0.3.6\t${rows[0].diff}\twhy`;
  assert.deepEqual(check(rows, 'v0.3.6', line), { bad: [], unused: [] }, 'its line allows it');
  assert.equal(check(rows, 'v0.3.5', line).bad.length, 1, 'a line of another base does not');
  const other = check([{ ...rows[0], diff: rows[0].diff + '; stack int>long x1' }], 'v0.3.6', line);
  assert.deepEqual([other.bad.length, other.unused.length], [1, 1], 'a new difference on an allowed method FAILs');
  assert.equal(check([], 'v0.3.6', line).unused.length, 1, 'an unused line FAILs');
  assert.deepEqual(landings([...rows, { ...rows[0], diff: 'locals [a]>[b]' }]).map(r => r.diff), ['resumes BfxSingedHook::AddHook']);
  assert.equal(landings([{ ...rows[0], key: 'C.<F>b__4f' }])[0].key, 'C.<F>b__');
  assert.equal(unlisted(['v0.3.9', 'v0.3.10', 'v0.4.0-exp.1'], ['v0.3.9']), 'v0.3.10', 'newest release by number, pre-releases aside');
  assert.equal(unlisted(['v0.3.6', 'v0.3.7'], ['v0.3.7']), null);
  const src = 'Patch(typeof(T), "Go", null, typeof(H), "GoHook", "GoOrig");', s = (method: string, sum = 7) => ({ type: 'N.F+H', method, sum });
  assert.equal(unresolved([7], [s('GoHook')], src).length, 1, 'a hook without the game name is lost');
  assert.equal(unresolved([7], [s('GoHook'), s('Go', 8)], src).length, 1, 'the game name with another body too');
  assert.deepEqual(unresolved([7], [s('GoHook'), s('Go')], src), []);
  assert.deepEqual(unresolved([7], [s('GoHook')], src + ' class H : T'), [], 'the inherited target carries the hook body');
  assert.equal(unresolved([7], [s('XHook')], src).length, 1, 'a hook with no Patch call');
  assert.equal(unresolved([7], [s('<F>b__1'), s('<F>b__2', 8)], src).length, 1, 'two lambdas of one name');
  assert.deepEqual(unresolved([7], [s('<F>b__1'), s('Own')], src), []);
  assert.equal(unresolved([7], [s('GoImpl')], src + ' Swap(t, "GoImpl");').length, 1, 'a hooked method not named Hook, Patch call not matched');
  assert.equal(unresolved([7], [s('GoImpl')], src + ' Swap(nameof(H.GoImpl));').length, 1, 'the same by nameof');
  assert.deepEqual(unresolved([7], [s('Helper')], src), [], 'a plain method is saved under its own name');
}

selfCheck();
if (!process.argv.includes('--self-check')) {
  const skip = (why: string) => { console.log(`oldframes: SKIP, ${why}; no released frame was compared`); process.exit(0); };
  if (!existsSync(join(REF_DIR, 'ScriptCore.dll')) || !existsSync(INDEX)) skip('no game assemblies and call graph index (set TS3_REF_DIR)');
  for (const b of [...OLD, ...BASES]) {
    try { execFileSync('git', ['rev-parse', '--verify', '-q', b + '^{commit}'], { cwd: import.meta.dirname, stdio: 'ignore', windowsHide: true }); }
    catch { if (process.env.CI) skip(`no tag ${b} in this clone (CI)`); console.log(`oldframes: FAIL, tag ${b} not found (git fetch --tags)`); process.exit(1); }
  }
  const missed = unlisted(String(execFileSync('git', ['tag'], { cwd: import.meta.dirname, windowsHide: true })).split(/\r?\n/), BASES);
  if (missed) { console.log(`oldframes: FAIL, release ${missed} is not in BASES`); process.exit(1); }
  const ix = JSON.parse(readFileSync(INDEX, 'utf8')) as Index, head = methodsOf(buildRef(null), ix);
  const allow = readFileSync(join(import.meta.dirname, 'allow.txt'), 'utf8');
  let fail = 0;
  const srcDir = join(import.meta.dirname, '..', '..', '..', 'mods', 'ts3fixes', 'src');
  const src = readdirSync(srcDir).filter(f => f.endsWith('.cs')).map(f => readFileSync(join(srcDir, f), 'utf8')).join('\n');
  for (const u of unresolved(refusedSums(), methodSums(buildRef(null), 'Ts3Fixes'), src)) { console.log(`oldframes: FAIL refused sum lost by name: ${u}`); fail++; }
  const hit = new Set<number>();
  for (const b of BASES) {
    const r = compareFrames(methodsOf(buildRef(b), ix), head), c = check(r.fail, b, allow);
    for (const s of r.refused) hit.add(s);
    for (const f of c.bad) console.log(process.argv.includes('--print') ? `${f.key}@${b}\t${f.diff}\t` : `oldframes: FAIL ${f.key}@${b}: ${f.diff} ${f.why.slice(0, 40)}`);
    for (const u of c.unused) console.log(`oldframes: FAIL unused allow line: ${u}`);
    fail += c.bad.length + c.unused.length;
    console.log(`oldframes: ${b}: ${r.same} same, ${r.fail.length} differ (${r.fail.length - c.bad.length} allowed), ${c.bad.length} FAIL, ${c.unused.length} unused lines, ${r.dropped.length} dropped`);
  }
  const old: Frames['fail'] = [];
  for (const b of OLD) {
    const r = compareFrames(methodsOf(buildRef(b), ix), head), rows = landings(r.fail);
    for (const s of r.refused) hit.add(s);
    old.push(...rows);
    console.log(`oldframes: ${b}: ${rows.length} landings in another method (allow.txt), ${r.dropped.length} dropped`);
  }
  const o = check(old, 'old', allow);
  for (const f of new Set(o.bad.map(f => `${f.key}@old\t${f.diff}\t`))) { console.log(process.argv.includes('--print') ? f : `oldframes: FAIL ${f}`); fail++; }
  for (const u of o.unused) { console.log(`oldframes: FAIL unused allow line: ${u}`); fail++; }
  for (const s of refusedSums()) if (!hit.has(s)) { console.log(`oldframes: FAIL unused SsSumTable.Refused entry 0x${s.toString(16)}`); fail++; }
  if (fail) process.exit(1);
}
