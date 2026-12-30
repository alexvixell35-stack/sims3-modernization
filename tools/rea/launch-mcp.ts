// Starts the REA MCP server over stdio for the ts3-static-re / ts3-crash-triage agents.
// Paths come from env REA_MJS, REA_GHIDRA_DIR, REA_JAVA_HOME; an unset one falls back to the "env" key of
// <main checkout>/.claude/settings.local.json (gitignored), then ~/.claude/settings.json, because it is not proven that
// inline subagent MCP servers inherit settings env. The main checkout comes from the git common dir, so this works from
// any worktree. Values are never printed.
//   node tools/rea/launch-mcp.ts               start the server (stdin/stdout = MCP channel)
//   node tools/rea/launch-mcp.ts --self-check  check the fallback lookup
import { execFileSync, spawn } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';

const NEED = ['REA_MJS', 'REA_GHIDRA_DIR', 'REA_JAVA_HOME'];

// Env wins; then the first file whose "env" has the key. Unreadable or invalid files count as empty.
export function resolveVars(keys: string[], env: Record<string, string | undefined>, files: string[],
  read: (f: string) => string): { vals: Record<string, string>; missing: string[] } {
  const envs = files.map((f) => { try { return JSON.parse(read(f))?.env ?? {}; } catch { return {}; } });
  const vals: Record<string, string> = {};
  const missing: string[] = [];
  for (const k of keys) {
    const v = env[k] || envs.map((e) => e[k]).find((x) => typeof x === 'string' && x);
    if (v) vals[k] = v; else missing.push(k);
  }
  return { vals, missing };
}

function mainCheckout(): string | undefined {
  try {
    const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'],
      { cwd: import.meta.dirname, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true }).trim();
    return dirname(common);
  } catch { return undefined; }
}

if (process.argv.includes('--self-check')) {
  const files: Record<string, string> = {
    local: '{"env":{"REA_MJS":"L1","REA_GHIDRA_DIR":""}}',
    user: '{"env":{"REA_GHIDRA_DIR":"U2","REA_MJS":"U1"}}',
    bad: '{not json',
  };
  const read = (f: string) => { if (!(f in files)) throw new Error('ENOENT'); return files[f]; };
  let r = resolveVars(NEED, { REA_JAVA_HOME: 'E3', REA_MJS: '' }, ['missing', 'bad', 'local', 'user'], read);
  console.assert(r.vals.REA_MJS === 'L1' && r.vals.REA_GHIDRA_DIR === 'U2' && r.vals.REA_JAVA_HOME === 'E3' && !r.missing.length,
    'fallback order', r);
  r = resolveVars(NEED, { REA_MJS: 'E1' }, ['local'], read);
  console.assert(r.vals.REA_MJS === 'E1', 'env wins over files');
  console.assert(r.missing.join() === 'REA_GHIDRA_DIR,REA_JAVA_HOME', 'missing listed', r.missing);
  console.log('launch-mcp self-check done');
} else {
  const main = mainCheckout();
  const files = [main && join(main, '.claude', 'settings.local.json'), join(homedir(), '.claude', 'settings.json')]
    .filter((f): f is string => !!f);
  const { vals, missing } = resolveVars(NEED, process.env, files, (f) => readFileSync(f, 'utf8'));
  if (missing.length) {
    process.stderr.write(`launch-mcp: ${missing.join(', ')} unset in env and in "env" of: ${files.join(', ')}` +
      `${main ? '' : ' (no git checkout found for .claude/settings.local.json)'}\n`);
    process.exit(2);
  }
  const child = spawn(process.execPath, [vals.REA_MJS, '--mcp'], {
    stdio: 'inherit', windowsHide: true,
    env: {
      ...process.env,
      ...vals,
      GHIDRA_INSTALL_DIR: vals.REA_GHIDRA_DIR,
      JAVA_HOME: vals.REA_JAVA_HOME,
      REA_ANALYSIS_PROVIDER: 'ghidra',
      REA_MCP_INPUT_SCHEMA_PROFILE: 'compact',
    },
  });
  child.on('error', (e) => { process.stderr.write(`launch-mcp: ${e.message}\n`); process.exit(1); });
  child.on('exit', (code, sig) => process.exit(code ?? (sig ? 1 : 0)));
  for (const s of ['SIGINT', 'SIGTERM'] as const) process.on(s, () => child.kill(s));
}
