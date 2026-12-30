// PreToolUse hook for Bash and PowerShell (2026-12-18, "fast RC gating"; Rodney: only the merger runs full selftests and mutants).
// Denied unless the call comes from the ts3-merger subagent (PreToolUse input `agent_type` = 'ts3-merger', set only for subagent calls) AND that
// worktree's branch is fold/*, merge/*, master or release/* (git -C <input.cwd>), or the hook's environment has CI set:
//   - `selftest-all ... --full`            (the full selftest)
//   - `run-mutants` / `gate-check --run-mutants` without --dry or --self-check   (mutant runs)
// Denied always: a detached launch with a visible window (Win32_Process Create without ShowWindow=0, Start-Process without -WindowStyle Hidden / -NoNewWindow);
// use `node tools/harness/detach.ts --out <file> -- <cmd>`. Also denied always: an external `timeout` / wait-process wrapper around selftest-all (it kills the child checks: fake FAILs; use --max-hours / --lock-timeout).
// The env var TS3_SELFTEST_FULL is not a gate any more (agents inherit launch env, so it guarded nothing). selftest-all and run-mutants still want
// TS3_SELFTEST_FULL=1 as a signal; the merger writes it inline (`TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`) and this hook is the only thing
// that lets that command through for anyone else. Nobody else can send it: --full and run-mutants are denied for them, inline env or not.
//   Registered in .claude/settings.json (matcher Bash|PowerShell), resolved via the git common dir like orchestrator-guard.ts.
//   node .claude/hooks/selftest-scope-guard.ts --self-check
// Fail open on a hook error (bad input).
import { strict as assert } from 'node:assert';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const DETACH = 'detach guard: a detached launch needs a hidden window (a visible console pops up and closing it kills the job). Use `node tools/harness/detach.ts --out <file> [--cwd <dir>] -- <command> [args...]`, or add ShowWindow=0 / -WindowStyle Hidden / -NoNewWindow. ';
const INCR ='Run the incremental selftest instead: `node tools/selftest-all.ts` (default scope = git diff vs the nearest base; add --failed to rerun only what failed). ';
export const FULL_BRANCH = /^((fold|merge|release)\/.+|master)$/;
export type Who = { agentType?: string; branch?: string; ci?: boolean };
// mutant: ["timeout wrapper allowed", "if (wrapped) return", "if (false) return"]
// mutant: ["full allowed for anyone", "if (full && !gate)", "if (false)"]
// mutant: ["mutants allowed for anyone", "if (mutants && !gate)", "if (false)"]
// mutant: ["any branch allowed", "FULL_BRANCH.test(who.branch ?? '')", "true"]
// mutant: ["any agent allowed", "who.agentType === 'ts3-merger'", "true"]
export function decide(tool: string | undefined, command: string | undefined, who: Who): string | null {
  if ((tool !== 'Bash' && tool !== 'PowerShell') || !command) return null;
  // launch shapes only (Invoke-CimMethod ... Win32_Process ... Create, .Create(, Start-Process); read-only Get-CimInstance and search/commit text (git/grep/rg/echo/cat/sed first) pass
  const launch = /Invoke-CimMethod\b(?=[^\n]*Win32_Process)(?=[^\n]*\bCreate\b)|Win32_Process\W{0,4}\)?\.Create\(|\b(?:Start-Process|saps)\b/i.test(command);
  if (launch && !/^\s*(?:cd\s+\S+\s*&&\s*)?(?:git|grep|rg|echo|cat|sed|printf)\b/.test(command) && !/ShowWindow\s*=\s*(?:\[\w+\])?0\b|-WindowStyle\s+Hidden|-NoNewWindow/i.test(command)) return DETACH;
  const gate = !!who.ci || (who.agentType === 'ts3-merger' && FULL_BRANCH.test(who.branch ?? ''));
  // only a real invocation counts: quoted text (commit messages, echo) is dropped, then each ;/&&/|| /| segment must START with the tool (env assignments and `node` first)
  const segs = command.replace(/"[^"]*"|'[^']*'/g, '""').split(/;|&&|\|\|?|\n/).map(x => x.trim());
  const inv = (s: string, name: string) => new RegExp(`^(?:(?:\\w+=\\S*|\\$env:\\w+\\s*=\\s*\\S+)\\s+)*(?:node(?:\\.exe)?\\s+(?:-\\S+\\s+)*)?\\S*\\b${name}(?:\\.ts)?(?:\\s|$)`).test(s);
  const st = segs.filter(s => inv(s, 'selftest-all'));
  const wrap = (s: string) => /^(?:\w+=\S*\s+)*(?:timeout|wait-process)\b/i.test(s), wrapped = segs.some(s => wrap(s) && /\bselftest-all\b/.test(s)) || (st.length > 0 && segs.some(s => /^wait-process\b/i.test(s)));
  if (wrapped) return `selftest scope guard: no external timeout around selftest-all (it kills the child checks, fake FAILs). Use --max-hours / --lock-timeout. ${INCR}`;
  const full = st.some(s => /(?:^|\s)--full(?![\w-])/.test(s));
  if (full && !gate) return `selftest scope guard: the full selftest (--full) is only for the ts3-merger agent on a fold/*, merge/*, master or release/* branch (this call: agent ${who.agentType ?? 'main/none'}, branch ${who.branch ?? '?'}). ${INCR}`;
  const mutants = segs.some(s => (inv(s, 'run-mutants') || (inv(s, 'gate-check') && /--run-mutants\b/.test(s))) && !/(?:^|\s)--(?:dry|self-check)(?![\w-])/.test(s));
  if (mutants && !gate) return `selftest scope guard: mutant runs are only for the ts3-merger agent on a fold/*, merge/*, master or release/* branch (this call: agent ${who.agentType ?? 'main/none'}, branch ${who.branch ?? '?'}); lanes run no mutants. Test only what changed.`;
  return null;
}

