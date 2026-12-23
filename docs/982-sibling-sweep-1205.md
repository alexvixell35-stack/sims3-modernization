# 982: Sibling sweep of the docs/993 and docs/996 bug shapes (`portalbeamgone`, `waterjumpgone`, `watchfirefail`, `sibstalehh`)

2026-12-05, built from code, offline selftest 8/8, **not yet run in game**. All switches default off.

The four EA bug shapes fixed on 2026-12-05 (docs/993 `whackwatchnull`, `horsejumploop`; docs/996 `elevcancelkeep`,
`elevgone`) were searched for again over the whole decompiled gameplay code and our `mods/`, because the first sibling
rules were semgrep rules and semgrep's C# parser reads only about a quarter of the decompile.

## 1. Rules and coverage

| Tool | Files parsed / total | Notes |
|---|---|---|
| `tools/static/sib-shapes` (Roslyn syntax walker, `dotnet run -c Release -- <out.tsv> <root>...`) | 9778 / 9778 decompiled (0 with a parse error), 864 / 864 `mods/` | all four shapes, statement order, one-level helper yields, cross-file field use |
| `tools/static/sib-shapes.astgrep.yml` (ast-grep 0.51) | 9778 / 9778 (no file with an ERROR node) | quick forms of shapes 2-4; needs `--no-ignore vcs --no-ignore parent`, because `game-copy/` is git-ignored and ast-grep otherwise skips it silently |
| semgrep (docs/993 rules) | about 27 % | kept, but not the coverage pass |

Seed recall: `WhackASupernatural.Watch.Run` (NULLYIELD), `HorseJump.Jump.Cleanup` (CLEANUPPUSH self),
`AcquireLaneRouteAction.WaitInLine` (CLEAREXIT). The elevator line of docs/996 is a `SimQueue` with its own API, which
SIMSTATE does not follow (the docs/996 ast-grep rule `simqueue-field` lists those).

Hits (decompile): NULLYIELD 44, CLEANUPPUSH 1 (the seed) + CLEANUPOTHER 5 (no cycle), CLEAREXIT 135, SIMSTATE 97;
ast-grep `sim-list-add-in-run` 18, `cleanup-pushes-own-interaction` 7, `clear-exit-reasons-after-wait` 121.
`mods/`: NULLYIELD 1, CLEAREXIT 3, SIMSTATE 13, all hand-checked as not bugs (§4).

Frequency: the run logs (1,200+ runs) and the 44 ErrorTrap files in the run folders hold no frame of any sibling
method; the hits below are ranked by reachability from the code, not by log counts.

## 2. Confirmed siblings, fixed (shape 4: per-Sim entry in a shared list, removed only on Run's normal path)

A Sim reset runs the interaction's `Cleanup` (`InteractionQueue.OnReset` > `CleanupInteraction` / `Cleanup`) but not the
rest of `Run`. EA's other watcher lists (TV, MovieScreen, HalfPipe, MechanicalBull, ElectroDanceSphere, UnderwaterCave)
are removed in `Cleanup`; these three are not.

- **`portalbeamgone`**: `AncientPortal.CatchABeam.Run` adds the Actor to `mRoutingSims`, walks to the portal
  (`RouteToPortal`, yields), then removes it on both route outcomes. Reset during the walk: the entry stays, and
  `CatchABeam`'s Test refuses that Sim at that portal for good ("PortalInUse"; the list is a saved field). Fix: after EA's
  `Cleanup` the Actor is taken off the list. Run removes it before anything else, so after Cleanup the entry is never
  one EA still needs. Counters 7400 removed / 7401 seen and left / 7402 errors.
- **`waterjumpgone`**: `WaterJump.Drink.Run` and `WaterJump.MountedDrink.Run` add the Actor to `StartleSims` before the
  drink loop and remove it after. Reset while drinking: the Sim is startled by every good jump over that water jump
  (`HorseJump` > `PetStartleBehavior.StartlePet` for each entry), wherever it is; a pet that later leaves the world stays
  in the list. EA clears it only in `HorseJump.DoReset`. Fix: after EA's `Cleanup` of either interaction the Actor is
  taken off. Counters 7403 / 7404 / 7405.
- **`watchfirefail`**: `FireSource.WatchFire.Run` adds the Actor to the fire's `mSimsWatchingFire` first, then walks.
  EA removes it on the daredevil return and after the at-home panic loop, not on the route-failure returns (a cancelled
  walk is one) and not when Run throws. The fire's ReactToFire broadcaster skips every Sim in that list, so a Sim whose
  walk to watch was cancelled is never told to react to that fire again. Fix: when Run returned false or threw, the
  Actor is taken off. A Run that watched (returned true) is left as EA has it (whether EA keeps a past watcher in the
  list on purpose is not clear from the code). Counters 7406 / 7407 / 7408.
