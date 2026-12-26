# 3900: motivelerpnocopy, no per-frame motive table copy

2026-12-22. Built from the decompiled code, not yet run in game. Switch `motivelerpnocopy` (tuning `kMotiveLerpNoCopy`), **default ON** (performance, exact: the same UI values as EA). Counters 37000-37007 (block `fixes-37000`).

## 1. Cost [verified, decompiled]

`SimUpdate.Simulate` calls the active Sim's `Motives.UpdateMotiveLerp(minutes)` inside its `Sleep(0)` loop, so it runs once per frame. EA's body copies the motive table into a new `List<Motive>` (`new List<Motive>(mMotives.Values)`: a list and its array) and then calls `Motive.UpdateMotiveLerp` for the eleven needs the UI shows (Bladder, Hunger, Energy, Hygiene, Fun, Social, MagicFatigue, VampireThirst, AlienBrainPower, MermaidDermalHydration, AuraPower). `Motive.UpdateMotiveLerp` only moves the motive's own `mUIValue` toward `mValue`: no table change, no yield. The copy guards nothing; it is two allocations per frame for the GC.

## 2. Fix

A swap of `Motives.UpdateMotiveLerp` walks EA's live table through the public `Motives.AllMotives` view with the same commodity filter, in the same order. Same UI values, no allocation. If the view is not EA's dictionary value collection (another mod replaced it), EA's method runs (error counter).

Sibling, not changed: `Motives.UpdateMotives` copies the table too, but its loop yields (`Simulator.Sleep(0)` every 10 motives after 1 ms), so other code may change the table between steps; the copy is needed there. `Motives.RecreateMotives` removes motives while walking, so its copy is needed as well.

## 3. Counters and checks

- 37000 would (EA's method ran, runtime switch off), 37001 fixed (calls walked without the copy), 37002 errors, 37003 motives lerped by the hook, 37004-37007 spare.
- `MotiveLerpCheck run|force|result`: `run` checks the commodity rule; `force` calls the active Sim's `UpdateMotiveLerp` 400 times, times it and checks that every lerped need's UI value moved toward its value; `result` writes the counter line to ts3native.log.
- Forced repro `motivelerpnocopy-force`, queue `tools/harness/queues/force-motivelerpnocopy-1222.json`. Off: `verdict: BROKEN` (EA's copy ran 400 times). On: `verdict: FIXED` (400 walks without the copy), sane in both arms, 0 errors.

Unbounded worlds: per active Sim, no world state; unchanged on a 4x or streamed world.

Save safety: the walk is its own method (`MlnWalk`), so the hook's frame holds no enumerator while EA's method runs (`waitinglocals`). Still no allocation per frame.
