# SafeSpot save failure: handoff 3 (2026-12-28, built and compiled, not run in game)

## Cause
- [verified, `waiting-hook-locals.ts --discover` on the branch copy-first-save-1227 build] `SemRoutable` (`SemLot`, `SemEntry`) and
  `RoutableCheck` (`SpotVerdicts`) held own classes on a frame that can sleep.
- [verified in IL, EA 1.69] EA `Sim.IsPointInLotSafelyRoutable` holds a `RadialRangeDestination` (no `[Persistable]`) across the plan.
- [inferred] which value the save writer refuses first; that it refuses the destination type.

## Done
- `EaCheck` (SpotEdgeMemo.cs), written from the behaviour, not copied. [verified against EA 1.69 IL and SimIFace enum values]
  same order and answers for: null lot or corners, Zero / OutOfWorld, other lot, sea / pond / pool, world lot (true), corner
  then edge middle, radius 1 (houseboat 2), water planning = IsHuman, Succeeded = true. No `why` output, no basement case.
  A null routing component throws, as EA's does. Steam 1.67 IL not compared separately.
- Another mod's hook on the check (`!L3Ok && !OwnSwap` at install): its code is called, memo off, one log line.
  A save during a sleep in it can still fail. A mod that hooks after us is unaffected by this.
- Compiles for EA 1.69 and Steam 1.67 (refs-resolve-check 0 problems on both, before the last `SemMemoLine` edit;
  EA 1.69 rebuilt after it, Steam 1.67 NOT rebuilt).
- `waiting-hook-locals.ts`: `Route::PlanFromPoint` callers are seeds; `RadialRangeDestination` is refused. Planted cases added.
  run.ts passes. `SemRoutable`, `RoutableCheck`, `SemPlan`, `EaCheck` are ok and off known-offenders.txt.

## Open
1. `BEp4DsHook::RouteHook` holds a `RadialRangeDestination` local: the new rule found it. Older than this branch, not fixed;
   added to known-offenders.txt. Needs the same frame split as SemRoute if it can sleep.
2. `routableasync` callers of EA's check (unseen NPCs): not examined. [inferred] callers go through `RoutableHook` and reach
   `EaCheck`, since the hook replaces the method itself; which callers or worker paths bypass it is unchecked.
3. Mutants: none run. Wanted: a `RadialRangeDestination` local back in `SemPlan` must fail run.ts; drop the PlanFromPoint seed
   and the planted BadDestination must fail.
4. builds.json, ledger (`scope`), PLAN.md, docs/1016 §19 (pre-mortem, static review), EA queue (save during a SafeSpot wait,
   savefail_ours 0, reload; hitch of the check), selftest-all, gate-check, push.

## Handoff 4 (2026-12-28, WIP: run.ts is RED on purpose)
Step 1 done (4bcaa1f9d): `DsPoolRoute`, off known-offenders.

Step 2, EA callers [verified, EA 1.69 IL and DLLs]: 25 call sites of IsPointInLotSafelyRoutable: Teleporter.Teleport,
MagicGnomeBase.WarpTo, Sim.CreateTeleportInstanceToPosition / AttemptToFindSafeLocation (2) / IsInSafeLocation /
IsPointSafelyRoutable.Test, ServiceSituation.IsGoodSpawnPoint, Service.CreateSim / GetPositionNearLotCorners,
PerformerBase.GetPositionForShow (5), Boat.GetAlternativeLandPositionForSim, GoOnStrollSocial.Plan, HaveLitter.Run (2),
HaveBabyHome.Run, TravelUtil.PositionSimInSafeSpotAtVacationWorld, ReturnHomeBehaviorInHomeWorld.ScatterEarlyDepartureSim,
FglOnHouseboatTestFuncHelper.IsValidSpotInternal, SimDescription.Instantiate (2).
- Evaluation stack below the call is empty at every site. No class-typed local or argument from the game assemblies lacks
  [Persistable]/IPersistable (structs, SimIFace types, lists, list enumerators and Callback args were not proven; [inferred] saveable).
