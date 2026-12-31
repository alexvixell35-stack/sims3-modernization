// Proposals of docs/1011 §2.2 from the existing generators; never a violation, never a queue change (the "do:" command runs the
// generator, which has its own verify()): 10 order (snapshot-worlds.ts grouping), 28 fold (fold-queue.ts), 29 / 37 merge
// (queue-merge.ts), 30 sweep (world-coverage.ts when present), 36 suite (two queues of a chain on one build set).
import { cost, COST_MIN, fold, verify } from '../fold-queue.ts';
import { estMin, merge } from '../queue-merge.ts';
import { coldLoads, grouped, iniValues, planJobs } from '../snapshot-worlds.ts';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx), p =>","export const audit = (ctx: AuditCtx) => [] || check(ctx, envFor(ctx), p =>"]
import { type Env, envFor, jobsOf, pinsOf, reproIds } from './env.ts';
// self-check: node tools/harness/test-audit.ts --self-check covers this module
// mutant: ["fold min save ignored", "saves >= MIN_SAVE) P('fold'", "saves >= -1e9) P('fold'"]
// mutant: ["merge min save ignored", "&& saves >= MIN_SAVE) P('merge'", "&& saves >= -1e9) P('merge'"]
// mutant: ["suite needs one queue", "qs.length > 1) P(", "qs.length > 5) P("]
// mutant: ["order proposal dropped", "if (saved > 0) P('order'", "if (saved > 1e9) P('order'"]

export const rules = [
  { id: 'order', n: 10, moments: 'write,start', source: 'AGENTS.md' },
  { id: 'fold', n: 28, moments: 'write,start', source: 'fold handoff 1211' },
  { id: 'merge', n: 29, moments: 'write,start', source: 'queue-merge.ts; rule 37 bundle-testing' },
  { id: 'sweep', n: 30, moments: 'write,start', source: 'memory sweep-coverage-world-set' },
  { id: 'suite', n: 36, moments: 'start', source: 'memory fold-smokes-into-one-suite' },
];
export const MIN_SAVE = 5; // minutes: below this a proposal is noise (docs/1011 §3.1 thresholds)
const isSweep = (j: any, e: Env) => j.sweepRewind || reproIds(j).some(id => e.repros.get(id)?.steps?.some((s: any) => s?.cmd === 'clouded_sweep'));

export function check(ctx: AuditCtx, e: Env, iniOf: (p: string) => Map<string, string> = () => new Map()): Finding[] {
  const out: Finding[] = [], P = (rule: string, q: string, msg: string) => out.push({ rule, kind: 'proposal', queue: q, msg });
  if (ctx.moment === 'register') return out; // register runs the pin rules only (docs/1011 §3.2: 3, 7, 8)
  for (const q of ctx.queues) {
    if (!q.json || /\.(sh|ps1|cmd)$/i.test(q.path)) continue;
    const jobs = jobsOf(q.json); if (jobs.length < 2) continue;
    try { // 10: jobs of one game start sit together, so each world loads cold once
      const p = planJobs(jobs, e.repros), g = grouped(p), saved = coldLoads(p) - coldLoads(g);
      if (saved > 0) P('order', q.name, `${saved} cold load(s) fewer with each start key's jobs together (saves ~${Math.round(saved * COST_MIN.load)} min): ${g.map(x => x.id).join(', ').slice(0, 300)} | do: node tools/harness/snapshot-worlds.ts ${q.path} --out ${q.path}`);
    } catch { /* plan needs repros this tree lacks */ }
    if (!jobs.some((j: any) => j.foldGroup)) try { // 28
      const f = fold(jobs, e.repros as any, j => j.iniBase ? iniOf(j.iniBase) : new Map(), 8);
      if (!verify(jobs, f, e.repros as any, j => j.iniBase ? iniOf(j.iniBase) : new Map(), 8).length) {
        const n = jobs.length, loads = q.json.rewindGroupBySave ? coldLoads(grouped(planJobs(jobs, e.repros))) : n;
        const before = n * COST_MIN.job + loads * COST_MIN.load + (n - loads) * COST_MIN.rewind, saves = before - cost(f).hours * 60;
        if (saves >= MIN_SAVE) P('fold', q.name, `${f.groups.filter(x => x.length > 1).map(x => x.join('+')).join(', ').slice(0, 300)} share world and switch set (saves ~${Math.round(saves)} min) | do: node tools/harness/fold-queue.ts ${q.path} --out ${q.path.replace(/\.json$/, '-fold.json')} --repros-out <repros.json>`);
      }
    } catch { /* fold refuses this queue */ }
    try { // 29 / 37: profile jobs equal in their game start and run -> one job with several repros
      const m = merge([{ name: q.name, json: q.json }]), saves = jobs.reduce((s: number, j: any) => s + estMin(j), 0) - m.estMin;
      if ((m.queue.jobs?.length ?? jobs.length) < jobs.length && saves >= MIN_SAVE) P('merge', q.name, `${jobs.length} jobs -> ${m.queue.jobs.length} (saves ~${Math.round(saves)} min) | do: node tools/harness/queue-merge.ts ${q.path} -o ${q.path.replace(/\.json$/, '-merged.json')}`);
    } catch { /* not mergeable */ }
    if (jobs.some((j: any) => isSweep(j, e))) { // 30
      const lines = e.coverage?.(q);
      if (lines === null || lines === undefined) P('sweep', q.name, 'world-coverage.ts is not on this tree (feature/world-coverage-tool-1212): sweep coverage proposal skipped');
      else for (const l of lines) P('sweep', q.name, `${l} | do: node tools/harness/world-coverage.ts --full`);
    }
  }
  if (ctx.moment === 'start') { // 36
    const by = new Map<string, typeof ctx.queues>();
    for (const q of ctx.queues) { if (!q.json) continue; const k = [...new Set(jobsOf(q.json).flatMap(pinsOf))].sort().join(',') + `|${q.json.binState ?? ''}`; if (k.startsWith('|')) continue; by.set(k, [...(by.get(k) ?? []), q]); }
    for (const qs of by.values()) if (qs.length > 1) P('suite', qs.map(q => q.name).join('+'), `${qs.length} queues on one build set and Bin state: one suite queue saves the extra Bin switches and loads | do: node tools/harness/queue-merge.ts ${qs.map(q => q.path).join(' ')} -o <suite.json>`);
  }
  return out;
}
const inis = new Map<string, Map<string, string>>();
export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx), p => { if (!inis.has(p)) { try { inis.set(p, iniValues(readFileSync(join(ctx.repo, p), 'utf8'))); } catch { inis.set(p, new Map()); } } return inis.get(p)!; });
