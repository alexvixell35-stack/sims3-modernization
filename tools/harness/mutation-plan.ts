// Which changed core files need a mutant run, and which of them go to Duet (rules-to-code L6, decision 9).
//   node tools/harness/mutation-plan.ts --branch <b> [--base master] [--json] [--post]   after a lane gate PASS
//   node tools/harness/mutation-plan.ts --self-check
// Candidate = changed core file (gate-check isCore) of the branch with `// mutant:` lines and no valid record (local or the dev `records/mutation` store).
// NEAR (likely to change again, a record would be thrown away; run later by the merger) when its latest commit is younger than 2 h, or the branch has
// no gate stamp for its head. Everything else is FAR: its record stays valid at fold, so Duet runs it now.
// shortcut: a pending fix-ledger row on the branch (`propagate.ts status`) and the live chain's feature map (L5a) are not read; branch age + gate stamp only. Upgrade with L5a.
// --post puts ONE marker comment on dev PR #3: <!-- ts3-mutation-request sha=<sha12> files=a,b -->  (skipped when that sha already has one).
// Duet takes it, checks the sha out in its own worktree and runs: TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants-missing --branch <b>
// (records are published to the store; the merger's gate reads them there). Poller wiring of the take step: docs/1043 (open).
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { listComments, postComment } from '../ci/ci-common.ts';
import { isCore, mainRoot } from './gate-check.ts';
import { fetchStore, inputsHash, readStored, recordStale } from './mutation-store.ts';
import { parseMutants } from './run-mutants.ts';
import { cleanGitEnv } from '../git-env.ts';

export const NEAR_MIN = 120;
export const PR = { repo: 'rodneypantonial/sims3-modernization-dev', pr: 3 };
export type Cand = { file: string; blob: string; zone: 'near' | 'far'; why: string };
// mutant: ["young commit is far", "ageMin < NEAR_MIN", "false"]
// mutant: ["ungated branch is far", "if (!gated)", "if (false)"]
// mutant: ["old gated commit is near (split inverted)", "return { zone: 'far', why: `stable", "return { zone: 'near', why: `stable"]
export function zoneOf(ageMin: number, gated: boolean): { zone: 'near' | 'far'; why: string } {
  if (!gated) return { zone: 'near', why: 'no gate stamp for the branch head yet (still being written)' };
  if (ageMin < NEAR_MIN) return { zone: 'near', why: `commit ${Math.round(ageMin)} min old (< ${NEAR_MIN})` };
  return { zone: 'far', why: `stable ${Math.round(ageMin)} min, gated` };
}
// mutant: ["marker without sha", "sha=${sha.slice(0, 12)}", "sha="]
export const marker = (sha: string, files: string[]) => `<!-- ts3-mutation-request sha=${sha.slice(0, 12)} files=${files.join(',')} -->`;
export const parseMarkers = (body: string) => [...body.matchAll(/<!-- ts3-mutation-request sha=([0-9a-f]{12}) files=([^ >]+) -->/g)].map(m => ({ sha: m[1], files: m[2].split(',') }));

