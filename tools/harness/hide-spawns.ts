// No visible console windows from harness process trees (Windows).
// Cause: a detached or WMI-started node process has no console, so every console child it starts without `windowsHide: true`
// (tasklist, git, gh, powershell, node ...) gets a NEW console, shown as a Windows Terminal window that flashes and takes focus.
// Two guards:
//   1. hideEnv(env): env with a NODE_OPTIONS preload that makes `windowsHide: true` the default of every child_process call in
//      that node process and all node processes below it (an explicit `windowsHide: false` still shows a GUI app). detach.ts and
//      chain.ts start their trees with it, so scratch scripts outside the repo (waiters, turn, insert, autoshare) are covered.
//      The preload is a data: URL, not a file: a removed worktree cannot break node starts in a long-lived tree.
//   2. lintHide(src): static scan; `--self-check` runs it over tools/ and .claude/hooks/ (.ts .cjs .mjs .js) and fails on a
//      spawn/exec call without windowsHide, unless a `// visible: <reason>` (GUI launch) or `// hide-ok: <reason>`
//      (not a child_process call: fixture text, a local function of that name) comment sits on its first or last line. Calls of the
//      csc-shim execFileSync wrapper pass: the wrapper adds windowsHide.
//   node tools/harness/hide-spawns.ts --self-check
//   node tools/harness/hide-spawns.ts --lint <file>...      scan scripts outside the repo (scratch waiters); exit 1 on a hit
import { strict as assert } from 'node:assert';
import cp, { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { promisify } from 'node:util';

// Plain JS, runs in every node start of the tree: keep it small and dependency-free.
const PRELOAD = `import cp from 'node:child_process'; import { syncBuiltinESMExports } from 'node:module'; import { promisify } from 'node:util';
if (!cp.spawn.ts3Hidden) {
  const hide = a => { const i = a.findIndex(x => x && typeof x === 'object' && !Array.isArray(x));
    if (i >= 0) { if (a[i].windowsHide === undefined) a[i] = { ...a[i], windowsHide: true }; }
    else a.splice(typeof a[a.length - 1] === 'function' ? a.length - 1 : a.length, 0, { windowsHide: true });
    return a; };
  globalThis.__ts3Hide = hide;
  for (const n of ['spawn', 'spawnSync', 'execFile', 'execFileSync', 'exec', 'execSync', 'fork']) { const f = cp[n];
    cp[n] = function (...a) { return f.apply(this, hide(a)); }; cp[n].ts3Hidden = true;
    if (f[promisify.custom]) { const p = f[promisify.custom]; cp[n][promisify.custom] = (...a) => p(...hide(a)); } }
  syncBuiltinESMExports();
}`;
export const PRELOAD_URL = `data:text/javascript;base64,${Buffer.from(PRELOAD).toString('base64')}`;

/** `env` plus the windowsHide-by-default preload in NODE_OPTIONS (added once). */
export function hideEnv(env: NodeJS.ProcessEnv = process.env): NodeJS.ProcessEnv {
  const key = Object.keys(env).find(k => k.toUpperCase() === 'NODE_OPTIONS') ?? 'NODE_OPTIONS', cur = env[key] ?? '';
  return cur.includes(PRELOAD_URL) ? env : { ...env, [key]: `${cur} --import=${PRELOAD_URL}`.trim() };
}

// Returns "file:line" for each spawn/exec call in `src` that lacks windowsHide, unless a `// visible: <reason>` or `// hide-ok: <reason>` comment sits on its first or last line.
export function lintHide(src: string, file = ''): string[] {
  const bad: string[] = [], lines = src.split('\n'), re = /(?<![\w.])(?:(?:cp|child_process)\.)?\b(?:spawn|spawnSync|execFile|execFileSync|exec|execSync)\(/g;
  for (let m: RegExpExecArray | null; (m = re.exec(src));) {
    let i = re.lastIndex, d = 1, q = '';
    for (; i < src.length && d > 0; i++) { const c = src[i]; // shortcut: quote-aware paren match, a regex literal with an unbalanced quote or paren would confuse it; the self-test scans the real files
      if (q) { if (c === '\\') i++; else if (c === q) q = ''; } else if (c === '\'' || c === '"' || c === '`') q = c; else if (c === '(') d++; else if (c === ')') d--; }
    if (/windowsHide/.test(src.slice(m.index, i))) continue;
    const a = src.slice(0, m.index).split('\n').length, b = a + src.slice(m.index, i).split('\n').length - 1;
    if (/\/\/ (?:visible|hide-ok): \S/.test(lines[a - 1] + (lines[b - 1] ?? ''))) continue;
    bad.push(`${file}:${a}`);
  }
  return bad;
}

const SKIP = new Set(['node_modules', 'game-copy', 'build', 'probe-out', 'bin', 'obj']);
const walk = (d: string): string[] => readdirSync(d, { withFileTypes: true }).flatMap(e => SKIP.has(e.name) ? [] : e.isDirectory() ? walk(join(d, e.name)) : /\.(ts|cjs|mjs|js)$/.test(e.name) ? [join(d, e.name)] : []);
const SHIM = /import \{[^}]*\bexecFileSync\b[^}]*\} from '[^']*csc-shim\.ts'/; // this file's execFileSync is the wrapper, which hides
export const shimSafe = (src: string) => SHIM.test(src) ? src.replace(/\bexecFileSync\(/g, 'shimExecFileSync(') : src;
export const lintFiles = (files: string[], rel = (f: string) => f) => files.flatMap(f => lintHide(shimSafe(readFileSync(f, 'utf8')), rel(f)));

if (resolve(process.argv[1] ?? '') === import.meta.filename) {
  const ROOT = resolve(import.meta.dirname, '..', '..'), argv = process.argv.slice(2);
  if (argv[0] === '--lint' && argv.length > 1) { const bad = lintFiles(argv.slice(1)); for (const b of bad) console.log(`no windowsHide: ${b}`); process.exit(bad.length ? 1 : 0); }
  else if (argv[0] === '--self-check') {
    const SP = 'spawn('; // built from parts so the lint does not flag its own test text
    assert.deepEqual(lintHide(`exec${'FileSync'}('a', [], { windowsHide: true });`), []);
    assert.deepEqual(lintHide(`x\n${SP}'a', ['b'], {\n  stdio: 'ignore' });`, 'f'), ['f:2']);
    assert.deepEqual(lintHide(`cp.exec${'Sync'}('tasklist');`, 'g.cjs'), ['g.cjs:1']);
    assert.deepEqual(lintHide(`${SP}'a'); // visible: GUI app`), []); assert.deepEqual(lintHide(`${SP}'a'); // visible:`), [':1']);
    assert.deepEqual(lintHide(`${SP}'a'); // hide-ok: fixture text`), []);
    { const shim = `import { execFileSync, CSC } from '../csc-shim.ts';\nexec${'FileSync'}(CSC, []);\n${SP}'x');`, own = `import { execFileSync } from 'node:child_process';\nexec${'FileSync'}('a');`;
      assert.deepEqual(lintHide(shimSafe(shim), 's'), ['s:3'], 'shim wrapper calls pass, a direct call in the same file does not'); assert.deepEqual(lintHide(shimSafe(own), 'o'), ['o:2']); }
    assert.deepEqual(lintHide(`re.exec${''}(s); obj.spawn${''}(1);`), [], 'method calls on other objects are not child_process');
    const bad = lintFiles([...walk(join(ROOT, 'tools')), ...walk(join(ROOT, '.claude', 'hooks'))], f => f.slice(ROOT.length + 1).replace(/\\/g, '/'));
    assert.deepEqual(bad, [], `child_process calls without windowsHide (add it, or a "// visible: <reason>" comment for GUI launches): ${bad.join(' ')}`);
    // preload: argument shapes, then one real child that must see the patched functions through a named ESM import
    const hadCustom = !!(cp.execFile as any)[promisify.custom];
    await import(PRELOAD_URL);
    const hide = (globalThis as any).__ts3Hide as (a: unknown[]) => unknown[], cb = () => {};
    assert.deepEqual(hide(['a']), ['a', { windowsHide: true }]);
    assert.deepEqual(hide(['a', ['b']]), ['a', ['b'], { windowsHide: true }]);
    assert.deepEqual(hide(['a', cb]), ['a', { windowsHide: true }, cb]);
    assert.deepEqual(hide(['a', ['b'], { cwd: 'x' }, cb]), ['a', ['b'], { cwd: 'x', windowsHide: true }, cb]);
    assert.deepEqual(hide(['a', { windowsHide: false }]), ['a', { windowsHide: false }], 'an explicit false stays (GUI launch)');
    assert.equal(hideEnv(hideEnv({ NODE_OPTIONS: '--no-warnings' })).NODE_OPTIONS, `--no-warnings --import=${PRELOAD_URL}`);
    assert.equal(hideEnv({ Node_Options: 'x' }).Node_Options, `x --import=${PRELOAD_URL}`, 'Windows env keys are case-insensitive');
    assert.equal(!!(cp.execFile as any)[promisify.custom], hadCustom, 'util.promisify(execFile) keeps its { stdout, stderr } result');
    const probe = `const cp = require('node:child_process'); console.log(String(!!cp.spawnSync.ts3Hidden) + cp.spawnSync(process.execPath, ['-p', 'process.env.NODE_OPTIONS.includes("data:text")']).stdout.toString().trim());`; // hide-ok: probe text, the preload must hide it
    assert.equal(execFileSync(process.execPath, ['-e', probe], { encoding: 'utf8', env: hideEnv(), windowsHide: true }).trim(), 'truetrue', 'preload reaches a child and its child');
    console.log('hide-spawns self-check ok');
  } else { console.error('usage: node tools/harness/hide-spawns.ts --self-check | --lint <file>...'); process.exit(2); }
}
