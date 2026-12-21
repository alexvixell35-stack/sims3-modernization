# Old hook bodies kept for v0.3.4 saves (branch duet/old-hook-bodies, 2026-12-14)

Static and offline only: no game run, no mod build (no game DLLs here). Request: EA laptop, task 7714462887. Base release/v035-final-3 429e60cb1. Needs a doc number (docs/1019 is taken on the own-waits line).

Marks: **[verified]** = read in our source or measured offline here; **[inferred]** = our reading; **[not compiled]** = C# not built against the game.

## 1. What and why

The game keeps a saved frame only if the method's IL checksum still matches (EA, 1.67 and 1.69: opcodes and non-token operands; no tokens, locals, max stack or signature). A hook whose body changed since v0.3.4 loses every Sim asleep in it on the first load after the update. savedstacks' `SsRemap` (SavedStacks.cs) points every dropped entry at a method of ours with the saved checksum: it walks every non-generic type of Ts3Fixes.dll and every declared method (`kSsAll`: public, private, static, instance), so an unused method is a candidate with no mark and no attribute [verified in source]. csc keeps unused methods (build-fixes.ts: plain `csc /optimize+`, no linker) [verified in source]. So the released body, copied under a new name into the same class, gives an old frame a place to go on.

Conditions for a kept body to land [inferred unless marked]: same compiler as the release (both builds use the Windows csc); every name it calls binds the same way (a helper that turned virtual, or new overloads or parameter types, change opcodes); the consts it names keep their values (inlined operands) [checked: hookbodies const rule]; no other method of ours has the same checksum (SsRemap refuses a shared sum) [checked only with built DLLs: `ssremap --dll --old`]; the class is not generic.

## 2. The v0.3.4 -> v0.3.5 diff (hookbodies --base=v0.3.4)

20 hook methods changed (every patch-table entry and stub, plus every method of GoHomeHook, VirtualHomeHook, RouteBackoffHook, BuRouteHook). 14 keep their v0.3.4 body as `<Method>_v034`; 6 are allowed (below). What a kept body does when its frame wakes in the new build (it goes on after the call it slept in):

| Hook | Kept as | On wake-up in v0.3.5 |
|---|---|---|
| RouteBackoffHook.PlanHook | PlanHook_v034 | the v0.3.4 tail after UfPlan: notes, stuck check, RflPlan, boattrip, Lfs/Snr/BuAfterPlan; skips only the RmdNote probe line (log). LpBeforePlan runs before the plan, so nothing is missed. |
| RouteBackoffHook.AsyncWait | AsyncWait_v034 | the READY poll loop with v0.3.4's jobyieldready test (the global JOBBUSY bit, not readyowndone's own-route ask): polls are skipped while any job runs, same poll cap (kAsyncMaxPolls 1000, then StepAside), same result. Timing only. |
| RouteBackoffHook.PreCb (3 args) | PreCb_v034 | a frame exists only if a pre-plan callback slept [inferred possible]; goes on with counter [295] and `return true`. |
| LoopIdleHook.IdleHook | IdleHook_v034 | after Sim.LoopIdle's original: the bridge catch and QwIdleAfter, as now (PiIdleBefore runs before, nothing missed). |
| BuRouteHook.RouteBlocked | RouteBlocked_v034 | the rest of the v0.3.4 chain (Reach, Reach2, View, Social, Stuck); RouteJig is first in v0.3.5, so a frame past it is the same. |
| BuRouteHook.RouteUse | RouteUse_v034 | after the clip walk: BuRemember if walked. v0.3.5 also asks `k.Assist`, a field a v0.3.4 BuCase never set: same answer. |
| AlRoomHook.RoomHook | RoomHook_v034 | after Sim.RoomChanged: v0.3.4 pending-room and tracking; skips BgAfter (basementgreet, default off) for that one room change. |
| GoToWorkStaleHook.PushHook | PushHook_v034 | can sleep only inside PushOrig: returns. |
| CbSaveHook.SaveGameHook / SaveTravelHook | *_v034 | ScAfterSave without the savenames log line [inferred: the saving task is not expected to be saved at all]. |
| SpsSteerHook.ObstHook | ObstHook_v034 | returns ObstOrig's answer without StpDoorAfter (stairstop door note) for that one event. |
| BuffGridHook.PopulateHook | PopulateHook_v034 | rebuilds the UI buff snapshot as v0.3.4 did (no buffgridreuse timing). UI task [inferred: not a Sim frame]. |
| BuffAddHook.AddHook / AddFullHook | *_v034 | the `finally` counters only; the v0.3.5 Bfx fix runs before AddOrig, so it is already past. |