const git = (root: string, ...a: string[]) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, maxBuffer: 1 << 26 }).trim();
// mutant: ["gate stamp of another sha counts", ".sha === sha;", ".sha !== undefined;"]
// mutant: ["non-core files planned", ".filter(isCore);", ".filter(Boolean);"]
// mutant: ["store not read", "let rec = readStored(root, blob);", "let rec = undefined;"]
// mutant: ["stale record skips the file", "if (rec && !recordStale(rec, src, wt ? inputsHash(wt, file) : undefined)) continue;", "if (rec) continue;"]
// mutant: ["missing record not planned", "if (rec && !recordStale(rec, src, wt ? inputsHash(wt, file) : undefined)) continue;", "if (true) continue;"]
// mutant: ["inputs not compared", "wt ? inputsHash(wt, file) : undefined", "undefined"]
// mutant: ["age in seconds, not minutes", "* 1000) / 60000", "* 1000) / 1000"]
export function plan(root: string, branch: string, base = 'master', now = Date.now()): { sha: string; cands: Cand[] } {
  const main = mainRoot(root), sha = git(root, 'rev-parse', branch);
  let gated = false; try { gated = JSON.parse(readFileSync(join(main, 'probe-out', 'gate', `${branch.replace(/[\\/]/g, '__')}.json`), 'utf8')).sha === sha; } catch { /* no stamp */ }
  const files = git(root, 'diff', '--name-status', '-M', `${base}...${branch}`).split('\n').filter(Boolean).map(l => l.split('\t')).filter(p => !p[0].startsWith('D')).map(p => p[p.length - 1]).filter(isCore);
  const wt = (() => { for (const b of git(root, 'worktree', 'list', '--porcelain').split(/\n\n/)) if (b.includes(`branch refs/heads/${branch}`)) return /^worktree (.+)$/m.exec(b)?.[1]; })();
  fetchStore(root);
  const cands: Cand[] = [];
  for (const file of files) {
    const src = git(root, 'show', `${branch}:${file}`);
    if (!parseMutants(src).mutants.length) continue;
    const blob = git(root, 'rev-parse', `${branch}:${file}`), p = join(main, 'probe-out', 'mutation', `${blob}.json`);
    let rec = readStored(root, blob); try { rec = JSON.parse(readFileSync(p, 'utf8')); } catch { /* store only */ }
    if (rec && !recordStale(rec, src, wt ? inputsHash(wt, file) : undefined)) continue;
    cands.push({ file, blob, ...zoneOf((now - Number(git(root, 'log', '-1', '--format=%ct', branch, '--', file)) * 1000) / 60000, gated) });
  }
  return { sha, cands };
}

