# 714: Lag in a large-fire emergency: window-fire spread re-plans unreachable windows (`windowreachmemo`)

2026-12-09. Same player log as docs/713 (Bridgeport apartment fire, Apex Radiance build). Decompiled EA code (ilspycmd).
Built from code, offline self-check; **not yet run in game**.

## 1. Measured (player `ts3native.log`, our `routefail` lines)

- 2,794 failing **sync** route plans, all with goals at this building's own window spots (x 272-303, z 846-866),
  in 6 bursts about a minute apart (272, 322, 440, 440, 660, 660 plans). The planner time summed from those lines is 322, 394, 508, 584,
  801 and 976 ms per burst, 3,585 ms in all. The cost of writing our own route-fail log lines comes on top.
- Each window gives two plans: one at the window's height (y 32.7 / 46.7), then one at terrain height (y 15.7). Both
  fail `FailedBecauseNoDestinationSpecified`, with no planner nodes: no valid outdoor spot exists around those windows.
- The router is always whoever is **selected**, not a Sim near the fire: the firefighter (ExtinguishWindow 1,034,
  idle 550, ConvinceToRun 110), his wife at home on another lot (GoHome 440, a social 330, a reaction 110), an elder
  (Mourn 110, idle 113). The goals go round the building's facade in object order, not in distance order.
- None of our hooks drives them. These are plain EA sync `Route.Plan` calls from an alarm. Checked against every
  existing switch on upstream/main and the open branches:
  - `failrepeat` (routebackoff family) only remembers `NoPathToDestination`, for 500 ms;
  - `autonomyfailcooldown(hh)` only scores autonomous picks, and these plans are not interactions;
  - `fireclip(hh)` and `reachuse` act on `Fire.PlanRouteToExtinguish` (floor tiles) and on a false `RemoveFire`, adding
    plans rather than removing them;
  - `reachassist` repairs failed plans, it does not remember them;
  - `safespotdedupe` covers `FindGoodLocation`, not route plans.

## 2. Cause [verified, decompiled]

