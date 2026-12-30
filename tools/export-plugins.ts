// Builds the public plugin repo rodneypantonial/claude-autoclear from this repo (source of truth stays here; never edit the plugin repo by hand).
//   node tools/export-plugins.ts            build in a temp folder, scrub, guard, run the self-checks, print the file list (no git)
//   node tools/export-plugins.ts --push     the same, then commit as the public author and push (needs PERSONAL_GITHUB_TOKEN; the repo must exist)
//   node tools/export-plugins.ts --self-check
// Reuses the scrub, the guard lists (tools/public-strip.json guard + banned) and the commit author of tools/publish-public.ts. Any guard hit refuses the export.
// Windows, Ubuntu and macOS; no npm dependencies. The report names a file and the kind of hit, never the matched text.
import { strict as assert } from 'node:assert';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { PUBLIC_AUTHOR, childEnv, guardHits, isText, mergeGuard, scrub } from './publish-public.ts';
import { cleanGitEnv } from './git-env.ts';

const ROOT = resolve(import.meta.dirname, '..');
export const REMOTE = 'https://github.com/rodneypantonial/claude-autoclear.git';
const SRC = 'tools/plugin-claude-autoclear'; // hand-written plugin content: copied to the repo root as is
// [source file or folder, destination], all relative; each destination is the plugin repo's own path
export const MAP: [string, string][] = [
  ...['auto-handoff', 'handoff-size-guard', 'cache-cold-log', 'config'].map((f): [string, string] => [`.claude/hooks/${f}.ts`, `session-handoff/hooks/${f}.ts`]),
  ...['auto-clear', 'handoff-cost', 'record'].map((f): [string, string] => [`.claude/mods/auto-clear/hooks/${f}.ts`, `session-handoff/hooks/${f}.ts`]),
  ...['status-trim.ts', 'handoff-stats.ts', 'handoff-cost.json'].map((f): [string, string] => [`.claude/mods/auto-clear/${f}`, `session-handoff/${f}`]),
  ['.claude/mods/auto-clear/tests', 'session-handoff/tests'],
];
// checks run in the exported tree: [file, flag]
export const CHECKS: [string, string][] = [
  ['session-handoff/hooks/config.ts', '--self-check'], ['session-handoff/hooks/handoff-size-guard.ts', '--self-check'], ['session-handoff/hooks/auto-handoff.ts', '--self-check'],
  ['session-handoff/hooks/cache-cold-log.ts', '--self-test'], ['session-handoff/status-trim.ts', '--self-check'], ['session-handoff/handoff-stats.ts', '--self-check'],
];
// words that must not reach the public plugins (project, machines, private repo, personal names); "rodneypantonial" (the public account) and the LICENSE holder stay
export const BANNED: [string, RegExp][] = [
  ['project name', /\bsims\s*3\b|\bts3|\bsims3|modernization/i], ['machine', /alienware|lenovo|\bduet\b|redemptor/i], ['private PR', /\bPR\s*#\s*\d+/i],
  ['personal name', /\brodney\b(?!\s+pantonial)/i], ['home path', /[A-Za-z]:[\\/]+Users(?![\\/]+(?:x\b|someone\b|<user>|Public|Default))[\\/]+/], ['session link', /claude\.ai\/code\/session_/i], ['trailer', /Co-Authored-By/i],
];

// mutant: ["walk enters .git", "d.name === '.git' ? []", "false ? []"]
// mutant: ["map not copied", "cpSync(join(root, s), join(out, d), { recursive: true });", "void d;"]
// mutant: ["missing source accepted", "if (!existsSync(join(root, s))) throw", "if (false) throw"]
// mutant: ["no scrub", "if (n !== t) writeFileSync(join(out, f), n);", "void n;"]
// mutant: ["banned words not checked", "for (const [k, re] of banned) if (re.test", "for (const [k, re] of []) if (re.test"]
// mutant: ["private banned list ignored", "...(strip.banned ? [", "...(false ? ["]
// mutant: ["license holder banned", "(?!\\s+pantonial)", ""]
// mutant: ["home path not banned", "['home path', /[A-Za-z]", "['home path', /^$/, /[A-Za-z]"]
// mutant: ["placeholder home path banned", "(?![\\\\/]+(?:x\\b|someone\\b|<user>|Public|Default))", ""]
// mutant: ["trailer not banned", "['trailer', /Co-Authored-By/i]", "['trailer', /^$/]"]
export function walk(dir: string, base = dir): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap(d => d.isDirectory() ? (d.name === '.git' ? [] : walk(join(dir, d.name), base)) : [relative(base, join(dir, d.name)).replace(/\\/g, '/')]);
}
export function build(root: string, out: string): string[] {
  cpSync(join(root, SRC), out, { recursive: true });
  for (const [s, d] of MAP) {
    if (!existsSync(join(root, s))) throw new Error(`export: source missing: ${s}`);
    mkdirSync(dirname(join(out, d)), { recursive: true });
    cpSync(join(root, s), join(out, d), { recursive: true });
  }
  const files = walk(out);
  for (const f of files) { // scrub text files in place (the same SCRUB list as the Sims sync)
    const b = readFileSync(join(out, f));
    if (isText(b)) { const t = b.toString('utf8'), n = scrub(t); if (n !== t) writeFileSync(join(out, f), n); }
  }
  return files;
}
export function hits(out: string, files: string[], strip: { guard?: any; banned?: string }): string[] {
  const g = mergeGuard([strip as any]);
  const entries = files.map(path => ({ path, data: readFileSync(join(out, path)) }));
  const res = guardHits(entries, { paths: [], text: g.text }, new Set()); // g.paths guard the Sims tree layout, not this one
  const banned: [string, RegExp][] = [...BANNED, ...(strip.banned ? [['private banned list', new RegExp(strip.banned)] as [string, RegExp]] : [])];
  for (const e of entries) if (isText(e.data)) for (const [k, re] of banned) if (re.test(e.data.toString('utf8'))) res.push(`${e.path}: ${k}`);
  return res;
}

