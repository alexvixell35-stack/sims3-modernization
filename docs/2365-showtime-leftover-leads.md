# 2365: Showtime leftover leads: stage light flag, magician volunteer wait, stage footprint

2026-12-21. Decompiled code (ilspycmd), built from code, not yet run in game. Three switches: `stagelightstuck` and `magicvolunteerwait` default ON since 2026-12-21, `stagefootprintfail` default off (it changes routing footprints, which stay as they are); each
swapped only when True at load (`ApplyTuned`). Source: `mods/ts3fixes/src/ShowtimeLeads.cs`, rules in
`ShowtimeLeadsCore.cs`, check `tools/selftest/showtimeleads` (21 checks, 11/11 mutants).

## stagelightstuck

`StageLightObject.StartSequence(bool)` waits `while (mTransitioning) Sleep(1)` with no exit, sets the flag, runs two
`RequestState` calls on the light's state machine (Set Motion passes `Yield: true`) and clears the flag at the end, with
no `finally`. A Sim reset while the sequence is yielded throws `ResetException` through it, so the flag stays true.
`DoReset` resets speed, color, motion and the state machine but not the flag, and the field is saved. Afterwards
Turn On/Off stays greyed ("light is transitioning") and every later `StartSequence` caller (the light's menu, `FXObject`
show events) spins in the wait for good.

Fix: the hook counts the sequences of this session running on each light. A flag that is set while none runs is stale
and is cleared (a saved flag, or one left by a reset). The wait is capped (`kLightWaitCap`, 900 ticks; a real sequence
lasts a few seconds). EA's sequence then runs inside a `finally` that clears the flag only when the sequence did not
return. A sequence that returns is EA's. Counters: [12760] stale flags cleared at entry, [12761] waits capped, [12762]
flags cleared after an interrupted sequence. A saved stale flag also greys Turn On/Off until the next sequence on that
light (any other light menu item or a show event clears it).

## magicvolunteerwait

`MagicianCareer+MagicianStageTricks.Run` adds `StageComplete` to the volunteer, then loops
`while (!VolunteerSim.InteractionQueue.IsInteractionQueueEmpty()) { Sleep(0); CancelAllInteractions(); }`. The loop has
no exit test for the magician and no cap, so an interaction the volunteer cannot cancel holds the magician and the show.
A volunteer destroyed during the wait has no queue, and the loop throws.

Fix: the hook makes EA's own volunteer pick first (`GetRandomVolunteer` when autonomous, else the selected object; same
calls in the same order, and Run skips its pick when `VolunteerSim` is set). It then runs the same wait with three exits:
the volunteer is gone, the magician is cancelled (`UserCanceled` or `CanceledByScript`), or 600 frames pass. On an exit
the volunteer's exit reasons are cleared, as EA does later in Run, and Run returns false. Otherwise EA's Run runs and its
loop finds the queue empty. Counters: [12764] volunteer gone, [12765] magician cancelled, [12766] cap reached.

## stagefootprintfail

`ShowStage+SetupStage.Run` turns the stage's discouragement footprint off (`SetPathingFootprint(false)`) before it routes
to the setup spot. The route-fail return resets `PendingStageSetup` but leaves the footprint off. Only `PreShowSetup` and
`PostShowCleanUp` turn it back on, so Sims walk across an idle stage until the next show.

Fix: after `ShowStage.RouteSimToStageSetupLocation(Sim)` fails, when the actor's current interaction is `SetupStage`, no
show is in progress and the stage is not in a SimFest, EA's own `SetPathingFootprint(true)` runs. The other caller
(`PerformTheShowAsDJ`) and SimFest stages stay EA's. Counters: [12768] restored, [12769] would restore (switch off),
[12770] errors.

## Leads checked and not built

| Lead | Verdict |
|---|---|
| `PerformanceMeter.CleanupPerformanceMeter` never called | Not a leak. The only `ShowPerformanceMeter` call (`PerformTheShow.Run`) reaches `HidePerformanceMeter` on every return. A throw is rethrown by `InteractionInstance.RunInteraction`, which also sets the stage to reset; the Sim reset (`Sim.DoReset`) and `ShowStage.DoReset` both hide the meter. |
| `MagicBroomArena` / `AcademicBusinessPlanner` back to the inventory at opacity 0 | Not a bug. `Inventory.AddInternal` calls `World.ObjectSetOpacity(id, 1, 0)` on every add (also docs/615). |
| `SocialInteraction.SetupTwoPersonSocial` tests `RouteIsOkToIdleFlags` with `==` | Not a bug. The native `IC_RouteManager_IsOkToIdleAtCurrentLocation` (0x7556B0, Ghidra decompile) returns one bit per early return (2, 0x80, 4, 0x40, 0x20, 0x10, 8, else 0), never a combination. |

**Default ON (2026-12-21).** `stagelightstuck`, `magicvolunteerwait` now default to ON (`kStageLightStuck`, `kMagicVolunteerWait` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.

## Another save in the same session

The count of running light sequences is emptied when the world is left. A sequence cut off by the quit may never count down; the same light would then look busy after the next load and its stuck flag would not be repaired. Read in the code, not tried in the game.
