// docs/1011 rule 59 (detect), moment gate/start: a selftest check that FAILED in one stamp and passed in a later full stamp of the same
// branch while its own file did not change is a flake candidate (memory prevent-flakes: fix it, never rerun it). Stamps are
// <main checkout>/probe-out/selftest/<sha>.json. The audit prints ONE summary line (count), never one per candidate (docs/1014 §6 #3:
// 116 lines at every chain start). `node tools/harness/audit/lint-flake.ts [--verbose] [--write]`: the summary, --verbose the list,
// --write rewrites probe-out/selftest/flakes.md with the list.
// mutant: ["one line per flake again", "list.length ? [{ rule: 'flake'", "list.length > 1e9 ? [{ rule: 'flake'"]
// mutant: ["count wrong", "${list.length} flake candidate", "1 flake candidate"]
// mutant: ["file change ignored", "changed(list[i].sha, later.sha, c) === false", "true"]
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return summary(found(ctx.repo))","return []"]
import { git } from './lint-util.ts';

export const rules = [{ id: 'flake', n: 59, moments: 'gate,start', source: 'memory prevent-flakes' }];
export type Stamp = { sha: string; branch: string; at: string; mode?: string; partial?: boolean; failed?: string[]; fail?: number };

// mutant: ["unknown commit counts","changed(list[i].sha, later.sha, c) === false","changed(list[i].sha, later.sha, c) !== true"]
// mutant: ["subset run proves pass","s.mode !== 'only' && ",""]
// mutant: ["partial proves pass","!s.partial && ",""]
// mutant: ["TIMEOUT not stripped","(?:FAIL|TIMEOUT)","FAIL"]
// mutant: ["other branch mixed","by.set(s.branch, [...(by.get(s.branch) ?? []), s]);","by.set('b', [...(by.get('b') ?? []), s]);"]
const names = (s: Stamp) => (s.failed ?? []).map(x => x.replace(/^(?:FAIL|TIMEOUT)\s+/, ''));
// stamps = all stamps; changed(a, b, file) = did `file` differ between the two commits (undefined: unknown)
export function flakes(stamps: Stamp[], changed: (a: string, b: string, file: string) => boolean | undefined): { check: string; branch: string; failedAt: string; passedAt: string }[] {
  const out: { check: string; branch: string; failedAt: string; passedAt: string }[] = [];
  const by = new Map<string, Stamp[]>();
  for (const s of stamps) by.set(s.branch, [...(by.get(s.branch) ?? []), s]);
  for (const [branch, list] of by) {
    list.sort((a, b) => a.at.localeCompare(b.at));
    for (let i = 0; i < list.length; i++) for (const c of names(list[i])) {
      const later = list.slice(i + 1).find(s => !s.partial && s.mode !== 'only' && s.mode !== 'changed' && !names(s).includes(c));
      if (later && changed(list[i].sha, later.sha, c) === false && !out.some(o => o.check === c && o.branch === branch)) out.push({ check: c, branch, failedAt: list[i].at, passedAt: later.at });
    }
  }
  return out;
}
const stampDir = (repo: string) => { const g = git(repo, ['rev-parse', '--git-common-dir'])?.trim(); return g ? join(resolve(repo, g), '..', 'probe-out', 'selftest') : join(repo, 'probe-out', 'selftest'); };
const readStamps = (dir: string): Stamp[] => existsSync(dir) ? readdirSync(dir).filter(f => /^[0-9a-f]{40}\.json$/.test(f)).flatMap(f => { try { return [JSON.parse(readFileSync(join(dir, f), 'utf8')) as Stamp]; } catch { return []; } }) : [];
export const line = (f: { check: string; branch: string; failedAt: string; passedAt: string }) => `${f.check}: FAIL ${f.failedAt} then PASS ${f.passedAt} on ${f.branch} with the check's file unchanged`;
type Flake = ReturnType<typeof flakes>[number];
export const summary = (list: Flake[]): Finding[] => list.length ? [{ rule: 'flake', kind: 'proposal', msg: `${list.length} flake candidate(s) in the selftest stamps (fix the root cause, prevent-flakes; do not rerun) | do: node tools/harness/audit/lint-flake.ts --verbose` }] : [];
const found = (repo: string): Flake[] => {
  const changed = (a: string, b: string, file: string) => { const o = git(repo, ['diff', '--name-only', a, b, '--', file]); return o === null ? undefined : o.trim() !== ''; };
  return flakes(readStamps(stampDir(repo)), changed);
};
export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'gate' && ctx.moment !== 'start') return [];
  return summary(found(ctx.repo));
}

if (process.argv.includes('--self-check') && /lint-flake\.ts$/.test(process.argv[1] ?? '')) {
  const S = (sha: string, at: string, failed: string[], o: Partial<Stamp> = {}): Stamp => ({ sha, branch: 'b', at, failed, mode: 'full', ...o });
  const same = () => false, diff = () => true;
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', [])], same).length, 1, 'fail then pass, file unchanged');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', [])], diff).length, 0, 'file changed: a fix, not a flake');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', [])], () => undefined).length, 0, 'unknown commits never count');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', [], { mode: 'only' })], same).length, 0, 'a subset run does not prove a pass');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', [], { partial: true })], same).length, 0);
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', ['FAIL tools/a.ts'])], same).length, 0, 'still failing');
  assert.equal(flakes([S('1', '1', ['TIMEOUT tools/a.ts']), S('2', '2', ['FAIL tools/a.ts'])], same).length, 0, 'still failing under another prefix');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), { ...S('2', '2', []), branch: 'other' }], same).length, 0, 'other branch');
  assert.equal(flakes([S('2', '2', []), S('1', '1', ['TIMEOUT tools/a.ts'])], same).length, 1, 'order by time, TIMEOUT counts');
  assert.equal(flakes([S('1', '1', ['FAIL tools/a.ts']), S('2', '2', []), S('3', '3', ['FAIL tools/a.ts']), S('4', '4', [])], same).length, 1, 'one line per check and branch');
  assert.match(line({ check: 'tools/a.ts', branch: 'b', failedAt: 'x', passedAt: 'y' }), /^tools\/a\.ts: FAIL x then PASS y/);
  assert.equal(audit({ moment: 'write', repo: '.', base: 'master', queues: [] }).length, 0, 'gate/start only');
  const many = Array.from({ length: 116 }, (_, i) => ({ check: `tools/a${i}.ts`, branch: 'b', failedAt: 'x', passedAt: 'y' }));
  const sm = summary(many); assert.equal(sm.length, 1, '116 candidates: one line'); assert.match(sm[0].msg, /^116 flake candidate\(s\).*--verbose$/); assert.equal(sm[0].kind, 'proposal');
  assert.deepEqual(summary([]), [], 'no candidates: no line');
  console.log('lint-flake self-check ok');
} else if (process.argv[1] && /lint-flake\.ts$/.test(process.argv[1])) {
  const repo = process.cwd(), list = found(repo);
  for (const f of summary(list)) console.log(f.msg);
  if (process.argv.includes('--verbose')) for (const f of list) console.log(`  ${line(f)}`);
  if (process.argv.includes('--write')) writeFileSync(join(stampDir(repo), 'flakes.md'), `# Flake candidates (lint-flake.ts, rule 59)\n\n${list.map(f => `- ${line(f)}\n`).join('')}`);
}
