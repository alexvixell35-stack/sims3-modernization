// Names and numbers that two branches of a set both add for different things, before they are merged into one build:
// ts3fixes counter slots, switch names, tuning names and docs/ numbers. Git shows no conflict for most of them.
//   node tools/branch-set-check.ts [<ref or glob> ...] [--base origin/main] [--kind slot,switch,tuning,doc]
//     refs as in counter-slots.ts ('fork/fix/*', 'pull/*/head', a sha); read with git, no checkout and no network.
//   node tools/branch-set-check.ts --self-check
// Per ref it takes what the ref has and its merge-base with the base does not:
//   slot     ts3fixes counter slot (counter-slots.ts read())         owner: constant and file
//   switch   `case "name": return <value>;` of ts3fixes' ShortcutOn   owner: the value returned
//   tuning   `[Tunable] ... kName = <value>;` in mods/ts3fixes/src    owner: file, value and comment
//   doc      docs/<number>-<name>.md                                  owner: the file name
// FLAG (exit 1): the same slot, name or number with another owner on two refs, or on a ref and on the base since they parted.
// Not flagged: the same owner on both (a stacked branch, a cherry-pick), and a thing that the two refs' merge-base has.
// counter-slots.ts compares each pair of refs and also reads the registry rows and native offsets; this tool reads each ref
// once and then looks each name up, so it also runs over hundreds of branches.
// Limits: those of counter-slots.ts for slots; a comment changed on one of two stacked branches counts as the same tuning
// only when their merge-base has the name.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { expand, ranges, read } from './counter-slots.ts';

const FIXES = 'mods/ts3fixes/src', KINDS = ['slot', 'switch', 'tuning', 'doc'] as const;
type Kind = typeof KINDS[number];
type Names = Map<string, string>;  // 'switch gohome' -> owner

const git = (cwd: string, args: string[]) => execFileSync('git', args, { cwd, windowsHide: true, encoding: 'utf8', maxBuffer: 256 << 20, stdio: ['ignore', 'pipe', 'pipe'] });
function grep(cwd: string, sha: string, re: string): [string, string][] {
  const r = spawnSync('git', ['grep', '-E', re, sha, '--', FIXES], { cwd, windowsHide: true, encoding: 'utf8', maxBuffer: 256 << 20 });
  if (r.status !== 0 && r.status !== 1) throw new Error(`git grep on ${sha} failed: ${r.stderr.trim()}`);
  return r.stdout.split('\n').filter(Boolean).map(l => { const rest = l.slice(sha.length + 1), i = rest.indexOf(':'); return [rest.slice(0, i), rest.slice(i + 1)]; });
}
const squash = (s: string) => s.replace(/\s+/g, ' ').trim();

export function switchName(line: string): [string, string] | null {
  const x = /^\s*case "(\w+)":\s*return\s+([^;]*);/.exec(line);
  return x && [x[1], squash(x[2])];
}
export function tuningName(line: string): [string, string] | null {
  const x = /^\s*\[Tunable\][^=;]*\b(k\w+)\s*=\s*(.*)$/.exec(line);
  return x && [x[1], squash(x[2])];
}
export function docName(path: string): [string, string] | null {
  const x = /^docs\/(\d+)-([^/]*)\.md$/.exec(path);
  return x && [String(+x[1]), x[2]];
}

const cache = new Map<string, Names>();
function names(cwd: string, sha: string, kinds: readonly Kind[]): Names {
  const key = `${cwd}|${sha}|${kinds}`, old = cache.get(key);
  if (old) return old;
  const out: Names = new Map(), add = (k: string, owner: string) => { const o = out.get(k); if (o !== owner) out.set(k, o === undefined ? owner : `${o}, ${owner}`); };
  if (kinds.includes('slot')) for (const [n, who] of read(cwd, sha).slots) add(`slot ${n}`, [...who].sort().join(', '));
  if (kinds.includes('switch')) for (const [, l] of grep(cwd, sha, '^[[:space:]]*case "[A-Za-z0-9_]+":[[:space:]]*return ')) { const x = switchName(l); if (x) add(`switch ${x[0]}`, x[1]); }
  if (kinds.includes('tuning')) for (const [f, l] of grep(cwd, sha, '^[[:space:]]*\\[Tunable\\]')) { const x = tuningName(l); if (x) add(`tuning ${x[0]}`, `${f.slice(f.lastIndexOf('/') + 1)}: ${x[1]}`); }
  if (kinds.includes('doc')) for (const p of git(cwd, ['ls-tree', '--name-only', sha, 'docs/']).split('\n').sort()) { const x = docName(p); if (x) add(`doc ${x[0]}`, x[1]); }
  cache.set(key, out);
  return out;
}

