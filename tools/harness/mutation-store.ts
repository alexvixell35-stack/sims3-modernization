// Shared mutation-record store (rules-to-code L6, decision 9): probe-out/mutation/<blob>.json is per machine; the same records also live on
// branch `records/mutation` of the dev remote, one <blob sha>.json per file, so a mutant run on Duet is reused by the merger at fold.
//   node tools/harness/mutation-store.ts --self-check
// A record is valid for a file when its blob matches (the file name), its `inputs` hash (selftest-cache planInputs of the file's check)
// matches, and its `mutantCount` equals the `// mutant:` lines in the file now. Records without `inputs` (older local ones) are accepted.
// Publish uses git plumbing only (temp index, commit-tree, push): no worktree, no checkout, no touch of the caller's branch.
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { planInputs, treeIndex } from '../selftest-cache.ts';
import { parseMutants } from './run-mutants.ts';
import { cleanGitEnv } from '../git-env.ts';

// mutant: ["store on another branch", "BRANCH = 'records/mutation'", "BRANCH = 'master'"]
// mutant: ["store on the public remote", "REMOTE = 'dev'", "REMOTE = 'origin'"]
export const BRANCH = 'records/mutation';
export const REMOTE = 'dev';
const g = (root: string, args: string[], o: { input?: string; env?: NodeJS.ProcessEnv } = {}) =>
  execFileSync('git', ['-C', root, ...args], { encoding: 'utf8', windowsHide: true, input: o.input, env: o.env ?? process.env, stdio: ['pipe', 'pipe', 'pipe'], maxBuffer: 1 << 26 }).trim();

// mutant: ["markers not counted", "parseMutants(src).mutants.length", "0"]
export const mutantCount = (src: string) => parseMutants(src).mutants.length;
// why a record cannot be used for this file content, or undefined when it can
// mutant: ["stale inputs accepted", "rec.inputs !== inputs", "false"]
// mutant: ["unknown inputs reject the record", "rec.inputs !== undefined && inputs !== undefined && ", "rec.inputs !== undefined && "]
// mutant: ["non-object record accepted", "if (!rec || typeof rec !== 'object') return 'no record';", "if (!rec) return 'no record';"]
// mutant: ["changed mutant count accepted", "rec.mutantCount !== mutantCount(src)", "false"]
export function recordStale(rec: any, src: string, inputs?: string): string | undefined {
  if (!rec || typeof rec !== 'object') return 'no record';
  if (rec.inputs !== undefined && inputs !== undefined && rec.inputs !== inputs) return 'the file\'s selftest inputs changed since the record';
  if (rec.mutantCount !== undefined && rec.mutantCount !== mutantCount(src)) return `the file has ${mutantCount(src)} mutants now, the record ${rec.mutantCount}`;
  return undefined;
}
// the hash of what the file's check reads; undefined when planInputs cannot tell (non-.ts files)
export function inputsHash(root: string, file: string): string | undefined {
  try { const p = planInputs(root, file, treeIndex(root)); return p.never ? undefined : createHash('sha1').update(JSON.stringify(p.inputs)).digest('hex'); } catch { return undefined; }
}

// fetch the store branch into refs/remotes/<remote>/records/mutation; false = no remote or no such branch yet
export function fetchStore(root: string, remote = REMOTE): boolean {
  try { g(root, ['fetch', '--quiet', remote, `+refs/heads/${BRANCH}:refs/remotes/${remote}/${BRANCH}`]); return true; } catch { return false; }
}
export function readStored(root: string, blob: string, remote = REMOTE): any | undefined {
  try { return JSON.parse(g(root, ['show', `refs/remotes/${remote}/${BRANCH}:${blob}.json`])); } catch { return undefined; }
}
// push one record; a non-fast-forward (another machine published first) refetches and retries. Names are content hashes, so retries never collide.
// mutant: ["publish drops earlier records", "if (parent) g(root, ['read-tree', parent], { env });", ""]
// mutant: ["publish pushes to another ref", "`${c}:refs/heads/${BRANCH}`", "`${c}:refs/heads/master`"]
// mutant: ["publish pushes a root commit", "...(parent ? ['-p', parent] : [])", "...([])"]
// mutant: ["publish reports success on failure", "return false; // tries exhausted", "return true; // tries exhausted"]
export function publish(root: string, blob: string, rec: object, o: { remote?: string; tries?: number } = {}): boolean {
  const remote = o.remote ?? REMOTE, tries = o.tries ?? 4, idx = join(mkdtempSync(join(tmpdir(), 'mutstore-')), 'index');
  const env = { ...process.env, GIT_INDEX_FILE: idx };
  // token helper like the agents' dev pushes; a remote with its own credentials needs none
  const tok = process.env.PERSONAL_GITHUB_TOKEN, auth = tok ? ['-c', 'credential.helper=', '-c', 'credential.helper=!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f'] : [];
  try {
    for (let attempt = 0; attempt < tries; attempt++) {
      fetchStore(root, remote);
      let parent: string | undefined; try { parent = g(root, ['rev-parse', '--verify', `refs/remotes/${remote}/${BRANCH}`]); } catch { /* first record */ }
      rmSync(idx, { force: true });
      if (parent) g(root, ['read-tree', parent], { env });
      const sha = g(root, ['hash-object', '-w', '--stdin'], { input: JSON.stringify(rec) });
      g(root, ['update-index', '--add', '--cacheinfo', `100644,${sha},${blob}.json`], { env });
      const tree = g(root, ['write-tree'], { env });
      const c = g(root, ['commit-tree', tree, ...(parent ? ['-p', parent] : []), '-m', `mutation record ${blob.slice(0, 10)}\n\nAssisted with AI`]);
      try { execFileSync('git', ['-C', root, ...auth, 'push', '--quiet', remote, `${c}:refs/heads/${BRANCH}`], { windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] }); return true; } catch { /* non-fast-forward or offline: retry */ }
    }
    return false; // tries exhausted
  } finally { rmSync(resolve(idx, '..'), { recursive: true, force: true }); }
}

