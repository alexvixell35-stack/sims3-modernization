# 4402. Queue cancel loops run past a shrinking list (cancelindexguard, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `cancelindexguard` (tuning `kCancelIndexGuard`), default ON (crash
guard, behaviour-neutral). Source `mods/ts3fixes/src/CancelIndexGuard.cs`, check `Fixes.CancelIndexGuardCheck run|result`.

## Bug

- [verified, decompiled `Sims3.Gameplay.ActorSystems.InteractionQueue`] `CancelUserDirectedInteractions`,
  `CancelAutonomousInteractions` and `CancelAllInteractions` count an index down from `Count - 1` and call
  `CancelNthInteraction(index)` for each matching entry, reading `mInteractionList[index]` first.
- [verified] `CancelNthInteraction` -> `RemoveInteraction` -> `CleanupInteraction` cancels the entry's linked interaction
  through its `InstanceActor`'s queue, fires the entry's OnFailure callback (situation, carpool and put-down callbacks are
  reachable) and raises `QueueChanged`. If any of these removes a second entry of the same queue, the next index is past
  the end and the indexer throws `ArgumentOutOfRangeException`: the cancel stops half way in a reset, a travel cleanup or a
  situation exit, and the entries below are never cancelled.
- [verified] `CancelNthInteraction` itself indexes without a range check, so a caller holding a stale index (for example
  `ReplaceInteraction`) throws the same way.
- [inferred] the trigger in play is a callback or cross-queue link that cancels another entry of the same Sim.

## Fix

Four swaps, installed only when the switch is on at load. The three loops run EA's loop with a range check before each
index; `CancelNthInteraction` returns when its index is out of range, else runs EA's body. Only an index that no longer
exists is skipped: nothing extra is cancelled, nothing is reordered, and player-queued interactions are cancelled exactly
when EA's code cancels them. With the runtime switch off the hooks keep EA's throw and count `would`.

Scope: all Sims (a crash guard, not a teleport, fake or save change). Unbounded worlds: per-queue work only.

## Counters

| Slot | Meaning |
|------|---------|
| 40020 | stale index skipped, NPC queue |
| 40021 | stale index skipped, household or selected Sim's queue |
| 40022 | errors |
| 40023 | would: switch off, a stale index reached EA's indexer (it throws) |

## Proof status

Forced repro `cancelindexguard-force`, queue `tools/harness/queues/force-cancelindexguard-1222.json`. The agent queues
three Go Here orders on an NPC, links the last two (`LinkedInteractionInstance`, the link `CleanupInteraction` cancels)
and calls EA's `CancelAllInteractions`, off then on. Off: `ArgumentOutOfRangeException`, an entry is left and `would`
40023 rises (BROKEN). On: no throw and `fixed` 40020 rises (FIXED). Errors 40022 at 0. Built from code, not yet run in game.
