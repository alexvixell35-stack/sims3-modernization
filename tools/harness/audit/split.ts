// docs/1011 rule 35 / docs/1014 item 5: both laptops always have work. A sweep queue is split by the world sets of
// docs/data/world-coverage-config.json "split" (machine tag -> sweep repro tags, e.g. main = bp ip ap china mf, ea-laptop = tb rv ol):
// a P line names the jobs that belong to the OTHER machine's share and the --only lists for both. Proposals only; nothing is moved.
//   P split <queue>: ... | do: <this machine's --only list>; on <other>: <its --only list>
// The machine is TS3_MACHINE (game-exe.ts MACHINE, default "main"). A sweep job is one whose repro id is clouded-sweep-<tag>; a tag in no set
// (a world the coverage sweep dropped) stays where it is and is never named.
//   node tools/harness/audit/split.ts --self-check [--mutants]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { estMin } from '../queue-merge.ts';
import type { AuditCtx, Finding } from './types.ts';

export type Config = { split?: Record<string, string[]>; machines?: Record<string, string> };
export const rules = [{ id: 'split', n: 35, moments: 'write, start', source: 'world-coverage-config.json split; memory both-laptops-busy' }];
const jobsOf = (q: any): any[] => (Array.isArray(q) ? q : Array.isArray(q?.jobs) ? q.jobs : []);
export const tagOf = (j: any): string | undefined => /^clouded-sweep-([a-z]+)$/.exec(String(j?.run?.repro ?? j?.run?.profile?.repro ?? ''))?.[1];

export function check(ctx: AuditCtx, cfg: Config, me: string, est: (j: any) => number = estMin): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const sets = cfg.split ?? {}, mine = sets[me], others = Object.keys(sets).filter(m => m !== me);
  if (!mine || !others.length) return [];
  const out: Finding[] = [], name = (m: string) => cfg.machines?.[m] ?? m;
  for (const q of ctx.queues) {
    const jobs = jobsOf(q.json), by = (m: string) => jobs.filter(j => { const t = tagOf(j); return t !== undefined && sets[m].includes(t); });
    for (const o of others) {
      const theirs = by(o), keep = jobs.filter(j => !theirs.includes(j));
      if (!theirs.length) continue;
      const saved = Math.round(theirs.reduce((s, j) => s + est(j), 0));
      out.push({ rule: 'split', kind: 'proposal', queue: q.name, msg: `${theirs.length} sweep job(s) (${theirs.map(tagOf).join(', ')}) are the ${name(o)} share of the coverage set; ${name(me)} keeps ${by(me).map(tagOf).join(', ') || 'none of the sweep worlds'} (saves ~${saved} min here) | do: ${keep.length ? `node tools/harness/queue.ts ${q.path} --only ${keep.map(j => j.id).join(',')}` : 'skip this queue here'}; on ${name(o)} (TS3_MACHINE=${o}): --only ${theirs.map(j => j.id).join(',')}` });
    }
  }
  return out;
}
export function audit(ctx: AuditCtx): Finding[] {
  let cfg: Config = {};
  try { cfg = JSON.parse(readFileSync(join(ctx.repo, 'docs', 'data', 'world-coverage-config.json'), 'utf8')); } catch { /* no config: no split */ }
  return check(ctx, cfg, process.env.TS3_MACHINE || 'main');
}

