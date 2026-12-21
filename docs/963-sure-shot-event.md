# 963. sureshotkeep: the career sure-shot event is lost when the Sim stops being selectable

2026-12-04. Status: **built from code, not yet run in game.** Default off. Offline proof:
`node tools/selftest/career/run.ts`, `SureShotKeepCheck run` and `census` (repro `sureshotkeep-check`).
Source: `mods/ts3fixes/src/SureShotKeep.cs`, rule in `CarpoolMissCore.cs` (`SureShotKeepCore`). Counters 6930-6932.

## 1. The bug [verified, decompiled 1.67]

- `CareerEventManager.SureShotEvent` is `[Persistable(false)]`. The constructor and `OnLoadFixup` copy it from
  `Career.SureShotEvent` (the career event row with `SureShotEvent=1`; Business's office prank result runs on it).
- `CareerEventManager.CancelAllActiveEvents` removes the two event alarms, then sets `SureShotEvent = null`.
- Its only caller is `Sim.NullSelectableSimManagers`: every time the Sim stops being selectable (the player switches
  household and comes back, any temporary loss of control).
- Nothing sets the field again before the next load. For the rest of the session `RollForEvent` skips the sure-shot
  event for that career. The daily event cleared in the same method is re-rolled the next work day; only this
  reference is lost.

## 2. Evidence

Code only. No log line names this state. `SureShotKeepCheck census` counts, in a loaded world, the careers whose manager
has lost the reference; it has not been run in game yet.

## 3. The fix

After EA's `CancelAllActiveEvents`, the reference is put back from `Career.SureShotEvent`, as `OnLoadFixup` does. The
alarms stay removed, as EA intends; the next work day's `RollForEvent` schedules the event again. No chance, pay or
performance value changes. The hook is installed only when the package has `kSureShotKeep` True.

| slot | meaning |
|---|---|
| 6930 | references restored |
| 6931 | would have restored (switch off at run time) |
| 6932 | errors |

## 4. Forced repro (2026-12-21)

Repro `sureshotkeep-force`, queue `tools/harness/queues/force-pr931-1221.json` (job `force-sureshotkeep`). Agent step
`sureshotkeep_force` takes a household Sim with a sure-shot career (a jobless adult joins one when nobody has it) and calls
EA's `CancelAllActiveEvents`. Off: the reference is lost (`verdict: BROKEN`, `sureshotkeep_would` 6931). On: it is kept
(`verdict: FIXED`, `sureshotkeep_fixed` 6930). `SureShotKeepCheck result` logs `sureshotkeep result (switch on|off): would
6931=n, fixed 6930=n, errors 6932=n`. Built from code, not yet run in game.

## 5. Siblings

Rule `tools/static/career-unsaved-ref.semgrep.yml`: an unsaved field that the class restores in `OnLoadFixup` /
`PersistPostLoad` and another method sets to null at run time. Over Sims3GameplaySystems, Sims3GameplayObjects,
Sims3StoreObjects and `mods/ts3fixes/src` (8,899 files): **1 hit, this one.** No sibling.
