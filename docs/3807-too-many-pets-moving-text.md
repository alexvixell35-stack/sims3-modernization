# 3807. Moving check shows the plain too-many-pets text (hhpetmsg, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhpetmsg` (tuning `kHhPetMsg`), default ON (EA intent; message
only). Source `mods/ts3fixes/src/HhPetMsg.cs`, result line `Fixes.HhPetMsgResult result`.

## What EA does

- [verified, decompiled] `Household.IsValidHousehold(IEnumerable<ISimDescription>, out string)` (the move check in
  `GameEntryMovingModel`) counts humans, pets and pregnant ones. The human branch picks `TooManySims` when `humans > 8`,
  else `TooManySims_Pregnant`. The pet branch (`pets + pregnant pets > 6`) copies that test as `if (num > 8)` (humans),
  and is only reached with humans <= 8, so it always shows `TooManyPets_Pregnant`; the plain `TooManyPets` text is never
  shown, even with 7 pets and no pregnancy.

## Fix

- In the pet branch the text follows `pets > 6`, as the human branch follows `humans > 8`. The verdict (valid or not)
  stays EA's; only the text changes.

## Counters

| Slot | Meaning |
|------|---------|
| 36470 | would: pregnancy text for a plain pet overflow (switch off) |
| 36471 | fixed: plain text given |
| 36472 | errors |

## Proof status

Forced repro `hhpetmsg-force`, queue `tools/harness/queues/force-hhpetmsg-1222.json`: EA's `IsValidHousehold` for the
selected Sim plus 7 cat descriptions (`GeneticsPet.MakeRandomPet`, in no household, disposed after). Off must give the
pregnancy text (would 36470), on the plain text (fixed 36471), errors 0. Built from code, not yet run in game.
