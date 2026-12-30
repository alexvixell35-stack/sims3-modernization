// R7 Part A (docs/1022 §3): the result of the dev-repo workflow .github/workflows/dev-native.yml (ts3native, retail 1.67 and
// EA 1.69 builds on GitHub-hosted Windows runners, for redemptor/** pushes).
//   node tools/ci/native-result.ts <sha> [--repo <owner/name>] [--workflow build.yml]   newest dev-native run for that head sha over REST: one line per job
//                                                                  (conclusion, duration, selftest.exe summary). Reads through the
//                                                                  `gh` CLI when installed, else REST with GH_TOKEN / GITHUB_TOKEN.
//   node tools/ci/native-result.ts --write --job <job> --sha <sha> --outcome <success|failure|cancelled|skipped> [--log <build log>] --out <result.json>
//                                                                  (in the workflow) writes result.json and prints the job's one
//                                                                  `::notice title=ts3native-result::<json>` line, which the REST
//                                                                  reader takes from the check run's annotations (no artifact zip)
//   node tools/ci/native-result.ts --self-check
// The annotation text is parsed as untrusted (fixed keys, size cap): a branch's own code wrote the build log it summarizes.
// mutant: ["selftest ok not found", "/^selftest ok\\s*$/m", "/^never$/m"]
// mutant: ["failure verdict from outcome lost", "outcome === 'success' ? 'PASS' : 'FAIL'", "'PASS'"]
// mutant: ["annotation percent not escaped", ".replace(/%/g, '%25')", ""]
// mutant: ["unknown job accepted", "JOBS.includes(o.job)", "typeof o.job === 'string'"]
// mutant: ["oldest run picked", "b.run_number - a.run_number", "a.run_number - b.run_number"]
// mutant: ["annotation size cap off", "if (msg.length > 1024)", "if (false)"]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { REPO, safeLine, SHA } from './ci-common.ts';

export const JOBS = ['native', 'native-retail167', 'native-ea169'];
export const WORKFLOW = 'dev-native.yml';
export const TITLE = 'ts3native-result';
// selftest.exe prints "selftest ok" last (native/ts3native/selftest.cpp main); an assert failure prints the CRT's
// "Assertion failed: <expr>, file <f>, line <n>"; its exception filter prints "selftest: unhandled exception <code> at ..."
export const SELFTEST_OK = /^selftest ok\s*$/m;
export const SELFTEST_FAIL = /^(Assertion failed: .*|selftest: unhandled exception [0-9A-F]{8}.*|\S+ FAIL\b.*)$/m;

export function selftestSummary(job: string, log: string | null, outcome: string): string {
  if (job !== 'native') return 'no selftest.exe in this job';
  if (log === null) return 'no build log';
  if (SELFTEST_OK.test(log)) return 'selftest ok';
  const f = SELFTEST_FAIL.exec(log);
  if (f) return safeLine(`selftest FAIL: ${f[1]}`, 160);
  return outcome === 'success' ? 'selftest: no summary line' : safeLine(`build failed before selftest: ${log.split(/\r?\n/).filter(l => /error|fatal/i.test(l))[0] ?? 'see the job log'}`, 160);
}
export type NativeResult = { schema: string; job: string; sha: string; verdict: 'PASS' | 'FAIL'; selftest: string };
export function makeResult(job: string, sha: string, outcome: string, log: string | null): NativeResult {
  if (!JOBS.includes(job) || !SHA.test(sha)) throw new Error('bad job or sha');
  return { schema: 'ts3-native-result/1', job, sha, verdict: outcome === 'success' ? 'PASS' : 'FAIL', selftest: selftestSummary(job, log, outcome) };
}
// workflow command escaping (GitHub docs: %, CR, LF in the message)
export const annotation = (r: NativeResult) => `::notice title=${TITLE}::${JSON.stringify(r).replace(/%/g, '%25').replace(/\r/g, '%0D').replace(/\n/g, '%0A')}`;
export function parseNativeResult(msg: unknown): NativeResult | null {
  if (typeof msg !== 'string') return null;
  if (msg.length > 1024) return null;
  let o: any; try { o = JSON.parse(msg); } catch { return null; }
  if (typeof o !== 'object' || o === null || Array.isArray(o)) return null;
  if (Object.keys(o).sort().join() !== 'job,schema,selftest,sha,verdict') return null;
  if (o.schema !== 'ts3-native-result/1' || !JOBS.includes(o.job) || !SHA.test(o.sha) || !['PASS', 'FAIL'].includes(o.verdict) || typeof o.selftest !== 'string' || o.selftest.length > 160) return null;
  return { ...o, selftest: safeLine(o.selftest, 160) };
}

