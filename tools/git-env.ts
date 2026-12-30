// Git's repo variables override `git -C <dir>` and cwd: a self-test started with GIT_DIR set writes into that repo instead of its temp one
// (2026-12-22: hh-lint --self-test changed the shared .git/config and index). Call this before git writes in a temp folder.
export const GIT_REPO_VARS = ['GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_OBJECT_DIRECTORY', 'GIT_PREFIX'];
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
// mutant: ["repo vars kept", "for (const k of GIT_REPO_VARS) delete env[k];", "for (const k of []) delete env[k];"]
// mutant: ["GIT_DIR not cleaned", "['GIT_DIR', 'GIT_WORK_TREE',", "['GIT_WORK_TREE',"]
export function cleanGitEnv(env: NodeJS.ProcessEnv = process.env): NodeJS.ProcessEnv {
  for (const k of GIT_REPO_VARS) delete env[k];
  return env;
}

// node tools/git-env.ts --self-check: hh-lint's self-test, started with GIT_DIR and GIT_WORK_TREE at a throwaway repo, leaves it unchanged
if (process.argv[1] && resolve(process.argv[1]) === import.meta.filename && process.argv.includes('--self-check')) {
  cleanGitEnv();
  const d = mkdtempSync(join(tmpdir(), 'git-env-')), victim = join(d, 'victim');
  try {
    execFileSync('git', ['init', '-q', victim], { windowsHide: true });
    writeFileSync(join(victim, 'a'), 'a');
    execFileSync('git', ['-C', victim, 'add', 'a'], { windowsHide: true });
    const state = () => ['config', 'index'].map(f => readFileSync(join(victim, '.git', f), 'base64'));
    const before = state();
    execFileSync(process.execPath, [join(import.meta.dirname, 'hh-lint.ts'), '--self-test'], { windowsHide: true, stdio: ['ignore', 'ignore', 'inherit'], env: { ...process.env, GIT_DIR: join(victim, '.git'), GIT_WORK_TREE: d } });
    assert.deepEqual(state(), before, 'hh-lint self-test wrote into the repo named by GIT_DIR');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('git-env self-check ok');
}
