# 5103. Give Gift "already owns it" check with no home lot (giftownednohome)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled Sim.GiveGift]
- `DoesSimAlreadyOwnObject` scans the Sim's inventory and the family inventory (`FindAll` copies), then `s.LotHome.GetObjects<GameObject>()` with no null check.
- `CalculateAcceptReject` (the GiveGiftAccept ProcTest) calls it for a target with the Spoiled buff once the `kChanceSpoiledRejectBecauseAlreadyHave` roll passes; `DoAcceptReject` calls it again for the notice.
- A Spoiled Sim with no home lot (a townie, a moved-out household) throws `NullReferenceException` inside social rule evaluation, so the Give Gift social fails.

## Fix (giftownednohome, ON: crash fix, user rule 12-22)
- The same three checks; the lot scan only when there is a home lot (none: not owned there).
- The inventory scans use EA's `Inventory.Find` with the same resource-key test (stops at the first match, no list copy).
- Read-only: all Sims. The hook goes in only when the switch is on at load.

## Counters 44230-44233
| Slot | Meaning |
|---|---|
| 44230 | checks answered with no home lot (switch on) |
| 44231 | checks with no home lot where EA throws (switch off) |
| 44232 | errors |
| 44233 | checks with a home lot (early-exit scans) |

## Proof
- Forced repro `giftownednohome-force`, queue `force-giftownednohome-1222.json`.
- An instantiated human Sim with no home lot and an object near it; EA's private `DoesSimAlreadyOwnObject` is called by reflection, as the Spoiled branch calls it.
- Not yet run in game.
