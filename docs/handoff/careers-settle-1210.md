# Handoff: careers settle (2026-12-10)

Branch `bugfix/clouded-careers-settle-1210`, worktree `.claude/worktrees/careers-settle-1210` (game-copy junction). Base dev `merge/clouded-cost-1208t` @6093e0c40 + `bugfix/clouded-urnstone-rhhh-1210` @95de591ad + `feature/harness-vacate-rhgate-1210` @c02f66a6c.

Design, matrix (78 EA paths) and evidence: docs/370 §201. Ledger docs/51 §779.

## Done
- ts3native 0.36.334-cs1210: `ClStaysIn`, refusal reason 13 (rabbit-hole proxy rows and keep rows without the keep load load whole); native selftest ok.
- ts3fixes: `CloudedCareersSettleCore.cs` (rules), `CloudedCareersSettle.cs` (harness op `rhsettle`), call sites in `CbProxyRecord`, `CbProxyMust`, `RhRecloudGate`.
- `tools/selftest/careerssettle` (rules, native parity, 288 load-order combos, 14/14 mutants, pins), registered in selftest-all.
- Build set `careers-settle-1210` in game-copy and docs/data/builds.json (asi, ts3fixes, ts3agent, ini = 1208t).
- Repros `careers-settle-sv`, `-bp`, `-saveload-bp`; queue `tools/harness/queues/clouded-careers-settle-1210.json` (dry-run 5 jobs OK, not started, no chain).

## Left
1. Run the queue. Jobs 1-3 (KeepObjects=0) are the shipping default; jobs 4-5 are the first game run of the native keep load (RUN FIRST for the keep tier).
2. After jobs 1-3 are green: delete the superseded layers in one mechanical pass. Files: `CloudedRabbitHoleLive.cs`, `CloudedRhLiveCore.cs`, `CloudedRabbitHoleHousehold.cs`, `CloudedRhHouseholdCore.cs`, `CloudedRhHhProSports.cs`, `CloudedRhGate.cs`, `CloudedRhGateCore.cs`, `CloudedRhGateSlots.cs`, `CloudedRhQuery.cs`, `CloudedRhQueryCore.cs`, `CloudedRhAway.cs`; in `CloudedProxy.cs` the hold (`RhTake`, `RhTick`, `RhRebindOne`, `RhHook.FixHook`), keep the careers census (`CbCareersCheck`, `Ck*`) and the role / vehicle proxy; the rabbit-hole part of `CloudedMapTag.cs`; the Apply calls in `Fixes.cs` (573-575, 652, 658-660). Keep `RhRecloudGate` as a three-line refusal and the active-career pin (matrix rows 61-62). Then: the seven switches (`kCloudedRabbitHoleHold`, `-Live`, `-Household`, `-DeferredQuery`, `kCloudedRhAway`, `kCloudedRhHhProSports`, `kCloudedRhqLength`) out of `Instantiator.cs` and `tools/setup/build-fixes.ts` TUNING_XML; selftests `rhhousehold`, `rhlive`, `rhquery` and their selftest-all lines; harness ops `rhgate*`, `rhhh*`, `rhlive`, `rhquery`, `rhjoblist`, `rhrecloud`, `commute*` (keep `rhunseen`, `rhjoin`, `rhactive`: move them next to `rhsettle`); queue read-backs `settings on: ... kCloudedRabbitHole*` in queues not yet run. `rhsettle` then drops its `waiting=` term (reads `sRhHeld`, `sRhHhParked`).
3. Keep tier: if jobs 4-5 pass, set `[Clouded] KeepObjects=1` in the shipped ini (decision for Rodney, recommended).
4. The 1208u merger takes the same two prerequisite branches; docs/370 § number 201 and ledger §779 may need renumbering there.

## Known limits
- Old queues that require park lines (`rhhh park`, `rhgate`, `rhlive page-in`, `rhleave deferred`) on rabbit-hole lots fail on this build by design: careers-park-all-rerun-1209, clouded-careers-rhhh-*, clouded-rhhh-*; replace them with clouded-careers-settle-1210.
- EA 1.69: no script DLLs in game-copy; reason 13 sits in shared `ClWhy` code, the EA address map is untouched.