function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const src = 'const a = 1;\n// mutant: ["m", "a = 1", "a = 2"]\n';
  ok(mutantCount(src) === 1 && mutantCount('x') === 0, 'mutantCount');
  ok(recordStale({ inputs: 'h', mutantCount: 1 }, src, 'h') === undefined, 'matching record valid');
  ok(/inputs changed/.test(recordStale({ inputs: 'h', mutantCount: 1 }, src, 'x') ?? ''), 'changed inputs stale');
  ok(/2 mutants|1 mutants/.test(recordStale({ inputs: 'h', mutantCount: 2 }, src, 'h') ?? ''), 'changed mutant count stale');
  ok(recordStale({ killed: 3 }, src, 'h') === undefined, 'older record without inputs accepted');
  ok(recordStale(undefined, src) === 'no record', 'no record');
  ok(recordStale({ inputs: 'h', mutantCount: 1 }, src, undefined) === undefined, 'inputs unknown here: record kept (non-.ts check)');
  ok(recordStale('x', src) === 'no record' && recordStale(7, src) === 'no record', 'a non-object record is no record');
  ok(BRANCH === 'records/mutation' && REMOTE === 'dev', 'store = branch records/mutation on the dev remote, never origin (the public repo on the laptops)');
  // round trip through a local bare repo standing in for the dev remote
  const d = mkdtempSync(join(tmpdir(), 'mutstore-t-'));
  try {
    const bare = join(d, 'bare.git'), a = join(d, 'a'), b = join(d, 'b');
    execFileSync('git', ['init', '-q', '--bare', bare], { windowsHide: true });
    for (const w of [a, b]) { execFileSync('git', ['init', '-q', w], { windowsHide: true }); g(w, ['remote', 'add', REMOTE, bare]); g(w, ['config', 'user.email', 't@t']); g(w, ['config', 'user.name', 't']); }
    ok(!fetchStore(a) && readStored(a, 'x'.repeat(40)) === undefined, 'empty store: nothing to fetch, nothing to read');
    const b1 = 'a'.repeat(40), b2 = 'b'.repeat(40);
    ok(publish(a, b1, { killed: 2, ran: true }, { tries: 2 }), 'first publish creates the branch');
    ok(publish(b, b2, { killed: 5, ran: true }, { tries: 2 }), 'second machine publishes on top of the first');
    ok(readStored(b, b1)?.killed === 2 && readStored(b, b2)?.killed === 5, 'both records in the store');
    const refs = execFileSync('git', ['--git-dir', bare, 'for-each-ref', '--format=%(refname)'], { encoding: 'utf8', windowsHide: true }).trim();
    ok(refs === 'refs/heads/records/mutation', `publish writes only refs/heads/records/mutation: ${refs}`);
    ok(execFileSync('git', ['--git-dir', bare, 'rev-list', '--count', 'refs/heads/records/mutation'], { encoding: 'utf8', windowsHide: true }).trim() === '2', 'each publish is one commit on top of the last');
    fetchStore(a); ok(readStored(a, b2)?.killed === 5 && readStored(a, 'c'.repeat(40)) === undefined, 'other machine sees it after a fetch; unknown blob unread');
    g(a, ['remote', 'set-url', REMOTE, join(d, 'gone.git')]); ok(!publish(a, 'c'.repeat(40), {}, { tries: 1 }), 'unreachable remote: false, no throw');
    g(b, ['remote', 'remove', REMOTE]); ok(!publish(b, 'd'.repeat(40), {}, { tries: 1 }), 'no dev remote: false (a clone whose dev remote is called origin publishes nothing)');
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('mutation-store self-check ok');
}
if (process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url)) && process.argv.includes('--self-check')) selfCheck();
