# 2622. A neighbour litter restarts its lifetime on every load (litteralarm, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `litteralarm` (tuning `kLitterAlarm`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/LitterAlarm.cs`, check `Fixes.LitterAlarmCheck run|result`.

## EA's defect

- [verified, decompiled `PetAdoption`; extracted tuning] `sNeighborAdoption` is a `[PersistableStatic]`, so the litter is
  saved. Its lifetime is `kNeighborLitterRemoveDays`: 5 in code, 3 in the shipped tuning, with the tuning comment "How long
  the litter will exist in the neighborhood".
- [verified] The removal alarm is `AlarmType.NeverPersisted`. `PetAdoption.Startup` (every world load) starts it again with
  the full lifetime whenever a litter exists. The adding alarm starts only from the removal (`NeighborPetRemoveCallBack`).
- Effect in play [inferred from code]: a litter is removed only after 3 sim days in one session. A player whose sessions
  are shorter keeps it for good. The puppies or kittens, and the adult "mom" EA made for the litter, stay in that
  household and grow up there, and no new litter is ever offered.

## Fix

A swap of `PetAdoption.Startup`. After EA's body, when EA started the removal alarm for a saved litter, the alarm is moved
to the time left of the litter's lifetime:
- It uses EA's own callback, name, type (NeverPersisted) and owner (`Household.PetHousehold`).
- The time is `Max(1 sim hour, kNeighborLitterRemoveDays - elapsed)`. The 1-hour floor means a litter past its time goes
  soon after the load, not during it.

Where `elapsed` comes from:
- [verified, decompiled `SimDescription`] Every `SimDescription` sets `LastMakeoverReceivedUserDirected` to "now minus 4
  weeks" when it is made (a field initializer). It is a public field of a `[Persistable]` class, so it is saved.
- Only Styling's makeover writes it later, and that targets humans.
- The litter is made by `MakePetDescendant` in the same `NeighborPetAddCallBack` call that starts the first removal alarm.
- So `elapsed` = days since that stamp minus 4 weeks. The newest member counts, so the litter is never removed early.
- If any stamp lies in the future, or there is no member, EA's full time stays. If the field were not restored on load,
  `elapsed` would be about 0, which is EA's behavior.

The lead first suggested the litter's `AgingYearsSinceLastAgeTransition`. That does not work: new Sims start with a random
offset of up to `kPercentCasOffset` (28 %) of the stage (`AgingManager.GetStaggeredSimAge`).

Scope: NPC households (the litter's). Nothing new is saved.

## Counters

| Slot | Meaning |
|------|---------|
| 13820 | removal alarm moved to the time left |
| 13821 | EA's alarm kept (fresh litter or no usable stamp) |
| 13822 | errors (EA's alarm stays) |
| 14460 | would: switch off, EA restarted the full removal time for a litter already partly through it |

## Proof status

Not run in game. Offline: Roslyn build. In game, `LitterAlarmCheck run` checks the pure rows and shows the litter's age
and the alarm's time left.

Forced repro `litteralarm-force`, queue `tools/harness/queues/force-litteralarm-1221.json`. The agent step
`litteralarm_force` makes a litter, stamps it 2 days old, clears the alarm as a load does and calls EA's `Startup`.
Off: the full life again and `litteralarm_would` (14460) counts. On: about 2 days less and `litteralarm_fixed` (13820)
counts. Errors (13822) stay 0. Built from code, not yet run in game.

Overlap: `littercap` (docs/572 §15) hooks `PetAdoption.CanAddPetInHouse`, which is a different method. NRaas Overwatch's
pet adoption clean-up only stops or cleans adoptions.
