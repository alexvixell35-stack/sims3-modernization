# 1006 Process leaks in test tooling (2026-12-12, branch bugfix/process-leaks-1212)

Harness-only. Nothing here changes the game or a shipped switch.

## What was found [verified unless marked]
1. `gate-check.ts` dry-run workers were stopped with `p.kill()`; no exit or signal handler.
2. `selftest-all.ts` exit/signal handlers released locks but did not kill the RUNNING check pids.
3. The selftest-all self-check started child runs untracked; a failing `ok()` exits and left them.
4. Nothing capped gate-check workers machine-wide (`jobs` workers per gate-check, several gate-checks).
5. `rewind-smoke.ts --self-check`: `execFileSync(tExe,..., {timeout})` kills only the selftest exe, its toys stay.
6. A `job-running` marker with a dead pid made `track.ts status` print `job: <id> pid N DEAD (stale marker)`; the backlog scripts' busy test (`job:` line other than `-`) waited forever (`25-desimsave-baseline.sh`, marker `modguard-g-ops` pid 36908).

**Platform fact (measured here, Node 24, Windows 11):** libuv puts every non-detached child in a kill-on-close job object of its parent node process. Killing a node process in any way (also `taskkill /F`, no handler) therefore takes all its descendants (node or native, job membership is inherited). So a hard kill of a node parent does not leak by itself; leaks come from parents that stay alive, from children started outside node (bash pipelines, `detached`), and from anything that escapes the job. Item 6 of the brief (own Job Object) is therefore already provided by Node; no native module needed. The reaper covers what escapes.

## What changed
- `tools/proctree.ts` (new): `killTree` (taskkill /T /F, sync), `track` + `guardExit` (kill every tracked tree on exit and on SIGINT/SIGTERM/SIGHUP/SIGBREAK, release locks), `killUnder(dir)` (processes whose exe/cmdline is under a temp build folder, path-scoped so other agents' processes are never touched).
- `gate-check.ts`: dry-run workers tracked, killed by tree on timeout, exit and signals; each worker holds a machine-wide heavy slot.
- `selftest-lock.ts`: `acquireHeavy` = counting semaphore `<main>/probe-out/selftest/heavy/slot-N`, `TS3_HEAVY_SLOTS` (default 4), dead-pid slots reclaimed, waiting costs one sleeping process polling once a second (notice every 5 min).
- `selftest-all.ts`: exit and signal handlers kill RUNNING trees; the self-check's child runs are tracked (killed on a failing `ok()`); the timeout kill uses the shared `killTree`.
- `rewind-smoke.ts`: `killUnder(tmp)` after a failed/timed-out toy selftest and in the final cleanup.
- `reap-watchers.ts`: `leakedTools` (roots whose parent is gone for > 2 min: node on `tools/**/*.ts ... --dry-run|--self-check`, `rewind-spike/rewind-toy`) killed by tree in `reap()`; `reap()` also removes a dead-pid `job-running` marker with a log line (`hold.ts dropStaleJob`, also used by `wait-job-end`).
- `track.ts status`: `job:` is `-` unless the marker's pid is alive; a dead marker prints on its own line `stale job:   <id> pid N DEAD ...`. A busy check that tests `job:` != `-` now agrees with `hold.ts runningJob`. The backlog script itself lives outside the repo: its busy loop must read that line (or call `hold.ts wait-job-end`).

Not changed, checked: other `.kill()` sites are leaf processes (profilers, toys, pin helpers); `apex-run.ts` already tree-kills; `queue.ts` dry-run spawns not found leaking; native build scripts (`build.cmd`) run under execFileSync timeouts: a node parent kill takes them (job). Open: builds are not counted in the heavy slots; selftest-all SLOW checks use their own slots.

## Tests and mutants
`proctree.ts --self-check` (child plus grandchild, timeout / exit / signal / hard kill + reaper fallback), `gate-check.ts --self-check` (cap n=2 peak, dead slot reclaimed, slots released, timed-out dry-run takes its grandchild), `reap-watchers.ts --self-check`, `hold.ts`, `track.ts`. Mutants run by hand (each self-check fails): slot removed, job marker logic inverted, track `job:` line, reaper parent test, reaper kill, reaper marker drop, proctree `tree`. Equivalent on Windows (libuv job): `p.kill()` instead of killTree, proctree exit/signal handler removed, `guardExit(releaseAll)` removed (dead-pid slots are reclaimed anyway).

## Static review
`killUnder` matches on path prefix of a mkdtemp folder only. `leakedTools` never matches chain.ts, queue.ts without `--dry-run`, game, or our own ancestors, and spares fresh orphans for 2 min. Slots: same stale/maxAge logic as the selftest lock (2 h). No household/Sim code touched.

## Pre-mortem
- A legitimate detached `queue.ts x --dry-run` whose shell exited: killed after 2 min; harmless (dry-run).
- Slot never freed by a hung but live holder: `maxAgeMs` 2 h reclaims; DRY_TIMEOUT 600 s bounds a worker.
- `TS3_HEAVY_SLOTS=1` + nested acquisition by one process deadlocks: workers acquire one slot each, not nested.
- `taskkill` missing (non-Windows): POSIX path uses SIGKILL of the pid only (no tree); the self-check's POSIX branch is untested here.
- `track.ts status` consumers that parsed `DEAD`: only its own self-check (updated).

## Follow-up 12-12 (backlog busy loops, lock priority)
- No generator in the repo writes the backlog `busy()` awk loops (hand/agent-written, outside the repo). They test `track.ts status` `job:` != `-`: with this branch's track.ts a dead marker prints `job: -` (+ `stale job:` line), so those loops already agree once this branch is merged (they run the main checkout's track.ts). `night-plan.ts` chains already use `hold.ts wait-job-end`. Armed scripts untouched.
- `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts`: per-check lock tickets sort ahead of normal ones (selftest-lock.ts `priority`, logged `PRIORITY ticket`), never preempt the holder. Self-check covers it.
- chain.ts lint FAIL fixed: gate-check.ts selftest fixture spawn lacked windowsHide.

