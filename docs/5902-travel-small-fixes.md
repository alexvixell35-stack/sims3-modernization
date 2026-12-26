# 5902: relicsetbonus and vachomelots, two small World Adventures fixes (2026-12-22)

Built from decompiled code, not yet run in game. Both switches default ON. Counters 49020-49025.

## 1. relicsetbonus (`kRelicSetBonus`): a broken-up relic collection loses its room bonus

Cause [verified, decompiled `CollectableRelic`]: a room with every piece of a collection gets a broadcaster on one piece. It gives each Sim in the room the Wondrous Collection moodlet, repeats every 10 sim minutes and has no end time. EA counts the set again only in `OnHandToolPickup` and `OnHandToolPlacement`. A piece a Sim takes (`PickupRelic`) leaves the broadcaster running on its own piece, so the room keeps the bonus of a complete collection for good, across saves. (If the Sim takes the broadcasting piece, the lot's reaction clean-up ends it.)

Fix: each time the moodlet is about to be given, the set in the broadcaster's room is counted by EA's rule. Incomplete: EA's `StopBroadcasterInRoom`, which also takes the moodlet back, then EA's `StartBroadcasterIfNecessary`, so another complete set in the room still counts. If the room list does not hold the broadcasting piece itself, EA's answer stands.

Counters: 49020 would, 49021 fixed, 49022 errors. Check: `Fixes.RelicSetBonusCheck run|result`.

Not a bug: dead entries in the static broadcaster list. `ReactionBroadcaster.Dispose` keeps the object reference when the piece is off-lot, so `StopBroadcasterInRoom` finds no null, and the entry goes when the piece is placed again or destroyed.

## 2. vachomelots (`kVacHomeLots`): the owned homes are read once

Cause [verified, decompiled]: `RealEstateManager.GetPurchaseableLots` calls `IsVacationLotOwned` for each vacation lot for sale, and that builds a new list of the household's vacation homes each time. The phone's and computer's "buy vacation home" tests run the loop on every pie menu in a vacation or future world.

Fix: EA's loop and tests with the owned homes read once. Same lots, same order. The gain is small (allocations only).

Counters: 49023 would (extra lists EA built), 49024 fixed (lists saved), 49025 errors. Check: `Fixes.VacHomeLotsCheck run|result`.

Follow-up, not done: `Lot.IsOwned` makes the same list per lot on a map-tag refresh. `IsVacationLotOwned` is in the off-thread autonomy closure (`AutShadowLists.cs`), so swapping it for a small gain is not worth the risk.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## 3. Forced repros

Queue `tools/harness/queues/force-travelsmall1222-1222.json`:
- `relicsetbonus-force` (agent step `relicset_force`): a complete collection at the selected Sim, EA starts the bonus, one piece goes to the inventory. Off: bonus runs and the moodlet is given (BROKEN). On: the bonus ends (FIXED).
- `vachomelots-force` (agent step `vachomelots_force`): up to 8 empty lots read as vacation lots, one as owned, for the call only. The result must equal EA's per-lot test in both arms.

## 4. Other leads looked at, no change

- Build/Buy on the future base camp: EA blocks it only for `kEP1_BaseCamp`. The required lot objects (`Lot.EnsureLotObjects`) give the future base camp a mailbox and no post box, the reverse of the World Adventures one, so EA treats it as a different kind of home and the missing block can be deliberate. The post box paths (`FindPostBox`, `PlaceSimsOnSafeSpots`, `FindRouteDestinationGameObject`) are right for a lot that has none.
- `PositionSimInSafeSpotAtVacationWorld`'s second call: `AttemptToPutInSafeLocation` keeps the Sim's position when it is already safe on its home lot, so the front-door spot is not thrown away, and the call is needed to add the Sim to the world and show it.
