# Handoff: second fold into merge/integration-1212e (2026-12-13)

Worktree `.claude/worktrees/merge-1212e`, on top of 401ae1a9d. Not run in the game.

## In
| Branch | Commit | How |
|---|---|---|
| bugfix/held-sim-leak-sweeps-1213 | 9400a840c | merge |
| bugfix/grave-lookup-clouded-1213 | 276155aea | merge |
| bugfix/household-wish-load-1213 | 6a6f3c6f9 | merge |
| bugfix/recloud-route-refusal-1213 | ed376eda9 | merge, `kCloudedRecloudRouteCross` stays off |
| bugfix/gotoworkstale-school-1213 | 86c588d27, 462e63243 | cherry-pick: the branch stands on release/v035 and a merge would bring the release work in. Its CHANGELOG lines stay with the release |

Conflicts: rows of PLAN.md, docs/index.md, docs/51 and `queue.ts` `NEVER_LOG` kept from both sides. Ledger ids I-1213-30 to 32 of the held-Sim branch were taken by section 848, they are now I-1213-40 to 42. `CareerLogic.cs`: `GwPush` and the hook of household-wish-load, with `GwOwners(c)` as the owner answer. `tools/selftest/gotoworkstale` now reads that joined code.

## Test packages of 1212e
Variant list as in docs/handoff/integration-1212d.md ("Next, in this order"), so `kCloudedDesimTied=True` is in every variant except the standard package. Decided 2026-12-13: test packages only, the code default and the release list stay off. The rule keeps the body and the lot of an NPC that is pregnant, romantic with the household, its guest or invited, or maybe on the phone with it. It does not know fatherhood: the father of a household pregnancy can still lose his body (docs/519 section 5 links him again). Clouding numbers change with it, because more bodies and lots stay in.

## Open gaps taken over
- household-wish-load: no detection line for a lost wish or opportunity; carried lots skip the `CslStage` check.
- grave lookup, held Sims, route refusal: no game run.
- EA 1.69 compile of the fold.

## State and what is left (stopped at the context limit, 2026-12-13 15:45 PHT)
Pushed to dev as `merge/integration-1212e-fold2`. The shared branch `merge/integration-1212e` is still at the gated 401ae1a9d: move it only after the gate.

Done: merges, `deadrefs` selftest (PASS, 9 of 9 mutants), Steam compile without unresolved references, `gotoworkstale` (576 cases, 10 of 10 mutants), `rhhousehold` (39 of 39), `cloudedcensus` (a source pin followed the joined owner rule). Mutation records: CloudedRhHouseholdCore, RecloudTriggerCore, deadsim-stress, build-fixes, 0 survivors. No native file changed, so no native build or native selftest.

1. Wait for the mutant run of `tools/selftest-all.ts` and `tools/harness/queue.ts` in this worktree (it changes these two files while it runs; `git status` must be clean after it). Read both records.
2. `node tools/harness/run-mutants.ts mods/ts3fixes/src/CloudedCore.cs --check "node tools/selftest/cloudedcensus/run.ts"`: it stopped on a failing baseline before the pin was corrected.
3. Build and register the 1212e test packages under new names (standard, main and the other variants of integration-1212d.md, all but standard with `kCloudedDesimTied=True`). `builds.ts register --lineage integration` repins queues by itself: read its options first, no queue may be repinned. The gate wants a builds.json row that names `integration-1212e`.
4. Fetch dev again and fold what the Lenovo pushed. Commit everything.
5. One full `node tools/selftest-all.ts --timing` at low priority on the final tree, after the selftest lock is free (`waitfor.ts`).
6. `gate-check.ts --branch merge/integration-1212e --base 401ae1a9d --full-timing`, no waiver. Last dry run: only selftest, mutation, builds and pushed were red.
7. Push `merge/integration-1212e` and `refs/notes/gates` to dev.
8. Comment on PR #3: what was folded, the new sha, the files the far-Sim fold will meet (CareerLogic.cs, HeldRefs.cs, UnloadDesim.cs, CloudedRecloud.cs, CloudedRecloudTrigger.cs, RecloudTriggerCore.cs), the EA compile request.

## Fourth agent (2026-12-13): version line, builds, set, first queues
- Native 0.36.355-int1212e, selftest ok (commit 64b8fb854). Standard package, five variants and the agent built at 64b8fb854; `kCloudedDesimTied` and
  `kCloudedRecloudRouteCross` are True in all five variants and False in the standard package (tuning read back from builds.json).
