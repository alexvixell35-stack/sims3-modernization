# fsbempty-finish-1224 handoff
Branch `bugfix/fsbempty-finish-1224`, worktree `.claude/worktrees/fsbempty-finish-1224`. Not pushed.

## Done
- FsbEmpty: EA's `Car.GetOut`, 5 passes, then placement (bus, school, home lot; never a clouded lot); no spot = bus kept, retried every 30 s; save flush places at once. No new switch.
- Saved bus with a rider (1055c1976a): once per new world `FsbAdopt` makes it the live bus again (rule `FarSchoolBusCore.Orphan`), then the same empty-and-retry path. farschoolbus switch.
- EA on load (decompiled): only destroys out-of-world `IDeletedIfOutOfWorldOnLoad` cars (LotManager ~2676); an in-world bus keeps its persisted passenger list, nothing empties it. The household's bus stays owned by CarpoolManager's persisted `mCar` [inferred: default field persistence].
- Selftest `tools/selftest/farschoolbus/run.ts` passes. Package compiled clean, staged `game-copy/ts3fixes.package.fsbempty-1224`, registered in builds.json.
- Household decision at the code and in docs/1024.

## Queue dry-run `fsbempty-riders-1224`: exit 2
Job preflight 9 ok 0 fail. Blockers: `V superseded` (pins rc1219-fold2-1218-ea169; `node tools/harness/repin.ts thirdfold1223t-ea169 --queues fsbempty-riders-1224` at fold) and `P pending-ledger` rows from 12-17 branches (not ours).

## Left
- Repin at fold, then dry-run again. Not armed.
- Mutants (the `// mutant:` lines, incl. 4 new on Orphan) not run. selftest-all, gate-check, push: not run.
- No save/reload step for the gap: would need a new test hook that drops the record with riders aboard. Offline only.

## Risks (only a game run proves)
- Placement calls and `FsbAdopt` not run in game: passenger list and `CreatedFromCarpoolManager` surviving a load, the rider's posture after load.
- Adopted bus that stays on screen is emptied at the 8 min ceiling, else once unseen. School fallback is lost after reload (bus spot, then home).
- A mod's own school bus made outside CarpoolManager with no driver or a pool driver, mid-ride at load, would be adopted.

## Review fixes (2026-12-24): analysed, NOT implemented
One agent read the code and EA's decompile and stopped at its context limit. No source changed.

Verified in decompiled `Sims3.Gameplay.Objects.Vehicles`: `Car.GetOut(a, bOnReset)` calls `ReleaseSim` in a finally, also on its early return (posture container not the car). `ReleaseSim` drops the Sim from driver/passengers, then `ShouldRelease` (CarNpcWithNpcDriver: no passengers and driver null or pool driver) calls `Release`: no driver = bus destroyed at once, else `ReleaseNpcCar` queued.

1. MAJOR, open. Design:
   - `FarSchoolBusCore`: `interface IRider { CarGone; InCar (Sim parent or posture container is the bus, also a destroyed one); Listed; PooledDriver; OtherPassengers; DriverStays (driver exists, not this Sim, not pooled); GetOut(); Spot(int at) 0 bus 1 school 2 home; ResetQueue(); Detach(); ReleaseRef(); Move(); Stand(); Placed(int at); NoSpot(); }`.
   - `Aboard = InCar || (!CarGone && Listed)`.
   - `LetOut`: PooledDriver = return; `CarGone || (OtherPassengers == 0 && !DriverStays)` = `Place` (never GetOut when the release could follow); else `GetOut`.
   - `Place`: first spot from (CarGone ? school : bus) to home, none = NoSpot, false. Then ResetQueue, Detach, ReleaseRef only if !CarGone, Move, Stand (posture last); true only if !Aboard.
   - Keep `EmptyPass` generic; the game side passes `LetOut` / `Place` inside try/catch (rethrow ResetException).
   - `FsbEmpty`: drop the `car.HasBeenDestroyed` early return (keep `car == null`), skip reading Passengers/Driver when gone, drop `!car.HasBeenDestroyed &&` from the aboard delegate.
   - `FsbTend`: move the `r.Kept && !RetryDue` check above the `AGone` branch; count `Gone` only when `FsbDrop` succeeds.
   - Test first: move today's rules into core unchanged, add fake riders (ReleaseSim in finally, bus destroyed at 0 passengers), see it fail, then fix.