- CreateTeleportInstanceToPosition holds two Callback delegates (PoliceSituation.BringTeensHome passes non-null ones);
  [inferred] the game saves delegates to its own persisted objects. Not proven.
- Sleep needs a yielding task (`ForeignEligible`: CheckYieldingContext), so FindGoodLocation test callbacks
  (IsPointSafelyRoutable.Test, FglOnHouseboat) plan synchronously [inferred from the guard].
- Frames further up than the direct callers: not examined.

Step 2, OUR callers: the tool did not treat a call to EA's IsPointInLotSafelyRoutable as sleeping. Seed added in
tools/waiting-hook-locals.ts; run.ts now lists (with TS3_REF_DIR=<main>/game-copy/assemblies-ea169):
- real path, fix first: `SpotVerdict` (arg SpotVerdicts, Fixes.cs:5056), `UfVerdict` (local SpotVerdicts, UnseenFallback.cs:732):
  same SaveHold pattern as FewerPlans.RoutableCheck.
- check each: VwfInterrupt / VwfPass closure (UnseenVisitTrip.cs:157-205), StartUrEditWatch closure (UnseenFallback.cs:833).
- test/diagnostic commands (HrScan, HrEaSpots, HssRun, HssScan, HssOwReset): use a sync path or SaveHold; do not just allow-list.

Also found, not fixed: `sInRoutableCheck` (FewerPlans.cs:43) is a global bool saved/restored across a sleep. Two interleaved
sleeping checks leave it stuck true, then any unseen NPC's PlanFromPoint may go async (and sleep). Fix: track task ids
(Simulator.CurrentTask.Value) instead; also read by Fixes.cs:4829 and RouteBackoff.cs:629.

Open: steps 2 (above), 3, 4, 5, 6. Packages not rebuilt after step 1. Stray untracked nothing in repo (temp script moved to /tmp).
Build/test: TS3_REF_DIR / TS3_BUILD_DIR with tools/setup/build-fixes.ts.

## Handoff 5 (2026-12-28, code part)
- run.ts green with TS3_GAME_COPY pointed at a missing folder: the 69 no-sleep proofs and the callee report were NOT re-verified
  (they need game-copy/assemblies under the worktree; run run.ts from a checkout that has it).
- `SpotVerdict` overload removed: `UfVerdict` passed mayCheck=false (never slept); it now calls `SpvPre` itself.
- Vwf: interrupt action is the static `VwfInterrupt`; the sleeping frame holds `Lot` and the trip's start tick only.
- UrEditWatch closure: allow line (LoopTask on a plain Task, never written).
- Hr/Hss diagnostics: checks go through `DiagRoutable` (RouteBackoff refuses the async START); the tool excludes that name.
  Not wrapped: `AttemptToPutInSafeLocation` in HssRun and the NRaas ResetTask call in HssOwReset (they reach the check
  inside EA / mod code while those frames hold our objects). Open.
- Point 3: the flag was already per task (handoff 4 was wrong); now a `UrTaskDepth` counter, cleared at world quit.
  A dead task's entry stays until quit ([inferred] task ids are not reused). Offline cases in unseenfb.
