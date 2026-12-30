# Handoff: lots refused while no household is active (2026-12-13)

WIP, stopped at the context limit. **Not compiled against the game, not run, gate not run.** Base 65eb2c52a. Design: `travel-dead-household-1213.md` (a037752e9).

Only homes with a household and something standing on them (native answers -7, for example a mailbox) are hit.

| State | Before the fix | Player sees |
|---|---|---|
| Edit Town, household active | loads | nothing |
| Edit Town from a save made without a household (`InWorldState` goes there, not to play flow) | every such home refused [verified in code] | empty homes |
| Edit another town | the same; the way back is held by the travel hold, which needs these lots, so it is refused too [inferred from the code path] | empty homes, cannot go back |
| Household switch (play flow) | loads | nothing |
| Play flow, then Edit Town or CAS before play flow finished its page-ins | refused [inferred] | empty homes |
| World still loading | waits, correct | nothing |
| All dead in the home town | refused until the reaper leaves, then play flow loads them | empty homes for a while |
| All dead on a trip | refused for good | trip home never starts |
| Save in these states | about 30 s of retries, then refused; the old file stays [read in code] | save refused |
| First visit without base camp (Edit Town while travelling) | `CbStep` returns early while travelling; **not fixed** | possibly empty homes [inferred] |

1212d has the same code (`CloudedBorn.cs:1270`, 1041, 1743). `release/v035` has no such check and `kCloudedBorn` is off there: not affected.

## Built
- `CbScopeHousehold` (CloudedBorn.cs): active household, on a trip `sOldActiveHousehold`, else known as soon as the world is up, nobody travels and no Sim is about to be selected (`CloudedCore.PageInScopeKnown`). Used at the three places. Gates that let a lot go are unchanged.
- `CbInUse`: without any household every Sim on the lot counts as the player's; a placeholder he uses or is on his way to is not destroyed.
- `ThHomeHold`: no household = one more round every 10 minutes (`HomeWaitMs`), one notice, one log line; ends when a household is active. Each round still logs its own hold lines, `STUCK` included.
- `NEVER_LOG`: `cloudedborn: no-household refused`, logged when the 600 uncounted tries ran out. No switch of its own: on with clouding and `kCloudedTravelHold`.

## Checked
travelhold and saveguard selftests pass, `queue.ts --self-check` ok. **householdexempt FAILS**: the new scope lines must be reviewed and listed in its `sites.json`. **cloudedcensus: no result**, cut off after 80 s (its 32-row table is new and unproven; its text checks at run.ts 268-270 may need the new lines).

## Left
1. Steam compile. 2. `sites.json`, then cloudedcensus with a longer limit. 3. Mutants of `CloudedTravelHoldCore.cs` (3 new lines) and of `PageInScopeKnown`, none run. 4. EA 1.69: no 1.69 scripts were found; `sOldActiveHousehold`, `sNextSimToSelect`, `GetInWorldSubState` unchecked there. 5. docs/51 rows for the [inferred] lines, fix ledger, PLAN, docs/index.md. 6. `selftest-all --changed`, gate-check, build registration. 7. `swap-stack-audit.ts --self-check`: not looked at. 8. The catch-up after such a load is skipped as unknown-scope (`CloudedCatchUp.cs:192`), not studied.

Needs `TS3_REF_DIR=<main checkout>/game-copy/assemblies` and an existing `build/` folder. Fix reaches: needs fold (1212e, 1212d).

## Second agent (2026-12-13): lanes joined, review done, stopped at its context limit
Branch `bugfix/no-active-household-pagein-1213` now holds lane A (d1a6329b2) too. **Not ready to fold: no game compile, no gate.** This section replaces "Checked" and "Left" above.

**Review of the fix: it holds, two things changed.**
- `CbInUse` looked only at Sims on the lot. Without a household it now asks every Sim in the world (`LotManager.Actors`), so a placeholder somebody is walking to from elsewhere is not destroyed.
- First visit without a base camp: EA opens Edit Town while `IsTravelling` is still true [read in code], so `CbStep` returned early. It now does page-ins only there; the checks of those lots run after the arrival. `CbScopeHousehold` spares the travelling household. Not seen in a game.
- The gates that let a lot go are unchanged and still refuse without an active household.

**Saving without an active household** [read in code]: nothing is carried (`CarryExempt`), so every deferred lot is paged in by the settle passes and `SgRetry`, the same path as the fix, and the write goes ahead. Offline test in `SaveGuardTest.cs` (two homes load, the save is not refused; a Sim about to be selected still waits). It uses the real rule functions on a model page-in, not `CbClearEnsure` itself.