function selfCheck() {
  const M: Who = { agentType: 'ts3-merger', branch: 'fold/x-1218' };
  const blocked = (cmd: string, who: Who = {}, tool = 'Bash') => assert.ok(decide(tool, cmd, who), `should block: ${cmd} ${JSON.stringify(who)}`);
  const allowed = (cmd: string, who: Who = {}, tool = 'Bash') => assert.equal(decide(tool, cmd, who), null, `should allow: ${cmd} ${JSON.stringify(who)}`);
  // block: --full and mutants for everyone but the merger on fold/master/release
  blocked('node tools/selftest-all.ts --full');
  blocked('node tools/selftest-all.ts --full --timing');
  blocked('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full');            // inline env is no gate
  blocked('$env:TS3_SELFTEST_FULL=1; node tools/selftest-all.ts --full', {}, 'PowerShell');
  blocked('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', { agentType: 'ts3-lane-builder', branch: 'fold/x' });
  blocked('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', { branch: 'master' });              // main session, no agent type
  blocked('node tools/selftest-all.ts --full', { agentType: 'ts3-merger', branch: 'feature/a-1218' }); // merger on a lane branch
  blocked('node tools/selftest-all.ts --full', { agentType: 'ts3-merger', branch: 'bugfix/a' });
  blocked('node tools/selftest-all.ts --full', { agentType: 'ts3-merger' });
  blocked('node tools/harness/gate-check.ts --run-mutants tools/x.ts', { agentType: 'ts3-fail-triage', branch: 'master' });
  blocked('node tools/harness/run-mutants.ts tools/x.ts', { agentType: 'ts3-merger', branch: 'feature/x' });
  blocked('timeout 600 node tools/selftest-all.ts');
  // detached launches need a hidden window
  blocked('Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{CommandLine="bash x.sh"}', {}, 'PowerShell');
  blocked('powershell -c "Invoke-CimMethod Win32_Process Create -Arguments @{CommandLine=1}"');
  blocked(`([wmiclass]'Win32_Process').Create("x")`, {}, 'PowerShell');
  blocked('Start-Process node -ArgumentList x', {}, 'PowerShell');
  blocked('Start-Process node -WindowStyle Minimized', {}, 'PowerShell');
  allowed('$s=New-CimInstance Win32_ProcessStartup -ClientOnly -Property @{ShowWindow=[uint16]0}; Invoke-CimMethod Win32_Process Create -Arguments @{CommandLine=1}', {}, 'PowerShell');
  allowed('Start-Process node -WindowStyle Hidden', {}, 'PowerShell');
  allowed('Start-Process node -NoNewWindow', {}, 'PowerShell');
  allowed('Get-CimInstance Win32_Process | Where-Object Name -eq node', {}, 'PowerShell');
  allowed('git commit -m "block Start-Process and Win32_Process Create"');
  allowed('grep -rn "Start-Process" tools');
  allowed('node tools/harness/detach.ts --out o.txt -- node x.js');
  blocked('timeout 600 node tools/selftest-all.ts --full', { ...M, ci: true });      // the wrapper is blocked for everyone
  blocked('wait-process 123 && node tools/selftest-all.ts');
  // allow
  allowed('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full --timing', M);
  allowed('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', { agentType: 'ts3-merger', branch: 'master' });
  allowed('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', { agentType: 'ts3-merger', branch: 'merge/scope-guard-1218' });
  allowed('TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', { agentType: 'ts3-merger', branch: 'release/v0.36' });
  allowed('TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants tools/x.ts', M);
  allowed('TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts tools/x.ts', M);
  allowed('node tools/selftest-all.ts --full', { ci: true });
  allowed('node tools/selftest-all.ts --full', M, 'PowerShell');
  allowed('node tools/selftest-all.ts');
  allowed('node tools/selftest-all.ts --failed');
  allowed('node tools/selftest-all.ts --changed --base master --max-hours 1');
  allowed('node tools/selftest-all.ts --only tools/x.ts --lock-timeout 30');
  allowed('node tools/selftest-all.ts --self-check');
  allowed('node tools/selftest-all.ts --list');
  allowed('node tools/harness/run-mutants.ts tools/x.ts --dry');
  allowed('node tools/harness/run-mutants.ts --self-check');
  allowed('git log --full-history');
  allowed('git commit -m "selftest-all --full gate"');
  allowed('echo node tools/selftest-all.ts --full; node x.ts --lock-timeout 5');
  allowed('node tools/x.ts --lock-timeout 5 && node tools/selftest-all.ts');
  blocked('cd x && node tools/selftest-all.ts --full');
  blocked('git status; TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts tools/x.ts');
  allowed('node tools/selftest-all.ts --full', {}, 'Read');
  allowed(undefined as unknown as string);
  { // the hook as Claude Code runs it: only the hook's own environment (CI, or TS3_ROLE exactly 'helper') opens the gate; a command's inline env does not
    const run = (cmd: string, env: Record<string, string>) => { const { CI: _c, TS3_ROLE: _r, ...base } = process.env;
      const out = execFileSync(process.execPath, [import.meta.filename], { input: JSON.stringify({ tool_name: 'Bash', tool_input: { command: cmd }, cwd: import.meta.dirname }), env: { ...base, ...env }, encoding: 'utf8', windowsHide: true });
      return /"permissionDecision":"deny"/.test(out); };
    const full = 'TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full', mut = 'TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants-missing --branch feature/x';
    assert.ok(run(full, {}) && run(mut, {}), 'hook: no CI, no role: --full and mutants denied');
    assert.ok(!run(full, { TS3_ROLE: 'helper' }) && !run(mut, { TS3_ROLE: 'helper' }), 'hook: TS3_ROLE=helper in the hook env: allowed');
    assert.ok(!run(full, { CI: 'true' }), 'hook: CI in the hook env: allowed');
    for (const v of ['Helper', 'helper ', 'merger', '1', 'x']) assert.ok(run(full, { TS3_ROLE: v }), `hook: TS3_ROLE=${JSON.stringify(v)} is not the helper role`);
    assert.ok(run(`TS3_ROLE=helper ${full}`, {}) && run(`export TS3_ROLE=helper; ${mut}`, {}), 'hook: TS3_ROLE=helper written in the command is no gate');
    assert.ok(run('timeout 60 node tools/selftest-all.ts --full', { TS3_ROLE: 'helper' }), 'hook: the timeout wrapper stays blocked for the helper');
  }
  console.log('selftest-scope-guard self-check ok');
}