function main() {
  cleanGitEnv();
  const push = process.argv.includes('--push');
  const strip = JSON.parse(readFileSync(join(ROOT, 'tools/public-strip.json'), 'utf8'));
  const out = mkdtempSync(join(tmpdir(), 'claude-autoclear-'));
  try {
    const files = build(ROOT, out);
    const bad = hits(out, files, strip);
    console.log(`export: ${files.length} files`); for (const f of files) console.log('  ' + f);
    if (bad.length) { console.error(`export REFUSED, ${bad.length} guard hits:\n` + bad.map(x => '  ' + x).join('\n')); process.exit(1); }
    console.log('export: guard clean (0 hits)');
    for (const [f, flag] of CHECKS) {
      execFileSync(process.execPath, [join(out, f), flag], { cwd: out, stdio: ['ignore', 'pipe', 'pipe'], timeout: 600_000, windowsHide: true });
      console.log(`export: check ok ${f} ${flag}`);
    }
    if (!push) return;
    const tok = process.env.PERSONAL_GITHUB_TOKEN || '';
    if (!tok) throw new Error('export: PERSONAL_GITHUB_TOKEN is not set');
    const env = { ...childEnv(process.env, tok), GIT_AUTHOR_NAME: PUBLIC_AUTHOR.name, GIT_AUTHOR_EMAIL: PUBLIC_AUTHOR.email, GIT_COMMITTER_NAME: PUBLIC_AUTHOR.name, GIT_COMMITTER_EMAIL: PUBLIC_AUTHOR.email };
    const git = (cwd: string, ...a: string[]) => execFileSync('git', a, { cwd, env, encoding: 'utf8', timeout: 600_000, windowsHide: true });
    const clone = mkdtempSync(join(tmpdir(), 'claude-autoclear-clone-'));
    try {
      git(clone, 'clone', '-q', REMOTE, '.');
      for (const n of readdirSync(clone)) if (n !== '.git') rmSync(join(clone, n), { recursive: true, force: true });
      cpSync(out, clone, { recursive: true });
      git(clone, 'add', '-A');
      if (!git(clone, 'status', '--porcelain').trim()) { console.log('export: nothing changed, nothing pushed'); return; }
      const src = execFileSync('git', ['rev-parse', '--short', 'HEAD'], { cwd: ROOT, encoding: 'utf8', windowsHide: true }).trim();
      git(clone, '-c', 'core.autocrlf=false', 'commit', '-q', '-m', `Update from source ${src}\n\nAssisted with AI`);
      git(clone, 'push', '-q', 'origin', 'HEAD');
      console.log('export: pushed ' + git(clone, 'rev-parse', 'HEAD').trim());
    } finally { rmSync(clone, { recursive: true, force: true }); }
  } finally { rmSync(out, { recursive: true, force: true }); }
}

