# 2103. Pushable statue arrow handles survive a world quit (statuearrowquit)

2026-12-19. Static (decompiled C#), built, default off, **not yet run in game**. Native code untouched.

## 1. The bug [verified, decompiled; trigger timing inferred]

`PushableStatue.ShowDirectionIndicator` (World Adventures tombs) shows one shared push/pull arrow object and keeps two plain statics:
`sDirectionIndicatorFadeAlarm` (fades after `kDirectionIndicatorFadeDelayTime`, 2 Sim minutes) and `sDirectionIndicatorDisposeAlarm` (destroys after `kDirectionIndicatorDestroyDelayTime`, 30). A static that is not `kInvalidHandle` is moved with `SetNewAlarmTime`; a new alarm is added only when it is invalid. Only the two alarm callbacks set them back. Nothing resets them at world quit (no ClearStatics, no world-quit handler), and the alarms themselves are on the statue's lot AlarmManager, which goes with the world.

Leave the vacation world within 30 Sim minutes of a push (2 for the fade alarm): for the rest of the session the next push in any tomb only moves a handle that no longer exists, so the arrow never fades and is never destroyed and stays on that statue. If the handle value is reused by another alarm, that alarm is retimed instead.

## 2. The fix

`statuearrowquit` (`kStatueArrowQuit`, off; `StatueArrowQuit.cs`): a world-quit handler sets both handles back to `kInvalidHandle` and drops the indicator reference (its object goes with the world), so the next push adds fresh alarms the way EA does on the first push of a session. No EA method is swapped; no Sim and no save data is touched (no `hh` twin).

Counters 10104-10106: reset at quit / nothing to reset / errors. Check: `Ts3Fixes.Fixes.StatueArrowQuitCheck` (`run`: decision with controls and the live statics).

Repro: Egypt tomb, push a pushable statue, travel home within 30 Sim minutes, travel again (same session), push a statue: off, the arrow stays at full opacity; on, it fades after 2 minutes.

Forced repro (offline, any world, 2026-12-21): `statuearrowquit-force` in tools/harness/repros.json, queue `tools/harness/queues/force-pr1195-1221.json` (job `force-statuearrowquit`). Agent step `statuearrowquit_force` writes two dead alarm handles into the statics (the state a quit leaves) and runs the world-quit handler once; off logs would 97940, on fixed 10104, errors 10106 = 0 (`StatueArrowQuitCheck result`). Built from code, not yet run in game.

## 3. Related (not built)

- `ShowDirectionIndicator` adds the alarms on the statue's own (lot) manager but the callbacks remove them through `AlarmManager.Global` (a no-op after a one-shot alarm fired, so harmless), and `SetNewAlarmTime` from a statue on another lot misses the alarm (the arrow fades on the first statue's schedule; cosmetic).
