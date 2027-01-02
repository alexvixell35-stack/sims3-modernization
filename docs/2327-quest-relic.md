# 2327. The relic of an adventure: a full quest chest, and a Sim who goes home early

Code: `mods/ts3fixes/src/QuestRelic.cs`. Two switches, on by default. Both faults are in the game's own code. The fix keeps nothing of its own: it
only puts the game's objects into the game's saved chest list.

## `questchest`: the relic that is not in the chest

A quest that hides a relic puts it into its chest with `TreasureComponent.PlaceAdventureTreasure`. That call refuses when something is in the chest
already, and nobody reads its answer. The new relic then lies nowhere. The chest gives the old one, which the quest does not accept. 31 quest steps of
World Adventures use such a chest. The chest still holds a relic when

- the Sim went home without opening it and cancelled the quest there: only a cancel in the vacation world empties the chest,
- another Sim of the household has the same quest and has not opened the chest yet.

The other way round, a quest that ends (done, failed, cancelled) empties its chest completely, also of another Sim's relic.

The fix puts the new relic beside the old one. A quest that ends takes only its own relic out. A Sim who opens the chest and has a relic of their own in it
gets that one; the others stay. Without one of their own the Sim takes everything, as in the game, and can hand it over.

## `questearly`: the item of a Sim who went home early

When one Sim leaves a trip early, the game stores the quests for the way back. Then the Sim leaves the household, and that cancels every open quest: the
relic in the chest and the key or letter in the pocket are destroyed. At the end of the trip the quest comes back, without its item. It then also counts
as lost as soon as any object in the world is destroyed. A quest without a deadline does not even get that far: its stored deadline is 0, which the game
reads as long past, and the quest fails on the spot (simler90's core repairs this part).

The fix leaves the item alone when a quest is cancelled for this reason, and stores "no deadline" as one that never comes. A quest that comes back takes
the item from the Sim's pocket, then the relic in its chest. The game takes the first object marked with the quest, which can be the relic of another Sim
with the same quest.

## Limits

- A relic that an earlier version already destroyed does not come back. Cancel the quest and take it again.
- An old relic stays in the chest until a Sim without one of their own opens it.
- Dig sites (`TreasureSpawnPoint`) are left as they are.

## Test

`questrelic-force`, Steam 1.67, Bridgeport and a trip to Egypt, simler90's core and NRaas mods loaded, one start of the game.

| | off | on |
|---|---|---|
| the same quest a second time, the old relic still in the chest | the new relic is nowhere, the Sim gets the old one | the Sim gets the new one, the old one stays |
| two Sims have the quest | one relic for both | each gets their own |
| the second Sim cancels the quest | the first Sim's relic is gone | it stays |
| one Sim alone cancels | the chest is empty | the chest is empty |
| a Sim goes home early with the quest item in the pocket | the item is destroyed | the item is there and the quest knows it |
| a Sim goes home early, the relic still in the chest | the relic is destroyed | the relic is there and the quest knows it |

The chest is opened through the game's own call, without the walk. The early departure is the game's own order. For the end of the trip
the test puts both Sims back into the household, where the game restores the quests.

Not run: the way through the tomb to the chest, a whole trip with two returns, China and France, a game without Traveler, EA 1.69.
