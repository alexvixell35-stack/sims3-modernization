# 2054: Impress Celebrity points decay again on every meter re-show

2026-12-14. Static: decompiled game code (simler90's core). Built, not run in game.

Switch: `impressdecayonce` (default on) and `impressdecayoncehh` (on; EA bug, household Sims too). Code: `mods/ts3fixes/src/CelFix1214.cs`, rule in `CelFix1214Core.cs`, self-check `tools/selftest/celfix1214` (8 rows), status op `CelFix1214Check` (`status`, `result`). Nothing saved. Counters 23680 would (switch off: EA charged hours again), 23681 would hh, 23682 fixed (re-charge avoided), 23683 charged, 23684 errors.

## The bug [verified]

`CelebrityManager.TryGetImpressCelebrityPoints(..., decayImpressPoints: true)` (only caller `ShowImpressProgressMeterIfNecessary`: selected-Sim change in `PlumbBob`, and each impress social) subtracts `(hours since the last attempt - kMinimumTime) * kPointsLostPerSimHour` every call. Nothing moves the attempt's stamp until the next `AddImpressAttempt`, so the same hours drain again on every re-show.

## The fix

Hook on that method: EA runs with decay off, then only the hours past those already charged for the (attempter, celebrity, attempt stamp) are charged through `Relationship.SubtractImpressCelebrityPoints`. The first show charges EA's exact amount.

shortcut: the charged-up-to hours live in a static dictionary, not saved. After a reload the first re-show charges the whole span once more (EA's amount); upgrade by saving it with the manager.

## Proof status

Forced repro `impressdecayonce-force`, queue `tools/harness/queues/force-pr1132-1221.json`. The agent step `impressdecayonce_force`
gives two NPCs 500 impress points and one attempt 3 sim hours old, then calls EA's method twice, off then on.
Off must show both calls charging and `would` 23680 counting up; on shows the second call charging 0 and `fixed` 23682 up, errors 23684 at 0.
Built from code, not yet run in game.
