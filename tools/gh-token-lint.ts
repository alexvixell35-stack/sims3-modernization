// Lint: a script under tools/ that spawns `gh` must use ghDev() / childEnv() (tools/harness/gh-dev.ts: PERSONAL_GITHUB_TOKEN, never the PostNord
// GITHUB_TOKEN; Rodney 2026-12-20), or carry `// gh-token-ok: <reason>` within 3 lines above or 2 below the spawn.
//   node tools/gh-token-lint.ts [--self-check]     (self-check also scans the repo)
import { strict as assert } from 'node:assert';
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';

const SPAWN = /\b(execFileSync|execFile|spawnSync|spawn|execSync|exec)\(\s*[`'"]gh(?:[`'"\s])/;
const OK = /\b(ghDev|childEnv)\b|gh-token-ok:/;
export function lintText(text: string): number[] {
  const L = text.split(/\r?\n/), bad: number[] = [];
  L.forEach((l, i) => { if (SPAWN.test(l) && !L.slice(Math.max(0, i - 3), i + 3).some(x => OK.test(x))) bad.push(i + 1); });
  return bad;
}
const SKIP = new Set(['node_modules', 'probe-out', '.git']);
function files(d: string): string[] {
  return readdirSync(d, { withFileTypes: true }).flatMap(e => SKIP.has(e.name) ? [] : e.isDirectory() ? files(join(d, e.name)) : /\.(ts|mts|cjs|mjs|js)$/.test(e.name) ? [join(d, e.name)] : []);
}
export function lintTools(root: string): string[] {
  const out: string[] = [];
  for (const f of files(join(root, 'tools'))) {
    const rel = relative(root, f).replaceAll('\\', '/');
    if (rel === 'tools/gh-token-lint.ts') continue;
    for (const n of lintText(readFileSync(f, 'utf8'))) out.push(`${rel}:${n}: gh spawned without ghDev()/childEnv() (use tools/harness/gh-dev.ts, or // gh-token-ok: <reason>)`);
  }
  return out;
}

if (process.argv[1]?.replaceAll('\\', '/').endsWith('gh-token-lint.ts')) {
  const root = join(import.meta.dirname, '..');
  if (process.argv.includes('--self-check')) {
    assert.deepEqual(lintText("execFileSync('gh', ['pr', 'list']);"), [1]); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText('spawnSync("gh", args, {});'), [1]); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText("execSync(`gh pr list`);"), [1]); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText("execFileSync('gh', a, { env: childEnv(process.env) });"), []); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText("const env = childEnv(process.env);\nx;\nexecFileSync('gh', a, { env });"), []);
    assert.deepEqual(lintText("// gh-token-ok: CI token\nexecFileSync('gh', a);"), []);
    assert.deepEqual(lintText("execFileSync('gh', a); // gh-token-ok: probe"), []); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText("ghDev(['pr', 'list']);"), []);
    assert.deepEqual(lintText("execFileSync('ghost', a); execFileSync('git', ['gh']);"), []); // hide-ok: lint test string, not a spawn
    assert.deepEqual(lintText("a\n\n\n\n\n\nexecFileSync('gh', a);\n\n\n\n\n// gh-token-ok: too far"), [7]);
    const bad = lintTools(root);
    assert.deepEqual(bad, [], bad.join('\n'));
    console.log('gh-token-lint self-check ok');
  } else { const bad = lintTools(root); console.log(bad.length ? bad.join('\n') : 'gh-token-lint: ok'); process.exit(bad.length ? 1 : 0); }
}
