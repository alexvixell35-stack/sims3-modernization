# 3902: detailpushskip, push a lot's detail priority only when it changes

2026-12-22. Built from the decompiled code, not yet run in game. Switch `detailpushskip` (tuning `kDetailPushSkip`), **default ON** (performance; goes slightly beyond EA, see §2). Counters 37016-37023 (block `fixes-37016`).

## 1. Cost [verified, decompiled]

`Lot.Simulate` loops once per sim tick for a lot that simulates (else after `kInactiveLotSleepTicks`) and calls `UpdateDetailPriority` on every pass: `World.LotSetDetailPriority(LotId, CalculateDetailPriority())`, an interface call into ScriptCore and an icall. The value is Home for the active household's home lot, PlayerSim for a lot where one of its Sims stands outside a rabbit hole, else None. It changes only when the household moves or is switched, so nearly every push repeats the last one. `detailprio` / `detailprioexact` (docs/74, ScriptHotSpots.cs) make the computation cheaper; the push stays.

## 2. Fix

A swap of `Lot.UpdateDetailPriority` computes the value with EA's `CalculateDetailPriority` (a closed delegate per lot, so any hook on it still runs) and sends it only when it differs from the last value that lot sent, and in any case on every 64th pass. The forced re-send covers a native lot that lost its value (a lot paged out and back in by the clouded-lot work, docs/370, or any engine-side reset): it gets the value back within about 2 s of play. Entries are keyed by lot id and checked against the lot object, cleared at world quit.

Difference from EA: an unchanged value is re-sent every 64 passes instead of every pass. A change is sent on the same pass as in EA. Off the sim thread, and with the runtime switch off, EA's method runs.

## 3. Counters and checks

- 37016 would, 37017 fixed (pushes skipped), 37018 errors, 37019 pushes sent (changed or refresh), 37020 lot entries made, 37021-37023 spare.
- `DetailPushCheck run|force|result`: `force` calls `UpdateDetailPriority` 20 times for every lot of the world, times it, and checks every lot's last pushed value against `CalculateDetailPriority` now (stale must be 0).
- Forced repro `detailpushskip-force`, queue `tools/harness/queues/force-detailpushskip-1222.json`. Off: `verdict: BROKEN` (every call pushes). On: `verdict: FIXED` (most pushes skipped, stale 0, errors 0).

Unbounded worlds: one small entry per lot that simulates, keyed by lot id and dropped at world quit (table capped at 4096 lots, whole table dropped past it); a streamed world's lot that unloads and reloads gets a new entry (new lot object) and a push on its first pass.
