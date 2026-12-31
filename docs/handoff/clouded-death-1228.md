# Clouded lots, package P1: a death with the reaper

Branch `feature/clouded-death-1228`, base 9f2184928. Design: `docs/handoff/clouded-events-design-1228.md` section 1
(branch of that name). Not run in the game, not compiled into the mod yet, nothing calls it. Step 3 below is newer than the parts above it.
S = `Sims3GameplaySystems.il`, EA 1.69. [verified] = read in the IL, [inferred] = not read.

## The five gates (design 1.6)

1. **Same in 1.67.** [verified] `ReapSoul.Cleanup` and `ReapSoul.Run` are equal line by line (1.67 S:666753, S:666954).
   So are all other methods of `ReapSoul`, `ReapPetSoul`, `GrimReaperSituation`, `KillSim` and `Urnstone`; the only
   differences found are the file order of classes that share a name.
2. **C is safe only with EA's own preparation; a bare `CreateInstance` + `Cleanup` is not.** [verified]
   - `mSMCDeath` is set by `Run` alone, from `GrimReaperSituation.SMCDeath` (S:1764962). `Cleanup` calls `EnterState` on it
     without a null test (S:1764929), before `SocialInteraction.Cleanup`. C sets it from the situation; the situation has it
     from the reaper's appearance on (S:1764144). Null there: D.
   - `Run` starts with `CreateGraveStone()` (S:1766105): `KillSim.CancelDeath = false`, `mWasMemberOfActiveHousehold`,
     `mDeadSimsHousehold`, `mSituation`, `LastGraveCreated`, the grave, progress 1. C calls that method instead of setting
     the fields. It returns false without a grave: hold.
   - `CreateGraveStone` writes `CancelDeath` only when `KillSim` is the Sim's current interaction, so C writes it itself too.
   - The state machine belongs to the situation. While the reaper is in a scene with another Sim, C would pull him out of
     it: C waits for the next pass.
   - `InteractionInstance.Cleanup` and `SocialInteraction.Cleanup` test their fields for null (S:55847, S:331669).
     That they are harmless for an instance that was never queued is [inferred]: game proof.
3. **`HasSavedFromDeath` is set in `PostPetSave.Init` only** (S:1763532), on the relationship of the pet and the saved Sim.
   [verified] It also shows a notice, starts a social between the two and sends an event. `CheckAndSetPetSavior` itself
   sets only `PetSavior` on the situation, and reads the Sim's household without a null test. "Live" by a pet sets the flag
   and leaves out notice, social and event: the lot is unseen. `PetSavior` must be set back to null after it, or
   `FinalizeDeath` of the next Sim counts as saved by a pet (S:1767007 reads it).
4. **`EndService()` accepts the state after a reset.** [verified] It tests only that the child state is not `Leave`
   (S:1770255). `Situation.OnReset` is empty (S:383963) and `GrimReaperSituation` has no override. `Leave.Init` needs
   `Worker`, so the reaper body must exist.
   **But** the reset can leave the child state at `Reaping`, and the idle reaper rule of package C lets only `Socializing` and
   `UseVendingMachine` go. So this package ends the service itself: `OsDeathCore.ReaperMayLeave`.
5. **Yes.** [verified] `ReapPetSoul` extends `ReapSoul` and has no `Cleanup` of its own (S:1767575-1767976). Pets join R and
   C; C makes the instance from `ReapPetSoul.PetSingleton`. D stays closed for pets. `ReapSoulDiving` has its own `Cleanup`
   (S:1768750) and holds.

## Differences from the design

- **`ReapSoul.Cleanup` has only the Unlucky and the flower rule.** Design rule 2 (death style 19 without the trait) is in `Run` only.
  C asks it first and takes "live". R does not ask it: a Sim of that kind whose scene is cut dies, which is what
  EA's own interrupted scene does.
- R writes `CancelDeath = false` before the reset: with it still true, the destroy of the body would run `KillSim.Cleanup` and undo
  the death. EA writes it at the start of the scene, so this only repeats EA's value.
- A death style of old age does not block the flower (S:1764848), only the Unlucky rule.

## Step 2: the pure core