- Open: step 4 (Callback args, frames above EA's 25 call sites: unproven), mutants, the two calls above.

## Handoff 6 (2026-12-28)
Step 1: run.ts green with TS3_GAME_COPY=<main>/game-copy on both ref sets (assemblies-ea169 and assemblies = Steam 1.67): 2639 methods, 94 known, 178 allowed; no-sleep proofs and callee report re-verified. No junction needed.
Step 2: 4/4 mutants killed (unsaveable local in SemPlan; UrTaskDepth keyed globally, unseenfb; hook detection off; null lot true). Source guards added to waitinglocals/run.ts.
Step 3 [verified, ildasm text diff]: `Sim::IsPointInLotSafelyRoutable` in il-ea169 and il-steam167 Sims3GameplaySystems.il is identical (188 lines each, empty diff).
Step 1 note: a CHANGED dll makes run.ts resolve virtual targets from the worktree; run it as `run.ts --asm <main>/game-copy/assemblies` with TS3_GAME_COPY and TS3_REF_DIR.
Added (test only, before step 4): `reflect_call Ts3Fixes.Fixes.SafeSpotHold ["arm"]` keeps the next non-household check asleep (log `safespothold: holding` / `released`, 120 s cap) until a save is written; the savefail line ends in `routable_waiting N`. waitinglocals green on assemblies-ea169 with it (2640 methods); Steam ref set: see the report.

Open:
- Step 4: rebuild both packages at head (tools/setup/build-fixes.ts, TS3_BUILD_DIR/TS3_REF_DIR), tools/static/refs-resolve-check.ts <dll> --game <ref dir> on both, builds.json rows.
- Step 5: queue on the pattern of queues/v036-steam-v036final3-1221.json (save/load jobs, regexCases) with asi/iniBase copyfirst1227-ea169(-eacrash), own repro in repros.json: arm, set_speed ultra ~60 s, wait for `safespothold: holding`, save_game <new name>, game_state until not saving, load_save it. logRequire `safespothold: holding` 1 and `savefail: savefail_ours 0 .*routable_waiting [1-9]` (else hollow); logForbid `savefail_ours [1-9]` 0. The hold sits after the plan in SemPlan, so it proves the check's frames, not the AsyncWait job-in-flight state (already covered by the stack audit). Hitch of the check against today's build: needs a second arm; not designed. If no unseen NPC check happens the job is hollow by design.
- Step 6: docs/1016 section, pre-mortem, static review (unproven: Callback args, frames above EA's 25 callers, HssRun/HssOwReset diagnostics), ledger row with scope, PLAN.md, index line.

## Handoff 7 (2026-12-28)
- Step 4 done: packages `safespot-asleep-1228` (Steam 1.67) and `-ea169`, built from 2e3bebef2, refs-resolve-check 0 problems, builds.json rows.
- Step 5 done: queue `safespot-asleep-save-1228-ea` + repro `safespot-asleep-save`, dry run OK. No new agent command (`reflect_call` has its preconditions row).
  The repro has no log wait: it runs ultra 90 s under the hold's 120 s cap; the logRequire lines decide HOLLOW. "Not reset" is judged by savefail_ours 0 and 0 script errors only.
- Open: hitch comparison arm (today's build vs this one) is not designed and not in the queue.

## Handoff 8 (2026-12-28, rule review fixes; stopped on the context limit)
- Done, one commit each: no struct of ours on the sleeping check frames + audit refuses our structs; held record dropped in `finally`; memo diagnostic uses `RoutableOrig` planned sync; queue (released 2, savefail_unknown); docs comments section 20.
- waitinglocals run.ts green on assemblies-ea169 after the diagnostic change; on both ref sets after the first change only.
- NOT done: rebuild EA and Steam packages at head (never compiled for Steam since these edits), refs-resolve-check, builds.json, repin, queue dry run (queue JSON edited since the last one). The queue still pins the old package.
- Confirmed in code for the queue: `released` is logged once the save sets `sCheckHold` false; a resumed loaded stack logging it again is [inferred], the queue now tests it.
- Gate row (suggested): `| bugfix/safespot-asleep-save-1228 | SafeSpot check asleep during a save | review fixes in, rebuild + dry run open |`

## Handoff 9 (2026-12-28, mechanical finish)
- waitinglocals green on assemblies-ea169 and assemblies (Steam 1.67) at 839e68cf7: 2640 methods, 160 known, 178 allowed.
- Packages rebuilt at 839e68cf7, refs-resolve-check 0 unresolved on both, builds.json rows replaced (lineages unchanged): Steam `c101eb5a7114...`, EA `286e2e7bbc54...`.
- Queue `safespot-asleep-save-1228-ea`: pins the new EA package, dry run green (regexCases parse), test-audit `--at write` exit 0.
- check-docs-code, skip-fixed and propagate `--self-test`, fix-ledger JSON parse, builds `--self-check`: ok.
- Lane mutants 4/4 killed, run on a throwaway copy of mods+tools. The SemPlan mutant must use a local of a class of ours; a `StringBuilder` local survives (framework type, not targeted by the audit).
- Open: hitch arm (not designed), selftest-all, gate-check, push, game run; needs fold.
