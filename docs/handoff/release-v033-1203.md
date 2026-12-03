# Handoff: stable v0.3.3 release (2026-12-03)

Rodney chose: stable v0.3.3 after the gates (option 2). #724 closed (superseded by v0.3.2). Experimental v0.3.3-exp.20261203 is already out.

## State (12:25 PHT)
- Set **m1203**: asi 0.36.309-m1203 (7c55d66e5563), ini d905e47f58a2 (= m1201, repo default, stable), ts3fixes 12fd00ced1da, agent 22696c34c103. Registered in docs/data/builds.json. Master b6427faa2, pushed to dev. `release-defaults-check` vs v0.3.2 passes.
- Flaky selftest fix `bugfix/flaky-tests-1203` (b1527775e, 899afbd28) was NOT on master when the set was built. If it lands before the tag, the tag build includes it (CI builds from source); the asi sha then differs from the tested one only if native code changed (check `git diff b6427faa2 master -- native`); rebuild + rerun smoke if so.
- Gate queue `tools/harness/queues/release-verify-v033-m1203.json` (13 jobs, Steam only: 12 rc1119 jobs + `bp-bar-service-m1203`). Job notes sum to 331 min (timeouts 467 min); real pace is usually lower. Chain **v033-gate-1203** (pid 34688) started 12:21 PHT, first job `bp-s3ss-release-travel-rc1119` confirmed running. ETA ~17:00-18:00 PHT.
- Not in the queue: `bp-jit1129c-smoke` (the bar-service job reads back all 8 MonoJit switches; the old smoke forbids RunBehavior yieldrefuse lines, which the m1201 revert produces by design).

## Remaining
1. `node tools/harness/chain.ts status v033-gate-1203`, then `verdict.ts` per queue; FAIL/HOLLOW goes to ts3-fail-triage (max 2 fix rounds; flaky = fix cause). Bar service pass = served counters 3600-3605 > 0.
2. **EA verify (Lenovo, EA 1.69.47):** build the EA asi for the same source (ts3native 0.36.309-eam1203), run the EA release verify (as v0.3.2: release-verify-rc1119-m1124b-ea.json style, repinned), Buy-mode delete, hookflat. Needs the Lenovo machine; EA zip `ts3native-ea169-v0.3.3.zip` is added to the release by hand afterwards.
3. Numbers: `node tools/harness/release-numbers.ts ...` baseline vs latest only, from existing results (no new timing run); write CHANGELOG `## v0.3.3` (player words), README table, docs/release-notes/v0.3.3.md + v0.3.3-dev.md (setting names, switches ON since v0.3.2: the 8 MonoJit, Dalexlol imports). Check `docs/PLAYERS.md` names every shipped switch.
4. `node tools/builds.ts check build/ts3fixes.package --expect ts3fixes.package.m1203`.
5. Atlas scrub: `node tools/publish-public.ts release v0.3.3 --native-version 0.36.309 --message-file <msg> --ini game-copy/ts3native.ini.m1203 --package game-copy/ts3fixes.package.m1203` dry run; stop on any Atlas doc, result or queue in the file list.
6. Same with `--yes` (GH_TOKEN="$PERSONAL_GITHUB_TOKEN"). Then: public CI on the sync and the tag build including the `release` job all green (non-`-exp.` tag); record run ids. Zero failures; no contributor PR merges.
7. Close-out: release URL + assets, PLAN.md entry, re-enable the "TS3 Experimental Release" task if still disabled, remove worktrees (junction link only).
