# 1026 Subagent background shells: recorded, cleaned up at stop (2026-12-17, branch feature/subagent-proc-cleanup-1217)

Tooling only. No game run, no shipped switch. Status: built and self-checked; **not live until the branch is merged** (the hook is registered in `.claude/settings.json`).

## Problem
A subagent starts a background shell (`run_in_background`), reports, and the shell keeps running: a hung `.mutcheck.cmd` ran 3 h 43 min after its agent moved on. The rule in AGENTS.md ("stop your own background shells") was text only.

## Hook facts (Claude Code docs `hooks.md` read 2026-12-17, and one live probe)
| Fact | Source |
|---|---|
| A subagent's `PreToolUse` input carries `agent_id` and `agent_type`; a main-session call has neither | [verified] docs + capture 2026-12-10 (orchestrator-guard.ts) |
| `PreToolUse` can replace the tool input: `hookSpecificOutput.updatedInput` (whole object). Permission rules are then checked against the new input; with no `permissionDecision` auto mode can deny the changed call | [verified] docs; in use since 12-13 in log-read-guard.ts |
| `SubagentStop` input: `agent_id`, `agent_type`, `agent_transcript_path`, `stop_hook_active`, `last_assistant_message`, `background_tasks` (parent-session scope: id, type, status, command, no pid, no owner) | [verified] docs |
| `SubagentStop` can keep the agent running: `{"decision":"block","reason":...}`; 8 blocks in a row at most | [verified] docs |
| A subagent that stops with a live background shell is not finished for Claude Code: the parent gets "is waiting on its own background work", the agent is woken when the shell ends and stops again | [verified] probe 2026-12-17 (75 s shell: interim notice at 5 s, woken and final at 80 s) |
| `SubagentStop` runs at each of those stops | [inferred] the docs say "when a subagent finishes" and give `background_tasks` to tell "done" from "paused"; not captured live (needs the hook registered). Entry in docs/51 not added: the design does not depend on it |
| No field says "final stop" | [verified] docs. A hung shell looks exactly like awaited work |
| The background Bash tool result carries no documented pid | [verified] docs |

So the hook cannot see which stop is final. It asks the agent once, in code, and kills on the answer.

## Design (`.claude/hooks/agent-procs.ts`, one file: hook, CLI, self-check)
1. **Record.** `PreToolUse` on `Bash|PowerShell`, only for a subagent call with `run_in_background: true`: the command gets a one-line prefix. The shell appends `{id, pid, at}` to `probe-out/agent-pids/<agent_id>.jsonl` in the main checkout (Git Bash: `/proc/$$/winpid`, PowerShell: `$PID`, both builtins, no extra process). The hook wrote `{id, agent, t, cmd, keep}` before. Main-session calls and foreground calls are not touched.
2. **Stop.** `SubagentStop`: the agent's live, not kept shells.
   - none: the stop goes through (this is every final stop of a tidy agent).
   - some, first time: the stop is blocked with the list (pid, age, command) and three choices.
   - the agent runs `agent-procs.ts wait <agent>` and stops: **interim stop, nothing is killed**.
   - the agent stops again without `wait`: **final stop, each tree is killed** with `killTree` (tools/proctree.ts).
   - a kill needs both `stop_hook_active` and the "told" mark of this hook, so another hook's block never causes one.
3. **Backstop.** Every stop of any agent also sweeps all ledgers: a not kept tree older than 3 h (`MAX_H`, the `--max-hours` default) is killed, awaited or not; a ledger with nothing live and no launch in 10 min is deleted. `agent-procs.ts sweep` does the same by hand.
4. **Keep.** `# keep` anywhere in the command, or by script basename anywhere in the command (`cd tools/harness && node chain.ts`, `node tools/selftest-all.ts` match): chain, chain-resume, queue, night-run, apex-run, gate-check, turbo-compat, selftest-all, selftest-lock, publish-public, run-mutants, fold-queue, apply-queue, night-plan, cleanup, backup-docs, send-to-lenovo. A wrapper `.sh` that arms a chain hides the name from the match: it needs `# keep`. By name because a tree kill of those hurts more than the agent: a game run restores Bin itself at its end, gate-check holds the per-branch claim other agents wait on. `waitfor.ts` is not kept by name: a subagent's waitfor is its own wait, and a leaked one is exactly the leak class (use `# keep` when it runs for the orchestrator). After the fact: `agent-procs.ts keep <agent> <pid>`.
5. **Ledger for the orchestrator.** `node .claude/hooks/agent-procs.ts list [--json]`: every live recorded shell with state `keep`, `wait` or `open`, agent id, pid, age, command.
6. **Pid reuse.** A recorded shell that ended frees its pid. A row counts as live only when the process with that pid started before the shell wrote `at` (start times from `listProcs`, reap-watchers.ts, read only when a recorded pid is alive).
7. Fails open: any error lets the call or the stop through.

