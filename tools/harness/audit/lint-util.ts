// Shared helpers of the lint-*.ts audit modules (docs/1011 package 10). No audit() here, so test-audit.ts does not load it as a plugin.
import { execFileSync } from 'node:child_process';
import assert from 'node:assert/strict';

// mutant: ["jobsOf object dropped","json?.jobs ?? []","[]"]
// mutant: ["noiseCheck ignored"," && j.noiseCheck !== false",""]
// mutant: ["profile repros dropped","...(p.repros ?? []).map","...([] as any[]).map"]
// mutant: ["git error not null","} catch { return null; }","} catch { return ''; }"]
export const jobsOf = (json: any): any[] => (Array.isArray(json) ? json : json?.jobs ?? []);
// same definition as queue.ts isTimingJob: a profile job whose noise check is not waived
export const isTiming = (j: any): boolean => !!j?.run?.profile && j.noiseCheck !== false;
export const reproIds = (j: any): string[] => { const r = j?.run ?? {}, p = r.profile ?? {}; return [r.repro, p.repro, ...(p.repros ?? []).map((x: any) => typeof x === 'string' ? x : x?.id)].filter((x): x is string => typeof x === 'string'); };
export const git = (cwd: string, args: string[]): string | null => {
  try { return execFileSync('git', args, { cwd, encoding: 'utf8', windowsHide: true, timeout: 60000, maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] }); } catch { return null; }
};

if (process.argv.includes('--self-check') && /lint-util\.ts$/.test(process.argv[1] ?? '')) {
  assert.deepEqual(jobsOf([{ id: 'a' }]).length, 1); assert.deepEqual(jobsOf({ jobs: [{ id: 'a' }, { id: 'b' }] }).length, 2); assert.deepEqual(jobsOf({}), []);
  assert.equal(isTiming({ run: { profile: { minutes: 10 } } }), true); assert.equal(isTiming({ noiseCheck: false, run: { profile: {} } }), false); assert.equal(isTiming({ run: { repro: 'x' } }), false);
  assert.deepEqual(reproIds({ run: { repro: 'a', profile: { repro: 'b', repros: ['c', { id: 'd' }] } } }), ['a', 'b', 'c', 'd']);
  assert.equal(git('.', ['no-such-subcommand']), null);
  console.log('lint-util self-check ok');
}
