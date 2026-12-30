# Handoff: Duet far-Sim liveness stack (merge/farsim-live-duet-1223, 2026-12-23)

Base: merge/third-fold-1223 `361fce8da4`. Merge commit `81d70227ea`. Not gated, no TIMING run, nothing run in game.

## Why it was missing
Forgotten. Rodney 12-21 asked for a second fold of the six `duet/farsim-live-*` branches (also `clouding-fold-1221.md`, "Next"). The second fold took other Duet lanes and no record rejects these.

## In
`duet/farsim-scntake-fix-1222` @23f479a4c, a linear stack: view-scene, walk-cars, lease-group, act-packs, yard, schoolbus, ScnTake fix (review PASS, PR #3 7951505967).

## Resolutions
- FarChildBeeper counters moved 9831-9832 to 9588-9589 (farview holds 9831-9837). `registry-reservations.json` and `docs/registry.md` updated; 9998+ free.
- Fixes.cs merged with LF on all three sides. repros.json merged row-wise (ours + 10 rows, no row changed or lost).
- PatchHandlers switch list, FarSimShadow frame call, Instantiator tunables, proven-fixes, PLAN.md: both sides.
- Two `probe-out/mutation` records dropped; placeholder user paths in three queues changed (pre-commit).

## Switches (all default OFF, none game-tested)
farview, farscene, farwalk, farviewcars, farscenelease, farscenegroup, farsceneact, farscenepacks, farsceneyard, farschoolbus.
Evidence: self-tests and a compile/CI pass on the Lenovo host only (PR #3 7839674778, 7907045037: no game run).

## Build and tests
ts3fixes compiles against EA 1.69 assemblies; native `build.cmd` and its selftest ok (farview's native query was marked "[not compiled]" upstream). ts3agent not built (only change: switch names). No set registered, no queues repinned.

## For a rule review (not done)
- Save data: `FarScene.cs` `ScnTake` destroys a Sim and writes a far record; `ScnSaveFlush` runs from `FpSaveFlush` before EA writes. Known follow-up at `FarScene.cs:334`: two throws inside the save flush can leave a description with no Sim in that save.
- Save flush also removes our school bus and cars (`FarSchoolBus.cs`, `FarWalk.cs`).
- Household: `FarSceneCore.Hold`/`HoldNear` (80 m), spot 3 m from household Sims, scope checks in the take; new go-live rule 2 reason `scene` (in view at opacity 0).
- The take predates the third fold's take rules (odd-role and child checks); compare them.

## Selftest
`selftest-all.ts --base 361fce8da4 --defer-timing`: 118 PASS, 1 FAIL (`interaction-sweep-report --self-check`: repros.json rows after the `sweep-*` block). Rows moved; that check run alone passes. The whole set was not rerun after. TIMING deferred. No background run left alive.

## Rule-review fixes (2026-12-23): analysed, NOT applied
Head at analysis: `cd7496c020`. The agent hit its context limit before editing; no code or test changed, nothing compiled or run. Paths in `mods/ts3fixes/src`. All switches stay OFF; add or remove no household check (now decided case by case).

1. Confirmed. `FslTravel` (`FarSimLive.cs:101-108`) only calls `FpUnparkAll(true)`. Add `ScnSaveFlush()` and `FsbSaveFlush()`, each in its own try, BEFORE the `Fp.Count == 0` early return. Both are no-ops with the switches off (empty lists, `sFsbRun` null).
2. Confirmed. `ScnTake` (`FarScene.cs:310`): after `if (sFt4.Has(id)) return false;` add `if (!Ft4On() || !ScnMayTake(s, d) || !FbpCareerOk(d, true)) return false;`, with `ScnMayTake` = `!UhTaken(s)` && no `sUdWalks` entry with `w.S == s` && `LgTakeExcl(s, d) == FM.XNone` && `!DhKeeps(s)`. `FsgTakeAway` (`FarGroup.cs:202`) uses `ScnMayTake` too. In the `give` delegate, after `UdKeepState(s);`: park drop as `FarTake.cs:187`, then `FchAtTake(d); FbpAtTake(d);`. `FchAtTake` is child-only, so a no-op there. `ScnUndo` should also `sFchTaken.Remove(id); sFbpTaken.Remove(id);` (the closed beeper page is not given back). The `give` regex in `tools/selftest/farview/run.ts` ends on `UdKeepState(s); \},` and needs updating.
3. Confirmed (`ScnTry`, `FsgOne`, yard cast). From `SetOpacity(0,0)` to `sScnL.Add`: `bool kept = false; try { ...; kept = true; } finally { if (!kept) ScnShow(s); }`. `finally` avoids the old-Mono catch/rethrow problem. `ScnShow` = never throws, skips a destroyed Sim, `SetOpacity(1f, 0f)`. The NoPlace returns set `kept = true` after `ScnGiveUp`.
4. Confirmed. Fix in `ScnGiveUp` itself (same `finally` + `ScnShow`, covers all callers) and call `ScnShow(r.S)` in the `ScnSaveFlush` per-record catch. `FsgTakeAway`: a throw after `UdKeepState` strands items; reuse `UdUndo(s, why)` (`UnloadDesim.cs:217`: fade alarm, opacity, items, car, `DsNote` claim), as `UdFade`'s catch does.
5. Confirmed. `FpSaveFlush` (`FarSimPark.cs:355`) and `DisposeSaveHook` both swallow, so rethrowing there does not help. In `ScnSaveFlush`, remember the `ResetException`, finish the other records and `Clear`, then throw it after the loop (no try inside a catch).
6. Confirmed. `ScnPick` (`FarScene.cs`) checks only `AssignedRole`, `CreatedByService`. Share `FsgMay`'s two expressions (`odd`; role incl. `HasActiveRole`) as helpers. Update the pick pin in `run.ts`. `YrdResident` (`FarSceneYard.cs:242`) has the same gap (not in the finding).
7. Real. `FsFrame` with `FsOn()` false calls `FsReset` and ends the task; `FsReset` (`FarSimShadow.cs:172`) never flushes scene Sims, so they stay hidden. Call `ScnSaveFlush()` in `FsReset` while `sFs` is still set, skipped when `GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown` (as `Ft4Flush`). Other switch paths already flush through `ScnFrame`.
8. Open. `DsClaim` puts the Sim in `sDs`, which `DsBeforeSave` rebuilds (`UD.SaveMake` over `sDs.Keys`, `DsDecide`). Its only caller is `CloudedSaveBarrier.cs:269`: still to check that this hook is installed when the clouding switches are off. If not, a two-throw Sim is not rebuilt.

Also to do: offline test rows with `// mutant:` markers (one per guard in 2, throw paths in 3 and 4), compile ts3fixes and ts3agent, targeted selftests (farview, farlease, farsceneyard, farschoolbus, farsimlive), check-log-paths.

## Rule-review fixes: applied (2026-12-23)
Findings 1-7 applied (commits after `68364d8928`), with text pins in `tools/selftest/farview/run.ts` and `// mutant:` markers. The text above ("analysed, NOT applied") is the plan they followed.
- Extra to the plan: `FsgTakeAway` rethrows `ResetException` and calls `UdUndo` on any other throw.
- Checks: ts3fixes package and ts3agent compile against the main checkout's `game-copy/assemblies` (refs-resolve-check skipped); every `tools/selftest/far*/run.ts` passed (farsceneyard after its pick pin update); `check-log-paths` ok. No full selftest-all, no mutant run, no game run, no build registered.
- 8 still open. Lead: `DsBeforeSave` runs in `SbRunOnce` (`CloudedSaveBarrier.cs`), reached through `SbRun`, called at `CloudedBorn.cs:1925` and `:1964`. Check whether the hook holding those calls is installed with every clouding switch off; if not, a two-throw Sim claimed by `DsClaim` is not rebuilt at save.
- Not covered: `FlsBack` (leased Sim coming back) returns from `ScnPick` before the odd-role checks; a `ResetException` from `YrdFlushHanded` still skips the scene records.

## Leftovers (2026-12-23, after 27e30a16cb)
- Finding 8 fixed. The save hook (`CbSaveHook`, `CloudedBorn.cs:410`) is installed with every clouding switch off (`ApplyCloudedBorn` has no switch gate), so `DsBeforeSave` runs after the scene flush. It never refuses a claim with no home: `DsDecide` calls it odd and writes the description with no Sim. `ScnClaim` now marks the claim `Lost` with the build spot, so the save rebuilds it there.
- A reset from `YrdFlushHanded` no longer skips the other yard or scene records; rethrown last.
- `FlsBack`: no code change. `EcMay` already refuses every `FsgOdd` / `FsgRole` state (the line above saying it skips them was wrong). A refused Sim is not picked as a scene cast and stays a far record, which FS-16 or the save rebuilds; nothing is left hidden. Pinned in `farview/run.ts`.
- Checks: 34 `tools/selftest/far*/run.ts` pass, check-log-paths ok, ts3fixes and ts3agent compile (refs-resolve-check skipped), every marker's `from` text is in its file.
- NOT done: mutant run. `.claude/hooks/selftest-scope-guard.ts` denies it to the lane-builder agent. Merger: `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/<f>.cs` for FarScene, FarGroup, FarSceneYard, FarSimLive, FarSimShadow.
- pr-preflight: the hook gives it 20 s (`tools/githooks/hook.ts:125`). Run by itself with the hook flags (`--no-prs --no-checks`, base origin/main) it ends in 16 s with `spawnSync git ENOBUFS` (`pr-preflight.ts:166`: the `git diff -U0` output is over the buffer). So on this branch it never gives a result: close to the time limit, else crash. Not fixed; no preflight findings exist for this branch.
- Unproven: nothing run in game. If the `SaveGame` patch itself failed (`sCbSaveHooked` false, not checked by the scene take) no claim is rebuilt. A save calling `LoadSaveManager.SaveGame` directly (not through `OptionsModel.SaveGame`) skips the scene flush (read from the code, not tested).

## Save hook guard and direct saves (2026-12-23, after 8fc660b489)
- `ScnTake` (group take away too) refuses when `sCbSaveHooked` is false; the callers show the Sim and it stays live. `UhGate` has input 13 "save hook": closes unload takes and load holds.
- `SbRunOnce` calls `ScnSaveFlush` and `FsbSaveFlush` before `DsBeforeSave` (every save path; empty lists do nothing).
- Group counters 9900+ are mirrored only while `FsgOn()`.
- Open: with the far gate closed the clouding stub (`UdFade`, `UnloadDesim.cs`) still removes NPCs, and it needs the same save hook. Not changed.
- Open: whether any Sim can board our school bus (`FsbDropObjects` destroys the car with no passenger check), and whether EA or a mod calls `LoadSaveManager.SaveGame` directly. Neither was read in the script DLLs.
- Busker: `FsaMatch` side reads `IsPlayerSim(performer)` after the cast only (`FarSceneAct.cs:279`); the pick of the performer was not traced.
- Not done: mutant run, selftest-all, game run.

## No body removal without the save hook (2026-12-23, second commit)
- Verified in code: the stub (`UdHandOff` to `UdStart` to `UdFade`) ran with `UhGate` 13. Now `UdNoReturn` is true for every Sim while `sCbSaveHooked` is false (covers `ClearArea`, walk end, route fade, object-user fade, NPC cars); `UdStart`, `UdFade`, the urn ghost step and the T4 demote (`Ft4Facts` On) refuse too. The flag is set in `Fixes.Apply`, before any world; it is asked live, no refusal is for good.
- NOT COMPILED: log-guard refused the ts3fixes build command twice (`TS3_REF_DIR=<main>/game-copy/assemblies TS3_BUILD_DIR=<dir> node tools/setup/build-fixes.ts`; this worktree has no game-copy). Build before merging.
- Selftests: unloaddesim, cloudedidentity, cloudinggates pass. desimrefs fails on "the T4 demote scrubs before its destroy": its pin wants `Destroy` right after `UdKeepState`, but the `FchAtTake` line stands between. Neither file changed there today; fix the pin. The other far, save and recloud tests were not run after this change.
- OPEN, bus (`FsbDropObjects`): not changed. EA pushes `GetInCarPassenger` only at a car its own caller holds (carpool, situations, police), so no EA path to our bus was found in the callers read; not ruled out (mods, unread callers). Plan: before the driver goes, `car.GetOut(car.Passengers, true)` (EA's own exit, places the Sim), then return without destroying anything while a passenger is left, and keep the record so the next tick tries again. A household Sim as driver counts as a passenger. `GetOut` may release the car itself, so check `HasBeenDestroyed` after it.
- Busker: no performer is picked by us. The row's target is a Sim (`FarSceneActCore.cs` `st-busker`, `TSim`), `FsaObjOn` skips Sims and `FsaMayPush` needs `TObject`, so nothing is pushed. EA's autonomy may choose a household performer; then `FsaFadeOk` keeps our watcher hidden, but the watch itself is not stopped.

## Compiled, and riders leave our bus (2026-12-23, after 71301c3568)
- Compile: `TS3_REF_DIR=<main>/game-copy/assemblies node tools/setup/build-fixes.ts` (output in the worktree's `build/`) builds; `71301c3568` compiled without a change. log-guard refuses the command when `TS3_BUILD_DIR` points into `probe-out/` (a guarded log folder): leave the variable unset. refs-resolve-check is skipped without a local game-copy.
- Bus: `FsbDrop` lets every rider out first with EA's `Car.GetOut(sim, true)` (all Sims, household too, also a foreign or household-scope driver). While one is left aboard, or it cannot be read, nothing is destroyed and the record stays; the next tend, switch-off frame (once a second) or save flush tries again. EA's exit takes a Sim off the passenger list even when it did not get it out, so the record remembers riders and checks parent and posture. EA's exit destroys a Sim of its driver pool, so a household-scope pool driver is not asked; the bus stays. `DriveOffscreenAndRelease` runs only on an empty bus. Pins and seven `// mutant:` markers (no mutant run).
- Bus, left: a bus whose rider cannot be let out goes into the save with the rider; what EA does with it on load was not read.
- desimrefs pin: failed since `f2dd0af3ed` (added the `FchAtTake` line), also at `361fce8da4`, `7896465757`, `4354871f70` and `8fc660b489` (pin evaluated on those sources). The order holds: `DhScrub`, `UdKeepState`, `FchAtTake`/`FbpAtTake`, `Destroy`. The pin now allows exactly that line and wants one `Destroy` in the file. The third fold needs the same pin change.
- `RouteFixes.cs:602` (stuck watchdog, not changed): fades the body of an unseen non-household Sim with no `LotHome`, as EA's `GoToVirtualHome` does, and asks neither `sCbSaveHooked` nor `UdNoReturn`. The code does not touch the description or its household. Without the save hook nothing of ours makes the body again at save, so the save can hold the Sim without a body. It also takes role Sims and genies (`UdNoReturn` keeps those elsewhere) and does not require a `VirtualLotHome`. Whether EA makes the body again after a load was not checked.
- Not done: mutant run, selftest-all, gate, game run, ts3agent build.
- Tests on `cd15aa9ac0`: recloud pass (302 checks; it runs its own mutations by default, 205 of 205 caught), cloudinggates (176 of 176 core, 26 of 26 shape), farschoolbus, desimrefs, farview pass. farlease, farsurface, farsimlive, savebarrier, saveaudit, unloaddesim, directsave, faron pass on `71301c3568`, not rerun after the bus fix; frozenpageout and cloudedidentity passed while it was being edited.
