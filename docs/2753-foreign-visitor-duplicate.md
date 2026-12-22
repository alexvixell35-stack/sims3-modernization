# 2753. Invited foreign friend unpacked a second time (foreignvisitdup, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `foreignvisitdup` (tuning `kForeignVisitDup`), default ON: an EA bug guard that uses EA's own test from a sibling. Source: `mods/ts3fixes/src/ForeignVisitDup.cs`. Counters 28840-28847.

## Cause

[verified, decompiled `ForeignVisitorsSituation`, `Annex`, `MiniSimDescription`, `RoleManagerTask`]

1. A foreign friend invited by phone arrives through `ForeignVisitorsSituation.UnpackForeignVisitors`: for every guest MiniSim it calls `UnpackSimAndUpdateRel`, which always builds a new `SimDescription` with the MiniSim's id, adds it to the tourist household and sets `Instantiated`.
2. The method has no test whether a description with that id is already in the world. The phone tests `!Instantiated` only when the call is made. The unpack runs later, from the `TryInvite` alarm, which retries while no host is at home.
3. In between the same friend can arrive another way: `RoleManagerTask` picks foreign MiniSims for tourist and explorer roles, `Annex` unpacks graduation guests, a second invite can be made.
4. The unpack then makes a second Sim with the same id. The first copy to leave clears `Instantiated`; the other stays as a tourist-household Sim and can be unpacked again.
5. EA's sibling for the same job does test: `Annex` calls `SimDescription.Find(id)` first, unpacks only when nothing is found, and uses the description it found.

## Fix

Before EA's `UnpackForeignVisitors`, each guest MiniSim is tested the way `Annex` does it. A guest whose description is already in the world is kept out of the list EA's loop unpacks, and that description joins the situation's guest list (once). After EA's method the MiniSim list is put back. Guests who are not in the world are unpacked by EA as before. EA's method is not rewritten.

Known side effect: a friend who is already in town as a tourist joins the visit with that Sim, and EA packs the visit's guests when it ends, as it does for every guest.

Scope: NPC visitors from another world. No teleport, no fake, no save change. The hook goes in only when the switch is on at load.

## Counters

| Slot | Meaning |
|---|---|
| 28840 | would: switch off, a guest was already in the world and EA unpacks a second copy |
| 28841 | fixed: the description in the world was used |
| 28842 | errors |
| 28843-28847 | spare |

## Proof status

Not run in game yet. Forced repro `foreignvisitdup-force` (queue `tools/harness/queues/force-foreignvisitdup-1222.json`) is built but not yet run.

The repro does not wait for a real invite to collide. It builds a MiniSim (EA's private constructor, never registered) with the id of an NPC who is in the world, puts it in a throw-away guest list and runs the hook's guard step. EA's unpack itself is not run, because off it would make the duplicate. Off: the MiniSim stays in the list EA unpacks (would 28840). On: it is taken out and the NPC's own description is in the guest list (fixed 28841).

## Siblings checked

All `UnpackSim` / `UnpackSimAndUpdateRel` call sites [verified]:

- Guarded by EA: `Annex` graduation guests (`SimDescription.Find`), `RoleManagerTask` (`Instantiated`), `MiniSimDescription.PostVacationWorldFixUp` (`SimDescription.Find`), the hologram picker (`Instantiated: false`, unpacked at once).
- Temporary or by design: `Pregnancy`, `PetPregnancy`, `GameplayMovingModel`, `GameStates` arrival, `Terrain` debug spawn, the `CauseEffectService` statue build.
- Other fixes: `CauseEffectService.RequestTimeTravelerSimDesc` (docs/2754), `PerformanceCareer.GetSteadyGigProprietors` (docs/2757), `FutureDescendantService` (docs/587).

No further unguarded visitor unpack was found.

## Overlap

None found in this repo's fixes or open PRs.