- Registered as `integration-1212e` with --no-repin, nine rows, `builds.ts check` OK each. The queues of 1212d were not changed.
- Queues `integration-1212e-smoke`, `-sweep` (both standard package), `-recloud-auto` (-on) and `save-matrix-integration-1212e` dry-run with 0 errors. Not started.
- Still missing: the job for a day with school and work, and the ErrorTrap lines.

**Not landed (2026-12-13, stopped at the context limit).** The full selftest was red and was stopped before its end, so more failures are possible. No gate, dev `merge/integration-1212e` is still 401ae1a9d.
Red, all from the fold, none caused by load:
1. `fix-repro-check`: `householdtargets` and `cloudedrecloudroutecross` are missing from the agent's names list (mods/ts3agent, PatchHandlers.cs). This changes the agent package: build it again, replace `game-copy/ts3agent.package.integration-1212e` and the hash in its builds.json row (the set has never run).
2. `proven-fixes`: `cloudedrecloudroutecross` is neither in the set nor in its excluded block (tools/harness/sets/proven-fixes.txt).
3. `swap-stack-audit`: four new swaps of GraveLookup.cs (Urnstone.FindGhostsGrave, Urnstone.CreateGrave and the two originals): `--recompute`, then review (docs/242).
4. `householdexempt`: eight unlisted scope lines: CloudedRabbitHoleHousehold.cs 3, CloudedRecloud.cs 1, CloudedRecloudTrigger.cs 3, CloudedSaveLoad.cs 1. Reviewed entries with reasons: dev `bugfix/no-active-household-pagein-1213` f07d66f32, tools/selftest/householdexempt/sites.json. Take only those whose line exists here, after an own look at each.

Then, in this order:
- Run the four checks alone, then `node probe-out/i1212e/gen-day.mjs . --write` (repro `clouded-workday-sv`, queue `integration-1212e-workday` with the ErrorTrap lines: two school and work days, the game sends the Sims itself). Tried without `--write` only: dry-run and review it. Commit everything.
- `selftest-all.ts --timing` (BelowNormal priority), gate with `--full-timing`. The earlier gate run was red only on selftest, pushed and the save matrix; the queue `save-matrix-integration-1212e` was added for the last one, the gate was not repeated.
- Fast-forward, notes, then the comment on PR #3: draft in probe-out/i1212e/pr3-comment.md (fill in SHA_FULL and SELFTEST). The Lenovo folds `merge/cand-1212e-ea-1213` after this lands.
- If mods/ts3fixes/src changes, build the six packages again (`probe-out/i1212e/pkgs.sh`; the standard package by hand).

## Third agent (2026-12-13, stopped at the context limit): not landed
State: dev `merge/integration-1212e` is still 401ae1a9d, the Lenovo has not pushed to it. Nothing built, no full selftest, no gate.

- Mutants: `tools/selftest-all.ts` 14 killed, 0 survived. `CloudedCore.cs` 6 killed, 0 survived. `tools/harness/queue.ts` 31 killed, 0 survived with both self-checks (`probe-out/i1212e/mutrun.ts`, 7 min, ended 16:26 PHT); the file is restored. `node probe-out/i1212e/mut.cjs | cut -c1-400` prints every record of the fold.
- The native code is not that of 1212d: 5391f90a6 (native half of the twin slot fix) came in with the first fold, the ini changed too. `TS3NATIVE_VERSION` still says `0.36.354-int1212d`, as in the 1212d asi with another hash. So set `0.36.355-int1212e` (native/ts3native/ts3native.cpp line 21, old line kept as a `was` comment, version line in docs/registry.md), then build native with its selftest. The native selftest of errortrap-slot-1213 had a timing assert under load and was never rerun.
- Packages: commands and variant table in docs/handoff/integration-1212d.md ("Next, in this order", step 1), tag `integration-1212e`. The list B gets `kCloudedRecloudRouteCross=True` as well (`kCloudedDesimTied=True` is already in it). Decided 2026-12-13: clouding features are on in the test packages. The standard package and the code defaults are unchanged (`tools/selftest/unloaddesim` pins the `kCloudedDesimTied` default).
- Register with `node tools/builds.ts register integration-1212e --lineage integration --no-repin`. Without `--no-repin` it rewrites the queues of the live run.
- Queues: `node probe-out/i1212e/gen-1212e.mjs <worktree> tools/harness/queues` writes, from the 1212d queues, `integration-1212e-smoke` (sv-core-saveload, limit 75 min), `-sweep` (Sunset Valley, limit 90 min) and `-recloud-auto` (sv-rcauto-visits, limit 75 min). Not dry-run, because the set does not exist. `recloud-auto-visits-sv` has the steps save_game and load_save. The generator tools/harness/gen/recloud-auto-visits-1212.mjs also writes the 1212d queue, so its self-check must still pass.
- Missing: the job for a normal day with school and work. `clouded-rhskip-sv` sends a household Sim to work or school while the lot is out and is the nearest repro. `household-miss` is in NEVER_LOG, so every job checks it. The ErrorTrap lines (`kCloudedErrorTrap`) need NRaas ErrorTrap in the job; no 1212e queue asks for them yet.
- Order: version line, builds, builds.json, queues and dry-runs, one commit and push, then `selftest-all.ts --timing` (wait for the lock with `waitfor.ts`), gate, fast-forward, notes, comment on PR #3.