function selfCheck() {
  const t = mkdtempSync(join(tmpdir(), 'export-selfcheck-'));
  try {
    const root = join(t, 'root'), out = join(t, 'out');
    mkdirSync(join(root, SRC), { recursive: true }); writeFileSync(join(root, SRC, 'README.md'), 'hello');
    mkdirSync(join(root, '.claude/hooks'), { recursive: true });
    for (const [s] of MAP) { mkdirSync(dirname(join(root, s)), { recursive: true }); if (s.endsWith('tests')) mkdirSync(join(root, s), { recursive: true }); else writeFileSync(join(root, s), '// ok\n'); }
    writeFileSync(join(root, MAP[0][0]), 'const p = 1; // by ' + 'rod' + 'ne\n');
    mkdirSync(out);
    const files = build(root, out);
    assert.ok(files.includes('README.md') && files.includes('session-handoff/hooks/config.ts') && files.includes('session-handoff/handoff-cost.json'), 'map copied');
    assert.ok(!readFileSync(join(out, 'session-handoff/hooks/auto-handoff.ts'), 'utf8').includes('rod' + 'ne'), 'scrubbed');
    assert.deepEqual(hits(out, files, {}), [], 'clean tree: no hits');
    writeFileSync(join(out, 'README.md'), 'see Sims 3 and Alienware, PR #3, Rodney, claude.ai/code/session_x');
    assert.equal(hits(out, files, {}).length, 5, 'each banned kind reported once');
    writeFileSync(join(out, 'README.md'), 'rodneypantonial and Rodney Pantonial');
    assert.deepEqual(hits(out, files, {}), [], 'public account and license holder allowed');
    writeFileSync(join(out, 'README.md'), 'xx secretword');
    assert.deepEqual(hits(out, files, { banned: 'secretword' }), ['README.md: private banned list'], 'private banned list');
    assert.throws(() => build(join(t, 'none'), join(t, 'out2')), /./, 'missing source refused');
    writeFileSync(join(out, 'README.md'), 'C:\\' + 'Users\\bob\\x and Co-Authored-' + 'By: y');
    assert.deepEqual(hits(out, files, {}).filter(h => !/publish guard|personal name, machine/.test(h)), ['README.md: home path', 'README.md: trailer'], 'home path and trailer banned');
    writeFileSync(join(out, 'README.md'), 'C:\\' + 'Users\\someone\\x and C:/Users/Public/y');
    assert.deepEqual(hits(out, files, {}), [], 'placeholder and public home paths allowed');
    const r2 = join(t, 'root2'); cpSync(root, r2, { recursive: true }); rmSync(join(r2, MAP[1][0]));
    assert.throws(() => build(r2, join(t, 'out3')), /source missing/, 'a missing mapped source refused');
    mkdirSync(join(out, '.git'), { recursive: true }); writeFileSync(join(out, '.git', 'HEAD'), 'x');
    assert.ok(!walk(out).some(f => f.startsWith('.git')), '.git not walked');
  } finally { rmSync(t, { recursive: true, force: true }); }
  console.log('export-plugins self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else if (import.meta.filename === resolve(process.argv[1] ?? '')) main();
