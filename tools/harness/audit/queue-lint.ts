// Queue lint of docs/1011 §2.1 / §2.2 / §2.4: 9 rewind auto, 12 clouded queue grouped by save, 13 smoke stops an
// independentJobs queue, 102 a required counter pattern that a zero count also passes, 64 wait hygiene of a chain / backlog script (start moment). Rule 34 (budget) lives in history.ts: one estimator.
import { existsSync, readFileSync } from 'node:fs';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx));","export const audit = (ctx: AuditCtx) => [];"]
import { type Env, envFor, finding, jobsOf } from './env.ts';
// self-check: node tools/harness/test-audit.ts --self-check covers this module
// mutant: ["smoke stop not enforced", "j.stopQueueOnFail !== true", "j.stopQueueOnFail === true"]
// mutant: ["rewind false needs no reason", "typeof j0.rewindReason !== 'string'", "false"]
// mutant: ["zero count passes", "if (n >= 1 && zeroCount(re))", "if (false)"]
// mutant: ["non-zero sibling ignored", "if (NONZERO.test(re)) return false;", ""]
// mutant: ["sleep 60 allowed", "[6-9]\\d|", "[7-9]\\d|"]

export const rules = [
  { id: 'rewind', n: 9, moments: 'write,start', source: 'AGENTS.md' },
  { id: 'clouded-group', n: 12, moments: 'write,start', source: 'AGENTS.md' },
  { id: 'smoke-stop', n: 13, moments: 'write,start', source: 'AGENTS.md' },
  { id: 'count-zero', n: 102, moments: 'write,start', source: 'clouding-final-1231: pagedin=[0-9]+ and a pattern ending at global= passed on zero' },
  { id: 'wait-hygiene', n: 64, moments: 'start', source: 'AGENTS.md, docs/1009' },
];
// shell waits that leak or stall (AGENTS.md "Waiting"): sleep over 60 s, a sleep loop, tail -f / -F
export const WAIT_BAD: [RegExp, string][] = [
  [/\bsleep\s+(?:[6-9]\d|\d{3,})\b/, 'sleep over 60 s'],
  [/\b(?:while|until)\b[^\n]*(?:\n[^\n]*){0,6}?\bsleep\b/, 'sleep loop'],
  [/\btail\s+-[fF]\b/, 'tail -f'],
];
export const regexCases = {
  'sleep over 60 s': { match: ['sleep 299', 'sleep 60 && x'], noMatch: ['sleep 30', 'sleep 5s'] },
  'sleep loop': { match: ['while true; do x; sleep 5; done', 'until [ -f a ]; do\n sleep 2\ndone'], noMatch: ['while read l; do echo $l; done'] },
  'smoke id': { match: ['bp-writer-memos-smoke', 'smoke-bp'], noMatch: ['sv-fold-smoke-identity', 'bp-smokey'] },
  'tail -f': { match: ['tail -f log | grep x', 'tail -F a'], noMatch: ['tail -n 5 log'] },
};
// rule 102: `name=[0-9]+` with nothing else in the key demanding a non-zero number, or a key that stops right after `name=`.
// ms, version, id, lot and sim are values, not counts. Where zero is right: "auditWaive": { "count-zero": "<reason>" }.
const NONZERO = /\[[1-9]-[1-9]\]|[=:][1-9]/;
export function zeroCount(re: string): boolean {
  if (/(?<!\b(?:ms|version|id|lot|sim))(?<=[\w-])= ?\$?$/.test(re)) return true; // stops at the number, even beside a non-zero demand
  if (NONZERO.test(re)) return false;
  return [...re.matchAll(/([\w-]+)=(?:\[0-9\]|\\d)[+*]/g)].some(m => !/^(?:ms|version|id|lot|sim)$/.test(m[1]));
}
// a measurement / gate smoke job: id ends in -smoke or starts with smoke- (sv-fold-smoke-identity is a fold check, not a gate)
export const SMOKE_ID = /(?:^smoke-|-smoke$)/i;

export function check(ctx: AuditCtx, e: Env, readScript = (p: string) => existsSync(p) ? readFileSync(p, 'utf8') : ''): Finding[] {
  const out: Finding[] = [], V = (rule: string, q: string, msg: string) => out.push(finding(rule, 'violation', q, msg, e));
  if (ctx.moment === 'register') return out; // register runs the pin rules only (docs/1011 §3.2: 3, 7, 8)
  for (const q of ctx.queues) {
    if (/\.(sh|ps1|cmd)$/i.test(q.path)) { // a chain / backlog script given at start
      const t = readScript(q.path);
      for (const [re, what] of WAIT_BAD) if (re.test(t)) V('wait-hygiene', q.name, `${what} in a chain script | fix: node tools/harness/watch.ts / waitfor.ts (one bounded wait), not a shell loop`);
      continue;
    }
    const j0 = q.json ?? {}, jobs = jobsOf(j0); // rule 1 (regexCases) stays in queue.ts parse, which this dry-run already ran
    if (Array.isArray(j0) || j0.rewind === undefined) V('rewind', q.name, 'no queue-level "rewind" | fix: "rewind": "auto", or the opt-out "rewind": "off" with "rewindReason"');
    else if (j0.rewind === false && typeof j0.rewindReason !== 'string') V('rewind', q.name, '"rewind": false without "rewindReason" | fix: "rewind": "auto", or the opt-out "rewind": "off" with "rewindReason" (queue.ts refuses false)');
    if (/clouded/i.test(q.name) && jobs.length > 1 && !j0.rewindGroupBySave && !jobs.some((j: any) => j.foldGroup))
      V('clouded-group', q.name, `clouded queue of ${jobs.length} jobs without rewindGroupBySave (one snapshot per world) | fix: node tools/harness/snapshot-worlds.ts ${q.path} --out ${q.path}`);
    for (const j of jobs) for (const [re, n] of Object.entries<number>(j.logRequire ?? {})) if (n >= 1 && zeroCount(re))
      V('count-zero', q.name, `job ${j.id}: logRequire /${re}/ also passes on a zero count | fix: require [1-9][0-9]*, or "auditWaive": { "count-zero": "<why zero is right>" }`);
    if (j0.independentJobs) for (const j of jobs) if (SMOKE_ID.test(j.id) && j.stopQueueOnFail !== true)
      V('smoke-stop', q.name, `smoke job ${j.id} in an independentJobs queue without job-level "stopQueueOnFail": true`);
  }
  return out;
}
export const audit = (ctx: AuditCtx) => check(ctx, envFor(ctx));
