# 2544. Wedding ceremony states that skip base.CleanUp() (weddingstatecleanup, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `weddingstatecleanup` (tuning `kWeddingStateCleanup`), **default ON**: it restores EA's intended behavior (the base `Situation.CleanUp` steps EA's overrides skipped). Source
`mods/ts3fixes/src/WeddingStateCleanup.cs`, check `Fixes.WeddingStateCleanupCheck run|result`
(`WeddingStateCleanupChecks.cs`).

## Cause

- [verified, decompiled `Sims3.Gameplay.Situations.WeddingCeremony`] `RouteToWeddingArch.CleanUp` and `GatherRound.CleanUp`
  override `Situation.CleanUp` and never call `base.CleanUp()`. A census of EA's `protected override void CleanUp()` bodies
  finds only four with neither `base.CleanUp()` nor `Exit()`: these two, `BonehildaSituation.Working` and
  `PerformerSituation.ShowSituation`. It is an oversight, not a pattern.
- [verified, `Situation.CleanUp`] the base clears the forced interactions (`ClearSituationSpecificInteractions`, which calls
  `ClearCallbacks()` on each forced `InteractionObjectPair` and drops situation-specific entries on Sim targets) and
  unsubscribes the state from `LoadSaveManager.ObjectGroupsPostLoad`.
- [verified] `RouteToWeddingArch.Init` forces `WeddingArch.RouteToWeddingArchSlot` on both partners with `OnRouteFailed` as
  the failure callback; `OnRouteFailed` calls `Parent.Exit()`. `RouteToWeddingArchSlot.Run` returns false when the partner
  has `UserCanceled` after its idle loop. With the callback never cleared, a late failure of that interaction after the
  ceremony has moved on (to `ExchangeRings`, or to `CallOut` through `weddingarchkeep`) runs the dead state's callback and
  ends the wedding: no rings, the couple stays engaged [inferred: the timing window is narrow].
- [verified] `GatherRound.Init` forces `GatherRoundInteraction` on the audience with the ring receiver as target; its
  situation-specific entries on the receiver are never removed. Each wedding also leaves both states on the static
  `ObjectGroupsPostLoad` event until the next load.

## Fix

After EA's `CleanUp` of these two states, the hook runs the two missing base steps with EA's own members
(`ClearSituationSpecificInteractions` by reflection, it is protected; `ObjectGroupsPostLoad -= PostLoad`). The rest of the
base is not run: `mParent.mChild = null` would race `SetState`, which assigns the next child after `CleanUp`, and the
states own no desires, checks or alarms by owner (their alarms are owned by the ring Sims and removed in EA's body).

Every Sim: nothing is moved, skipped or faked, and no player order changes; a player cancel still ends the wedding while
the arch state is current, as in EA.

### weddingarchkeep

`weddingarchkeep` (WeddingArchKeep.cs) switches a failed arch route to `CallOut` through `SetState`, which runs
`RouteToWeddingArch.CleanUp`. With this fix on, the replaced state's callbacks are cleared right there, so its
`sWaReplaced` guard is no longer reached (still harmless). The two switches are independent; either alone or both is safe.

## Counters

| Slot | Meaning |
|------|---------|
| 13440 | state cleanups completed (base steps run) |
| 13441 | errors |

## Proof status

Not run in game. Offline: build and the repo self-checks. Forced repro to run later: extend the `wedding-arch-keep-check`
repro: after the ceremony leaves `RouteToWeddingArch`, invoke the old state's `OnRouteFailed(sim, 0)` through the
interaction's stored failure callback (`InteractionObjectPair` of the partner's arch interaction). Off: the callback is still
set and the ceremony exits; on: the callback is null, the ceremony stays in its state, 13440 counts 1 per state left.

Unbounded worlds: per-wedding work only; nothing tied to world size.
