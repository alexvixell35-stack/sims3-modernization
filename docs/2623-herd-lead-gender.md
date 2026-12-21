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

## Proof status

Not run in game. Offline: Roslyn build. In game, `HerdLeadGenderCheck run` checks the rows (EA's loop as a mutant:
[colt, mare] gives the colt, [filly, stallion] the stallion, [mare, missing] a throw) and shows the live lead.

Force test:
1. Build a pool of [male foal, adult mare] and clear `mLeadHorseId`.
2. Call `GetLeadHorse`.
3. Add a bogus id to the pool and call it again.

Expected result for step 2: off, the foal; on, the mare. Step 3 must not throw.

Overlap: `petpoolghost` drops stale ids, but only before `RandomRemovePet`; `wildherdmother` (docs/574 §1) is another path.