- **`sibstalehh`**: household gate of the three (a player sees the portal usable again and a fire reacted to again).

Hooks: `Cleanup` swaps of `AncientPortal.CatchABeam`, `WaterJump.Drink`, `WaterJump.MountedDrink` (EA's body first,
then the list removal) and a `Run` swap of `FireSource.WatchFire` (`try { RunOrig } finally { ... }`). Rules in
`Sib1205Core`, selftest `tools/selftest/sib1205`. No spool job: there is no agent step that resets a Sim during these
walks or cancels a WatchFire walk; the natural-play counters 7400/7403/7406 show hits once switched on.

## 3. Shapes 1-3: nothing confirmed beyond the seeds

- **Shape 2 (Cleanup re-entry)**: the only Cleanup that pushes its own interaction is the seed. Five Cleanups push
  another interaction (`GiftPile.GetGift` > `WatchOpenGift`, `MinorPetTerrarium.Stock` > `CloseCageDoor`,
  `School.GraduateInCityHall` > `GraduateInPlace` / `TossDiploma`, `Pregnancy.InternalHaveBabyHome` > `PutDownChild`);
  none of the pushed ones pushes back (no cycle).
- **Shape 3 (exit reasons cleared after a wait)**: the 135 hits are mostly EA's deliberate `DoLoop` / animation exit
  pattern (the loop ends because of the exit reason; the clear consumes it before the exit animation) or follow
  `FinishLinkedInteraction`, which adds the reason being cleared. Hand-checked ones that keep the cancel another way:
  `CarpoolManager.WaitForCarpool` (result taken from the reasons before the clear), `GroupingSituation.FollowLeader`
  (clears only CancelExternal), `ChildUtils.PutDownClass.PutDownChild`.
- **Shape 1 (null re-read after a yield)**: most of the 44 are paths that nothing sets to null (posture, queue, jig
  references), a yield that does not return to the use (`Sleep; return false`), or a `RunInteraction` of a social that
  never yields (DJTurntable `RequestPIPS`). See leads.

## 4. Leads (not fixed)

| Shape | Where (decompiled) | Why not fixed |
|---|---|---|
| 1 | `Seesaw.Stand.Run` 762-770: `while (seesaw.Participant2.CurrentInteraction is Join) Simulator.Sleep(0)` | Participant is nulled only by Seesaw.DoReset during that wait; a reset of the seesaw is rare; also an unbounded wait if the partner hangs |
| 1 | store objects `ChangingTable.GiveBath` 190, `BabySwing.PutCarriedChildInSwing` 556, `WalkerClassic.PutCarriedChildInWalker` 378, `PlaypenClassic.PutCarriedChildInPlaypen` 438, `PlaygroundRide.LetCarriedSimRide` 295: `Actor.CarryingChildPosture.X` after a route | null only if the carried child is reset or taken during the route; not seen in logs |
| 1 | `ShowStage.ChatWithAudience.ChatExit` 2520 (`OccupationAsPerformanceCareer` after AnimateSim) | needs a job quit during the exit animation |
| 1 | science objects `MindMelderModule` 171, `PadTieNode` 164, `MagneticPulseArray` 128, `LeverOfDoom` 65 (`Target.MainObject` after AnimateSim) | MainObject changes only when the build is taken apart mid-use |
| 3 | `MagicianCareer.MagicianStageTricks.Run` 801 (`VolunteerSim.ClearExitReasons()` after Sleep), `CarpoolManager.CarpoolData.DoCarpoolPickupAndDropoff.Run` 306 | NPC/volunteer paths; a player cancel there is not expected |
| 4 | `SnowWaterFight.PlayersWhoShouldMove` (removed only in `SnowWaterFightWait.IdleLoop`) | a reset player's slot stays reserved for that fight only |
| 4 | `FireSource.WatchFire` normal watch path keeps the watcher in `mSimsWatchingFire` | intent unclear (§2) |
| 4 | `MagicBroomArena.mLeavingSims` | written, never read: a leak of Sim references only |

`mods/`: `EpBatch1aLogic` SummonShark (our copy of EA's Run, same jig lifetime as EA), `SleepQueue597b` (keeps the
reasons it clears), `Batch589Logic` carpool driver (NPC), `FacilityPlan.FpQuick` (`WaiterUrgent` is a pure test, not a
wait): not bugs.