**Selftests run:** saveguard 146/146 and 22 shapes, travelhold 17/17 and 20 shapes, cloudedcensus to its end (exit 0), householdexempt ok (87/87 of its own mutants). `sites.json`: 20 lines reviewed and listed with a reason; 8 of them came from earlier merges and fail on 1212e too. `sweep.ts` now also finds `CbScopeHousehold(`. The line endings of `CloudedCensusTest.cs` are back to those of lane A. The mutant "giving up is silent" of `CloudedTravelHold.cs` named text that was gone; corrected, not run.

**Left, in this order.**
1. Steam compile (`TS3_REF_DIR` as above), native build and selftest.
2. Mutants: `CloudedTravelHoldCore.cs`, `CloudedTravelHold.cs`, `PageInScopeKnown` in `CloudedCore.cs`, `CloudedBorn.cs` (no mutant lines yet), then `gate-check --record-mutation` (also the 11 of `clouded-offload.inl`).
3. Both queue files: the package and native pair have to be rebuilt from this branch, copied to `game-copy` (this worktree has no junction yet) and registered under the lane's own names without `--lineage`; then dry-run.
4. docs/51 rows (also I-1213-60 to 63 of dev a037752e9 and the [inferred] lines here), fix ledger, docs/index.md, PLAN.md, docs/395, docs/396, `travel-save-hold-1213.md` sections 3 and 4.
5. PLAN row: lots loaded without an active household skip their catch-up (`CloudedCatchUp.cs:192`), so plants and the like stand still for that time. Not studied.
6. `swap-stack-audit.ts --self-check`: still not looked at.
7. After the master merge: mutants of `queue.ts` with both self-checks, `selftest-all --changed` through `waitfor.ts`, gate-check without waiver, comment on PR #3. Names to check on EA 1.69: the four travel-hold names, `sOldActiveHousehold`, `TravelHousehold`, `sNextSimToSelect`, `GetInWorldSubState`.

## For the Lenovo (2026-12-13 18:25 PHT, third agent; fold, full selftest and gate go to the Lenovo)
**Done.** Steam compile ok (fixed `InteractionInstance` in `CbInUse`: `Sims3.Gameplay.Interactions.`), native build + native selftest ok, both on the merged tree. Mutants: `CloudedTravelHoldCore.cs` 9/9, `CloudedTravelHold.cs` 22/22, `CloudedCore.cs` 9/9 (3 new for `PageInScopeKnown`), `CloudedBorn.cs` 3/3 (new lines + one saveguard row), records written by `--run-mutants`; native `clouded-offload.inl` 9/11 (survivors at lines 498 and 559, not lane lines). docs/51 section 860 (851 on the lane, renumbered at the fold), fix ledger, index, PLAN rows (incl. the catch-up-skipped-without-household row, Alienware, 2026-12-15). `swap-stack-audit.ts --self-check`: fails on the lane because lane A moved `ThHooks.EditHook` to `GameStates.EditWorld`; passes on 401ae1a9d. Fixed by `--recompute --prune` in the merge commit (also adds 4 GraveLookup rows that failed on 1212e). Merged `7cc5306c7` (the 1212e tip, now on dev) into the branch: one conflict, the version line, now `0.36.356-nohh1213`.
**Left, in order.** 1. Merge dev `merge/integration-1212e` again if it moved past 7cc5306c7; redo the mutants if a blob of the four files changed (records are keyed by blob). 2. Far-sim fold (below). 3. `queue.ts` mutants with `queue.ts --self-check` and `queue-wiring-selftest.ts --self-check` (not run; the live chain takes that run, do it once before the selftest). 4. Full `selftest-all --timing`, `gate-check` without waiver, push gate notes. 5. Build and register the set `nohh1213` (asi, ini, ts3fixes, ts3agent; own names, no `--lineage` repin of the live run). 6. The two queues `travel-hold-trip-1213` and `offload-cloudwarm-sweep-1213` are pinned to an older set: repin to the new set, dry-run, do not start. 7. Comment on PR #3: sha, what is ON, files, names to check on EA 1.69 (four travel-hold names, `sOldActiveHousehold`, `TravelHousehold`, `sNextSimToSelect`, `GetInWorldSubState`).
**Known faults.** Not run in the game. First visit without a base camp: page-ins during travel, the checks only after arrival (not seen). `EtcDeleteHook` row of the swap table kept as `mod`. 8 householdexempt sites came from earlier merges and fail on 1212e too.
**Files that meet the far-Sim fold.** `CloudedBorn.cs` (CbInUse, CbScopeHousehold, CbStep), `CloudedCore.cs` (PageInScopeKnown), `CloudedTravelHold.cs`, `CloudedTravelHoldCore.cs`, `clouded-offload.inl`, `ts3native.cpp` (version line), `docs/data/swap-stack-audit.csv`, `tools/selftest/householdexempt/sites.json`, `docs/51` (section 851 may clash), PLAN.md, `tools/harness/repros.json`.