export type Get = (path: string) => Promise<any>;
const dur = (a?: string, b?: string) => { const s = a && b ? Math.max(0, Math.round((Date.parse(b) - Date.parse(a)) / 1000)) : NaN; return Number.isFinite(s) ? `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}` : '-'; };
// runs of every workflow for that sha, filtered by the workflow file's path (works before the file is on the default branch)
export async function report(get: Get, repo: string, sha: string, workflow = WORKFLOW): Promise<string[]> {
  if (!REPO.test(repo) || !SHA.test(sha) || !/^[\w.-]+\.ya?ml$/.test(workflow)) throw new Error('bad repo, sha or workflow');
  const runs = ((await get(`/repos/${repo}/actions/runs?head_sha=${sha}&per_page=50`))?.workflow_runs ?? []).filter((r: any) => r?.path === `.github/workflows/${workflow}`);
  if (!runs.length) return [`no ${workflow} run for ${sha.slice(0, 12)} (paths filter: only native/** and the ini tooling start one; workflow_dispatch to force)`];
  const run = [...runs].sort((a: any, b: any) => b.run_number - a.run_number)[0];
  const out = [`run ${run.id} #${run.run_number} ${run.status}${run.conclusion ? `/${run.conclusion}` : ''} ${safeLine(run.head_branch ?? '', 80)} ${run.html_url ?? ''}`];
  const jobs = (await get(`/repos/${repo}/actions/runs/${run.id}/jobs?per_page=50`))?.jobs ?? [];
  for (const j of jobs) {
    const cid = /\/check-runs\/(\d+)$/.exec(j.check_run_url ?? '')?.[1];
    let res: NativeResult | null = null;
    if (cid) for (const a of (await get(`/repos/${repo}/check-runs/${cid}/annotations?per_page=50`)) ?? []) if (a?.title === TITLE) { res = parseNativeResult(a.message); if (res) break; }
    out.push(`${safeLine(j.name ?? '?', 40).padEnd(17)} ${(j.conclusion ?? j.status ?? '?').padEnd(9)} ${dur(j.started_at, j.completed_at).padStart(6)}  ${res ? `${res.verdict} ${res.selftest}${res.sha === sha ? '' : ' (sha differs!)'}` : '-'}`);
  }
  return out;
}