`Windows.SpreadWindowFire` runs on a repeating alarm every 5 sim-minutes (`kSpreadFrequency`) on every burning,
spreadable window. It walks all the lot's windows and asks `TestCanBeSetOnFire` of each until one passes.
`TestCanBeSetOnFire` ends with `PlanRouteToExtinguish(Sim.ActiveActor)`: a sync radial-range plan, then a second one
at terrain height. EA's intent is to spread only to windows a firefighter can reach. Nothing remembers a "no", so
every alarm of every burning window re-plans every unreachable window. Large-fire setup (`FireFightingJob`,
WindowFires) asks the same test. `ExtinguishBase.RemoveFire` (the firefighter's own ExtinguishWindow) also plans every
burning window, and on a failure only starts EA's 15-minute self-extinguish alarm. The window still counts as
extinguishable, so the next pass plans it again.

## 3. Fix (`WindowReachMemo.cs`, `ReachMemoCore.cs` (shared, docs/721, since #1021 at the v0.3.5 release merge), default ON since v0.3.5)

`Windows.PlanRouteToExtinguish` remembers an answer whose final plan found **no destination** (geometry, not the
router's path). The key is the window, the router and EA's cone side (whether the router is in the window's front
room). An answer is kept for `kWindowReachMemoMinutes` (30) sim-minutes while the window stays in place. A clock that
goes back makes the entry stale. A fresh entry returns a route that failed the same way, without planning. Callers
take EA's own failure branch: the spread picks the same next window, and `RemoveFire` starts EA's self-extinguish
alarm. No teleport, no route change, no state of a Sim touched.

- `windowreachmemo`: the spread and setup probe (`TestCanBeSetOnFire`, no Sim acts on it) and NPC firefighters.
- `windowreachmemohh`: the household firefighter's own extinguish runs.
- `windowreachmemohh` needs `windowreachmemo` (alone it does nothing).
- Installed from `ApplyTuned` when `windowreachmemo` is on at load. Swaps `Windows.PlanRouteToExtinguish` and
  `Windows.TestCanBeSetOnFire`. The second swap only marks the probe.
- Counters: [8220] probe plans skipped, [8221] NPC plans skipped, [8222] household plans skipped, [8223] would skip
  (switch off), [8224] answers remembered, [8225] errors, [8226] calls planned by EA (two sync plans each), [8227] ms in those calls. [8228] spread tests with no active Sim answered false (below). 8229 is spare. Live check: `WindowReachMemoCheck pick | probe N | reset`. Each skip saves two sync plans.
- Expected effect on the logged case: after the first burst, each later burst drops from 110 plans (one spread pass)
  to none for 30 sim-minutes. Most of the 3.6 s of sync planning goes [inferred from the log, not measured].
- Self-check: `node tools/selftest/reachmemo/run.ts` (the shared reach memo, docs/721). #1021 moved the table onto the shared memo: entries now also drop when the lot stamp changes (build / buy); s2591 ran the #1019 table, before that move.
- No active Sim [verified, decompiled; built from code, not yet run in game]: `TestCanBeSetOnFire` plans as
  `Sim.ActiveActor` and never checks it; `PlanRouteToExtinguish(null)` throws (`actor.RoomId`, `actor.CreateRoute`) out of
  the spread alarm (`SpreadWindowFire`) or `FireFightingJob`'s window setup during a load, household switch or edit town.
  With `windowreachmemo` on, the swapped `TestCanBeSetOnFire` answers EA's own "cannot reach" (`false`, window not lit)
  in that case only, counted in 8228. Same switch: it is the probe's scope, and the swap already sits on this method.

## 4. Siblings

- `Fire.PlanRouteToExtinguish` (floor tiles): `fireclip` already keeps a 10 sim-minute per-Sim, per-tile cool-down
  after it gives up; EA's own re-plan per pass stays (a lead).
- `EmergencyFireObject` spread (`kSpreadFrequency` 5) places fire objects without a route test: no plan storm.
- `FireSource.ReactToFire.PlanToNearestFire` (watchers) is repaired by `fireclip`'s react hook. These logs show only
  4 such failures.
- Burglar and gawk situations: no per-tick route test over many targets was found on these paths.

### In game, s2591 (2026-12-09, Bridgeport, one load, arms off/on/on/off, memo reset per firing)

A forced repro runs `WindowReachMemoCheck probe 3`: 3 passes of EA's own `TestCanBeSetOnFire` over all 28 windows of
an apartment lot (lot F590...B550), routed as the selected Sim, the way the WindowFires setup and every spread alarm
run it. Lighting windows by hand (s2590) was hollow: `StartOnFire` starts no spread alarm, and the job turns spread on
later. s2590 is VOID.

| arm | pass 1 | pass 2 | pass 3 |
|---|---|---|---|
| off (x2) | 56 plans, 110-117 ms | 56 plans, 101-131 ms (would skip 15) | 56 plans, 109-111 ms (would skip 15) |
| on (x2) | 56 plans, 108-113 ms | 26 plans, 75-81 ms (15 skipped) | 26 plans, 75-80 ms (15 skipped) |

- Windows that pass the test: 0 in every pass of every arm. The spread answer is unchanged.
- 15 of the 28 windows fail with no destination and are remembered.
- The other 13 fail another way (a path failure, depends on the router) and are kept to EA on purpose.
- After the first pass, each pass costs about 30 % less (101-131 ms down to 75-81 ms).
- The verdict was PASS (report rule), and the Bin pair was restored.
- Proof status: **proven in game (forced repro s2591)**. Default off until review.

## 5. Proof status

Case check for a non-emergency repro [verified, decompiled]: an ordinary fire lights a window with
`Windows.StartOnFire(OnFire, spreadable: false)` (`Fire.cs`, a burning tile next to the window). Spreading needs a
spreadable window: `SpreadWindowFire` returns unless `FireManager.HasMajorWindowFires()` (some registered window with
`bSpreadable`), and the only `spreadable: true` callers are `FireFightingJob`'s WindowFires setup and the spread
itself. So `start_room_fire` cannot reach the case, and no repro was run. A forced repro would have to call
`StartOnFire(OnFire, true)` on an upper window by reflection, which is the emergency's own step. That is left for
a reviewer to accept as a repro.

Built and self-checked (selftest 29 checks, build-fixes, swap-stack-audit, fix-repro-check, proven-fixes,
tuned-gate, ea-ini, pr-preflight). Not run in game: no agent step starts a firefighter emergency with spreading window
fires, so a forced repro cannot show the off case. Natural test: a firefighter large fire on a tall Bridgeport
apartment building. With the switch on, 8220 rises and the `routefail` window-goal bursts stop after the first one.

## 6. Proof on the shared memo (2026-12-13, PASS on EA 1.69, job bp-windowreachmemo-proof-ea of 2026-12-12 22:27 UTC: the on arm skips 4 of 30 plans for NPCs with the same answers and 0 for the selected Sim)

s2591 ran the code from before the memo moved to `ReachMemo.cs` (docs/721), so it does not prove the v0.3.5 code. Repro
`windowreachmemo-probe` (queue `v035-proof-1213-ea`, EA 1.69, Baseline-BP, both arms in one load) is the same forced probe plus:

- `sRm.Count` above 0 and [8237] (stale answers dropped) rising, which only the shared memo has: after the lot's portal version
  moves (EA's `Lot.RefreshObjectCacheUsers`, what a door lock calls) and after 30 sim-minutes the windows are asked again.
- The firefighter's own call, `PlanRouteToExtinguish`, for an NPC and for the selected Sim, with the new agent step
  `window_reach`. NPC: second pass from the memo, same answers. Selected Sim: never from the memo (`windowreachmemohh` is off),
  EA plans every time. Both write one `window_reach` line to ts3native.log.

The fix is managed only, so no EA address is needed. It needs the test agent `ts3agent.package.earc-v035-proof-1213`. No window
is lit and nobody walks, so the emergency itself stays untested. Off: `kWindowReachMemo` false in `Instantiator.cs` and `False`
in `build-fixes.ts`.

Pre-mortem: the NPC may leave the world or no NPC may be in it (hollow); a lot without an unreachable window is hollow too.

Static review: `window_reach` only plans routes; its windows are the ones EA lets burn (level below 2, connected to room 0).
