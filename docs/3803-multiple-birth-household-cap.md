# 3803. Multiple births no longer cut one short of the 10-member cap (hhbirthcap, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhbirthcap` (tuning `kHhBirthCap`), default ON (EA intent; no cap
changed). Source `mods/ts3fixes/src/HhBirthCap.cs`, result line `Fixes.HhBirthCapResult result`.

## What EA does

- [verified, decompiled] `Household.GetAllowableNumChildren(desc, desired, simCount, petCount)` is called only by
  `Pregnancy.GetNumForBirth` and `PetPregnancy.GetNumForBirth`. Every caller passes counts that include the pregnancy (the
  pregnant member counts 2): `GetNumberOfSimsAndPets(includePregnancyInCount: true)` in `HaveBabyHome` /
  `PetPregnancy`, `MiniSimDescription.Num*MemberIncludingPregnant` for births while away.
- Its species tests subtract that placeholder: `desired + simCount - 1 > 8`, `desired + petCount - 1 > 6`.
- Its total test does not: `simCount + petCount + desired > 10`. A household of 8 with one pregnant (counts 9) gets 1
  baby when twins were rolled, though 8 + 2 = 10 is EA's cap; a pet litter the same.

## Fix

- The total test subtracts the placeholder too (`simCount + petCount - 1 + desired > 10`), as the species tests do.
  Everything else stays EA's: the 8 / 6 / 10 literals, the minimum of one baby, the number wanted (traits, the random roll).
- The result is never above what EA's own species and total caps allow for the real members.

## Counters

| Slot | Meaning |
|------|---------|
| 36430 | would: EA cut a birth below the cap (switch off, EA's number kept) |
| 36431 | fixed: the birth gets what the cap allows |
| 36432 | errors |

## Proof status

Forced repro `hhbirthcap-force`, queue `tools/harness/queues/force-hhbirthcap-1222.json`: EA's
`GetAllowableNumChildren(desc, 2, 6, 3)` (twins, 8 members with one pregnant, counted as `HaveBabyHome` counts). Off must
give 1 (would 36430), on 2 (fixed 36431), errors 0. A real birth is not forced (pregnancy, random twins). Built from
code, not yet run in game.