export async function selfCheck(): Promise<void> {
  const sha = 'a'.repeat(40);
  const okLog = 'cl /nologo ...\r\nts3native.cpp\r\nPatchImm32 ok\r\nselftest ok\r\nbuilt out\\ts3native.asi\r\n';
  assert.ok(SELFTEST_OK.test(okLog) && !SELFTEST_OK.test('selftest okay') && !SELFTEST_OK.test('x selftest ok'));
  assert.ok(SELFTEST_FAIL.test('Assertion failed: buf[2] == 0x20, file selftest.cpp, line 14943') && SELFTEST_FAIL.test('selftest: unhandled exception C0000005 at 0x1 (x) thread 4')
    && SELFTEST_FAIL.test('CE-1 FAIL: job state 3, IC ran 1 time(s) after the closing drain') && !SELFTEST_FAIL.test('PcCheck: 0 FAILs expected, none seen'));
  assert.equal(selftestSummary('native', okLog, 'success'), 'selftest ok');
  assert.equal(selftestSummary('native', 'x\nAssertion failed: a == b, file selftest.cpp, line 9\n', 'failure'), 'selftest FAIL: Assertion failed: a == b, file selftest.cpp, line 9');
  assert.equal(selftestSummary('native', 'ts3native.cpp(12): error C2065: x undeclared\n', 'failure'), 'build failed before selftest: ts3native.cpp(12): error C2065: x undeclared');
  assert.equal(selftestSummary('native-ea169', null, 'success'), 'no selftest.exe in this job');
  const r = makeResult('native', sha, 'success', okLog);
  assert.deepEqual(r, { schema: 'ts3-native-result/1', job: 'native', sha, verdict: 'PASS', selftest: 'selftest ok' });
  assert.equal(makeResult('native-retail167', sha, 'failure', null).verdict, 'FAIL');
  assert.throws(() => makeResult('evil', sha, 'success', null), /bad job/);
  const a = annotation({ ...r, selftest: '100% ok\nnext' });
  assert.ok(a.startsWith('::notice title=ts3native-result::{') && a.includes('100%25 ok') && !a.includes('\n'));
  assert.deepEqual(parseNativeResult(JSON.stringify(r)), r);
  for (const bad of [{ ...r, extra: 1 }, { ...r, job: 'node' }, { ...r, sha: 'x' }, { ...r, verdict: 'OK' }, { ...r, selftest: 'x'.repeat(161) }]) assert.equal(parseNativeResult(JSON.stringify(bad)), null, JSON.stringify(bad).slice(0, 60));
  assert.equal(parseNativeResult('{"a":' + ' '.repeat(1100) + '1}'), null); assert.equal(parseNativeResult(JSON.stringify(r).replace('{', '{' + ' '.repeat(1100))), null, 'size cap on a well-formed result'); assert.equal(parseNativeResult('[]'), null); assert.equal(parseNativeResult(7), null);
  assert.equal(parseNativeResult(JSON.stringify({ ...r, selftest: 'see @someone `x`' }))!.selftest, "see (at)someone 'x'");
  // REST: newest run by run_number, one line per job, annotation parsed
  const api: Record<string, any> = {
    [`/repos/o/r/actions/runs?head_sha=${sha}&per_page=50`]: { workflow_runs: [{ id: 1, run_number: 4, path: '.github/workflows/dev-native.yml', status: 'completed', conclusion: 'failure', head_branch: 'redemptor/x', html_url: 'u1' },
      { id: 2, run_number: 5, path: '.github/workflows/dev-native.yml', status: 'completed', conclusion: 'success', head_branch: 'redemptor/x', html_url: 'u2' }, { id: 3, run_number: 9, path: '.github/workflows/build.yml', status: 'completed' }] },
    '/repos/o/r/actions/runs/2/jobs?per_page=50': { jobs: [
      { name: 'native', conclusion: 'success', started_at: '2026-12-16T03:00:00Z', completed_at: '2026-12-16T03:05:01Z', check_run_url: 'https://api.github.com/repos/o/r/check-runs/77' },
      { name: 'native-ea169', status: 'in_progress', started_at: '2026-12-16T03:00:00Z', check_run_url: 'https://api.github.com/repos/o/r/check-runs/78' }] },
    '/repos/o/r/check-runs/77/annotations?per_page=50': [{ title: 'other', message: 'x' }, { title: TITLE, message: JSON.stringify(r) }],
    '/repos/o/r/check-runs/78/annotations?per_page=50': [],
  };
  const lines = await report(async p => api[p], 'o/r', sha);
  assert.equal(lines[0], 'run 2 #5 completed/success redemptor/x u2');
  assert.equal(lines[1], 'native            success     5:01  PASS selftest ok');
  assert.equal(lines[2], 'native-ea169      in_progress      -  -');
  assert.match((await report(async () => ({ workflow_runs: [] }), 'o/r', sha))[0], /^no dev-native.yml run/);
  await assert.rejects(report(async () => { throw new Error('HTTP 500'); }, 'o/r', sha), /500/);
  await assert.rejects(report(async () => ({}), 'o/r;x', sha), /bad repo/);
  await assert.rejects(report(async () => ({}), 'o/r', sha, '../x.yml'), /workflow/);
  console.log('native-result self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, write: { type: 'boolean' }, job: { type: 'string' }, sha: { type: 'string' },
    outcome: { type: 'string' }, log: { type: 'string' }, out: { type: 'string' }, repo: { type: 'string' }, workflow: { type: 'string' } } });
  if (values['self-check']) await selfCheck();
  else if (values.write) {
    let log: string | null = null; try { log = values.log ? readFileSync(values.log, 'utf8') : null; } catch { /* no log */ }
    const r = makeResult(values.job ?? '', values.sha ?? '', values.outcome ?? 'failure', log);
    if (values.out) writeFileSync(values.out, JSON.stringify(r, null, 1) + '\n');
    console.log(annotation(r));
  } else if (positionals[0]) {
    const repo = values.repo ?? process.env.TS3_DEV_REPO ?? (/github\.com[:/]([^/]+\/[^/.]+?)(?:\.git)?\s*$/.exec(execFileSync('git', ['remote', 'get-url', 'origin'], { encoding: 'utf8', windowsHide: true }))?.[1] ?? '');
    const token = process.env.GH_TOKEN ?? process.env.GITHUB_TOKEN;
    const hasGh = (() => { try { execFileSync('gh', ['--version'], { stdio: 'ignore', windowsHide: true }); return true; } catch { return false; } })(); // gh-token-ok: CI and read-only checks, auth comes from the caller's GH_TOKEN or gh login
    const get: Get = !hasGh && token
      ? async p => { const res = await fetch(`https://api.github.com${p}`, { headers: { authorization: `Bearer ${token}`, accept: 'application/vnd.github+json', 'x-github-api-version': '2022-11-28', 'user-agent': 'ts3-native-result' } }); if (!res.ok) throw new Error(`GET ${p}: HTTP ${res.status}`); return res.json(); }
      : async p => { try { return JSON.parse(execFileSync('gh', ['api', p], { encoding: 'utf8', windowsHide: true, maxBuffer: 16 << 20, stdio: ['ignore', 'pipe', 'pipe'] })); } catch (x: any) { throw new Error(`gh api ${p}: ${x.stderr ?? x.message}`); } }; // gh-token-ok: CI and read-only checks, auth comes from the caller's GH_TOKEN or gh login
    for (const l of await report(get, repo, positionals[0], values.workflow)) console.log(l);
  } else console.log('usage: node tools/ci/native-result.ts <sha> [--repo o/r] | --write ... | --self-check');
}
