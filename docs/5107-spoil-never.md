# 5107. Never-spoils fridge keeps a force-spoiled plate as it is (spoilnever)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, tuning and decompiled PreparedFood, SharedFridgeInventory, MagicWand]
- The Fridge of Infinite Freshness (`FridgeReward`) has `SpoilageMultiplier` -1. `UpdateFridgeSpoilageMultiplier` lets -1 win over every other fridge on the lot.
- EA's own handling of a negative multiplier (`UpdateSpoilageTime`, `UpdateSpoilageTimeFromFridge`): the spoil alarm is removed and the time left kept in `mSpoilageTimeLeft`, restored when the plate leaves.
- `ForceSpoil` (the spoil alarm, and the wand restoration spell's epic failure, which force-spoils every unspoiled plate in the fridge inventory) advances one stage, then re-arms the alarm at `BaseTimeToNextSpoilageStage * GetFridgeSpoilageMultiplier()` hours with no sign check: -8 h.
- The alarm is then already due and fires on its next pass, which spoils one more stage and re-arms again. The plate runs to Horrifying within a few ticks, in a fridge that should keep it as it is.

## Fix (spoilnever, ON: logic fix, user rule 12-22)
- After EA's `ForceSpoil` (stage change, VFX and fridge bookkeeping unchanged), a plate in a fridge inventory with a negative multiplier gets EA's own negative-multiplier handling: alarm removed, time to the next stage kept in `mSpoilageTimeLeft` (EA restores it when the plate is taken out).
- The forced stage itself stays, as in EA. Object state only: all households.
- Chains with spoilbroadcast (docs/615), which swaps the same method. The hook goes in only when the switch is on at load.

## Counters 44270-44272
| Slot | Meaning |
|---|---|
| 44270 | re-armed alarms parked |
| 44271 | negative re-arms left running (switch off) |
| 44272 | errors |

## Proof
- Forced repro `spoilnever-force`, queue `force-spoilnever-1222.json`.
- A single serving made for the check goes in the fridge inventory of a household with a home lot (NPC first); that inventory's multiplier is set to -1 for the call; EA's `ForceSpoil` runs once and the plate's alarm is read. The plate is then removed and destroyed and the multiplier put back.
- Not yet run in game.
