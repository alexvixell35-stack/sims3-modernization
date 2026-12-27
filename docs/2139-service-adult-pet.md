# 2139. Police and firefighter pick a grown pet as the household adult (svcadultpet, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `svcadultpet` (tuning `kSvcAdultPet`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/SvcAdultPet.cs`, check `Fixes.SvcAdultPetCheck run|result`
(`SvcAdultPetChecks.cs`), forced repro `svcadultpet-force` (queue `tools/harness/queues/force-svcadultpet-1222.json`).

**Gameplay change, stated plainly:** with the switch on, the police officer talks to (or lectures) a human adult of the
household and the firefighter scolds a human adult, never the dog, cat or horse.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Services.PoliceSituation`] `GetNearestHouseholdAdultSim` asks the active
  household's home lot for every Sim object that `IsHouseholdAdultSim` accepts and returns the one nearest to the
  officer. The predicate: same household as the active Sim, young adult or above, not queued to pass out. Used by
  "Policeman Talk to Sim", "Policeman Express Disappointment", the lecture state and the curfew fallback.
- [verified, decompiled `FirefighterSituation+StartBusinessOrChargeFine`] After a false alarm with no recorded caller,
  `GetSimToScold` picks a random Sim object on the lot that `IsAdultSimFromServiceRequestingLot` accepts: its household
  owns the lot, young adult or above.
- [verified, decompiled `Lot.GetObjects<T>(Predicate<T>)`] The lot query returns every Sim object, animals included. A
  grown dog, cat or horse is a household member and "young adult or above", so both predicates accept it.
- [verified] EA's own `SocialWorkerSituation.IsAdultSimOnLot`, the same kind of predicate, tests `IsHuman`.
- [not checked] whether the police social then plays on the animal or fails its own test. Either way the owner is not
  spoken to: success and failure share one callback and the situation moves on.

In play: after a burglary the dog is often the Sim object nearest to the officer, so the officer walks to the dog for
the talk; after a false fire alarm the firefighter can scold the pet.

## Fix

Both predicates are swapped (static, no yield). Each runs EA's body and then refuses a Sim object that is not human.
With no human adult left, EA's own fallbacks run: the police callers skip the talk on null, the firefighter falls back
to the worker itself. Service NPC behaviour only; no player order is involved. The hooks go in only when the switch is
on at load; flipped off at run time they keep EA's answer and count the case as "would".

## Counters

| slot | meaning |
|---|---|
| 28608 | would: a grown animal accepted, runtime switch off, EA's answer kept |
| 28609 | fixed: animal refused |
| 28610 | errors |
| 28611 | spare |

One count per predicate call, so one pick over a lot with two grown pets counts two.

## Forced repro

`svcadultpet-force` (agent step `svcadultpet_force`, `ForceSvcAdultPetHandlers.cs`): setup takes a grown animal of the
active household (an adult dog made with EA's `GeneticsPet.MakeRandomPet` on the home lot when there is none; removed by
undo); trigger calls `PoliceSituation.IsHouseholdAdultSim` on it and, when it stands on its home lot, the firefighter's
predicate. Off arm: accepted, would 28608 up, verdict BROKEN. On arm: refused, fixed 28609 up, verdict FIXED. Errors 0.
Not run yet.

## Related

- The `Sim.ActiveActor.LotHome` side of `GetNearestHouseholdAdultSim` (which lot is asked) is a separate lead
  (svc-emergency-1221 #2) and is not changed here.
- Lists that are human-only by construction (`Household.Sims`, `Lot.GetSims`) need no such test; this fix is for the two
  pickers that use the all-objects lot query.
