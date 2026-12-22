# 2901. The Fulfilled moodlet does not renew at its cap (fulfilledstack, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `fulfilledstack` (tuning `kFulfilledStack`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/FulfilledStack.cs`, check `Fixes.FulfilledStackCheck run|result`. Found by the
2026-12-22 deep wish-system read (lead B2).

**Corrected 2026-12-22.** The first version took two values from the code: `kFulfilledMultiplier` 2.5 (shipped 1) and
`kFulfilledBuffStackTimes` 2 (shipped 5). In the shipped game the lifetime wish changes nothing here, which is why the first forced
repro found no bug. What stays: the timer is not renewed at the cap (every Sim), and the moodlet of an Over-Emotional Sim stops
growing early. The code reads the live values, so it needed no change; the repro now tests the cap.

## EA's code [verified, decompiled]

`ActiveDreamNode.OnCompletion`, for a promised wish that is not the lifetime wish being completed, when the Sim already has the
Fulfilled moodlet (`BuffFulfilled.BuffInstanceFulfilled`):

    if (mEffectValue < mBuff.EffectValue + kFulfilledBuffStackTimes * kFulfilledBuffStackMoodValue)   // shipped 5 and 5
        AddElement(Fulfilled, mEffectValue + kFulfilledBuffStackMoodValue, ...)

- `BuffFulfilled.OnAddition` multiplies the new instance's value and timeout by `DreamsAndPromisesManager.kFulfilledMultiplier`
  (shipped 1; 2.5 in the code) when `HasCompletedLifetimeWish` (not on a travel re-addition). `BuffInstance.EffectValueForSim` multiplies by
  `TraitTuning.OverEmotionalTraitMoodMultiplier` (1.25) for Over-Emotional Sims. So `mEffectValue` is in multiplied units while the cap
  is in base units: an Over-Emotional Sim reaches the cap after fewer wishes than EA tuned, and each `mEffectValue + 5` is multiplied
  once more. With a mod that raises `kFulfilledMultiplier` the same happens to every Sim after the lifetime wish.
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
`fulfilledstack_force` gives a selectable Sim (lifetime wish marked done, restored afterwards) a Fulfilled moodlet through EA's
`AddElement`, at the cap and with half of its time gone, and calls EA's `OnCompletion` on a promised one-off wish of fulfilment 0 (no
lifetime happiness is added; a Sim other than the active one is preferred so no wish UI event fires; `kPromisedDreamCompleted` is
still sent once per arm). Off must show `would` 30412 up with value and timer unchanged; on `refreshed` 30411 up and the timer full;
errors 30413 at 0. The stacking branch is covered by the pure check rows and by counter 30410 in play. Not yet run in game.
