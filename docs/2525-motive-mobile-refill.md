# 2525: Motive Mobile refills at EA's tuned rate (`motivemobilerefill`)

2026-12-21. Built from decompiled code and the shipped tuning. NOT RUN in game. Switch `motivemobilerefill` (tuning `kMotiveMobileRefill`), default ON because it restores EA's intended behavior. Counters 13320-13322 (13323-13329 spare). Code: `mods/ts3fixes/src/MotiveMobileRefill.cs`, check `MotiveMobileRefillChecks.cs`.

## Cause

- [verified, decompiled `CarMotiveMobile`] `OnCarEntered` starts a repeating alarm (`kTimeBetweenMotiveUpdates`, 1 sim-minute) and calls `FreezeSelectedMotives(s, true)`, which calls `Motive.DisableMotive()` for every commodity in `kCommoditiesToUpdate` (also for a carried child).
- [verified, decompiled `Motive`] `DisableMotive` is `FreezeDecay(setToIdeal: true)` plus `mInstanceDisabled = true`. `FreezeDecay(true)` sets `Value = GetIdealMotiveValue()`, which is `Tuning.Max` for these motives. So every listed motive jumps to its maximum on entry.
- [verified] The alarm's `UpdateSimMotives` adds `kCommoditiesToUpdateDeltas[i]` through `Motives.ChangeValue` while the motive is below `kCommoditiesToUpdateMaxLevels[i]`. `ChangeValue` ends in `Motive.SetValue`, which does nothing while `mInstanceDisabled` is set. The refill never applies.
- [verified, shipped tuning] `kCommoditiesToUpdate` = Fun, Hunger, Hygiene, Energy, Bladder, Social, DogDestruction, CatScratch, BatteryPower, Maintenence. Deltas 5 each. Caps 60, 100, 100, 70, 100, 30, 100, ... The tunable comment reads "Motives will not be updated past this value."
- [verified] `GetOut` calls `EnableMotive`, which only restores decay, so the maxed values stay after the ride.

Effect: any ride, however short, sets the listed motives to full. EA tuned +5 per sim-minute with Fun capped at 60, Energy at 70 and Social at 30. The deltas, the caps and the update period are dead tunables. [inferred] EA meant the gradual refill: the freeze keeps decay off during the ride, and the alarm and its tunables would have no purpose otherwise.

## Fix

- `OnCarEntered` swap: save the listed motives of the rider (and a carried child), run EA's method (the freeze, alarm and Singed buff removal stay EA's), then write the saved values back through EA's `Motive.Value` setter. Decay stays frozen.
- `UpdateSimMotives` swap: for each listed motive below EA's cap, raise `Value` by EA's delta, capped at EA's cap and at the motive's own maximum. The `Value` setter skips Insatiable motives, as EA's does.
- Nothing else changes: exit, unfreeze, the alarm and the Singed outfit switch stay EA's. No EA tuning value changes; the hook reads EA's arrays when it runs.
- Riders gain EA's tuned +5 per sim-minute up to EA's caps, which is EA's intended behavior. The van is weaker than the instant fill of live play, by EA's own numbers.
- It applies to all riders (an EA bug fix, no teleport, skip or save change). The hooks go in only when the switch is on at load.

## Proof status

Forced repro `motivemobilerefill-force`, queue `tools/harness/queues/force-motivemobilerefill-1221.json` (Baseline-BP-Spring).
Built 2026-12-21 from code, not yet run in game. The agent step `motivemobilerefill_force` makes EA's van, sets an NPC
adult's listed motives to -50 and runs EA's `OnCarEntered`. Off: the motives jump to max, counter 14090 (would) +1.
On: they stay at -50, 13320 (fixed) +1, 13322 (errors) stays 0. `MotiveMobileRefillCheck("result")` logs the counter line.
The +5 per sim-minute refill (13321) is not timed by this repro; `MotiveMobileRefillCheck run` checks its rows offline.

## Overlap

None found in the repo, NRaas or simler90's core mod.