`mods/ts3fixes/src/CloudedOtherSimsDeathCore.cs` (`OsDeathCore.Plan`, `AskPet`, `ReaperMayLeave`, `LotHolds`), test
`tools/selftest/othersimsdeath/`. `Plan` returns the act, the reason and the steps in order; the game side only runs the steps, so the
order and the `CancelDeath` and progress-8 writes are under test.

## Step 3: the game side, written, partly tested

`mods/ts3fixes/src/CloudedOtherSimsDeath.cs`, switch `kCloudedOtherSimsDeath` (`cloudedosdeath`), off, needs `kCloudedOtherSims`.

- A household, selected or unknown-scope Sim on the lot: the pass does nothing. The dying Sim is asked again right before the first step.
- Style 19 without the trait in case R: [verified] EA's `Run` sets progress 5 and resurrects, `Cleanup` resurrects at progress 5.
  So R makes the ghost setup (progress 2 or lower), sets 5, then resets the reaper. No grave yet: hold. This replaces
  "R does not ask it" above.
- "Live" writes `CancelDeath` true before the reset, also when an earlier step or a load left it false.
- `ReapSoul`'s own test needs a death style, so a queued `ReapSoul` on a saved Sim ends by itself [verified test, inferred effect].
- One death per pass and lot. Horses in the dead Sim's household hold the lot in every case (EA sends them home from inside the scene).
- A grave whose fade alarm is lost gets the mausoleum rule after 6 passes. After a load that memory is gone: such an urn stays.
- `OtherSimsDeath "<lot hex>"` (reflect_call) runs one pass, for the queue before the join.

Calls for the join: `OsPass`, before `OsMayClear(lot, ...)`: `if (OsDeathPass(lot)) return;`; `OsReset()`: `OsDeathReset();`.
Until then nothing calls either, so the memory is not cleared on a world load.

**Done (game side proven offline):**

- Compiles against 1.67 and 1.69 assemblies. `refs-resolve-check` and portalplan-test are skipped in this worktree (no `game-copy`).
- `othersimsdeath` selftest: `ReapSoul.FinalizeDeath` call list equal in 1.67 and 1.69 (64 calls, hash in `run.ts`); with
  `--mutate`, 48 core and 16 wiring mutants killed, 0 alive. Wiring rules are read from the source, not run.
- `householdexempt --quick` passes; the 8 scope sites of the new file are in `sites.json`. Added by that review: the fade
  pass leaves the urn of a household Sim (the player can switch households during the fade). For a dead Sim the
  household test may answer "record" and keep the urn on the lot [inferred].

**Left for the next agent, in this order:**

1. Queue `othersims-death-1228` (not written), `"gateBranch": "feature/clouded-death-1228"`, `regexCases` per regex. First job: case C
   alone, proving that `Cleanup` on a never queued instance is harmless. Switches ON in the job: `kCloudedOtherSims`,
   `kCloudedOtherSimsDeath`. Driver until the join: reflect_call `Ts3Fixes.Fixes.OtherSimsDeath "<lot hex>"`
   (returns `other-sims-death: holds=0|1`); log lines `other-sims: death act=<act> why=<why> sim=<hex> lot=<hex>`.
   Needs harness test Sims only (no household, selectable or unknown-scope Sim), and a load after the death to check
   that the urn and the save are intact. Run `refs-resolve-check` from a tree with `game-copy`.
2. docs/51 rows for the inferred points, docs/index.md, PLAN.md, fix ledger, builds.json, gate. selftest-all was not run.
3. Join: the two calls above.

## Pre-mortem

- C runs EA's `Cleanup` on an instance that was never queued: null tests were read, the effect in the game was not.
- The reaper's reset is not immediate: a save in between holds a Sim with `CancelDeath` false and a reaper in reset.
- A body destroyed by another path before the pass still undoes the death (`KillSim.Cleanup`), as today.

Selftest: ok. 43 mutants killed, 0 alive before step 3; mutants not rerun since.

## Queue work, step 1 half done (2026-12-28)

Done: test-only driver `mods/ts3fixes/src/CloudedOtherSimsDeathTest.cs`, `Ts3Fixes.Fixes.OtherSimsDeathTest "<op>"`:
`make` (picks an empty unseen lot without a household and a non-household NPC, moves it there, queues `KillSim`; returns sim, lot,
`known=` for the Notifications method), `make flower`, `run cleanup|reset|direct` (returns `wait ...` until the case is set up),
`state`, `check` (`dead= body= urns=`), `houseurn` (`left=1`). Compiles against EA 1.69; 1.67 not compiled since. Never run in game.
`OtherSimsDeathTest` supersedes calling `OtherSimsDeath "<lot hex>"` by hand (no lot hex to carry between steps).

