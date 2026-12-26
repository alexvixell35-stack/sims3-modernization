# 3808. Look-after-baby motive removed when the last baby or toddler leaves (hhbabymotive, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhbabymotive` (tuning `kHhBabyMotive`), default ON (EA intent).
Source `mods/ts3fixes/src/HhBabyMotive.cs`, result line `Fixes.HhBabyMotiveResult result`.

## What EA does

- [verified, decompiled `Household`] `Add` ends with `UpdateMotivesToLookAfterBabiesAndToddlers()` and
  `UpdateMotivesToLookAfterPets()`. The private `Remove(SimDescription, bool)`, behind `Remove`,
  `RemoveSimKeepHousehold` and `RemoveSim` (moves out, the social worker taking a child, deaths that leave the
  household), ends with `UpdateMotivesToLookAfterPets()` only.
- So when the last baby or toddler leaves, every teen and adult keeps the `LookAfterBabyOrToddler` motive until
  something else calls the update: a Sim made again (`Sim` init, `Motives` creation), aging, or a load.

## Fix

- After EA's `Remove`, EA's `UpdateMotivesToLookAfterBabiesAndToddlers` runs when it would change something (no baby or
  toddler left in the household and a member still has the motive), the same call `Add` makes. Special households are
  skipped as EA's update skips them.

## Counters

| Slot | Meaning |
|------|---------|
| 36480 | would: motive left after the last baby or toddler left (switch off) |
| 36481 | fixed: EA's update run |
| 36482 | errors |

## Proof status

Forced repro `hhbabymotive-force`, queue `tools/harness/queues/force-hhbabymotive-1222.json`: a household made with EA's
`Household.Create`, one NPC adult moved in, a toddler description added with EA's `Add` (the adult gets the motive),
then EA's `RemoveSimKeepHousehold` of the toddler. Off must leave the motive (would 36480), on remove it (fixed 36481),
errors 0. Built from code, not yet run in game.
