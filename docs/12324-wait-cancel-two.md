# 12324: a cancelled waiting order spoils the running one, second part

2026-12-23, `WaitCancelTwo.cs`, slots 116996-117025, switches `poolkeep` `sparkeep` `pingpongkeep` `boardkeep` `djsocialkeep` `icecreamkeep`, all ON (EA bug fixes). Stacked on docs/12323 (`WaitCancel.cs`), which must be merged first. Decompiled and built; NOT RUN in game.

## Rule
The same as in docs/12323, with its helper `WcnSkip`: EA's `Cleanup` is skipped only when the order never started (`InteractionStartedAt` is 0) and another order would lose something. The Cleanup of the class above always runs. In every other case, also after a reset, EA's code runs. `djsocialkeep` has no second order: what is spared there is the wait time that a social nobody heard would start.

| Switch | Slots | What you see without it | EA's Cleanup is skipped when |
|---|---|---|---|
| `poolkeep` | 116996-116998 | You ask the same friend to play pool twice and cancel his second order: he drops out and the game ends for everybody. Or a waiting pool order is cancelled and the cup, gnome and other props of a Sim doing trick shots vanish | the Sim is a player, is not expected again, and another pool order of his is running; or somebody is doing trick shots at the table |
| `sparkeep` | 116999-117001 | A waiting "Spar" is cancelled and the Sim, or the one he wanted to spar with, trains on without gaining skill | one of the two is busy with another order and is gaining Athletic or Martial Arts |
| `pingpongkeep` | 117002-117004 | A second "play" is cancelled during a match: the score display vanishes and the player's place counts as free | the order is a first player's order that has set nothing yet, and either the Sim holds a place that another of his ping pong or juice pong orders will give back, or others are playing |
| `boardkeep` | 117005-117007 | A second practice order, given before the first Sim had reached the board breaker, is cancelled and the boards vanish before the strike; watchers are no longer called | another practice order is running at the same board breaker; or the Sim is busy with another order and is gaining Athletic or Martial Arts |
| `djsocialkeep` | 117008-117010 | You cancel a waiting "Give Track Mix", "Sell Remix Album" or "Talk About DJ Skill", order it again, and the other Sim refuses for 1 Sim hour (shipped value) | the pair has no time noted yet |
| `icecreamkeep` | 117011-117013 | The Sim has paid, a second order at the truck is cancelled, and the ice cream in his hand is destroyed | the order was cancelled while "eat ice cream" is in the queue and something is in the right hand; or another Sim is being served |

## Who frees what
In every row the kept thing belongs to an order that is still there. Its own Cleanup, which has started and so is always EA's, gives it back when it ends, is cancelled, when its Sim is reset, dies, leaves the lot, or when Build/Buy resets him.

- `poolkeep`: the running order takes the Sim out of the players when it ends or is cancelled (`UnregisterSim` in its `Run`, not in its Cleanup); when he is reset the table is reset with him and empties its lists (`PoolTable.DoReset`), as in EA's game; the trick shot order destroys its props. A Sim still on the list of expected players goes through EA's body, else the others would wait for him.
- `sparkeep`: the training or the other match ends its own skill gain and its own "watch" choice. Nothing is held by the waiting order.
- `pingpongkeep`: the use list is left alone only when another ping pong or juice pong order of the same Sim for this table has a first player noted; that order removes him. The order of a second player, whose place was taken for him in advance, always runs EA's body. The score display is ended by the first player's order.
- `boardkeep`: boards and broadcaster go in the Cleanup of the running practice order.
- `djsocialkeep`: nothing is held. Entries are only a time.
- `icecreamkeep`: the "eat ice cream" order owns the ice cream. The mark that keeps the truck waiting is kept only while another Sim's or his own order at the truck is running; that order clears it.

### Cancel, reset, death, leaving the lot, Build/Buy (followed in EA's code, not run)
- Cancel, death and leaving the lot with orders in the queue: the running order gets an exit reason, leaves its loop and cleans up itself. When all orders are cancelled together EA goes from the last to the first, so the waiting one goes first while the running one is still there to give things back.
- Reset or removal of the Sim: `InteractionQueue.OnReset` first marks the head order as not active. From then on none of the rules finds a running order of his, so EA's bodies run as in EA's game. A table he uses is reset with him.
- Reset of the object (also from Build/Buy): `GameObject.DoReset` empties the use list before it throws out the waiting orders, and the pool table has emptied its game before that. Again EA's bodies run.
- `icecreamkeep`, reset: the Sim's reset lets go of the ice cream before the orders are cleaned up, so EA's body would have found nothing in the hand either.

## Limits
- `pingpongkeep`: a cancelled second juice pong order still frees the place, as in EA's game; the hook is on ping pong only.
- `djsocialkeep`: a social cancelled while the Sim is already walking there has started, so it still counts as done, as in EA's game.
- `poolkeep`: a Sim who never became a player and ends the game of the others (he is cancelled on the way to the table) is the business of `pooljoin` in #1752. The two do not overlap and can be merged in either order.
- `sparkeep`: whether a training activity would set its skill gain again by itself was not checked for each one.

## Left out
- Toy blocks, "Knock Down" broken off by a reset: not as reported. Once the order has done its standard entry, a reset of that Sim also resets the blocks, and `Blocks.DoReset` destroys them, so no tower is left to stand still. Only a reset within the entry animation just before that would leave the mark. It has nothing to do with a cancelled waiting order.
- Fortune cookie machine, Cleanup: only the order's own sound; nothing to fix.
- `fortuneodds` (built, then dropped on 2026-12-23): an unlucky Sim or one with the Loser trait gets only bad fortunes from a machine with the "Always Good Fortune" upgrade. `GetFortuneOutcome` tests for exactly this Sim twice: the upgrade does not take the bad fortune away from him, and it does take the neutral one. It leaves the neutral one only where nothing else would be left. That reads as meant. The only text about the upgrade is its name, the tuning comments say nothing about unlucky Sims, so there is no evidence against it.

## Mods
simler90's core mod replaces none of the hooked methods (docs/data/mod-method-diff.csv). tiny-ui-fix replaces `OrderIceCream.ShowBuyFoodDialog`, which is not hooked here.

## Counters
would / fixed / errors, three per switch in the order of the table; 117014-117025 are spare. "would" counts only with the switch off.

## Forced repros
`<switch>-force` in `tools/harness/repros.json`, one queue: `force-waitcancel2-1223` (six jobs). Agent commands in `ForceWaitCancelTwoHandlers.cs`. Off arm BROKEN (would +1), on arm FIXED (fixed +1). Control in both arms: the running order is cancelled too and EA's clean-up must work. `poolkeep` and `icecreamkeep` run two cases each and count 2; `djsocialkeep` counts 3.
- `poolkeep` needs `pooljoin` (#1752) off in the build, else that one repairs part of the off arm.
- `boardkeep-force` and `djsocialkeep-force` are SIMULATED: EA's clean-up of the waiting order is called directly, nothing goes through the queue. In job `r42-big01` EA's queue had refused both orders: a board breaker in use takes no second order (so the waiting one must have been given earlier), and most likely the test Sim had no DJ skill.
- Set by hand: the board, the call to watchers and the running order in `boardkeep-force`, the start time in the control of the DJ socials, the place of the truck on a lot. Our own numbers, tests only: distances 5 to 15 m, 5 Sim minutes of watching.
- Not covered: juice pong, sparring with a Sim who trains the other way round, death, leaving the lot, Build/Buy.
