# 3901: worldnamecache, one native world-type read per world session

2026-12-22. Built from the decompiled code. Two game loads: the off arm ran (hook of `GetCurrentWorldType` in, every call counted), the on arm has not run yet. Switch `worldnamecache` (tuning `kWorldNameCache`), **default ON** (performance; the same answers as EA inside a world session). Counters 37008-37015 (block `fixes-37008`).

**The hook (12-23, `worldnamecache`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that in a build with about 1000 open PRs it was installed at app startup and refused in game ("already compiled"), because something in that build had already called the method [the refusal is verified, the reason inferred]. So this part did nothing. `force` said `NOTHOOKED` for this already. Not run in game since.

## 1. Cost [verified, decompiled]

`GameUtils.GetCurrentWorldType()` (SimIFace) first tests EA's debug `CheatOverrideCurrentWorld`, then asks `gGameUtils` (an interface into ScriptCore, then an icall) on every call. There are about 56 call sites, and `IsOnVacation` (138 sites) and the other `Is...World` tests go through it. The hot one: `Autonomy.CheckAvailability` asks for every interaction whose availability has a world restriction, on every autonomy pair.

Size [measured, 2026-12-22, off arm]: 9000 calls (3000 each of the name, the type and `IsOnVacation`) took 1.9 ms, about 0.2 us a call with our pass-through hook. So the gain is small; it is a saving only where autonomy asks thousands of times a tick.

## 2. Fix

A swap of `GetCurrentWorldType` keeps the first native answer of a world session, from `World.OnWorldLoadFinished` to `World.OnWorldQuit`, and returns it after that. Travel, a new game and a world change all quit the world first, so the answer cannot change inside a session. Outside a session (loading, main menu, CAS from the menu) EA's call runs. EA's `CheatOverrideCurrentWorld` is still read first on every call. If `ApplyTuned` runs inside the first load's own `OnWorldLoadFinished`, the session starts at once (`GameStates.IsInWorld`).

Shared lifecycle: the same load and quit events as `WorldContentFlags` (docs/3201, `fix/worldcontentgate`). World facts that never change inside a session need none of its build-mode invalidation, so this is kept as its own small cache next to it; when both land, the two can share the event registration.

**The world name is not cached.** The first version also swapped `GameUtils.GetCurrentWorld()` (363 call sites). `Patch` refused that hook in both game loads of 2026-12-22: once installed from `ApplyTuned`, once from the start of `Apply`. [verified] the applied log of a load with the `ApplyTuned` install says `GameUtils.GetCurrentWorld: already compiled` and `GameUtils.GetCurrentWorldType: ok`. For the `Apply` install only the refusal itself is recorded (`hooked name False`); [inferred] the reason is the same. Hooking the callers instead would be one swap per caller for about 0.2 us a call, so the name half was dropped and `GetCurrentWorld` keeps EA's native read. `RoleData.GetDataForCurrentWorld`, `Occupation.IsWorkHour`, `MapTagsModel.GetVenueIconKey` and the name test in `Autonomy.CheckAvailability` therefore gain nothing here (`MetaAutonomyManager.GetTuning` is memoized by `venuememo`, docs/122).

## 3. Counters and checks

- 37008 would (EA's call ran in a session, runtime switch off), 37009 fixed (answers from the cache), 37010 errors, 37011 native reads that filled the cache, 37012 check mismatches, 37013 sessions started, 37014-37015 spare.
- `WorldNameCheck run|force|result`: `force` calls `GetCurrentWorldType` and `IsOnVacation` 3000 times each, times them and compares the last answer with EA's native side (`IGameUtils`), asked directly. `NOTHOOKED` = the hook was refused.
- Forced repro `worldnamecache-force`, queue `tools/harness/queues/force-worldnamecache-1222.json`. Off: `verdict: BROKEN` (every call a native read, would +6000). On: `verdict: FIXED` (cached), 0 mismatches, 0 errors.

Unbounded worlds: one value per world session; a streamed world that keeps one world type is unaffected; a design that switched world types without a quit would need to clear the cache at that switch.
