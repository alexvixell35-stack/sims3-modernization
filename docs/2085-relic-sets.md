# 2085: relic collections

Switch `relicsets` (`kRelicSets`, default on). File `RelicSets.cs`. Needs docs/2083 (`handtoolguard`: dead entries of the same list).

A review of EA's relic code after the canopic jar report (docs/2083). All seven were found in the decompiled code; "Test" says what was seen in game.

1. **An unfinished set keeps its moodlet.** A whole set in one room gives Wondrous Collection through a broadcaster on one of its pieces. Only the hand tool ends it (`CollectableRelic.OnHandToolPickup`). A piece that a Sim picks up, or that is stolen, sold or destroyed, leaves it running. Placing another relic does not repair it: `StartBroadcasterIfNecessary` returns before it stops an old one. Now a relic that goes into an inventory or is destroyed, and a placed relic that completes nothing, checks the sets of its kind and ends the unfinished ones.
2. **A relic without data counts as a canopic jar.** A relic made without init parameters, or not yet read while a lot is placed, has type 0 = `ConopicJars` and guid 0. Four jars and that one make "five". In the journal it is a blank entry, "collection completed" comes with four real jars, and the fifth makes 6 of 5. Guid 0 no longer counts in a room, nor in `RegisterCollectableFound`.
3. **A placed house can lose a relic.** `ImportContent` calls `StartBroadcasterIfNecessary`, which reads `LotCurrent` without a check; `Lot.ImportContent` and `Inventory.ImportContent` destroy an object whose import throws. It returns now without a lot. (The other exception on that way, a dead entry in the list, is docs/2083.)
4. **The Historical Hoarder reward misses the relics in tombs.** The higher value is applied where `TreasureComponent` knows the Sim. Relics that lie on a `TreasureSpawnPoint` are made without a Sim. They get it now when they are collected.
5. **Dig sites and tomb chests in a home world.** The treasure rows `GenericDigSite`, `RelicTombLootSmall/Medium/Large/Epic`, `GoldFigurinesCollection` and `Quest_SecretGardenB4_RelicReward` name no culture, so the current world's is used, and only Egypt, China and France have one. The relic is null: the Sim finds nothing, and for a Historical Hoarder the pick throws, because the value of the null is raised before the null check. In a world without a culture the relic is now Egyptian, Chinese or French, by the day, so that the calls of one pick agree. A magic gnome keeps EA's home world version.
6. **A whole set without its moodlet, for good.** The broadcaster starts only when a piece is placed by hand or with a house. When it is lost later (lot clean-up disposes it), or was never made (a placement that threw on a dead entry, docs/2083), the set stands there without the moodlet until somebody lifts a piece and puts it down again. A player reported it with the four gold figurines. Now a world load starts it in every room that has a whole set and no live broadcaster; the log says how many (`relicsets: rooms with a whole set ...`).
7. **A piece that never was in a Sim's inventory is not counted.** `RelicItemComponent.OnAddToInventory` counts a find only when the inventory is a Sim's. A piece that went straight into the family inventory or a chest at home is owned, but the stack says "7 / 9 discovered", the journal lacks it, and "collection complete" does not come. Seen by a player with all nine pieces of the French Tomb set in a chest; the count was right after dragging them into the Sim's inventory. Now such a piece counts when it gets there, for the whole household as EA's own code does it. A world load counts the ones that lie there already.

Not a bug: a room gives one moodlet, for the best of its whole sets (figurines +20, vases +10). Copies of one piece count once.

Seen and left alone: a quest item stays hidden when a pushable statue stands on its spawn point (`TreasureSpawnPoint.PlaceTreasure`); it needs the player to have pushed a statue there.

## Test

In game (Icopolis, a set of five canopic jars in one room, then a home world's dig site):

| case | switch off | switch on |
|---|---|---|
| four jars and one without data | counts as a whole set | does not |
| the fifth jar is real and placed | whole set | whole set |
| a Sim takes the fifth jar | the set still counts, moodlet stays | ended |
| a Historical Hoarder collects a relic from a tomb (value before, after) | 605, 605 | 445, 667 |
| the fifth jar is a new find and goes into the family inventory (kinds found) | 4, then 4 | 4, then 5 |
| the same jar lies there already when the world loads | 4 | 5 |
| 60 finds at `GenericDigSite` for a Historical Hoarder in a home world | 34 `NullReferenceException` in `TreasureInfo.PickTrashRelic`, 0 relics | 0 exceptions, 43 relics |

Bridgeport, five canopic jars in one room, their broadcaster disposed as lot clean-up does it, then saved and loaded (`relicsets-saveload`, 2026-12-27):

| after the load | switch off | switch on |
|---|---|---|
| rooms with a whole set | 1 | 1 |
| broadcaster running | 0 | 1 |
| a Sim beside the set has the moodlet | no | yes |

Not tested: placing a house with a relic set, a robbery.

Repros `relicsets-check` and `relicsets-saveload`.
