// docs/1011 rules 69 and 73, moment start (a chain is about to run): 69 no build-heavy work (compilers, selftest or gate runs) while
// a queue with timing jobs starts (memory no-agents-during-timing: our own agents faked a -21% on 2026-10-27), 73 no launcher whose
// command line names a chain script (track.ts CHAIN would count it as a running chain and deadlock idle(), 2026-11-18).
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { runsScript } from '../proc-role.ts';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","if (process.env.TS3_AUDIT_PROCS) return check(ctx.queues, JSON.parse(process.env.TS3_AUDIT_PROCS));","if (process.env.TS3_AUDIT_PROCS) return [];"]
import { isTiming, jobsOf } from './lint-util.ts';

export const rules = [
  { id: 'heavy-during-timing', n: 69, moments: 'start', source: 'memory no-agents-during-timing' },
  { id: 'launcher-cmdline', n: 73, moments: 'start', source: 'memory launcher-cmdline-no-chain-name' },
];
// mutant: ["correctness queue counts","if (timing.length && heavy.length)","if (heavy.length)"]
// mutant: ["dotnet any command","/\\s(build|msbuild|publish)\\b/i.test(p.cmd)","true"]
// mutant: ["ancestors kept","ps = withoutAncestors(ps0, self);","ps = ps0;"]
// mutant: ["chain itself a launcher","/\\s-c\\s/.test(p.cmd) && ",""]
// mutant: ["gate-check not heavy","runsScript(p.cmd, 'selftest-all', 'gate-check')","runsScript(p.cmd, 'selftest-all')"]
export type Proc = { pid: number; name: string; cmd: string; ppid?: number };
// copy of track.ts CHAIN (selftest compares the source)
export const CHAIN = /([\w.-]*(?:chain-[\w.-]*|mono-loop[\w.-]*|probe-out[\\/]queue[\\/](?:backlog[\\/](?:started[\\/])?)?[\w.-]+)\.sh)(?![\w.-])/;
export const buildHeavy = (ps: Proc[]): Proc[] => ps.filter(p => /^(cl|link|csc|msbuild)\.exe$/i.test(p.name) || (/^dotnet(\.exe)?$/i.test(p.name) && /\s(build|msbuild|publish)\b/i.test(p.cmd))
  || (/^node(\.exe)?$/i.test(p.name) && runsScript(p.cmd, 'selftest-all', 'gate-check')));
// a real chain runs `bash <script>.sh`; a launcher that names the script inside `-c "<text>"` is the trap
export const chainLikeLaunchers = (ps: Proc[]): Proc[] => ps.filter(p => /^(bash|sh)(\.exe)?$/i.test(p.name) && /\s-c\s/.test(p.cmd) && CHAIN.test(p.cmd));

// our own ancestors (the calling agent's shell may mention a chain script) are never launchers, as in track.ts classify
export const withoutAncestors = (ps: Proc[], self = process.pid): Proc[] => {
  const by = new Map(ps.map(p => [p.pid, p])), mine = new Set<number>();
  for (let p = self; p && !mine.has(p); p = by.get(p)?.ppid ?? 0) mine.add(p);
  return ps.filter(p => !mine.has(p.pid));
};
export function check(queues: { name: string; json: any }[], ps0: Proc[], self = process.pid): Finding[] {
  const out: Finding[] = [], ps = withoutAncestors(ps0, self);
  const timing = queues.filter(q => jobsOf(q.json).some(isTiming));
  const heavy = buildHeavy(ps);
  if (timing.length && heavy.length) out.push({ rule: 'heavy-during-timing', kind: 'violation', queue: timing[0].name, msg: `timing job(s) start while build-heavy work runs (${[...new Set(heavy.map(p => p.name))].slice(0, 4).join(', ')}, pid ${heavy.slice(0, 3).map(p => p.pid).join('/')}); wait for it to end (other load must stay under 10% of the game CPUs)` });
  for (const p of chainLikeLaunchers(ps)) out.push({ rule: 'launcher-cmdline', kind: 'violation', msg: `pid ${p.pid}: launcher command line names a chain script (bash -c ...); track.ts counts it as a running chain. Start it as 'nohup bash probe-out/wait-X.sh' from its own Bash call` });
  return out;
}
// audit() is synchronous: the process list comes from a sync child running track.ts realProcs
export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'start') return [];
  let ps: Proc[];
  if (process.env.TS3_AUDIT_PROCS) return check(ctx.queues, JSON.parse(process.env.TS3_AUDIT_PROCS)); // test-only input (test-audit.ts wiring self-check). shortcut: the live realProcs() path has no fake, so the audit() dead marker covers this branch only; upgrade if realProcs gains an injectable source
  try {
    const out = execFileSync(process.execPath, ['--input-type=module', '-e', `import {realProcs} from ${JSON.stringify(new URL('../track.ts', import.meta.url).href)}; console.log(JSON.stringify(realProcs().map(p=>({pid:p.pid,ppid:p.ppid,name:p.name,cmd:p.cmd}))))`], { encoding: 'utf8', windowsHide: true, timeout: 60000, maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] });
    ps = JSON.parse(out.trim().split('\n').pop()!);
  } catch { return []; } // no process list: never a finding
  return check(ctx.queues, ps);
}

