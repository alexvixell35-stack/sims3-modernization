# 5105. Give Gift availability test without inventory copies (giftexistfast)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Cost [verified, decompiled Sim.GiveGift.Definition]
- `DoesGiftForTargetSimExist` allocates an unused `List<GameObject>`, then `FindAll<GameObject>(checkInUse: true)` on the Sim's inventory and on the family inventory (full copies: hundreds of items in a large family inventory).
- It runs `CanObjectBeGivenAsGift` (up to four native calls plus `target.Inventory.CanAdd`) on each item until one passes.
- It runs per target Sim each time the social menu is built (the social is not autonomous).

## Fix (giftexistfast, ON: performance, user rule 12-22)
- EA's `Inventory.Find` with the same test (`CanObjectBeGivenAsGift`, Sim inventory first, then the family inventory): it stops at the first giftable item and copies nothing.
- Same answer, except: `Find` skips in-use items, `FindAll` also skips items of a stack marked in use as a whole (rare; such items mostly fail `CanObjectBeGivenAsGift`'s own in-use test anyway).
- A missing household gives false instead of EA's `NullReferenceException`.
- All Sims. The hook goes in only when the switch is on at load.

## Counters 44250-44252
| Slot | Meaning |
|---|---|
| 44250 | tests answered by the early-exit scan |
| 44251 | tests where EA's copying scan ran (switch off) |
| 44252 | errors (EA's method then runs) |

## Proof
- Forced repro `giftexistfast-force`, queue `force-giftexistfast-1222.json`.
- The active Sim and another Sim: EA's `DoesGiftForTargetSimExist`, timed, with the answer compared to EA's picker list (`GetPossibleGiftsForSim` non-empty).
- Not yet run in game.
