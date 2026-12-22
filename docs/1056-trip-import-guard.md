# 1056. Trip home: one exception in the import no longer deletes the travellers after it (tripimportguard, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `tripimportguard` (tuning `kTripImportGuard`), default ON (crash guard). Source: `mods/ts3fixes/src/TripImportGuard.cs`. Counters 28728-28735.

**This touches the maintainer's travel-import path (save/load side of trips). It needs the maintainer's review before merge.** It is written as a narrow guard: EA's import is not replaced, restructured or reordered.

## Cause

[verified, decompiled `GameStates`, `Bin`, `SimDescription`]

1. `GameStates.ImportTravellingHousehold` starts with `mDeadSims = new List<ulong>(mTravelerIds)`: every traveller counts as dead until shown otherwise.
2. Its `EndVacation` branch loops over the imported travel household. The first statement of each Sim's turn takes that id off `mDeadSims`. The same turn then calls `SimDescription.MergeTravelInformation` (about 100 unguarded field copies), `BuffManager.LoadBuffsFromTravel`, `SimDescription.MergePregnancyInformation` and `Bin.ImportSim` (outfit keys, every carried object).
3. The whole method is one `try { } catch (Exception) { }`. An exception in traveller k's turn ends the method silently: travellers k+1..n are still on `mDeadSims`.
4. `GameStates.PostTravelingFixUp` then runs, for every id on `mDeadSims`, `MidlifeCrisisManager.OnSimDied`, `Household.Remove` and (with no grave) `SimDescription.Dispose` on the HOME descriptions.
5. Result: Sims who came back alive are removed and disposed. This is the long-known "family members vanish after a vacation / University / the future" report (links in docs/77). The same catch also skips EA's tail: return-home set-up, family inventory import, funds merge, clean-up of the imported temp household.

## Guard

Two layers. Both act only inside `ImportTravellingHousehold` while the trip state is `EndVacation`.

1. **Per Sim.** The four per-Sim steps named above run under their own catch. A throw ends that one step for that one Sim; EA's loop continues with its next statement, so the remaining travellers are processed and EA's own tail runs. Outside the trip-home import the four methods behave exactly as before (the wrapper calls straight through).
2. **Dead list.** When `Bin.ImportHouseholdForTravel` returns, the ids of the returning household are noted. After EA's method returns, each of those ids still on `mDeadSims` is taken off. This is EA's own rule ("in the returning household = came back") applied when an exception elsewhere in the loop cut it short. After a full EA run none is left, so nothing changes.

Each contained throw writes one log line with the step and the exception type and message.

## Left alone on purpose

- An import that returned no household: EA throws before the loop and nothing proves who came back. Counted (28733), not changed.
- Travellers who are not in the returning household (dead or given away abroad): EA's removal, unchanged.
- When layer 2 fires because EA's tail did not run: the imported temp household stays as EA leaves it and `ReturningFromWorld` is not reset; the rescued Sims keep their home state from before the trip (no merge, no return-home car). They are kept, which is the point of the guard; finishing EA's tail there would be a restructure and is left to the maintainer.
- The `StartVacation` branch (arrival abroad) and `PostTravelingFixUp` itself.

## Counters

| Slot | Meaning |
|---|---|
| 28728 | would: switch off, and a per-Sim step threw (EA's import ends there) or a returned traveller was left on the dead list |
| 28729 | fixed: a throw contained, or a returned traveller taken off the dead list |
| 28730 | errors in the guard itself |
| 28731 | per-Sim step throws seen (on or off) |
| 28732 | returned travellers found on the dead list after the import (on or off) |
| 28733 | trip-home imports with no household (left to EA) |
| 28734-28735 | spare |

In normal play all stay 0 on a clean return. Any value in 28731 or 28732 is a trip that would have lost Sims.

## Proof status

Not run in game yet. No forced repro: the path needs a real trip with a travel-bin household and a per-Sim step that throws, and harness jobs cannot travel. `tripimportguard` is listed in `fix-repro-check` EXEMPT with that reason. Offline: the rules (`TigContains`, `TigReturned`) are checked by `Fixes.TripImportGuardCheck("run")`; build, refs-resolve-check, swap-stack-audit, tuned-gate-check and hookbodies pass.

## Siblings checked

- `GameStates.MoveToWorld` has the same "catch-all, then go on" shape for the household export: docs/1063 (`worldmoveexport`).
- `GameStates.OnArrivalAtVacationWorld` (arrival abroad) has a catch-all too; no path was found that drops a traveller there without an earlier exception. Not changed.

## Overlap

- #1127 / docs/2052 (`midlifetripmerge`): `TrvMergeHook` also swaps `SimDescription.MergeTravelInformation(SimDescription)`. The two swaps chain (the later hook's stub receives the earlier hook's body); either order is correct, because #1127's part runs after EA's body in its own try and this guard only adds a catch around the call.
- #1168 (`vacimportfix`) removes one source of exceptions in the same import; this guard covers the consequence for any source.
- docs/336 section 16 (`DeadRefs.cs`) notes the catch-all and logs steps of our own hooks only.
- NRaas Traveler replaces the whole method (docs/77). Nothing was copied from it; with Traveler installed EA's method is not the one that runs and this guard does nothing.
