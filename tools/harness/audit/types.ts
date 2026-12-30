// Plugin contract of tools/harness/test-audit.ts (docs/1011 §3.1): every tools/harness/audit/*.ts module except this one exports
//   export function audit(ctx: AuditCtx): Finding[]
// test-audit.ts loads them all, calls each once per moment and prints the findings (violation = exit 2 at write / start).
// A module prints nothing itself and never changes a queue: proposals carry the command in msg ("| do: <command>").
export type Moment = 'write' | 'start' | 'register' | 'gate';
export type AuditQueue = { name: string; path: string; json: any; skip?: string[]; repo?: string }; // skip: job ids the spec's --only / --from leaves out
export type AuditCtx = {
  moment: Moment;
  queues: AuditQueue[];   // write: the queue files given; start: the chain's queues in order; register: not-started queues pinning the set
  repo: string;           // repo root the queues are read from (absolute)
  base: string;           // base ref (default master) whose docs/data/builds.json a chain runs from
  started?: (name: string) => boolean; // the queue has a run log or results (repin.ts started()); test-audit.ts run() fills it
};
export type Finding = { rule: string; kind: 'violation' | 'proposal' | 'judge'; queue?: string; msg: string };
