# 3903: rhtypeindex, a per-world rabbit-hole type index for GetRabbitHolesOfType

2026-12-22. Built from the decompiled code, not yet run in game. Switch `rhtypeindex` (tuning `kRhTypeIndex`), **default ON** (performance; the same list as EA). Counters 37024-37031 (block `fixes-37024`).

## 1. Cost [verified, decompiled]

`RabbitHole.GetRabbitHolesOfType(type)` takes `Queries.GetObjects<RabbitHole>()` (a native world scan and a new array) on every call, copies it into a list and removes the other types one `RemoveAt` at a time (O(n^2)). It has 23 callers, among them `Opportunity.CheckRequirement`, `OpportunityManager.GetLotTarget`, `AfterschoolActivity.WorldHasSchoolRabbitHole`, `Occupation.TryCreateJobCreationSpec`, `MapTagManager.Reset`, `Sim.GoShopping`, voucher / coupon / protest tests and the job and course schedulers.

## 2. Fix

No new swap: callcensus's pass-through hook (`CallCensus.cs` `CcStatic.Holes`) already routes the method to `RhImportCache.cs` `RhHolesOfType`, which handled only the character-import window. Outside that window it now calls `RhtLive`:

- The index keeps the query's array and, per type, the filtered array in EA's order (`Any` = the whole array).
- Before every answer it checks that the world's `RabbitHole` count (`Queries.CountObjects`, a native count with no array) equals the array's length and that no kept rabbit hole is destroyed; else the query is taken again. Rabbit holes change only in build / buy / Edit Town, at world load and, with the clouded-lot work, on page-in or page-out, and each of those moves the count or destroys an object.
- Each call still gets a new `List` with the same objects in the same order (callers remove and shuffle).
- EA's query runs with the runtime switch off, off the sim thread, and while `cloudedborn` is on (its own hook pages rabbit holes in, and out lots are answered there).

Same lifecycle as WorldContentFlags (docs/3201): built lazily, dropped at world quit. This is helper C of the 12-22 perf sweep; the per-world typed lists for other scans (P1 voucher / coupon / protest / school) use it through `GetRabbitHolesOfType` already.

## 3. Counters and checks

- 37024 would, 37025 fixed (answers from the index), 37026 errors, 37027 index rebuilds, 37028 check mismatches, 37029 calls left to EA because cloudedborn is on, 37030-37031 spare.
- `RhTypeIndexCheck run|force|result`: `force` calls `GetRabbitHolesOfType` for every `RabbitHoleType` value 30 times, times it, and compares every answer with EA's body computed directly (mismatches must be 0).
- Forced repro `rhtypeindex-force`, queue `tools/harness/queues/force-rhtypeindex-1222.json`. Off: `verdict: BROKEN`. On: `verdict: FIXED` (answers from the index, at most 2 rebuilds, 0 mismatches).

Unbounded worlds: one array of the world's rabbit holes; a streamed world that adds or drops rabbit holes changes the count, so the next call rebuilds. The count check is one native call per answer.
