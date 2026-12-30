# quit-sim-reset-1228: skip the Sim placement search while the world is discarded

Branch `bugfix/quit-sim-reset-1228`, worktree `quit-sim-reset-1228` (has a `game-copy` junction: remove only with `cleanup.ts worktrees`). No push, merge or game run.

## Done (2026-12-28)
Passport save gaps closed (no skip with a pending one-shot task or `Passport.mUploadSim` set, docs/12389); `why=` in the log line when `skipped=0`. `CheckLiveMap.cs` entry for `quitsimreset` comes from `tools/static/check-live-map.ts` (switch literal now in `HrResetHook`). Build `ts3fixes.package.quit-sim-reset-1228c-steam167` (sha in builds.json), queue repinned, lineage `ts3fixes-quit-sim-reset`.

## Left
1. Mutants: the 10 `// mutant:` lines in `tools/selftest/hhaudit/run.ts` all killed (2026-12-28, run by hand on a scratch copy, no gate record; the fold records them).
2. `node tools/selftest-all.ts`, then `node <main checkout>/tools/harness/gate-check.ts --branch bugfix/quit-sim-reset-1228`.
3. Game proof (queue `quit-sim-reset-1228`); check `skipped=` > 0, since the task-count check may keep EA's reset. Default ON only after it.

No background runs of mine are alive.

## Merger pass (2026-12-28, stopped at the context limit)
Pushed to dev. B1-B3 sent to the main session. ts3-rule-reviewer: PASS (one docs/index build name, fixed). Queue dry run: 12 jobs, 0 fail (6 "not checkable" WARNs on runtime-joined log lines; regexCases cover them).
Left: selftest-all on this head (log `C:/ts3wt/qsr-st.log`, started detached), then `node <main checkout>/tools/harness/gate-check.ts --branch bugfix/quit-sim-reset-1228`, push branch and `refs/notes/gates`, then check that the gate stamp covers the queue's pins (`queueGate` in `tools/harness/gate-stamp.ts`; asi, ini and agent pins come from `fvcroad-stall-1228b`, so their build commits must be in this head).

## EA 1.69 (branch bugfix/quit-sim-reset-ea-1228, 2026-12-28)
Head used: 783ef6ade6 (5bffd0042a..783ef6ade6 changes docs and repros.json order only). Checked in IL, il-steam167 against il-ea169: `Sim.AttemptToPutInSafeLocation`/`AttemptToFindSafeLocation`, `GameStates` ctor, state ids 5/6/7, `Passport.Notify` and the reflected fields are the same [verified]. Build `ts3fixes.package.quit-sim-reset-1228c-ea169` (refs-resolve-check vs assemblies-ea169: 0 unresolved). Queue `quit-sim-reset-ea-1228` (off, on), dry run ok, NOT RUN. asi/ini/agent: released v0.3.7 set v037-ea-smoke-1228-ea169 (rows copied into builds.json from bugfix/dryrun-memo-sig-1228; the merger will see the same rows twice).
No game proof. Gate not run. No background runs of this lane are alive.

## EA 1.69 rebuild from the final head (2026-12-28)
Merged 2f4ea7d70 (merge bbfa06b10; only `HarnessHandlers.cs` differs in mods). Builds `ts3fixes.package.quit-sim-reset-1228d-ea169` (dc1b86778191) and `ts3agent.package.quit-sim-reset-1228d-ea169` (1bf8f398f409); asi and ini stay the v0.3.7 EA set. refs-resolve-check vs assemblies-ea169: 0 unresolved; one by-name miss (`ForceWitchWandsHandlers.cs:151`, `Singleton`) comes with v0.3.7 code. Queue `quit-sim-reset-ea-1228` repinned, dry run 0 fail (1 WARN on a runtime-joined log line), NOT RUN. No selftest-all, gate or push. No background runs alive.