## One place for tree kills
| Site | Now |
|---|---|
| `agent-procs.ts` | `killTree`, `alive` from proctree.ts; process list from reap-watchers.ts `listProcs` |
| `reap-watchers.ts killTree(pid, ps)` (own taskkill + own POSIX walk) | folded: calls proctree `killTree`; `pidAlive` is proctree `alive` |
| chain.ts, queue.ts, apex-run.ts, gate-check.ts, selftest-all.ts, rea-runner.ts | already proctree (12-12, 12-17) |

Left as is, with reason:
- `deadsim-stress.ts` raw `taskkill /T /F` of its drip process: the file has no mutants, so any edit fails the gate's mutation row until a game-only tool gets some; eight unmerged branches also change it.
- `reap-watchers.ts killPid` (one pid, no tree, on purpose: an orphan watcher has no children worth a tree kill).
- `taskkill /IM TS3W.exe` and other by-image kills (queue.ts, cycle.ts, game-exe.ts, night-plan.ts, night-run.ts, mod-poller.ts): a kill by image name, not a tree kill by pid.
- `idle-watchdog.ts` self-check `taskkill /T /F`: the test simulates Task Scheduler's own kill.
- The eight local `alive`/`pidAlive` one-liners (chain.ts, hold.ts, propagate.ts, repin.ts, night-plan.ts, chain-resume.ts, mod-poller.ts, rea-runner.ts) and `selftest-lock.ts pidAlive`: each edit forces that file's mutant run again for one line; selftest-lock.ts and gate-check.ts are in another branch's hands (bugfix/scoped-timing-1217).
- `orchestrator-guard.ts`, `auto-handoff.ts`: no process handling in them.

## Static review (diff against this design)
- Record only when `agent_id` is a plain id, tool is Bash or PowerShell, `run_in_background === true`: read in `wrap`, self-check rows "main session / foreground / other tool / odd agent id: not touched".
- The original command text is the unchanged tail of the new command; other input fields are copied.
- No kill outside `killTree`; kill sites: `stop` (told + `stop_hook_active`), `sweep` (age), `killAgent` (CLI). All three skip `keep` rows. Automatic kills (`stop`, `sweep`) fail closed: a row without start time `at`, a failed or empty process lister, or no lister row for the pid means not ours, nothing is killed (the explicit `kill <agent>` CLI still acts on such rows). No kill of a tree that contains `TS3W.exe` (all three sites): skipped, one line on stderr.
- No Sim, save, switch or shipped file is touched; household rule not applicable.
- settings.json: one new `PreToolUse` entry (`Bash|PowerShell`), one `SubagentStop` entry, same command form as the other project hooks.

## Pre-mortem
1. **An agent that waits ignores the text and stops again: its work is killed.** It was told in the block reason one turn earlier; the kill ends in a task notice the agent sees. Cost: one rerun.
2. **Permission prompt on the prefix** in a session that is not in bypass mode: the prefix writes with `>>` and reads `/proc`. Agents here run in bypass mode. If a prompt shows up, drop the `PreToolUse` entry (cleanup then finds nothing and does nothing).
3. **Two hooks return `updatedInput` for one call** (log-read-guard.ts rewrites `log-request.ts ask`): that call is not a background call in practice; if it were, one rewrite wins and the shell may be unrecorded (a leak, not a wrong kill).
4. **`SubagentStop` does not run at interim stops** (the [inferred] row): then the block is only ever seen at the final stop, where "stop again" kills. Still correct.
5. **A shell that detaches children and exits** (`cmd &` in a foreground call, `start /b`, `nohup`): not recorded or root pid dead, tree not found. Stays a leak; the reaper (`reap-watchers.ts leakedTools`) covers our own tool scripts only.
6. **A foreground call that Claude Code moves to the background on its timeout** is not recorded.
7. **Nested subagents** are recorded and asked like any other; nothing special.
8. **3 h backstop kills a long awaited job.** Use `# keep` for anything meant to run longer.
9. **macOS `/bin/bash` 3.2** has no `printf '%(%s)T'`: `at` is 0, the pid-reuse check is skipped (marked `shortcut:` in code).

## Tests
`node .claude/hooks/agent-procs.ts --self-check` (class TIMING in `tools/selftest-pure.txt`), real process trees (child + grandchild):
record then final stop kills the tree; first stop kills nothing; `wait` then stop kills nothing; `# keep` and the named runners survive stop, sweep and `kill`; dead pid is a no-op; reused pid is not ours; fail closed (no `at`, empty lister) kills nothing; a tree with `TS3W.exe` is not killed; runners matched by basename; the Bash and PowerShell prefixes run in a real Git Bash / pwsh and the recorded tree dies with the command; sweep age limit and ledger removal. 20 inline mutants (`run-mutants.ts`).
