# 2548. Age-up lock released by an instance that never held it (ageuplock, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `ageuplock` (tuning `kAgeUpLock`), default ON: it restores EA's intended behavior. Source
`mods/ts3fixes/src/AgeUpLock.cs`, check `Fixes.AgeUpLockCheck run|result` (`AgeUpLockChecks.cs`).

## EA bug

- [verified, decompiled `Sims3.Gameplay.ActorSystems.AgeUp`] `AgeUp.ActiveAgingInteraction` is one static flag for all
  age-ups. `Run` returns early on a travel request or a failed privacy check, then waits in
  `while (ActiveAgingInteraction)` and leaves on `HigherPriorityNext`; only after the loop does it set the flag and call
  `RunNonPersistable`, whose first step is `StandardEntry`.
- [verified] `AgeUp.Cleanup` sets the flag to false with no condition. An instance that left early (privacy, travel,
  pre-empted wait) therefore clears the flag of the Sim that is still mid-transition.
- [verified] `AgingState.AgeTransitionWithoutCakeCallback` holds non-elder no-cake age-ups back on this flag, and
  `InWorldSubState` reads it too.
- [verified, decompiled `AgeDown`] `AgeDown` has the same pattern with its own static flag (sibling, same fix).
- Effect [inferred from the code]: a third age-up, or the refused Sim's next 15-minute retry, starts while the first is
  still running: two camera grabs and plumbob selects, two cheer broadcasters (twins, multi-child households). The outfit
  builds still go one at a time, so it is overlap, not a hang.

## Fix

A swap of `AgeUp.Cleanup` and `AgeDown.Cleanup` (method-body swap with an original stub). Before EA's body: when the
class's flag is set and another Sim's current interaction is an instance of the same class in the `StandardEntry`
state (entered and not yet exited, which only the holder of the flag can be), the hook remembers it. After EA's body it
sets the flag again. Everything else in EA's Cleanup runs unchanged.

- Never worse than EA: when no other instance is mid-transition, EA's clear stands, so the flag cannot stay stuck.
- Scope: all Sims (an EA bug fix; no teleport, fake or save change). Player orders are not touched.
- Cost: the hook goes in only when the switch is on at load; the Sim scan runs only when the flag is set at a Cleanup.
- Unbounded worlds: one pass over instantiated Sims per age-up Cleanup; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 13474 | AgeUp flag kept for another Sim mid-transition |
| 13475 | AgeDown flag kept for another Sim mid-transition |
| 13476 | errors (EA's result kept) |

## Proof status

Not run in game. Offline: build and the source checks. Force test to run later: queue `AgeUp` on Sims A and B (both due),
with B in a room with a `PrivacySituation` (or push a higher-priority interaction on B while it waits). Read the flag with
`AgeUpLockCheck run` while A is still in `RunNonPersistable`: off it is false after B's Cleanup, on it stays true until
A's Cleanup and 13474 counts 1.

## Overlap

None in the repo. A third-party core mod only reads the flag.