// mutant: ["any TS3_ROLE value opens the guard", "process.env.TS3_ROLE === 'helper'", "!!process.env.TS3_ROLE"]
// mutant: ["helper role for everyone", "process.env.TS3_ROLE === 'helper'", "true"]
// mutant: ["inline TS3_ROLE=helper in the command opens the guard", "process.env.TS3_ROLE === 'helper'", "/TS3_ROLE=helper/.test(cmd)"]
// mutant: ["helper role ignored", "process.env.TS3_ROLE === 'helper'", "false"]
// mutant: ["CI ignored", "ci: !!process.env.CI ||", "ci:"]
if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  try {
    const input = JSON.parse(readFileSync(0, 'utf8'));
    const cmd = input.tool_input?.command as string | undefined;
    // the branch is only looked up when a gated command shows up (a git call per Bash command would be waste)
    let branch: string | undefined;
    if (cmd && /--full|run-mutants/.test(cmd)) { try { branch = execFileSync('git', ['-C', input.cwd ?? process.cwd(), 'rev-parse', '--abbrev-ref', 'HEAD'], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch { /* unknown branch = not allowed */ } }
    const reason = decide(input.tool_name, cmd, { agentType: input.agent_type, branch, ci: !!process.env.CI || process.env.TS3_ROLE === 'helper' });   // Duet's poller launcher sets TS3_ROLE=helper (docs/1043)
    if (reason) process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: reason } }));
  } catch (e) {
    process.stderr.write(`selftest-scope-guard: hook error, allowing: ${(e as Error).message}\n`);
  }
}
