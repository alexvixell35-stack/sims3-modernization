# 2198. "Have N enemies" progress text throws for a Sim known in another world (enemiescount, 2026-12-22)

Status: built from code. Two force runs (2026-12-22) reached the off arm only, with one of the two hooks missing (section Fix); no verdict yet. Switch `enemiescount` (tuning `kEnemiesCount`), default ON: a crash guard
that restores EA's intended count with EA's own rule. Source `mods/ts3fixes/src/EnemiesCount.cs`, check
`Fixes.EnemiesCountCheck run|result` (`EnemiesCountChecks.cs`). Counters 29624-29627 (29628-29631 spare).

## What EA's code does

- [verified, decompiled `DreamsAndPromisesDelegateFunctions.HaveNEnemiesCountFunction` and
  `ChallengeDelegateFunctions.HaveNEnemiesCountFunction`] at home (current world = the owner's home world) both take
  `Relationship.GetMiniRelationships(owner)`, a `List<IMiniRelationship>`, and walk it as `foreach (Relationship item in
  ...)`: a cast to `Relationship` per entry. They count `Enemy` and `OldEnemies` and return the localized progress text.
- [verified, decompiled `Relationship.GetMiniRelationships`] the list holds every live `Relationship` of the Sim, then,
  from the Sim's `MiniSimDescription`, one `MiniRelationship` for every id that has no live relationship.
  `MiniRelationship` implements `IMiniRelationship` and is not a `Relationship`.
- [verified, decompiled] the sibling `HaveNEnemiesCheckFunction` in both classes walks the same list as
  `IMiniRelationship` and reads only `CurrentLTR`, which the interface has. A whole-tree search finds no other
  `GetMiniRelationships` caller that casts to `Relationship`.

In play: a Sim's `MiniSimDescription` keeps the relationships of every trip (Sims who live in the other world have no
live relationship at home). From the first trip on, every refresh of a "have N enemies" wish or challenge progress
text at home throws `InvalidCastException` (a script error, and the progress text is lost). The wish and the challenge
still complete, because their check functions read the list correctly.

## Fix

Two method-body swaps (each count function, with an original stub). They always go in from `Apply` and only pass through
when the switch is off at load. `Apply` is early enough; `ApplyTuned`, where they went in at first, is not: EA binds every
wish and challenge function to a delegate when it parses the tables at start-up, and `Patch` refuses a bound method.
[verified, applied log of a 2026-12-22 load] two wish functions of the same class were refused from `ApplyTuned`, `already
compiled`, and others installed from `Apply` were `ok` (docs/2902). This fix shows the same: in the two force runs of 2026-12-22
both calls threw with the switch off, but would 29624 rose by 1, not 2, so only one of the two hooks was in [inferred; the applied
log of those loads was not kept]. That is why the step read `NOBUG`.
When the owner is at home and the list holds an entry that is not a `Relationship` (exactly the case EA's cast cannot
take), the hook counts `Enemy` and `OldEnemies` over `IMiniRelationship`, the check function's rule, and returns EA's
own progress text (same string key, same arguments). Every other call (no such entry, not at home, no owner) runs EA's
body unchanged.

- No EA tuning value changes; no relationship, wish or challenge state is written.
- It applies to every Sim: it is a crash guard on a read-only text, not a route, teleport, fake or save change.
- With the runtime switch off after load the hook only counts the case (would) and EA's body runs (and throws).

## Counters

| slot | meaning |
|---|---|
| 29624 | would: a list with a MiniRelationship, runtime switch off (EA's body runs and throws) |
| 29625 | wish progress texts counted over IMiniRelationship |
| 29626 | challenge progress texts counted over IMiniRelationship |
| 29627 | errors |

## Forced repro

`enemiescount-force` (tools/harness/repros.json), queue `tools/harness/queues/force-enemiescount-1222.json`, agent step
`enemiescount_force` (`ForceEnemiesCountHandlers.cs`). The step gives the active Sim one `MiniRelationship` (Enemy) to an
id no Sim has (added to its `MiniSimDescription`, or to a bare one put in EA's table when it has none), then calls both
count functions by reflection on bare nodes owned by the active Sim (input number 3), and takes the entry out again.

- off arm (runtime switch off): `verdict: BROKEN`, both calls throw `InvalidCastException`, would 29624 +2.
- on arm: `verdict: FIXED`, both calls return EA's progress text, wish 29625 +1 and challenge 29626 +1.
- both lines end with `hooks in`; `hooks REFUSED` means nothing was tested.
- errors 29627 stay 0. The queue also requires the `settings on` line to name `kEnemiesCount`.

Not covered: a real trip (the step builds the MiniRelationship a trip would leave), and the UI that shows the text.

## Overlap

- Related lead, not built here (stale MiniRelationships): `MiniRelationship`s are only ever added, so a pair that decayed away at
  home after a trip still counts from the travel snapshot, here and in the check functions. That fix belongs in
  `GetMiniRelationships` / `MiniSimDescription.SetMemberFields` and would change which entries this hook counts; this
  fix only stops the throw and counts what EA's list holds. The two can ship in either order.
- No other ts3fixes switch swaps these functions. simler90's core does not patch them (docs/data/mod-method-diff.csv).

## Larger worlds

The hook walks one Sim's relationship list per progress-text refresh, as EA does; nothing scales with the world.