2. Open. `FsbAdopt`: `SB.Orphan(..., d == null, ...)`, remove `pooled`, `r.Driver = null`; update the pin in `run.ts`. Our own saved bus still qualifies: `FsbSaveFlush` destroys our driver on both paths and `FsbAdopt` maps a destroyed driver to null (read in code; if `drv.Destroy` throws it is not adopted).
3. Open. The `IRider` fakes cover order: Move throws = still aboard (posture not set early), ReleaseRef missing = false, Stand not changing posture = false, no spot = untouched. Household: move `d != r.Driver || IsPlayerSim(d)` into core as `DriverIsRider(ourDriver, playerSim)`; a household last passenger ends placed, not destroyed. Add `// mutant:` markers. How the markers are run was not found yet (`tools/mutate-clouding.ts` has its own operators).
4. Open: PLAN.md, docs/index.md line for this handoff, regexCases for `riders-off 2 of 2` and `savedrop [1-9]` (in the repro `fsbempty-riders-sv`, `tools/harness/repros.json` near line 423958).
5. Open: compile, stage, register, repin the queue, selftest, dry-run.

Ways a rider could still be lost after this design (inferred): no routable spot at a save with the bus already destroyed; a Sim left aboard by posture only (earlier failed exit) with no spot at a save, so the saved bus has 0 passengers and is not adopted; `InteractionQueue.OnReset` on a seated Sim running EA cleanup that releases the bus (not read).

## Newest (2026-12-24, second agent): review findings fixed, packaging left
Done: `db74f9393c` adopt needs no driver; `cbf1ca9de0` LetOut/Place in FarSchoolBusCore with fake riders; `30d336ac0b` lost rider (fake-rider test failed 8 checks before the fix); next commit: last-resort spot (any lot, then a non-routable spot by the Sim) and load pick-up of riders seated by posture only, also on a gone bus. `tools/selftest/farschoolbus/run.ts` passes.
Queue reset on a seated Sim (read): `InteractionQueue.OnReset` only stops interactions and runs their `Cleanup`; it does not reach the posture. `Sim.OnReset` does: `SittingInVehicle.OnReset` calls `vehicle.GetOut(sim, bOnReset: true)`, which can release an empty bus; aboard by posture/parent covers it.

Left, in order:
- NOT compiled since these changes: build the ts3fixes package (`tools/setup/build-fixes.ts`), stage, register `fsbempty-1224`, repin `fsbempty-riders-1224`, dry-run.
- PLAN.md, docs/index.md line, regexCases for `riders-off 2 of 2` and `savedrop [1-9]` (repro `fsbempty-riders-sv`, `tools/harness/repros.json` ~line 423958).
- `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/FarSchoolBusCore.cs --check "node tools/selftest/farschoolbus/run.ts"`; then selftest-all, gate-check.

Ways a rider can still be lost (inferred, needs a game run): the saved posture of a destroyed bus loads with a null container (not recognised); no spot at all and the save does not keep the posture; `GetObjects<Sim>` not returning a riding Sim.

