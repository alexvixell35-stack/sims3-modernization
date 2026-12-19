# 2144: juice pong leaves the partner on the table's use list (juicepongslave)

2026-12-19. Static only: decompiled code and ilspycmd (`PingPongTable.PlayJuicePong`, `PingPongTable.PlayPingPong`, `InteractionQueue`). Built, not run in game.

## The bug [verified, decompiled + ilspycmd]

When the master's `PlayJuicePong.Run` starts, it does this in order:

1. It puts `Master` and `Slave` on the table's use list (`AddToUseList`).
2. It creates the partner's linked `PlayJuicePong` only inside `if (isMaster && !Actor.HasExitReason())`.
3. It queues that interaction with `Slave.InteractionQueue.AddNext(...)` and ignores the result.

Each interaction's `Cleanup` removes only its own `Actor` from the use list. A partner interaction that is queued and later cancelled still runs its `Cleanup` (`InteractionQueue` cancel path), so that case is fine.

Two paths leave the partner on the list with no interaction that will ever remove it:

- The master already has an exit reason at step 2, for example when the player cancels at once.
- `AddNext` refuses the partner's interaction.

Then the table's `InUse` stays true. Both juice pong and ping pong `Test` grey out "table in use" for every other Sim until the table or the partner is reset.

EA's own `PlayPingPong.Run` on the same table checks `AddNext` and calls `RemoveFromUseList(mSimY)` when it fails, so leaving the partner is not intended.

## Fix: `juicepongslave` (off)

- A hook runs after the master's `PlayJuicePong.Cleanup`.
- If the partner is still on the table's use list and none of the partner's queued or running interactions targets this table, EA's `RemoveFromUseList(Slave)` takes the partner off.
- A partner interaction that is still live is left alone and cleans up after itself as EA does.
- Nothing is moved or saved. It is an EA bug fix for every Sim.
- Counters:
  - [10754] partners removed;
  - [10755] errors (EA's `Cleanup` still runs).
- Checks: `Ts3Fixes.Fixes.JuicePongSlaveCheck`, repro `juicepongslave-check`, and offline `tools/selftest/juicepongslave`.

## Overlap

- `flagwait` (`FlagWait.cs`) and `emptypick2` hook `PlayPingPong.Run`, not juice pong.
- No NRaas, simler90 or zoezoe code is used.

## Repro

1. Order Play Juice Pong with a partner and cancel it on the first frame, or pick a partner whose queue refuses the interaction.
2. Off: the table stays "in use" for other Sims.
3. On: `removed` +1, and the table is free.
