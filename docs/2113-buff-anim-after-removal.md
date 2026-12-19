# 2113. Buff application animation runs its callbacks after the buff is gone (`buffanimstale`)

2026-12-19. Static (ilspycmd on Sims3GameplaySystems, Roslyn sib-shapes over the Seasons weather and outdoor files), built,
offline selftest, NOT RUN in game. Switches `buffanimstale` / `buffanimstalehh`, both off by default. Counters 10250-10253
(block 10250-10299).

## 1. The bug [verified in code, ilspycmd]

`Buff.CreateAnimationInteraction` builds a `Buff.PlayBuffApplicationAnimation` (UserDirected, not cancellable by the player)
holding the buff manager and the buff instance; the buff's `OnAddition` queues it with `InteractionQueue.AddNext`. Its `Run`
calls the pre callback, plays the animation, calls the post callback. Three buffs build their state in those callbacks and
tear it down in `OnRemoval`:

| Buff | Callback (state built) | OnRemoval (teardown) |
| --- | --- | --- |
| `BuffSoCold` | post `PostAnimationHandleVfx`: hidden `ImmuneToFire` trait (`mAddedImmunityToFire`), nose / ear icicle and frost VFX | removes the trait when it added it, disposes the VFX |
| `BuffHaunted` | post `PostAnimationCallback`: `SpawnGhost` (urn ghost spawned, its Social motive set and locked when `kLockGhostSocialMotive`), `Sim.OnLotChangedEvent` handler | despawns the ghost, restores the motive, drops the handler, nulls `mHauntedSim` / `mUrnStone` |
| `BuffTooSpicy` | pre `CreateEffectsAndPrepForAnimation` (ear smoke, mouth flame, maybe a fire, on `mOwner`), post `SetupAlarms` (alarm on `mOwner`) | removes the alarm, nulls `mOwner`, disposes the VFX |

`Run` never tests that the instance is still the Sim's buff. When the buff is removed while the animation waits in the queue
(the head interaction has not ended yet), the callback runs after the teardown:

- SoCold: the Sim keeps the icicles and frost VFX and the hidden `ImmuneToFire` trait for good (nothing removes them; the
  trait is saved). SoCold is removed early by `SocialCallback.OnHug` and two other hug callbacks, `ToddlerHug`, the Medical
  career warm-up, and its timeout; it is added by the freeze spells (`MagicWand`) and when `BuffFrozenSolid` ends.
- Haunted: the ghost is spawned for a buff that is gone: it stays out, its Social motive stays locked, and the handler keeps
  the dead instance subscribed to `Sim.OnLotChangedEvent`. Removed early by `LongTermRelationship` (friends with the ghost).
- TooSpicy: `mOwner` is null after `OnRemoval`, so both callbacks throw (script error in the queued interaction).

How often [inferred]: needs a removal inside the window between `OnAddition` and the animation (usually short); a long
head interaction, a social in progress (hug) or a timeout during it opens the window.

## 2. Fix

Hook on `Buff.PlayBuffApplicationAnimation.Run` (`BuffAnimStale.cs`): before EA's body, when the instance is one of the three
buffs above and `Manager.GetElement(Instance.Guid)` is no longer that instance, the private `mPreAnimationCallback` /
`mPostAnimationCallback` are cleared, so EA's `Run` plays the animation without them. A buff still on the Sim, other buffs
and interactions without callbacks keep EA's path. The decision is `BuffAnimStaleCore.Decide` (pure, selftested).

Scope: the hidden trait is saved Sim data, so household, selected and unknown-scope Sims need `buffanimstalehh`
(`buffanimstale` alone counts them in 10252 and leaves them to EA). The hook is installed only when one of the switches is on
at load.

## 3. Siblings and what is left

- Same shape, all users of `CreateAnimationInteraction` (ast-grep / grep over all decompiled assemblies): `BuffSoCold`,
  `BuffHaunted`, `BuffTooSpicy` (fixed here), `BuffSpicy`, `BuffItchy` (no callbacks).
- `BuffSpicy` is left to EA on purpose: its post callback adds `kCardioMuscleIncrease` to the shape-delta multiplier and its
  `OnRemoval` subtracts it unconditionally. A late callback after removal happens to rebalance it; dropping it would leave
  the subtraction alone. The real Spicy bug is the other way round (animation cancelled, never run: removal still
  subtracts) and needs a per-instance "added" flag: lead, not built.
- `BuffSoCold` / `BuffFrozenSolid` both add the hidden `ImmuneToFire` only when absent and remove it only when they added it;
  overlapping instances can remove each other's immunity early (SoCold timing out while frozen). Not built (rare, no stuck
  state).

## 4. Counters and checks

`BuffAnimStaleCheck`: `hook=<swaps>/1 switch hh dropped droppedhh hhleft errors`.
[10250] callbacks dropped (non-household), [10251] dropped (household, `buffanimstalehh`), [10252] household Sim left to EA,
[10253] errors. Live-path assert in `CheckLiveMap.cs` (both callback fields found). Selftest `tools/selftest/buffanimstale`.

Repro (not driven yet, `fix-repro-check` EXEMPT): freeze-spell a Sim busy in a long interaction, hug them before the queued
`a_buff_soCold_x` runs; off: the Sim ends with icicles and `ImmuneToFire`; on: 10250 counts, no icicles, no trait.

No overlap with NRaas, simler90 or zoezoe code (no hook on `PlayBuffApplicationAnimation` or these callbacks).
