# 2623. The wild herd lead is picked on the wrong horse's gender, and a stale id throws (herdleadgender, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `herdleadgender` (tuning `kHerdLeadGender`), default ON because it
restores EA's intended behavior and guards a throw. Source `mods/ts3fixes/src/HerdLeadGender.cs`, check
`Fixes.HerdLeadGenderCheck run|result`.

## EA's defect

- [verified, decompiled `WildHorsePool.GetLeadHorse`] With no lead yet (`mLeadHorseId` 0), EA walks the pool ids. It
  replaces the pick when `pick.Age < candidate.Age && pick.IsFemale`. That tests the CURRENT pick's gender, not the
  candidate's. Results:
  - A stallion or colt first in the list is never replaced.
  - An older stallion replaces a mare.
- [verified, `WildHorseCreator`] EA's other code wants an adult mare as lead. `DecideGender` makes new wild horses Female
  while the lead is null or not female. `DecideAge` makes them Adult while the lead is not adult.
- `mLeadHorseId` is kept until `RemovePet` drops that horse. Until then:
  - a colt can lead the herd (the herd alarm routes the others after the lead);
  - new wild horses keep spawning adult and female.
- A pool id with no description in `PetHousehold` (the stale ids that `petpoolghost` also meets) has two effects:
  - it makes `candidate.Age` throw once a pick exists, and the herd alarm dies for the session;
  - picked or kept as lead, it makes `GetLeadHorse` return null forever, so the herd alarm returns at once.

## Fix

A swap of `WildHorsePool.GetLeadHorse`. Before EA's body runs, the lead is picked again when there is no lead, or when the
stored id no longer resolves:
- The pick is the oldest female (EA's `Age` order), else the oldest horse.
- Ids without a description are skipped.
- Ties keep the first, as EA does.

EA's body then returns that lead. A lead that is alive is never changed, so a wrong lead already in a save stays until EA
drops it.

This changes which horse EA's own herd code follows; it changes no routing code. `wildhorsegender` reads the lead through
the same method.

## Counters

| Slot | Meaning |
|------|---------|
| 13830 | lead picked other than EA's pick |
| 13831 | stale pool ids skipped, or a stale lead picked again |
| 13832 | errors (EA's method runs) |
| 14470 | would: switch off, EA picks another lead than the fix would (or keeps a stale lead) |

## Proof status

Not run in game. Offline: Roslyn build. In game, `HerdLeadGenderCheck run` checks the rows (EA's loop as a mutant:
[colt, mare] gives the colt, [filly, stallion] the stallion, [mare, missing] a throw) and shows the live lead.

Forced repro `herdleadgender-force`, queue `tools/harness/queues/force-herdleadgender-1221.json`. The agent step
`herdleadgender_force` builds a test-only pool [male, female] with no lead and calls EA's `GetLeadHorse`.
Off: the male leads and `herdleadgender_would` (14470) counts. On: the female leads and `herdleadgender_fixed` (13830)
counts. Errors (13832) stay 0. The stale-id case is covered by the check rows only. Built from code, not yet run in game.

Overlap: `petpoolghost` drops stale ids, but only before `RandomRemovePet`; `wildherdmother` (docs/574 §1) is another path.
