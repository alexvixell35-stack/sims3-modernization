# 3901: worldnamecache, one native world-name read per world session

2026-12-22. Built from the decompiled code, not yet run in game. Switch `worldnamecache` (tuning `kWorldNameCache`), **default ON** (performance; the same answers as EA inside a world session). Counters 37008-37015 (block `fixes-37008`).

## 1. Cost [verified, decompiled]

`GameUtils.GetCurrentWorld()` and `GameUtils.GetCurrentWorldType()` (SimIFace) first test EA's debug `CheatOverrideCurrentWorld`, then ask `gGameUtils` (an interface into ScriptCore, then an icall) on every call. There are about 363 + 56 call sites, and `IsOnVacation` (138 sites) goes through `GetCurrentWorldType`. The hot ones: `Autonomy.CheckAvailability` asks both for every interaction whose availability has a world restriction, on every autonomy pair; `Occupation.IsWorkHour`, `MetaAutonomyManager.GetTuning`, `RoleData.GetDataForCurrentWorld` and `MapTagsModel.GetVenueIconKey` ask on every call.

## 2. Fix

Swaps of both methods keep the first native answer of a world session, from `World.OnWorldLoadFinished` to `World.OnWorldQuit`, and return it after that. Travel, a new game and a world change all quit the world first, so the answer cannot change inside a session. Outside a session (loading, main menu, CAS from the menu) EA's call runs. EA's `CheatOverrideCurrentWorld` is still read first on every call. If `ApplyTuned` runs inside the first load's own `OnWorldLoadFinished`, the session starts at once (`GameStates.IsInWorld`).

Shared lifecycle: the same load and quit events as `WorldContentFlags` (docs/3201, `fix/worldcontentgate`). World facts that never change inside a session need none of its build-mode invalidation, so this is kept as its own small cache next to it; when both land, the two can share the event registration.

Covers lead items "GetTuning world reads" (`MetaAutonomyManager.GetTuning` itself is memoized by `venuememo`, docs/122), `RoleData.GetDataForCurrentWorld`, `Occupation.IsWorkHour` and `MapTagsModel.GetVenueIconKey` without hooks of their own.

Risk: `Patch` refuses a method that was already compiled before ts3fixes applies (the applied log then names it, and the counters stay 0). `ApplyTuned` runs at app startup, before any world load; if a startup path already called `GetCurrentWorld`, the fix stays inert (no harm). The forced repro shows which.

## 3. Counters and checks

- 37008 would (EA's call ran in a session, runtime switch off), 37009 fixed (answers from the cache), 37010 errors, 37011 native reads that filled the cache, 37012 check mismatches, 37013 sessions started, 37014-37015 spare.
- `WorldNameCheck run|force|result`: `force` calls `GetCurrentWorld`, `GetCurrentWorldType` and `IsOnVacation` 3000 times, times them and compares the answer with a native read through the original body.
- Forced repro `worldnamecache-force`, queue `tools/harness/queues/force-worldnamecache-1222.json`. Off: `verdict: BROKEN` (every call a native read). On: `verdict: FIXED` (cached), 0 mismatches, 0 errors.

Unbounded worlds: one value per world session; a streamed world that keeps one world name is unaffected; a design that switched world names without a quit would need to clear the cache at that switch.
