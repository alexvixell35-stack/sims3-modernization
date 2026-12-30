# Handoff: merge/retired-module-cleanup-1217 (stopped at the context cap)

Worktree `.claude/worktrees/merge-retired-module-cleanup-1217`, branch `merge/retired-module-cleanup-1217` (pushed to dev), merge commit dfdb513417 on master 2785b9179e.

## Done
- Lane gate PASS (all rows; mutant-left cleared): `tools/gen-retired-modules.ts` 8 mutants killed, fix-ledger row, lane head 4e8e6843d4 pushed. Lane selftest 497 PASS (--carry).
- 3-way merge: conflicts in ts3native.cpp (version now `0.36.351-rmc1217`), docs/index.md, docs/51 ledger (kept both, §853 kept). docs/1017 clashed with master's docs/1017-save-removal-test.md: ours is now `docs/1025-retired-module-cleanup.md` (reserved doc-1025; old reservation doc-1017 belongs to retired-module-cleanup-1217, release it with `registry.ts release doc-1017 --by retired-module-cleanup-1217`). Refs fixed (code, ini, RELEASE, FAQ, PLAN, ledger, index).
- Native built from the merge: `native/ts3native/out-rmc1217` (selftest ok). Not yet staged/registered.

## To do
1. Build set `rmc1217` (suffix .rmc1217): asi (copy out-rmc1217 to game-copy/ts3native.asi.rmc1217; EA/retail variants only if the last set had them), ini, ts3fixes (`node tools/setup/build-fixes.ts`), ts3agent (`node tools/harness/build-agent.ts`); `builds.ts add` each, `builds.ts check`, then `builds.ts register rmc1217 --lineage integration` (check the lane's own builds.json row names 0.36.339-rmc1217: superseded by this set).
2. `node tools/selftest-all.ts --timing` on the merge worktree (full stamp), then `gate-check.ts --branch merge/retired-module-cleanup-1217 --base master --full-timing`, read every row.
3. `git status` clean, `track.ts status` no job/chain, then in main checkout `git merge --ff-only merge/retired-module-cleanup-1217` (4 dirty docs there are not ours; the ff does not touch them), push dev master, push `refs/notes/gates`.
4. `node tools/agent-merge.cjs finish feature/retired-module-cleanup-1217`, then remove this merge worktree.
5. Optional queue: smoke for log regex `^cleanup: RetiredModules v1 on listed=\d+ scanned=\d+ moved=\d+` with regexCases. No game runs asked.

## Running processes
None.

## Update (second session, 12-17 ~17:30 PHT)
Done: build set rmc1217 (game-copy/*.rmc1217: asi, -retail167, -ea169 [built by hand with /DTS3A_TABLE], ini, ts3fixes-steam167, ts3agent-steam167; ini and agent rows added to builds.json by script, builds.ts add refuses files for those kinds), builds.ts check OK, register rmc1217 --lineage integration (no queue repinned: all skipped), commit 7b7ad9c76e pushed to dev (token helper needed). selftest-all --timing: 590 PASS 0 FAIL. gate-check --full-timing: all rows PASS (mutants re-run for gen-retired-modules.ts, 8 killed) except mutant-left: open journal probe-out/mutation/inflight/5bd12086f0a1d45849013e4925cc54e9f285ecc9.json from the rc1219-saves worktree (CloudedCore.cs, another agent, file still changing at 17:30; not ours, untouched).
Left: when that journal is gone (their --run-mutants run finished or repaired), rerun gate-check --branch merge/retired-module-cleanup-1217 --base master --full-timing (needs this commit pushed), then steps 3-4 of To do, and registry release doc-1017.