## TIMING reclass + lane deferral (2026-12-12, branch bugfix/selftest-timing-reclass-1212)
Goal (Rodney): the exclusive lock covers only real timing checks, and real timing checks wait for the measurement step instead of blocking lane gates.
- Evidence [verified, measured]: each of the 141 TIMING checks ran once under the clock trap (NODE_OPTIONS, node children trapped too); per check the
  static scan (`pureViolations` / `slowViolations`) was read. Result: 66 PURE (trap clean, static clean), 34 PURE-TRAP (trap clean; static hits only in
  code the self-check path never runs), 2 SLOW-TRAP (trap clean, TIMEOUT_S heavy), 39 stay TIMING (trap hit on a clock read that the timeout-only rule
  cannot clear, C# sources with Stopwatch/sleep the trap cannot see, or the check did not run cleanly here: night-run, machine-load, rewind-smoke, reftable).
  Not converted with fake clocks in this lane (left TIMING): orchestrator-guard, apex-run, cleanup, fixes-require, game-alive, gate-check, idle-watchdog,
  queue-rewind, queue, quit-cycle, reap-watchers, repro-gif, rewind-census, status, story-fuzzer, track, p5-lock-model, mts-helper, proctree,
  publish-public, registry, selftest-all, selftest-lock. Machine-state readers without timing: none needed a class of their own (SLOW is the lock-free one).
- Lock code: `<path> PURE-TRAP|SLOW-TRAP` in tools/selftest-pure.txt (`loadTrapOnly`): the runtime trap is the proof, the static scan only covers .cs
  (`trapOnlyViolations`), SLOW-TRAP checks run under the trap too. The trap now goes through NODE_OPTIONS and a per-run file (`SELFTEST_CLOCK_FILE`), so a
  node child's hit counts even when its parent test swallows stderr; it also traps `Atomics.wait`. The plain PURE static scan names only .cs (node code is trapped).
- Lane deferral: `selftest-all` skips TIMING checks on a lane branch (`deferTiming`; `--timing` runs them, `--defer-timing` forces the skip); the stamp gets
  `timing: 'deferred'` + `deferred` list. gate-check accepts it for a lane and FAILs it with `--full-timing` or on master/main/release/fold/merge branches
  (`needsFullTiming`). queue.ts preflight refuses a queue with timing jobs (`isTimingJob`: profile / ABBA / hitch arms) on a tree whose stamp deferred TIMING
  (`timingStampProblem`; a dry-run only logs it, so lane gate dry-runs stay green). One command for the full set: `node tools/selftest-all.ts --timing`.
- Tests and mutants: selftest-lock (branch rule, flags, deferred message, -TRAP loading, .cs-only scan, PURE sources), gate-check (lane accepts, fold refuses,
  full passes), queue.ts (timing queue refuses deferred; full / old / no stamp and non-timing queues pass), selftest-all (trap reaches a child, no false hit,
  deferred run end to end). 13 mutants, 13 killed.
- Static review: diff read against this section; `stamp.timing` changed from a count to 'run'/'deferred' (count moved to `timingN`; no reader of the old
  field); queue.ts preflight reads the stamp of the working-copy tree, the same key selftest-all writes (`workTree`, shared).
- Pre-mortem: (1) a PURE-TRAP check spawns a node child with a fresh env (no NODE_OPTIONS): its clock use is unseen; the static .cs scan does not cover it.
  (2) a timing queue on a tree with no stamp at all is not refused (only a deferred stamp is). (3) merging with bugfix/selftest-scope-1212: both edit
  checkSelftest and selftest-all's stamp; its `want` count must exclude the deferred checks or every lane stamp FAILs "stamp misses checks".
  (4) a lane whose changed checks are all TIMING gets a green gate without running them; the fold's full run is the backstop.
- After run (full, `--timing`): 318 PURE / 168 SLOW / 39 TIMING, 519 PASS 0 FAIL, 0 SELFTEST-CLOCK hits (so no demotion), 569 s total (includes waiting for another run's lock; before: 389.9 s with 141 TIMING and no waiting). [verified]
- Risk closed: the trap now also patches child_process (spawn, spawnSync, exec*, fork) to re-add `--import=<trap>` and `SELFTEST_CLOCK_FILE` to any explicit `env`, so a node child built with a fresh env is trapped (self-check: spawnSync, execFileSync, spawn; mutant: patch removed, self-check fails).
- Risk closed: queue.ts preflight refuses a timing queue on a tree with no selftest stamp at all (`no selftest stamp for this tree: run node tools/selftest-all.ts --timing`); queues without timing jobs still pass (mutant: old behaviour, self-check fails).

## Mutation records re-run on the merged files (2026-12-12, branch bugfix/mutation-records-1212)
The merge of the fold-tests and TIMING-reclass branches had recorded the mutation records for `tools/harness/queue.ts` and `tools/selftest-all.ts` as sums of each side's earlier runs. They are replaced by one run of the same mutants on the merged contents (one edit, self-check, restore) [verified].
- `queue.ts` (self-check + `queue-wiring-selftest.ts`): 13 mutants. Killed 12: solo-retry guards (no soloRepro, passed row, once-only, prefixFail/Final condition), `soloJob` keeping `rewindAt`, solo id, reload guard without delete, reload guard cut 0, lone-member drop removed, no-stamp not refused, `retryWhy` ignored, JOB_KEYS without foldGroup/soloRepro. Equivalent 1 (`final-exempt`): dropping the `rewindAt !== 'Final'` exemption changes nothing for any repro in repros.json (the Final marker sits on the reloading step; the wiring selftest asserts that invariant).
- Real survivors found and closed with checks: solo retry once-only (the old assert used a job with no soloRepro), lone group member dropped (new `lone.json` dry run in the wiring selftest: "0 groups"), `retryWhy` text (assert in the self-check).
- `selftest-all.ts` (`--self-check`): 8 mutants, 8 killed (priority off / inverted, trap env without NODE_OPTIONS, clock file not read, deferral off, nested `--timing` dropped, lock timeout unit, `-TRAP` SLOW not trapped). The last survived: `trapped` is now `isTrapped()` with its own assert.
- `queue-wiring-selftest.ts`: 4 killed (reload guard delete, guard cut 0, lone-member drop, JOB_KEYS).

## Partial stamps (2026-12-12, bugfix/gate-changed-partial-1212)
`--changed` was not counted partial, so a few-check run passed the gate [verified: master merge on a 62 PASS / 24 deferred stamp]. `isPartial` (selftest-lock.ts) marks `--only`, `--changed`, `--ci` and any run selecting fewer scripts than exist; gate-check refuses partial stamps and (fullTiming branches) deferred TIMING. Static review: no behaviour switch, tooling only. Pre-mortem: a lane branch named outside needsFullTiming still accepts deferred TIMING by design; a merge gate must run with --full-timing or a master/fold/merge branch name.

## Runner audit 2026-12-17 (branch `bugfix/runners-proctree-1217`)
- `proctree.killTree` now returns true when the tree ended; new `spawnSyncTree(cmd, args, {timeout, verbatim, ...})`: sync run whose timeout kills the whole tree (watchdog node process, request in env `PROCTREE_RUN`; exit 124 on timeout). `spawnSync`'s own timeout ends only the child (cmd.exe -> java survived) [verified, self-check case].
- Converted: `chain.ts` (killPid, queue child tracked, `guardExit()` in `run`), `queue.ts` (own taskkill helper -> proctree, job-command / probe / smoke-queue children tracked, `guardExit()`), `apex-run.ts` (own killTree -> proctree, runner child tracked, `killTracked()` on exit; no `guardExit()` because its SIGINT handler gives the runner 90 s to restore Bin), `tools/ci/rea-runner.ts` (headless .bat via `spawnSyncTree`, 15 min).
- Left on purpose: taskkill by image name (`/IM`: night-run close step, queue/apex game and Spotify kills, mod-poller sandbox stop; proctree kills by pid); detached launches that must outlive us (chain `launch`, Steam start, Sandbox start); `night-run.ts` queue `spawnSync` (sync `runList`, console Ctrl-C reaches the child); `sandbox-run.ts` (runs inside the Sandbox, one staged file, the VM is shut down after); short `execFileSync` git/gh/tasklist/powershell calls with timeouts (`ci-common`, `preflight`, `native-result`, `mod-poller.runReal`).
- Redeploy `C:\ts3ci\home`: `tools/proctree.ts` + `tools/ci/rea-runner.ts` (rea-runner imports `../proctree.ts`).
- Guard: `orchestrator-guard.ts` takes `--self-check` only; any other flag (e.g. `--selftest`) now exits 2 with a message (it used to print "hook error, allowing"). New rule `sleep-cmd` (hygiene 64): `waitfor /t N`, `timeout /t N` over 60 s or -1 refused; `tools/harness/waitfor.ts` unaffected.
- `sleep 59` orphans: no file in agents/skills/hooks/tools/.claude holds it [verified grep]; 59 is a model-written one-off pause just under the 60 s limit; `reap-watchers.ts` already reaps orphan `sleep`. Not fixed in code.
