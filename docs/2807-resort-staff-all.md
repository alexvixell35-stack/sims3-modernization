# 2807: resort staff in one pass (`resortstaffall`, `resortstaffallvalid`)

2026-12-22. Built from code, not run in game. Lead B1 of the 12-22 resorts research. Improvement beyond EA's code.

## Cause [verified, decompiled Sims3.Gameplay.Services]
- `Service.Simulate` -> `CheckForAssignment` calls `FindAssignment` once and repeats only while `AssignAnother` is set; only `Maid` sets it.
- `ResortWorker.FindAssignment` (also used by `ResortWorkerBar`, which does not override it) walks a copy of `mWorkerInfo` (every staffed
  object in the world, dictionary order) and returns on the first hire (`FindAssignmentForObject` true).
- `Services.Simulate` runs one service per 30 ticks, so each resort service runs about every 25-30 sim-minutes. A resort with a desk and
  three food stands needs up to four passes (about two sim-hours) after the household arrives at an NPC resort (staff exist there only while
  a selectable Sim is on the lot), and the main front desk can be last. `AskToCheckInOffLot` gives up after 50 sim-minutes.

## Fix (`resortstaffall`, default ON)
- Hook on `ResortWorker.FindAssignment` (`ResortStaffAll.cs`, `RsaHook`), installed only when the switch is on at load.
- Desk first: main front desks (`IResortFrontDesk.IsMainDesk`) that lack their worker get EA's own `FindAssignmentForObject` before EA's
  walk; on a hire EA's `ValidateWorkersInternal(false)` runs as in EA's method. Otherwise EA's `FindAssignment` runs unchanged.
- After a hire: while another registered object still lacks its worker, `AssignAnother` is set (EA's Maid mechanism), so
  `CheckForAssignment` runs again in the same pass. "Lacks its worker" re-reads EA's own gates of `FindAssignmentForObject`: in world,
  current shift, open resort, no moonlighting Sim, owned or visited lot (a selectable Sim on the lot or using the object), and no working
  worker (or one just hired).
- Bound: per pass at most one extra round per registered object and at most 32; a round without a hire ends the chain (EA's loop only
  recurses while the flag is set, and the flag is set only after a hire). A pass is one `CheckForAssignment` chain (no yield inside, so
  `SimClock.CurrentTicks` identifies it).
- No tuning changed; the staff are EA's own pool NPCs, never household Sims. Nothing is skipped or teleported: the hires are EA's.
- Default ON (user rule 12-22: improvements ship ON when clearly better). Risk checked: the chain is bounded, every hire is EA's own call,
  an object that cannot be staffed ends the chain.

## Efficiency (`resortstaffallvalid`, default ON, exact)
- EA's `FindAssignment` ends every call with `ValidateWorkersInternal(false)`: one `SimDescription.Find` (all households) and a pool test
  per staffed object in the world. B1's extra rounds would repeat it N times in one pass.
- The repeat is skipped when, in the same pass, a validate already ran, no staffed object was registered since (`mWorkerInfo` count not
  higher) and no Sim left the pool (`mPool` count not lower). Exact: after a validate every entry's desired worker exists and is in the
  pool; on the hire path (`FindAssignmentForObject`, `CreateSim`, `CreateSituation`, `MakeServiceRequest`, `AddAssignment`) nothing
  removes a pool Sim, disposes a description or registers an object (`UnregisterObject` only removes entries), and `SetWorker` only sets a
  pool Sim. So the skipped validate would change nothing. `removeOld: true` calls (the static `ValidateWorkers`) always run.
- Only reached with `resortstaffall` on; its hook is installed only when both switches are on at load.
- Per-pass Sim-id and lot caching of EA's walk is P1 (`resortstaffpass`, another branch); not duplicated here. B1's own "another object
  lacks" test walks the active household's Sims instead of the lot and stops at the first object found.

## Counters (`docs/registry.md`)
30170 would (switch off: a hire while another object still lacked its worker), 30171 extra rounds asked, 30172 desk-first hires,
30173 bound hit, 30174 errors; 30360 validate would (switch off), 30361 validate skipped, 30362 errors.

## Repro `resortstaffall-force` (queue `tools/harness/queues/force-resortstaffall-1222.json`)
Isla Paradiso (`Baseline-IP-Spring`), 10:00 (day shift). Agent step `resortstaffall_force`: set-up picks the open resort with the
most objects staffed in this shift. Trigger, simulated in one call: ends their service with EA's `EndService`, puts the active Sim on the
objects' lists of using Sims (EA then takes the resort as visited; nobody is moved) and runs one EA service pass
(`Service.CheckForAssignment`). In r43-ip22 the older form put the Sim on the road beside the resort, and EA rightly hired nobody. Off: one hire, `verdict: BROKEN`, would 30170 up. On: all staffed, `verdict: FIXED`, extra 30171 and
validate skipped 30361 up. Errors 0. Check `Ts3Fixes.Fixes.ResortStaffAllCheck run|result`.

## Overlap
- P1 `resortstaffpass` (pass-level caching in `FindAssignment` / `FindAssignmentForObject` / `ValidateWorkersInternal`) and A1
  `resortstaffimmediate` (the `Immediate` flag after `FindAssignmentForObject`) hook the same `ResortWorker` methods on other branches.
  Swaps chain; this hook calls EA's `FindAssignment` (or whatever hook sits under it) unchanged and calls `FindAssignmentForObject` through
  reflection, so the other hooks still run. B5 `resortsparewait` (docs/2811) works inside `FindAssignmentForObject`.
- Together with A1 the desk is staffed and walks out within about one pass.

## Unbounded worlds
Work is per registered staffed object and per active-household Sim; no world-size constant.