export function run(cwd: string, base: string, args: string[], kinds: readonly Kind[] = KINDS): { refs: number; flags: string[] } {
  const refs = expand(cwd, base, args), sha = new Map<string, string>(), flags: string[] = [];
  for (const r of refs) { const s = git(cwd, ['rev-parse', '--verify', `${r}^{commit}`]).trim(); if (![...sha.values()].includes(s)) sha.set(r, s); }
  const mb = (a: string, b: string): string | null => { const r = spawnSync('git', ['merge-base', a, b], { cwd, windowsHide: true, encoding: 'utf8' }); return r.status === 0 ? r.stdout.trim() : null; };
  const baseSha = sha.get(base)!, baseNames = names(cwd, baseSha, kinds), takers = new Map<string, [string, string][]>();
  for (const [r, s] of sha) {
    if (r === base) continue;
    const m = mb(baseSha, s);
    if (!m) { flags.push(`${r}: no common history with ${base}, not compared`); continue; }
    const before = names(cwd, m, kinds);
    for (const [k, owner] of names(cwd, s, kinds)) {
      if (before.has(k)) continue;
      const t = takers.get(k) ?? []; if (!t.length && baseNames.has(k)) t.push([base, baseNames.get(k)!]);
      t.push([r, owner]); takers.set(k, t);
    }
  }
  // one line per pair of refs and kind
  const hits = new Map<string, { name: string; a: string; b: string }[]>(), pairMb = new Map<string, string | null>();
  for (const [k, t] of takers) for (let i = 0; i < t.length; i++) for (let j = i + 1; j < t.length; j++) {
    const [ra, a] = t[i], [rb, b] = t[j];
    if (a === b) continue;
    const pk = `${ra} x ${rb}`;
    if (!pairMb.has(pk)) pairMb.set(pk, mb(sha.get(ra)!, sha.get(rb)!));
    const m = pairMb.get(pk);
    if (m && names(cwd, m, kinds).has(k)) continue;
    const [kind, name] = k.split(' '), key = `${kind} ${pk}`;
    hits.set(key, [...(hits.get(key) ?? []), { name, a, b }]);
  }
  const short = (s: string) => s.length > 90 ? `${s.slice(0, 87)}...` : s;
  for (const [key, h] of hits) {
    const kind = key.slice(0, key.indexOf(' ')), what = kind === 'slot' || kind === 'doc' ? ranges(h.map(x => +x.name)) : h.map(x => x.name).sort().join(', ');
    flags.push(`${kind} ${what}: ${key.slice(kind.length + 1)} (${short(h[0].a)} | ${short(h[0].b)})`);
  }
  return { refs: sha.size, flags: flags.sort() };
}

