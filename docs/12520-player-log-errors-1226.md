# 12520: three script errors from a player's log

Decompiled, built, not run in game. `fightslotlost` and `toddlercareempty` (EA bugs) and `trippassreset` (our bug), all default ON. Code and check `PlayerLogs1226.cs`, counters 120421-120427; `TripResetPass.cs`, 120428-120429. No tuning value of EA changes. simler90's core changes neither method (docs/data/mod-method-diff.csv).

## fightslotlost

- Log: `IndexOutOfRangeException` in `SnowWaterFightWait.IdleLoop` at the write to `PlayerSlots`.
- EA: `GetCurrentSlotOfPlayer` answers -1 for a player without a place; `IdleLoop` writes `PlayerSlots[-1]` [verified].
- How he loses the place [inferred]: a move is planned to a free neighbouring place, a joiner gets that place meanwhile (`GetGoodSlotToJoin` does not look at the planned moves), and the move writes over him.
- Now both are dropped: a move without a place and a move onto a place somebody else holds. The player stays where he is. `fightorphanwait` ends the wait of a player without a place.
- Left: a place taken while the step to the side is being animated is still written over.

## toddlercareempty

- Log: `ArgumentOutOfRangeException` in `InteractionQueue.InsertBabyOrToddlerTransition`, called by `TryLocalToddlerCareRules`; the Sim was carrying a child and had no order left.
- EA reads `mInteractionList[0]` and asks for null afterwards. `ProcessOneInteraction` had checked the list, so it got empty in between.
- When [inferred]: on this path a route is planned first. In EA's game that is one step. With ts3native's route planning in the background (`JobYield`) the Sim waits there, and an order can be cancelled meanwhile. So our own option may well open the gap; the log does not say.
- Now the step is dropped with the order it was for. `ProcessOneInteraction` asks for an empty list right after and ends as after any cancelled order.

## trippassreset: a pet at the water taxi (our bug)

- Log, three times: `NotSupportedException` "Attempting to yield in a non-yielding context!" in `GameObject.FadeOut`, from `GetInBoatRouteAction.PerformAction`. Each time a puppy or kitten of a town household on its own way home (`GoHome`).
- When the game resets a sleeping Sim, `ScriptHost_RunTask` (`0xD7F000`) wakes the task with a `ResetException` and clears its may-wait flag `state+0x148` (`0xD7F03D`-`0xD7F059`) [verified, disassembly]. The order is meant to unwind.
- `petlonghome` (ON in the package, NPC pets only) runs before EA's `GoHome.Run`. Its spot search waits for the route worker, inside a `catch (Exception)`. That catch ate the reset, EA's order went on, and EA's next wait threw [verified, source]. The fade is the first such wait at the taxi.
- That these three pets were reset in that wait is [inferred]: it fits the pets-only pattern and every frame of the log. Who reset them is not in the log. The interpreter's 64-frame limit (docs/873) is ruled out: 17 frames.
- Now the reset goes on to the game. The same catch stood in three more places with a route search: `rhoutside`, `visitwalkfinish` and the event crowd route (`EventRouteRetry.cs`). Same switch `kTripPassReset`, default ON.
- A fifth place, without a route search: the exit animation that `prankditchempty` (`Batch582Logic.cs`, `Exit()`) plays when a doorbell prank finds nobody home. It waits inside a `catch (Exception)` too, so it now passes a reset on under the same switch. Read in the source; no forced test for this place.
- Not changed: EA's boarding. A pet that is not reset fades and boards as before.

## Proof

Queue `playerlogs-1226`, repros `fightslotlost-force`, `toddlercareempty-force` and `petwatertaxi-force`, simulated: EA's own method on prepared values, off and on, with a control. The fight test asks for the animation of the step but doesn't wait for it: the test Sim stands in no fight, and the wait stopped with an error before EA's write to the places (first game run, 2026-12-26).
