# 12324: a cancelled waiting order spoils the running one, second part

2026-12-23, `WaitCancelTwo.cs`, slots 116996-117025, switches `poolkeep` `sparkeep` `pingpongkeep` `boardkeep` `djsocialkeep` `icecreamkeep` `fortuneodds`, all ON (EA bug fixes). Stacked on docs/12323 (`WaitCancel.cs`), which must be merged first. Decompiled and built; NOT RUN in game.

## Rule
The same as in docs/12323, with its helper `WcnSkip`: EA's `Cleanup` is skipped only when the order never started (`InteractionStartedAt` is 0) and another order would lose something. The Cleanup of the class above always runs. In every other case, also after a reset, EA's code runs. `djsocialkeep` has no second order: what is spared there is the wait time that a social nobody heard would start. `fortuneodds` is not about cancelling at all.

| Switch | Slots | What you see without it | EA's Cleanup is skipped when |
|---|---|---|---|
| `poolkeep` | 116996-116998 | You ask the same friend to play pool twice and cancel his second order: he drops out and the game ends for everybody. Or a waiting pool order is cancelled and the cup, gnome and other props of a Sim doing trick shots vanish | the Sim is a player, is not expected again, and another pool order of his is running; or somebody is doing trick shots at the table |
| `sparkeep` | 116999-117001 | A waiting "Spar" is cancelled and the Sim, or the one he wanted to spar with, trains on without gaining skill | one of the two is busy with another order and is gaining Athletic or Martial Arts |
| `pingpongkeep` | 117002-117004 | A second "play" is cancelled during a match: the score display vanishes and the player's place counts as free | the order is a first player's order that has set nothing yet, and either the Sim holds a place that another of his orders will give back, or others are playing |
| `boardkeep` | 117005-117007 | A second practice order is cancelled and the boards vanish before the strike; watchers are no longer called | another practice order is running at the same board breaker |
| `djsocialkeep` | 117008-117010 | You cancel a waiting "Give Track Mix", "Sell Remix Album" or "Talk About DJ Skill", order it again, and the other Sim refuses for 1 Sim hour (shipped value) | the pair has no time noted yet |
| `icecreamkeep` | 117011-117013 | The Sim has paid, a second order at the truck is cancelled, and the ice cream in his hand is destroyed | the order was cancelled while "eat ice cream" is in the queue and something is in the right hand; or another Sim is being served |

## Who frees what
In every row the kept thing belongs to an order that is still there. Its own Cleanup, which has started and so is always EA's, gives it back when it ends, is cancelled, when its Sim is reset, dies, leaves the lot, or when Build/Buy resets him.

- `poolkeep`: the running order takes the Sim out of the players when it ends or is cancelled (`UnregisterSim` in its `Run`, not in its Cleanup); when he is reset the table is reset with him and empties its lists (`PoolTable.DoReset`), as in EA's game; the trick shot order destroys its props. A Sim still on the list of expected players goes through EA's body, else the others would wait for him.
- `sparkeep`: the training or the other match ends its own skill gain and its own "watch" choice. Nothing is held by the waiting order.
- `pingpongkeep`: the use list is left alone only when another ping pong order of the same Sim for this table has a first player noted; that order removes him. The order of a second player, whose place was taken for him in advance, always runs EA's body. The score display is ended by the first player's order.
- `boardkeep`: boards and broadcaster go in the Cleanup of the running practice order.
- `djsocialkeep`: nothing is held. Entries are only a time.
- `icecreamkeep`: the "eat ice cream" order owns the ice cream. The mark that keeps the truck waiting is kept only while another Sim's or his own order at the truck is running; that order clears it.

## fortuneodds [117014-117016]
A Sim with the Loser trait or an unlucky moodlet can't get a good fortune. The "always good fortune" upgrade also takes the neutral one away, so only the bad one is left: always, instead of 1 in 7 without the upgrade (shipped weights good 0.3, neutral 0.6, bad 0.1).
- With the switch such a Sim gets bad and neutral with the weights they have on a machine without the upgrade, read from the game's tuning. No new number.
- Everybody else, and an unlucky Sim who also has a lucky moodlet: EA's own method, as before.
- For the one case the hook does EA's steps itself (draw, moodlet, text, the face of an Insane Sim). It does not touch the upgrade: adding the moodlet can wait, and a save could fall into it.
- EA's text for the upgrade was not read; nothing in the code says that the bad luck is meant as a joke on the Loser trait.

## Limits
- `djsocialkeep`: a social cancelled while the Sim is already walking there has started, so it still counts as done, as in EA's game.
- `poolkeep`: a Sim who never became a player and ends the game of the others (he is cancelled on the way to the table) is the business of `pooljoin` in #1752. The two do not overlap and can be merged in either order.
- `sparkeep`: whether a training activity would set its skill gain again by itself was not checked for each one.

## Left out
- Toy blocks, "Knock Down" broken off by a reset: not as reported. Once the order has done its standard entry, a reset of that Sim also resets the blocks, and `Blocks.DoReset` destroys them, so no tower is left to stand still. Only a reset within the entry animation just before that would leave the mark. It has nothing to do with a cancelled waiting order.
- Fortune cookie machine, Cleanup: only the order's own sound; nothing to fix.

## Mods
simler90's core mod replaces none of the hooked methods (docs/data/mod-method-diff.csv). tiny-ui-fix replaces `OrderIceCream.ShowBuyFoodDialog`, which is not hooked here.

## Counters
would / fixed / errors, three per switch in the order of the table, `fortuneodds` last; 117017-117025 are spare. "would" counts only with the switch off.