## Fifth agent (2026-12-13, stopped at the context limit): not landed
Newest section: read only this one. Done, pushed as `merge/integration-1212e-fold2` (ce6be834d plus this file); dev `merge/integration-1212e` is still 401ae1a9d.
- The four red checks pass alone: fix-repro-check, proven-fixes, swap-stack-audit, householdexempt. The four GraveLookup swaps were compared with the game's and NRaas' code and are right (docs/data/swap-stack-audit.csv).
- `swap-stack-audit.ts --recompute` also turns the row `EtcDeleteHook.ProcessHook` (ErrorTrapCloud.cs) from `mod` to `?`; that change was put back by hand. After another recompute put it back again.
- Agent package built at 98e6cf75d, sha256 0bd3cf25af88, row in builds.json changed; nine `builds.ts check` OK.
- Repro `clouded-workday-sv` and queue `integration-1212e-workday` are in. All five 1212e queues dry-run with 0 errors and the new agent hash. Not run in the game.

Left, in this order:
1. The 60 checks the aborted selftest had not reached: `probe-out/i1212e/st-left.log` (started 17:00 PHT, ends with its `self-checks:` line), then `probe-out/i1212e/st-queue.log` (`queue.ts --self-check`). 42 PASS, 0 FAIL when this was written. Wait for both to end, repair what is red.
2. Only after that, because it changes the file while it runs: `node tools/harness/run-mutants.ts tools/harness/fix-repro-check.ts`. The gate asks for this record. `git status` must be clean after it.
3. In this worktree `git switch merge/integration-1212e-fold2` (first `git branch -f merge/integration-1212e-fold2 merge/integration-1212e`). Gate that name: the row `pushed` compares with the dev branch of the same name, and `merge/integration-1212e` moves only after the gate. With the name not checked out, the rows build+queues and test-audit fail ("no worktree has ... checked out"); that was their only reason on ce6be834d.
4. Fetch dev, then the full `node tools/selftest-all.ts --timing` at BelowNormal (`nice -n 10`), no `timeout` around it, no commits. The lock file still named the dead pid 31764 at 17:00; the tool must take it over itself, which was not seen yet.
5. `gate-check.ts --branch merge/integration-1212e-fold2 --base 401ae1a9d --full-timing` in the background (over 2 minutes). On ce6be834d red: selftest (no stamp), mutation (step 2), the two rows of step 3.
6. Push `refs/notes/gates`, fast-forward dev `merge/integration-1212e`, comment on PR #3 (probe-out/i1212e/pr3-comment.md: fill SHA_FULL and SELFTEST; its last paragraph must say that the workday queue is in the branch; add that `merge/cand-1212e-ea-1213` can fold now, that our next fold is `bugfix/no-active-household-pagein-1213`, and ask the Lenovo to say when it starts).

First 1212e run, proposed order (lengths are the jobs' own estimates, not measured): smoke 20 min, save matrix 40, workday 40, recloud-auto 45, sweep (no estimate, limit 90). About 2 h 25 min plus the sweep, at most 6 h 20 min by the time limits.

## Sixth agent (2026-12-13): last steps
- Step 1 done: `st-left.log` 58 PASS, 0 FAIL; `queue.ts --self-check` ok.
- Step 2 done: mutants of `fix-repro-check.ts` 6 killed, 0 survived; record written.
- Left: full `selftest-all.ts --timing`, gate on `merge/integration-1212e-fold2`, fast-forward dev `merge/integration-1212e`, PR #3 comment. Nothing else goes in.