function selfCheck(): void {
  assert.deepEqual(switchName('                case "gohome": return Instantiator.kGoHomeShortcut;  // x'), ['gohome', 'Instantiator.kGoHomeShortcut']);
  assert.equal(switchName('                // case "gohome": return true;'), null);
  assert.deepEqual(tuningName('        [Tunable] public static bool kA = true;   // on'), ['kA', 'true; // on']);
  assert.deepEqual(docName('docs/0124-x-y.md'), ['124', 'x-y']); assert.equal(docName('docs/registry.md'), null);
  const dir = mkdtempSync(join(tmpdir(), 'branch-set-check-')), g = (...a: string[]) => git(dir, a);
  const put = (files: Record<string, string>, msg: string) => {
    for (const [p, s] of Object.entries(files)) { mkdirSync(dirname(join(dir, p)), { recursive: true }); writeFileSync(join(dir, p), s); }
    g('add', '-A'); g('commit', '-qm', msg);
  };
  // one file per branch, as in the source: a partial class with a slot, a switch and a tuning
  const src = (slot: number, sw: string, tuning: string, note: string) => `class Fixes {\n  const int kS${note} = ${slot};\n  static void X() { PatchCounters()[kS${note}]++; }\n  static bool On(string n) { switch (n) {\n    case "${sw}": return Instantiator.${tuning};  // ${note}\n  } }\n  [Tunable] public static bool ${tuning} = true;  // ${note}\n}\n`;
  const branch = (from: string, name: string) => { g('checkout', '-q', from); g('checkout', '-qb', name); };
  try {
    g('init', '-q', '-b', 'main'); g('config', 'user.email', 't@example.invalid'); g('config', 'user.name', 't'); g('config', 'core.autocrlf', 'false');
    put({ [`${FIXES}/Old.cs`]: src(1, 'old', 'kOld', 'Old'), 'docs/1-old.md': 'x\n' }, 'base');
    branch('main', 'fix/a'); put({ [`${FIXES}/A.cs`]: src(10, 'dup', 'kDup', 'A'), 'docs/2-a.md': 'x\n' }, 'a');
    branch('fix/a', 'fix/a-stacked'); put({ [`${FIXES}/A.cs`]: src(10, 'dup', 'kDup', 'A').replace('// A\n}', '// A, reworded\n}') }, 'a2');
    branch('main', 'fix/b'); put({ [`${FIXES}/B.cs`]: src(10, 'dup', 'kDup', 'B').replace('Instantiator.kDup', 'true'), 'docs/2-b.md': 'x\n' }, 'b');
    branch('main', 'fix/c'); put({ [`${FIXES}/C.cs`]: src(12, 'free', 'kFree', 'C'), 'docs/3-c.md': 'x\n' }, 'c');
    g('checkout', '-q', 'main');
    const f = (...refs: string[]) => run(dir, 'main', refs).flags;
    assert.deepEqual(f('fix/a', 'fix/b').map(x => x.split(' (')[0]), ['doc 2: fix/a x fix/b', 'slot 10: fix/a x fix/b', 'switch dup: fix/a x fix/b', 'tuning kDup: fix/a x fix/b']);
    assert.deepEqual(f('fix/a', 'fix/c'), [], 'mutation: other names, no flag');
    assert.deepEqual(f('fix/a', 'fix/a-stacked'), [], 'the comment differs, but their merge-base has the name');
    assert.equal(f('fix/*').length, 8, 'b against a and against a-stacked');
    assert.deepEqual(run(dir, 'main', ['fix/a', 'fix/b'], ['doc']).flags.length, 1);
    put({ 'docs/3-main.md': 'x\n' }, 'main moves on');
    assert.deepEqual(f('fix/c'), ['doc 3: main x fix/c (main | c)'], 'taken on the base after the branch was made');
  } finally { rmSync(dir, { recursive: true, force: true }); }
  console.log('branch-set-check self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-check')) selfCheck();
  else {
    const opt = (n: string, d: string) => { const i = argv.indexOf(n); return i < 0 ? d : argv.splice(i, 2)[1] ?? ''; };
    const base = opt('--base', 'origin/main'), kinds = opt('--kind', KINDS.join()).split(',') as Kind[], bad = kinds.filter(k => !KINDS.includes(k));
    if (bad.length) { console.error(`branch-set-check: unknown kind ${bad.join(', ')} (${KINDS.join(', ')})`); process.exit(2); }
    const r = run(git(process.cwd(), ['rev-parse', '--show-toplevel']).trim(), base, argv, kinds);
    for (const f of r.flags) console.log(`FLAG ${f}`);
    console.log(`branch-set-check: ${r.refs} refs (base ${base}), ${r.flags.length} flag(s)`);
    process.exitCode = r.flags.length ? 1 : 0;
  }
}