async function main() {
  const { values: v } = parseArgs({ options: { branch: { type: 'string' }, base: { type: 'string' }, json: { type: 'boolean' }, post: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  if (v['self-check']) return selfCheck();
  if (!v.branch) { console.error('usage: mutation-plan.ts --branch <b> [--base master] [--json] [--post] | --self-check'); process.exit(2); }
  const root = process.cwd(), { sha, cands } = plan(root, v.branch, v.base ?? 'master'), far = cands.filter(c => c.zone === 'far').map(c => c.file);
  if (v.json) console.log(JSON.stringify({ branch: v.branch, sha, cands, far }, null, 1));
  else { for (const c of cands) console.log(`${c.zone.toUpperCase().padEnd(4)} ${c.file}  ${c.why}`); console.log(`${cands.length} candidate(s), ${far.length} far; ${far.length ? marker(sha, far) : 'nothing for Duet'}`); }
  if (v.post && far.length) {
    const tok = process.env.PERSONAL_GITHUB_TOKEN ?? '', have = await listComments(PR.repo, PR.pr, tok);
    if (!have.ok) { console.error('mutation-plan: PR #3 not readable; nothing posted'); process.exit(1); }
    if (have.comments.some(c => parseMarkers(c.body).some(m => m.sha === sha.slice(0, 12)))) console.log('already requested for this sha');
    else console.log((await postComment(PR.repo, PR.pr, `${marker(sha, far)}\nMutant runs wanted for ${v.branch}: ${far.join(', ')}`, tok)).ok ? 'request posted on PR #3' : 'post failed');
  }
}

async function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  ok(zoneOf(30, true).zone === 'near' && zoneOf(500, true).zone === 'far' && zoneOf(500, false).zone === 'near' && zoneOf(120, true).zone === 'far', 'zones: young = near, old gated = far, ungated = near, boundary far');
  const m = marker('0123456789abcdef0123', ['tools/a.ts', 'tools/b.ts']);
  ok(m === '<!-- ts3-mutation-request sha=0123456789ab files=tools/a.ts,tools/b.ts -->', 'marker text');
  const p = parseMarkers(`text\n${m}\nmore`); ok(p.length === 1 && p[0].sha === '0123456789ab' && p[0].files.join() === 'tools/a.ts,tools/b.ts', 'marker round trip');
  ok(!parseMarkers('<!-- ts3-mutation-request sha=xyz files=a -->').length, 'bad sha not a request');
  ok(isCore('tools/harness/x.ts'), 'isCore reused from gate-check');
  { // plan() end to end on a temp repo: near/far, gate stamp sha, local + store records, stale records, non-core files
    const fs = process.getBuiltinModule('node:fs') as typeof import('node:fs'), { tmpdir } = process.getBuiltinModule('node:os') as typeof import('node:os');
    const { publish } = await import('./mutation-store.ts');
    const d = fs.mkdtempSync(join(tmpdir(), 'mutplan-t-'));
    try {
      const r = join(d, 'r'), bare = join(d, 'bare.git'), G = (...a: string[]) => git(r, ...a), T = 1_700_000_000;
      execFileSync('git', ['init', '-q', '--bare', bare], { windowsHide: true }); execFileSync('git', ['init', '-q', '-b', 'master', r], { windowsHide: true });
      G('config', 'user.email', 't@t'); G('config', 'user.name', 't'); G('remote', 'add', 'dev', bare);
      fs.writeFileSync(join(r, 'a.txt'), 'a'); G('add', '.'); G('commit', '-qm', 'base'); G('checkout', '-qb', 'feature/t');
      const src = 'export const k = 1;\n// mutant: ["k", "k = 1", "k = 2"]\n'; fs.mkdirSync(join(r, 'tools', 'selftest'), { recursive: true });
      fs.writeFileSync(join(r, 'tools', 'x.ts'), src); fs.writeFileSync(join(r, 'tools', 'selftest', 'y.ts'), src); G('add', '.');
      execFileSync('git', ['-C', r, 'commit', '-qm', 'x'], { windowsHide: true, env: { ...process.env, GIT_AUTHOR_DATE: `@${T} +0000`, GIT_COMMITTER_DATE: `@${T} +0000` } });
      const sha = G('rev-parse', 'HEAD'), blob = G('rev-parse', 'HEAD:tools/x.ts'), gd = join(r, 'probe-out', 'gate'), md = join(r, 'probe-out', 'mutation'), rp = join(md, `${blob}.json`);
      fs.mkdirSync(gd, { recursive: true }); fs.mkdirSync(md, { recursive: true });
      const gate = (s: string) => fs.writeFileSync(join(gd, 'feature__t.json'), JSON.stringify({ sha: s })), P = (min: number) => plan(r, 'feature/t', 'master', T * 1000 + min * 60000).cands;
      gate(sha); let c = P(30);
      ok(c.length === 1 && c[0].file === 'tools/x.ts' && c[0].blob === blob && c[0].zone === 'near', `30 min old commit = near; a tools/selftest file is not core: ${JSON.stringify(c)}`);
      c = P(500); ok(c.length === 1 && c[0].zone === 'far', `old + gated = far: ${JSON.stringify(c)}`);
      gate('0'.repeat(40)); ok(P(500)[0]?.zone === 'near', 'a gate stamp for another sha does not count: near'); gate(sha);
      fs.writeFileSync(rp, JSON.stringify({ ran: true, killed: 1, survived: 0, mutantCount: 1 })); ok(!P(500).length, 'a valid local record: nothing to run');
      fs.writeFileSync(rp, JSON.stringify({ ran: true, killed: 1, survived: 0, mutantCount: 3 })); ok(P(500).length === 1, 'a record for another mutant count is planned again');
      fs.writeFileSync(rp, JSON.stringify({ ran: true, killed: 1, survived: 0, mutantCount: 1, inputs: 'old' })); ok(P(500).length === 1, 'a record whose selftest inputs changed is planned again');
      fs.rmSync(rp); ok(publish(r, blob, { ran: true, killed: 1, survived: 0, mutantCount: 1 }), 'publish to the temp store'); ok(!P(500).length, 'a valid record in the store only: nothing to run');
    } finally { fs.rmSync(d, { recursive: true, force: true }); }
  }
  console.log('mutation-plan self-check ok');
}
if (process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url))) main();
