// Install the git hook shims (commit-msg, pre-commit, pre-push) into <git common dir>/hooks, shared by every worktree.
//   node tools/githooks/install.ts [--quiet] [--check]     --check: exit 1 if a shim is missing or stale, change nothing
//   node tools/githooks/install.ts --self-check
// Each shim runs tools/githooks/hook.ts of the main checkout (exit 0 when it is missing). Idempotent; a foreign hook file
// (no marker line) is left alone with a warning. SessionStart runs it with --quiet, so both laptops get the hooks with no step.
// core.hooksPath is not used (the orchestrator guard refuses it).
import { execFileSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';
import { dirname, join, resolve } from 'node:path';
import { strict as assert } from 'node:assert';

export const HOOKS = ['commit-msg', 'pre-commit', 'pre-push'];
const MARK = '# ts3-githook shim (tools/githooks/install.ts)';
export const shimText = (name: string, mainDir: string) =>
  `#!/bin/sh\n${MARK}\nf="${mainDir.replace(/\\/g, '/')}/tools/githooks/hook.ts"\n[ -f "$f" ] || exit 0\nexec node "$f" ${name} "$@"\n`;

/** Write missing or stale shims; returns what it did per hook. */
export function install(hooksDir: string, mainDir: string, checkOnly = false): Record<string, 'ok' | 'written' | 'stale' | 'foreign'> {
  const out: Record<string, 'ok' | 'written' | 'stale' | 'foreign'> = {};
  if (!checkOnly) mkdirSync(hooksDir, { recursive: true });
  for (const h of HOOKS) {
    const f = join(hooksDir, h), want = shimText(h, mainDir);
    const have = existsSync(f) ? readFileSync(f, 'utf8') : null;
    // mutant: ["foreign hook overwritten", "if (have !== null && !have.includes(MARK)) { out[h] = 'foreign'; continue; }", "if (false) { out[h] = 'foreign'; continue; }"]
    // mutant: ["check mode writes", "if (checkOnly) { out[h] = 'stale'; continue; }", "if (false) { out[h] = 'stale'; continue; }"]
    // mutant: ["up-to-date shim rewritten", "if (have === want) { out[h] = 'ok'; continue; }", "if (false) { out[h] = 'ok'; continue; }"]
    if (have === want) { out[h] = 'ok'; continue; }
    if (have !== null && !have.includes(MARK)) { out[h] = 'foreign'; continue; }
    if (checkOnly) { out[h] = 'stale'; continue; }
    writeFileSync(f, want, { mode: 0o755 }); chmodSync(f, 0o755); out[h] = 'written';
  }
  return out;
}

function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'ghk-')), h = join(d, 'hooks');
  try {
    assert.ok(shimText('pre-push', 'C:\\x').includes('C:/x/tools/githooks/hook.ts') && shimText('pre-push', '/m').endsWith('pre-push "$@"\n'), 'shim text');
    assert.deepEqual(Object.values(install(h, '/m', true)), ['stale', 'stale', 'stale'], 'check changes nothing');
    assert.ok(!existsSync(join(h, 'commit-msg')), 'check wrote nothing');
    assert.deepEqual(Object.values(install(h, '/m')), ['written', 'written', 'written'], 'first install');
    assert.deepEqual(Object.values(install(h, '/m')), ['ok', 'ok', 'ok'], 'idempotent');
    assert.equal(install(h, '/other')['pre-commit'], 'written', 'stale shim rewritten');
    writeFileSync(join(h, 'pre-commit'), '#!/bin/sh\necho mine\n');
    assert.equal(install(h, '/other')['pre-commit'], 'foreign', 'foreign hook kept');
    assert.ok(readFileSync(join(h, 'pre-commit'), 'utf8').includes('mine'), 'foreign content kept');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('githooks install self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else {
  const quiet = process.argv.includes('--quiet'), check = process.argv.includes('--check');
  const here = dirname(fileURLToPath(import.meta.url));
  const common = execFileSync('git', ['-C', here, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', windowsHide: true }).trim();
  const r = install(join(common, 'hooks'), resolve(common, '..'), check);
  const bad = Object.entries(r).filter(([, v]) => v === 'stale' || v === 'foreign');
  if (!quiet || bad.length || Object.values(r).includes('written')) console.log('githooks: ' + Object.entries(r).map(([k, v]) => `${k} ${v}`).join(', '));
  if (check && bad.length) process.exit(1);
}
