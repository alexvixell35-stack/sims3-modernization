// GitHub calls from repo scripts use PERSONAL_GITHUB_TOKEN, never the PostNord GITHUB_TOKEN (Rodney 2026-12-20). Spawn `gh` only through ghDev()
// (or pass childEnv(process.env) as env). Lint: node tools/gh-token-lint.ts --self-check. node tools/harness/gh-dev.ts --self-check
import { strict as assert } from 'node:assert';
import { execFileSync, type ExecFileSyncOptions } from 'node:child_process';

/** Env for a gh child: GH_TOKEN = PERSONAL_GITHUB_TOKEN (process env, else the Windows user registry); GITHUB_TOKEN (PostNord) dropped, no fallback. Value never logged. */
export function childEnv(base: NodeJS.ProcessEnv, regRead: () => string | undefined = readUserToken): NodeJS.ProcessEnv {
  const env = { ...base }, t = env.PERSONAL_GITHUB_TOKEN || regRead();
  delete env.GITHUB_TOKEN;
  if (t) { env.PERSONAL_GITHUB_TOKEN = t; env.GH_TOKEN = t; } else delete env.GH_TOKEN;
  return env;
}
function readUserToken(): string | undefined {
  if (process.platform !== 'win32') return undefined;
  try { return /PERSONAL_GITHUB_TOKEN\s+REG_\w+\s+(\S+)/.exec(execFileSync('reg', ['query', 'HKCU\\Environment', '/v', 'PERSONAL_GITHUB_TOKEN'], { encoding: 'utf8', windowsHide: true, timeout: 10000 }))?.[1]; } catch { return undefined; } // selftest-pure-ok: spawn timeout option, not a clock read
}

/** `gh <args>` with the personal-token env (opts.env is a base for childEnv). Returns a string unless opts.encoding is 'buffer'. */
export function ghDev(args: string[], opts: ExecFileSyncOptions = {}): string {
  return execFileSync('gh', args, { windowsHide: true, encoding: 'utf8', ...opts, env: childEnv(opts.env ?? process.env) }) as unknown as string;
}

if (process.argv[1]?.replaceAll('\\', '/').endsWith('gh-dev.ts') && process.argv.includes('--self-check')) {
  const f = (b: NodeJS.ProcessEnv, r?: string) => childEnv(b, () => r);
  assert.deepEqual([f({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn' }, 'me')].map(e => [e.GH_TOKEN, e.GITHUB_TOKEN, e.PERSONAL_GITHUB_TOKEN]), [['me', undefined, 'me']]);
  assert.equal(f({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn', PERSONAL_GITHUB_TOKEN: 'env' }, 'reg').GH_TOKEN, 'env');
  assert.equal(f({ GITHUB_TOKEN: 'pn', GH_TOKEN: 'pn' }).GH_TOKEN, undefined); // no fallback to PostNord
  assert.equal(f({ GITHUB_TOKEN: 'pn' }).GITHUB_TOKEN, undefined);
  console.log('gh-dev self-check: ok');
}