if (process.argv.includes('--self-check') && /lint-machine\.ts$/.test(process.argv[1] ?? '')) {
  const { readFileSync } = await import('node:fs');
  const src = readFileSync(new URL('../track.ts', import.meta.url), 'utf8');
  assert.ok(src.includes(String(CHAIN).slice(1, -1)), 'CHAIN is the same regex as track.ts');
  const P = (name: string, cmd: string, pid = 1): Proc => ({ pid, name, cmd });
  const tq = { name: 't', json: [{ id: 'a', run: { profile: { minutes: 10 } } }] }, cq = { name: 'c', json: [{ id: 'a', run: { repro: 'r' } }] };
  assert.equal(check([tq], [P('cl.exe', 'cl.exe /c x.cpp')]).filter(f => f.rule === 'heavy-during-timing').length, 1);
  assert.equal(check([tq], [P('dotnet.exe', 'dotnet build x')]).length, 1);
  assert.equal(check([tq], [P('node.exe', 'node tools/selftest-all.ts --only x')]).length, 1);
  assert.equal(check([tq], [P('dotnet.exe', 'dotnet --version')]).length, 0, 'not a build');
  assert.equal(check([tq], [P('node.exe', 'node tools/harness/gate-check.ts --branch x')]).length, 1);
  assert.equal(check([tq], [P('node.exe', 'node tools/harness/waitfor.ts no-proc selftest-all.ts')]).length, 0, 'names it only');
  assert.equal(check([cq], [P('cl.exe', 'cl.exe')]).length, 0, 'correctness queue may overlap builds');
  assert.equal(check([tq], []).length, 0);
  assert.equal(chainLikeLaunchers([P('bash.exe', 'bash -c "until x; do :; done; bash probe-out/queue/chain-foo.sh"')]).length, 1);
  assert.equal(chainLikeLaunchers([P('bash.exe', 'bash probe-out/queue/chain-foo.sh')]).length, 0, 'the chain itself is not a launcher');
  assert.equal(chainLikeLaunchers([P('bash.exe', 'bash -c "echo hi"')]).length, 0);
  const L = { ...P('bash.exe', 'bash -c "bash chain-x.sh"', 7), ppid: 3 }, me = { ...P('node.exe', 'node a', 9), ppid: 7 };
  assert.equal(check([], [L, me], 100).filter(f => f.rule === 'launcher-cmdline').length, 1, 'launcher of someone else');
  assert.equal(check([], [L, me], 9).length, 0, 'our own ancestor is skipped');
  assert.equal(chainLikeLaunchers([P('node.exe', 'node x -c chain-a.sh')]).length, 0, 'bash only');
  assert.equal(audit({ moment: 'write', repo: '.', base: 'master', queues: [] }).length, 0, 'start only');
  console.log('lint-machine self-check ok');
}
