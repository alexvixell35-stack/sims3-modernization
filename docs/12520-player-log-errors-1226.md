# 12520: two script errors from a player's log

Decompiled, built, not run in game. `fightslotlost` and `toddlercareempty`, both default ON (EA bugs). Code and check `PlayerLogs1226.cs`, counters 120421-120427. No tuning value of EA changes. simler90's core changes neither method (docs/data/mod-method-diff.csv).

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

## Not fixed: a pet at the water taxi

- Log, three times: `NotSupportedException` "Attempting to yield in a non-yielding context!" in `GameObject.FadeOut`, from `GetInBoatRouteAction.PerformAction`. Each time a puppy or kitten on its own way home (`GoHome`).
- Our hooks are on the stack, but as plain calls: no delegate, no `Invoke`, and none of them calls EA's body from a `finally` [verified, source]. Those are the ways a managed hook could forbid the wait.
- The interpreter's reason (docs/537 §40: task not yieldable, a `finally` running, a constructor) is not in the script error. The `yieldrefuse:` line of ts3native.log has it; the log of those sessions was gone. Without it the cause is open, ts3native not ruled out.
- Next time: keep ts3native.log before the game is started again.

## Proof

Queue `playerlogs-1226`, repros `fightslotlost-force` and `toddlercareempty-force`, simulated: EA's own method on prepared values, off and on, with a control.