Package build (no game-copy needed): `TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts
--on kCloudedOtherSims,kCloudedOtherSimsDeath --name ts3fixes.package.clouded-death-1228-ea169`
(output in `build/`; refs-resolve-check and portalplan-test skipped here).

Left:
1. `tools/harness/queues/drafts/othersims-death-1228.json.draft` (model: `clouded-lot-visitors-ea-1228-ea169.json`; `"save": "menu"` or a
   harness save copy; repro in `tools/harness/repros.json`, poll `run cleanup` with the step's until/everyS/maxS form).
   Jobs: smoke = cleanup (C) + `check dead=1 body=0 urns=1`, save under a new name, load, `check` again; then `direct`, `reset`,
   `make flower` + `direct` (expect body=1 urns=0 dead=0), `houseurn`. `logRequire` `other-sims: death act=cleanup` etc. so a run
   with no death is HOLLOW. Speed must be normal/fast for the reaper to arrive.
2. The houseurn case is weak: the selected Sim has a body, so the fade pass keeps the urn before the household test is asked.
3. Unverified: `Sim.CurrentInteraction is KillSim` right after `InteractionQueue.Add` on an unseen lot; whether EA sends a
   reaper to that lot; `GlobalFunctions.CreateObjectOutOfWorld("flowerDeath")` object name.
4. householdexempt: the new file adds scope calls (`CqHousehold`) and `Sim.ActiveActor`; rerun it and update `sites.json`.
5. builds.json (EA 1.69 package and agent), dry run, test-audit, PLAN.md, fix ledger, gameplay-preconditions rows.

## Queue written (2026-12-28, later step; nothing compiled, run, dry-run or audited)

`tools/harness/queues/drafts/othersims-death-1228.json.draft`, repros `othersims-death-*`. Minutes are estimates, about 1 h 40 min in all.

| Job | min | Proves |
|---|---|---|
| osd-control-1228 | 15 | smoke and control: lot picked, death made, result read back; what EA alone does |
| osd-cleanup-1228 | 18 | C: EA `Cleanup` on a never queued `ReapSoul`; reaper ends, lot released, same after save and load |
| osd-direct-1228 | 18 | D: no reaper yet |
| osd-reset-1228 | 18 | R: scene cut by the reset |
| osd-flower-1228 | 18 | death flower, Sim lives |
| osd-houseurn-1228 | 14 | household test on the urn: stays (memo), goes (control) |

No death (preNeed `deathMade`, until `hollow`) or no clouded lot (`cloudedlots=[1-9]`) = HOLLOW. Scratch saves `Repro-OsDeath-*` only.

**houseurn:** the fade pass asks the household test only for a Sim without a body, so the selected Sim never reached it. Now the driver
uses the dead test victim: with the in-memory scope memo `sCqWas` set (the "was in the played household" case) the urn must stay; cleared,
it must go. If the control answers `hh=1 why=record`, urns of dead NPCs are never removed: a finding for the game side, not a driver fault.

**Untested / inferred:** driver changes not compiled; the lot picker assumes an unclouded, empty, unseen lot without a household exists after a
born-clouded load (else HOLLOW); the reaper window for case C may be missed (HOLLOW); `DeathStyle` after the flower save is assumed unset;
driver statics survive an in-process load; `CreateGrave` on a dead description works.

**Left:**
1. Compile 1.67 and 1.69, build the package (`--on kCloudedOtherSims,kCloudedOtherSimsDeath`), stage it, builds.json rows (package, agent).
2. `refs-resolve-check` (tree with `game-copy`), othersims, othersims-mover, othersimsdeath, householdexempt, repro self-checks,
   queue dry run, test-audit.
3. gameplay-preconditions.csv: no row added, the branch adds no agent command (driver goes through `reflect_call`).
4. Household-save-untouched check in the queue (AGENTS.md correctness queue) is not in the jobs; add before the first run. The 10 min BP
   run is not in the queue either.
5. docs/51, docs/index.md, PLAN.md, fix ledger, gate. Join: the two calls above.