## Third agent (2026-12-24): compiled, registered, repinned
- ts3fixes compiles clean (refs check 0 unresolved). Registered `ts3fixes.package.fsbempty2-1224` (from 1b3aee2723, lineage fsbempty; `fsbempty-1224` is the old build). Queue repinned to it; regexCases, PLAN.md, index and docs/1024 lines added.
- Dry-run exit 2: preflight 9 ok 0 fail; left are `V superseded` for the native pair (`node tools/harness/repin.ts thirdfold1223t-ea169 --queues fsbempty-riders-1224` at fold) and `P pending-ledger` rows of other branches.
- Mutants NOT run: the selftest scope guard allows them only to the merger on a fold/merge/master/release branch. Merger: `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/FarSchoolBusCore.cs --check "node tools/selftest/farschoolbus/run.ts"`.
- selftest-all and gate-check not run (another lane's selftest-all was running). Targeted: farschoolbus selftest passes. Not pushed. Next: rule re-review.

## Review round 2 (2026-12-24, fourth agent)
Done: aboard check before the save; hollow instead of FAIL for no bus / no boarding; `riders-off` also tests the posture container; old-world record forgotten in `FsbDrop` (`OldWorld`, ObjectId identity lookup [inferred]); household or selected Sim aboard keeps the whole bus (`FsbHeld`, every drop path, again before `Destroy`); unknown scope handled like an NPC (Rodney 2026-12-24: "We can page it out if we can't identify the sim. We only mind household sims"; this bus only). The earlier "All Sims (Rodney 2026-12-24)" wording was wrong.

OPEN, stopped here (nothing moves or destroys a held bus):
- A held bus does not end by itself. The drive is `FsbDrive`, our interaction: never saved, and the save flush destroys our driver, in the running game too. After a load `FsbAdopt` takes the bus with `Ended = true`: no ride goes on.
- EA's own exit exists: `Car.GetOut(sim, bOnReset)`. For the last rider of a driverless bus its `ReleaseSim` (in a finally, also when the exit fails) destroys the bus, so a failed exit could leave the Sim seated in a destroyed bus [decompile; failure not seen in game].
- Bus and passenger list in the save, posture after load: [inferred], not traced further.
- Travel and town move: not traced. A world change only reaches `FsbDrop`, which forgets a record none of whose objects is in the loaded world.
- Item 7: a saved bus with riders is now a real case. Queue step "household Sim aboard, save, reload, gets off" NOT added: needs the ending below and a test hook that boards a household Sim (today refused).
- Mutants not run.

Options for the end of a held bus:
A. EA's `GetOut` once the ride has ended. Player sees the Sim step off beside the bus, bus vanishes. Risk: the failed-exit case above.
B. Keep the pool driver aboard through the save (queue reset, no ts3fixes type) and adopt a bus with that driver, so `GetOut` cannot release the bus under the Sim. More code, needs a game run.
C. Leave it: parked bus with the Sim in it until the player resets the Sim.


Left at this commit: compiles clean (refs check 0 unresolved). NOT done: stage and register a new build (`fsbempty3-1224`; `fsbempty2-1224` and the queue pin are stale, they predate these changes and the queue's `riders expect aboard` step needs the new build), repin `fsbempty-riders-1224`, dry-run, decision on the held bus.

## Option B (Rodney 2026-12-24), WIP commit, fifth agent
Done: held bus keeps the pool driver through save (queue reset, EA's queued ReleaseNpcCar removed); adopt takes it back (pool driver plus household rider); FsbDrive pushed again to the rider's school; at the ride end EA's `Car.GetOut(s, false)` for household riders only, release taken back while one is still aboard (`FarSchoolBusCore.HeldStep`/`ExitHeld`). No driver = stays parked. Harness modes `board household`, `riders expect held`. farschoolbus selftest passes (new fake-exit cases, `// mutant:` lines).
Decompile read: `CarNpcWithNpcDriver.OnRouteFinished` with a pool driver is EA's own `GetOut(Passengers)`; `ShouldRelease` = no passengers and driver null or pooled; with a driver `Release` only queues `ReleaseNpcCar`; `mNpcDrivers` is persisted with the singleton [inferred: survives load].
Compiles clean at the next commit (refs check 0 unresolved). NOT done: stage, build `fsbempty3-1224` + builds.json, repin `fsbempty-riders-1224`, queue steps (repro `fsbempty-riders-sv`, tools/harness/repros.json ~line 423958: add `board household`, `riders expect aboard`, save, `riders expect held`, wait, `riders expect off`; save and RELOAD mid-ride if the harness can), dry-run, docs/1024 and docs/index.md lines, PLAN.md, selftest-all, gate-check, mutants (merger only).
Risks (only a game run shows): whether queue reset stops the route or lets the old drive go on; FsbDrive resume from mid-road; pool driver and rider posture after load; a mod's school bus with a pool driver and a household rider would be adopted.

## Sixth agent (2026-12-24): adopt restriction done, rest open
Done (07471049de): `FsbEaBus` = exact type `CarBusSchool` or `HoverCarBusSchool`; farschoolbus selftest and pins pass. Not compiled. Remaining gap: a mod that drives EA's own class with a pool driver is still adopted (driver pool type is private in `NpcDriversManager.mNpcDrivers`; nothing of ours is in the save; a sidecar with the bus ObjectId would close it).

Next, in order (step 3 first, it changes code, so build after it):
1. Test ops (FarSchoolBus.cs, never throw while waiting): `ride` = "armed: ride off=k/n drive-ok=X ceiling=Y", "WRONG:" if a boarded Sim sits in a destroyed bus; ceiling = a new static counted where FsbRide does `drv.InteractionQueue.OnReset()`, zeroed in `FsbTestBoard`. `posture expect sane` = bus alive, driver is car.Driver with posture container the bus, each rider Aboard with posture container the bus; "armed: not adopted yet" while `sFsbRun == null`. Ride end proof: off=1 of 1, drive-ok >= 1, ceiling 0 (`sFsb.Clear` zeroes K on a new world, so after load drive-ok counts only the resumed drive).
2. Repro `fsbempty-held-sv` as a second queue job (copy `fsbempty-riders-sv`): `board household` (hollow "no household Sim boarded"), `riders expect aboard`, set_speed pause, `save_game Repro-FsbHeld` (waitS 2), `riders expect held`, `load_save` reload, `FarSimShadow start`, camera, set_speed normal, poll `posture expect sane`, poll `ride` until off=1 of 1, then `riders expect off`. regexCases for each new mustMatch.
3. Build `fsbempty3-1224`, stage, register (`--lineage fsbempty`), repin, dry-run. Then docs/1024, docs/index.md, PLAN.md, selftest-all, gate-check. Mutants: merger only (command above).

Inferred (game run needed): statics (`sFsbTest`) survive load_save; load makes a new `sFs`, which is what triggers `FsbAdopt` (if not, a held bus is forgotten and never re-adopted); `FsbDriveRun`'s finally sets `Ended` when the save's queue reset unwinds it, possibly after the flush set `Ended = false` (HResume resets it); driver and rider posture after load.

## Seventh agent (2026-12-24): test ops, held-bus job, build
Done: ops `ride` / `posture expect sane`, `board household` takes only a Sim with a school, repro `fsbempty-held-sv` (household "Goth") as second job, build `fsbempty3-1224` registered and pinned, dry-run preflight ok (left: `V superseded` native pair, repin at fold). `sFs` reload risk: not real (`sFsQuit` calls `FsReset`, `sFs = null`), no fix. NOT run in game. Owed: mutants (merger), game run.
selftest-all (incremental, head 5abfec526b): 680 compile ok; 534 PASS, 3 FAIL, 94 TIMING deferred. FAILs: `farlease` (FarLeaseTest.cs:184 CS0136) and `farview` (pin "travel: scene and bus flush before the early return"), both in files this session did not touch; `interaction-sweep-report --self-check` (12 entries after the `sweep-*` block in repros.json, 10 before this session plus `fsbempty-*`, ours included). Not fixed. gate-check stopped unfinished.

Fold 12-24: merged bugfix/followup-fold-selftests-1224 (fc738f4284), repros.json union checked; farlease, farview, unloaddesim, sweep self-check, pr-preflight self-check pass; dry run of fsbempty-riders-1224 exit 2 (V superseded pin rc1219-fold2-1218-ea169 and P pending-ledger rows; repin at fold). No selftest-all, gate, game, build or push.

## Eighth agent (2026-12-24): rule-review MAJORs
Done (compiled, farschoolbus selftest passes): decision in docs/1024 and at `FsbHouseholdSim`; `FsbWorldLoaded` + `FsbTask`/`FsbHeldTick` (adopt and ride with farschoolbus/farsim/farsimt3 off, nothing while DrHeld, held time not counted, record reset and `sFsbAdopt` re-armed each load); no driver / bus gone / failing exit: EA `GetOut`, then `SetObjectToReset` on the Sim, then a StyledNotification after 8 tries. New `// mutant:` lines on NotCounted, ResetDue, TellDue: NOT run (merger).
The "OPEN ... held bus does not end by itself" notes above are superseded.

Next, in order:
1. Stage, register `ts3fixes.package.fsbempty4-1224` (`--lineage fsbempty`), repin `fsbempty-riders-1224`, dry-run.
2. `tools/harness/repros.json` `fsbempty-held-sv`: failed adoption = FAIL (today `posture expect sane` stays "armed: not adopted yet" until timeout; check the verdict it gives), carpool taking the child first stays HOLLOW; regexCases for both.
3. Static: does `InteractionQueue.OnReset` remove `FsbDrive` from the queue list before the save writes it (FarSchoolBus.cs `FsbSaveFlush`)? Else list for the game run.
4. Mod removed: check decompile whether EA's load frees a child in a saved bus, document in docs/1024. Earlier read: in-world bus keeps its passenger list, EA only destroys out-of-world cars, so likely stays seated until the player resets the Sim [inferred].
5. Run other selftests reading FarSimShadow.cs.
Inferred, game run needed: `SetObjectToReset` leaves the Sim in place and drops the vehicle posture (`Sim.OnReset` not re-read); the task runs after load.