// ---- self-check (PURE: fixtures only)
const cfg: Config = { split: { main: ['bp', 'ip', 'ap', 'china', 'mf'], 'ea-laptop': ['tb', 'rv', 'ol'] }, machines: { main: 'Alienware', 'ea-laptop': 'Lenovo' } };
const job = (id: string, tag: string) => ({ id, run: { repro: `clouded-sweep-${tag}` }, timeoutMin: 30 });
const C = (jobs: any[], moment: AuditCtx['moment'] = 'write'): AuditCtx => ({ moment, queues: [{ name: 'sw', path: 'tools/harness/queues/sw.json', json: { jobs } }], repo: '.', base: 'master' });
function selfCheck() {
  const jobs = [job('bp-s', 'bp'), job('tb-s', 'tb'), job('sv-s', 'sv'), job('rv-s', 'rv'), job('mf-s', 'mf')], est = () => 20;
  const f = check(C(jobs), cfg, 'main', est);
  assert.equal(f.length, 1); assert.equal(f[0].kind, 'proposal');
  assert.match(f[0].msg, /^2 sweep job\(s\) \(tb, rv\) are the Lenovo share of the coverage set; Alienware keeps bp, mf \(saves ~40 min here\)/);
  assert.match(f[0].msg, /\| do: node tools\/harness\/queue\.ts tools\/harness\/queues\/sw\.json --only bp-s,sv-s,mf-s; on Lenovo \(TS3_MACHINE=ea-laptop\): --only tb-s,rv-s$/, 'sv (dropped world) stays with this machine');
  const g = check(C(jobs), cfg, 'ea-laptop', est);
  assert.match(g[0].msg, /^2 sweep job\(s\) \(bp, mf\) are the Alienware share/); assert.match(g[0].msg, /Lenovo keeps tb, rv /);
  assert.equal(check(C([job('bp-s', 'bp'), job('mf-s', 'mf')]), cfg, 'main', est).length, 0, 'all mine: nothing to say');
  assert.match(check(C([job('tb-s', 'tb')]), cfg, 'main', est)[0].msg, /\| do: skip this queue here; on Lenovo/, 'whole queue is theirs');
  assert.equal(check(C([{ id: 'x', run: { repro: 'other' } }, { id: 'y', run: { repro: 'my-clouded-sweep-tb' } }]), cfg, 'main', est).length, 0, 'not a sweep job (id must be exactly clouded-sweep-<tag>)');
  assert.equal(check(C(jobs, 'gate'), cfg, 'main', est).length, 0, 'gate moment: nothing'); assert.equal(check(C(jobs, 'start'), cfg, 'main', est).length, 1, 'start moment');
  assert.equal(check(C(jobs), {}, 'main', est).length, 0, 'no config'); assert.equal(check(C(jobs), cfg, 'unknown-machine', est).length, 0, 'unknown machine: no share');
  assert.equal(check({ ...C(jobs), queues: [{ name: 'q', path: 'q.json', json: jobs }] }, cfg, 'main', est).length, 1, 'array queue');
  console.log('split self-check ok');
}
// markers for gate-check --run-mutants (same as MUTANTS below; keep both in step)
// mutant: ["this machine own share named","m => m !== me","m => true"]
// mutant: ["no skip when nothing is theirs","if (!theirs.length) continue;",""]
// mutant: ["dropped world moved","keep = jobs.filter(j => !theirs.includes(j))","keep = jobs.filter(j => by(me).includes(j))"]
// mutant: ["saving not summed","theirs.reduce((s, j) => s + est(j), 0)","0"]
// mutant: ["repro id not anchored","/^clouded-sweep-([a-z]+)$/","/clouded-sweep-([a-z]+)/"]
// mutant: ["gate moment audited","if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];",""]
// mutant: ["unknown machine gets a share","if (!mine || !others.length) return [];","if (!others.length) return [];"]
// mutant: ["array queue not read","Array.isArray(q) ? q : ",""]
// ---- mutants ----
const MUTANTS: [string, string, string][] = [
  ['this machine own share named', 'm => m !== me', 'm => true'],
  ['no skip when nothing is theirs', 'if (!theirs.length) continue;', ''],
  ['dropped world moved', 'keep = jobs.filter(j => !theirs.includes(j))', 'keep = jobs.filter(j => by(me).includes(j))'],
  ['saving not summed', 'theirs.reduce((s, j) => s + est(j), 0)', '0'],
  ['repro id not anchored', '/^clouded-sweep-([a-z]+)$/', '/clouded-sweep-([a-z]+)/'],
  ['gate moment audited', "if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];", ''],
  ['unknown machine gets a share', 'if (!mine || !others.length) return [];', 'if (!others.length) return [];'],
  ['array queue not read', 'Array.isArray(q) ? q : ', ''],
];
function mutants() {
  const me = import.meta.filename, text = readFileSync(me, 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  let bad = 0;
  MUTANTS.forEach(([name, from, to], i) => {
    if (!head.includes(from)) { console.log(`MUTANT ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
    const f = join(dirname(me), `.mut-split-${i + 1}.ts`);
    writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
    let failed = false;
    try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; } finally { rmSync(f, { force: true }); }
    if (!failed) { console.log(`mutant ${i + 1} (${name}) SURVIVED`); bad++; }
  });
  console.log(`split mutants: ${MUTANTS.length - bad} of ${MUTANTS.length} killed`);
  if (bad) process.exit(1);
}
if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); if (a.includes('--mutants')) mutants(); }
  else console.error('usage: split.ts --self-check [--mutants]');
}
