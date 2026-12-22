# 2901. The Fulfilled moodlet never stacks or renews after the lifetime wish (fulfilledstack, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `fulfilledstack` (tuning `kFulfilledStack`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/FulfilledStack.cs`, check `Fixes.FulfilledStackCheck run|result`. Found by the
2026-12-22 deep wish-system read (lead B2).

## EA's code [verified, decompiled]

`ActiveDreamNode.OnCompletion`, for a promised wish that is not the lifetime wish being completed, when the Sim already has the
Fulfilled moodlet (`BuffFulfilled.BuffInstanceFulfilled`):

    if (mEffectValue < mBuff.EffectValue + kFulfilledBuffStackTimes * kFulfilledBuffStackMoodValue)   // 2 and 5
        AddElement(Fulfilled, mEffectValue + kFulfilledBuffStackMoodValue, ...)

- `BuffFulfilled.OnAddition` multiplies the new instance's value and timeout by `DreamsAndPromisesManager.kFulfilledMultiplier`
  (2.5) when `HasCompletedLifetimeWish` (not on a travel re-addition). `BuffInstance.EffectValueForSim` multiplies by
  `TraitTuning.OverEmotionalTraitMoodMultiplier` (1.25) for Over-Emotional Sims. So `mEffectValue` is in multiplied units while the cap
  is in base units: after the lifetime wish the first Fulfilled (EffectValue x 2.5) already fails the test for any tuned
  EffectValue >= 7, and the moodlet never grows or renews again. (Had it passed, `mEffectValue + 5` would be multiplied a second
  time.)
- At the cap nothing is re-added, so the timer is not refreshed either, for any Sim. EA's own tunable comment on
  `kFulfilledBuffStackTimes` says "0 means no increase in mood, only timer refresh", i.e. reaching the cap should still renew it;
  with the shipped code a value of 0 does nothing at all.

Sibling grep: this is the only stack test against `mBuff.EffectValue` in the gameplay code.

## Fix

After EA's `OnCompletion`, and only when EA's else-if branch applied and left the moodlet untouched (same instance, same value):

- base value = `mEffectValue` / (LTW multiplier when the lifetime wish is done x Over-Emotional multiplier), rounded;
- below the cap (`EffectValue + kFulfilledBuffStackTimes * kFulfilledBuffStackMoodValue`, EA's own tunables): one stack step through
  EA's `RemoveElement` + `AddElement(Fulfilled, base + step)` (EA's EffectValueForSim and OnAddition multiply it again, as for any
  stack; the step is clamped to the cap);
- at the cap (or with stack times 0): the instance's timer is set to its full EA timeout (tuned timeout x the LTW multiplier, as
  `OnAddition` gives a new instance) and the BuffManager is told as EA's `OnReAddition` does (0 s `OnBuffsChanged` alarm).

The Very Fulfilled moodlet (lifetime wish reward, `SetVeryFulfilledText`) is left alone. No tuning value changes. All Sims: it
restores EA's result and adds no teleport, fake or save data (CLAUDE.md, docs/1024).

- Cost: the hook goes in only when the switch is on at load; it runs once per promised wish completion.
- Efficiency: no efficiency change: cold path (once per fulfilled promise).

## Counters

| Slot | Meaning |
|------|---------|
| 30410 | stacked one step |
| 30411 | timer refreshed at the cap |
| 30412 | would: EA left the moodlet and the switch is off at runtime |
| 30413 | errors (EA's result kept) |
| 30414-30419 | spare |

## Proof status

Forced repro `fulfilledstack-force`, queue `tools/harness/queues/force-fulfilledstack-1222.json`. The agent step
`fulfilledstack_force` marks a selectable Sim's lifetime wish done (restored afterwards), gives it a fresh Fulfilled moodlet through
EA's `AddElement` (EA's OnAddition makes it 2.5x), and calls EA's `OnCompletion` on a promised one-off wish of fulfilment 0 (no
lifetime happiness is added; a Sim other than the active one is preferred so no wish UI event fires; `kPromisedDreamCompleted` is
still sent once per arm). Off must show `would` 30412 up and the value unchanged; on `stacked` 30410 up and the value grown; errors
30413 at 0. The refresh-at-cap branch is covered by the pure check rows and by counter 30411 in play. Built from code, not yet run
in game.
