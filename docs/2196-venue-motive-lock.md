# 2196. Bar / club NPC motive lock stays on for a Sim who becomes playable there (venuemotivelock, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `venuemotivelock` (tuning `kVenueMotiveLock`), default ON because it
restores EA's intended behavior; improvement switch `venuemotivelockown` (tuning `kVenueMotiveLockOwn`), default ON
because it is a clear improvement (it goes beyond what EA's code does). Source `mods/ts3fixes/src/VenueMotiveLock.cs`, check
`Fixes.VenueMotiveLockCheck run|result` (`VenueMotiveLockChecks.cs`). Counters 29608-29615.

## What EA's code does

- [verified, decompiled `Sim.FreezeVenueSpecificMotivesForNpcs`] on every lot change EA calls this method with the lot
  left and the new lot's venue type. It returns at once for a selectable Sim or a deer. Otherwise, when the lot left has the
  venue NPC motive lock (`MetaAutonomyTuning.HasSpecialMotiveLockForNpcs`), it restores the decay of each kind in
  `MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives` (Energy, Hygiene) per kind; when the new lot has the lock, it sets
  each of those motives to its value in `kMotiveLockForNpcAtVenuesValues` and freezes its decay.
- [verified, decompiled `Motive`] the frozen state is one bool per motive (`mInstanceHasDecay`), saved with the Sim, and
  shared by every freezer (note N1 of the siblings2 sweep).
- [verified, decompiled `Sim.OnBecameSelectable`] nothing there restores motive decay. This method is the only
  `RestoreDecay` for the lock.
- [verified, venue tuning per the sweep] 28 venue types carry the lock: bars, lounges, dance clubs, coffee shop, arcade,
  bistro, university hangouts, nectary, private venue and more.

In play [inferred]: an NPC who becomes playable while standing on such a lot (asked to move in, married into the family,
or the player switches to its household) keeps Energy and Hygiene frozen. It never gets tired or dirty until some unrelated
blanket `Motives.RestoreDecays()` (a class, a protest, frozen solid, a role ending) happens to clear it. When it later
leaves the venue, EA's method returns before the restore half because the Sim is now selectable.

## Fix (venuemotivelock, ON)

Two method-body swaps, installed only when the switch is on at load:

1. `Sim.FreezeVenueSpecificMotivesForNpcs`: for a selectable Sim (not a deer) leaving a lot with the lock, the hook runs the
   restore half EA's method gives an NPC, then calls EA's method (which returns for a selectable Sim as before). NPCs go
   through EA's method unchanged.
2. `Sim.OnBecameSelectable`: after EA's body, a Sim that is now selectable and stands on a lot with the lock gets the lock's
   kinds restored.

The restore is per kind (`Motives.RestoreDecay(kind)`), only for the kinds in `kMotiveLockForNpcAtVenuesMotives`, and only
for kinds whose decay is off. `Motives.RestoreDecays()` (the blanket restore) is never called. "Only when this lock froze
them" follows EA's own rule: the Sim leaves or stands on a lot with the lock. As in EA's own leave path, a freeze of the same
kind held by another owner is also ended; `venuemotivelockown` narrows that.

- No EA tuning value changes. No player order is blocked; nothing routes, teleports or fakes a result.
- Applies to every Sim that is selectable (that is who the bug hits). It changes a saved bool back to the value EA's own
  leave path would give; it is EA's intended state, not a new save path.
- With the runtime switch off after load the hooks only count the case ("would") and change nothing.

## Improvement (venuemotivelockown, ON)

The decay flag is a bool, so EA's own restore on leaving a lock venue also ends a freeze that another owner holds (a role
Sim's, a service Sim's). With `venuemotivelockown` on (and `venuemotivelock` on), the hook remembers per Sim (by
SimDescriptionId) which lock kinds EA's freeze turned off itself (decay was on just before), and every restore of this lock
(EA's NPC leave path, which the hook then runs itself before calling EA's method with no lot left, and the two cases above)
ends only those kinds. Kinds it did not freeze are left as they are (counter 29613).

The memory is not saved. After a load a Sim has none, and the restore falls back to EA's rule (every frozen lock kind;
counter 29614), so a Sim frozen before the load is still restored as EA intends.

Repaired 2027-01-01: the load itself puts the Sim on the venue again with no old lot, and the hook then stored an empty
memory, because both kinds were frozen already. An empty memory means "not frozen by this lock", so after such a load a
townsperson never got tired or dirty again once he had left. Now a Sim placed with no old lot and every
kind already frozen gets no memory. Check: `VenueMotiveLockCheck loaded`, part of `venuemotivelock-force`. It empties the memory and calls EA's method
as a load does; a real save and load was not run.
Proven in game 2027-01-01 (run solo-1423s, Bridgeport): both needs run again after leaving, errors 0.

## Counters

| slot | meaning |
|---|---|
| 29608 | would: a selectable Sim leaves a lock venue with lock kinds frozen, runtime switch off |
| 29609 | fixed: that case, kinds restored |
| 29610 | would: a Sim became selectable on a lock venue with lock kinds frozen, runtime switch off |
| 29611 | fixed: that case, kinds restored |
| 29612 | lock kinds restored by the hooks (29609 / 29611 cases, and EA's NPC leave path with venuemotivelockown) |
| 29613 | venuemotivelockown: frozen lock kinds left as they are (the lock had not frozen them) |
| 29614 | venuemotivelockown: restores with no memory for the Sim (after a load), EA's rule used |
| 29615 | errors |

## Forced repro

`venuemotivelock-force` (tools/harness/repros.json), queue `tools/harness/queues/force-venuemotivelock-1222.json`, agent step
`venuemotivelock_force` (`ForceVenueMotiveLockHandlers.cs`). The step finds a lot of the world with the lock and freezes the
lock's kinds on the active Sim (the state an NPC made playable on that lot carries). Then:

- `leave`: EA's `Sim.FreezeVenueSpecificMotivesForNpcs(venue lot, the Sim's own lot's venue type)` by reflection, which is
  the swapped method EA runs on the lot change.
- `select`: `Fixes.VmlSelectCase(Sim, venue lot)`, the body the OnBecameSelectable hook runs. Calling `OnBecameSelectable`
  on a played Sim would rebuild its managers, so the repro does not call it; check-live-map shows the hook is installed.

Off arm: `verdict: BROKEN` in both cases (still frozen), would 29608 / 29610 up. On arm: `verdict: FIXED` (decay back on),
fixed 29609 / 29611 up. Errors 29615 stay 0; the queue requires the `settings on` line to name `kVenueMotiveLock`. Undo
restores, per kind, only the kinds setup froze.

Not covered by the repro: a real NPC moved in on a bar lot, and `venuemotivelockown` (its rule is in the check rows).

## Overlap

- No other ts3fixes switch swaps either method. Nothing known in simler90's core or other mods patches them
  (docs/data/mod-method-diff.csv has no row).

## Larger worlds

Work is per lot change and per Sim made selectable: two motives each. The venuemotivelockown memory holds one small list
per NPC that is on a lock venue.

## Another save in the same session

The motives remembered per Sim are forgotten when the world is left. Before, a memory from another save could leave a motive frozen that this save's venue had locked. Without a memory all locked kinds are released, as after a restart. Read in the code, not tried in the game.