Household Sims: a kept body resuming is the v0.3.4 behaviour the Sim had, for the rest of that one call. None of the skipped v0.3.5 lines is a household fix or exemption that v0.3.5 added on purpose (LpBeforePlan, PiIdleBefore, BgAfter, StpDoorAfter, Bfx, readyowndone and RmdNote are new features or logs, and the parts that would act are before the sleep point) [inferred, read in source].

Left out (allow.txt, `@v0.3.4` lines):
- `SlResetHook.ResetHook` / `ResetOrig`: v0.3.4 hooked `Situation.OnReset(Sim)`, v0.3.5 hooks `SituationComponent.OnReset()`. The old frame pair (hook and stub of `Situation.OnReset`, which is no longer in sStubs) has no landing place; a reset handler is not expected to sleep [inferred].
- `SwAbuseHook`, `SwAdoptHook`, `SwPetAdoptHook`, `SwPutUpHook` `.InitHook`: the v0.3.4 bodies call `SwDefer` (removed) with an anonymous delegate; the four bodies differ only in tokens, so they share one checksum and SsRemap would refuse it (shown with real IL in tools/selftest/ssremap); the delegate frame lives in a compiler-made closure. A social worker (never household) resets once.

## 2b. v0.3.6 -> PR 1117 (familyfix / movefix counters, hookbodies --base=upstream/main)

The counter slots (would / fixed / errors) changed 10 released hook bodies; each keeps its v0.3.6 body as `<Method>_v036`
in the same class: `FfmBirthHook.BirthHook`, `FfmPapHook.PickHook`, `FfmFundsHook.FundsHook` (FamilyFix.cs) and
`MvfModelHook.ApplyHook` / `InstHook`, `MvfObjHook.LastHook` / `GiveHook` / `HomeHook`, `MvfStaticHook.RemoveHook` / `LotHook`
(MoveFix.cs). On wake-up a kept body runs the same helpers as the live one; only its error count goes to the old statics
`sFfmErrors` / `sMvfErrors` (kept for these bodies) instead of the counter slots. No allow.txt lines.

## 3. Checks

- `tools/selftest/hookbodies`: a changed body FAILs unless the class keeps the base body under another name (normalized source equal but for the name, per overload) or allow.txt lists it (`Class.Method[@ref]`). New: a const the body names with another value FAILs like a changed body (its IL changed); local types: a frame that lands on the base body FAILs when a struct of ours that its locals use changed its instance fields; an allowed changed body also FAILs when its declared local types differ (`Class.Method#locals` to allow). Limits: source level; no compiler temporaries, `var` stays `var`, enum values, auto-properties in structs, parameters and our class-typed locals (their objects) are not compared; call vs callvirt and overload binding are not seen (the DLL check is).
- `tools/selftest/ssremap`: the pure core `SsRemapCore.cs` (SsRemap now uses it) compiled with csc, fixture builds compiled to real IL: the kept copy has the released checksum, a frame with it lands there, a token-only twin or two kept copies are refused, a stub wins. `--dll <new> --old <old>` checks every `_v<tag>` body of built mods against the old build (run on Windows before release; not run here).

## 4. Pre-mortem

- A Roslyn and a csc build differ in IL: only the same compiler for both releases lands frames (releases use the Windows csc).
- A kept body binds a helper differently now (new overload): checksum differs, the frame is lost as before (no harm); found by `ssremap --dll --old`.
- A kept body shares its checksum with another method of ours: refused, frame lost as before; found by the same check.
- Someone "fixes" a kept body: hookbodies FAILs (the base body is no longer kept).
