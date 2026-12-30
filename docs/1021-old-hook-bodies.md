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

## 3. Checks

- `tools/selftest/hookbodies`: a changed body FAILs unless the class keeps the base body under another name (normalized source equal but for the name, per overload) or allow.txt lists it (`Class.Method[@ref]`). New: a const the body names with another value FAILs like a changed body (its IL changed); local types: a frame that lands on the base body FAILs when a struct of ours that its locals use changed its instance fields; an allowed changed body also FAILs when its declared local types differ (`Class.Method#locals` to allow). Limits: source level; no compiler temporaries, `var` stays `var`, enum values, auto-properties in structs, parameters and our class-typed locals (their objects) are not compared; call vs callvirt and overload binding are not seen (the DLL check is).
- `tools/selftest/ssremap`: the pure core `SsRemapCore.cs` (SsRemap now uses it) compiled with csc, fixture builds compiled to real IL: the kept copy has the released checksum, a frame with it lands there, a token-only twin or two kept copies are refused, a stub wins. `--dll <new> --old <old>` checks every `_v<tag>` body of built mods against the old build (run on Windows before release; not run here).

## 4. Pre-mortem

- A Roslyn and a csc build differ in IL: only the same compiler for both releases lands frames (releases use the Windows csc).
- A kept body binds a helper differently now (new overload): checksum differs, the frame is lost as before (no harm); found by `ssremap --dll --old`.
- A kept body shares its checksum with another method of ours: refused, frame lost as before; found by the same check.
- Someone "fixes" a kept body: hookbodies FAILs (the base body is no longer kept).

## 5. The v0.3.5 -> clouding-1216-main diff (hookbodies, default base, 2026-12-16)

117 FAILs inherited from the clouding line. 17 methods can hold a sleeping frame and keep their v0.3.5 body as `<Method>_v035` (FhAlarmHook.SimHook added 2026-12-23) [verified: hookbodies PASS; compiled on EA 1.69 on the fix branch, checksum as v0.3.5]:

| Hook | Why a frame can sleep in it |
|---|---|
| BuRouteHook.RouteHook | Route (walk) yields |
| GoToWorkStaleHook.PushHook | inside PushOrig (as _v034) |
| CbSaveHook.SaveGameHook / SaveTravelHook | CbSaveFlush sleeps (save drain) |
| DisposeSaveHook.SaveHook | RecloudSavePageIn -> RcSavePageInOne sleeps. The int version is now `RecloudSavePageInCount`; an empty void `RecloudSavePageIn` stays for the kept body only (a changed return type adds a `pop`, so the checksum differs while the source text is equal; hookbodies cannot see that) [compiled 2026-12-23: SaveHook_v035 0xcf61b3bd as v0.3.5; savekept pins the body and the void callee] |
| CpExitHook.ExitHook | RabbitHole.AnimateExitRabbitHole animates and routes |
| GoHomeHook.RunHook / ShellArrive | GoHome.Run; ShellArrive calls RunOrig and WaitForCarpool |
| RouteBackoffHook.BtAfter / BtBoat | BtBoat steps 3/4 sleep (boat route, get-out) |
| RouteBackoffHook.UbGo, UfArrive, UfGhostCut, UfLeave, UfPre, UfTeleport (4 args) | UfHold / sim.DoRoute |
| FhAlarmHook.SimHook | AlarmManager.Simulate -> InvokeYieldingAlarm (docs/data/swap-stack-audit.csv); it was wrongly allowed as "does not yield" until 2026-12-23. The frame sleeps inside SimOrig, the last call of the body: on wake-up it only returns |

Allowed (allow.txt `@v0.3.5`, which counts against every DEFAULT_BASES name): the 50 MtHooks / MtShellHooks map-tag hooks and stubs (UI, static -> instance form), and 49 hooks whose v0.3.5 body and target never yield (synchronous EA methods, native calls, load-time code; checked against every v0.3.5 function that sleeps, routes or holds). `#locals` lines for allowed bodies (no old frame resumes) and SteadyGigHook.MissedHook (name clash with FarCareerCore.Job, not its local). VnInst.RunHook / RunOrig are unchanged against v0.3.5 (landing kept; VnRunGate design untouched).

## 6. v0.3.7 (public 2026-12-26) as a base (bugfix/oldframes-v037-1227, 2026-12-27, static, no game run)

`v0.3.7` was not in the `oldframes` BASES. It is now, and the selftest FAILs when the newest `vX.Y.Z` tag is not listed.
`node tools/old-frames.ts v0.3.7`: 13 FAIL on dev/master 955fc05bd (12 on fp-save-flush-1227 25c40bd4f), 6 on the v0.3.7-into-master
merge 197243240. No `_v037` body is needed on that line.

The 6 on the merge are the same differences the v0.3.5/v0.3.6 allow lines already cover [verified, built DLLs]. Checksum, locals and
stack are equal, so a saved frame lands and goes on; player sees nothing:

- `Fixes.AgeUpSwapCheck`, `FarHubEnsure`, `LhEnsureTask`, `OutfitWaitCheck`: `GetProxy` to `GetTask` (c7ba94cef, 2026-12-18, master
  only), a non-sleeping null test.
- `FtaHook.BringHook`, `CarpoolHook`: `FtaNoChaperone` to `NoChaperone` (00ca05029 / 613263e50 on master), same body [verified].

The other 7 only mean that the line lacks v0.3.7's code. Release v0.3.8 only from a line that has the merge. Without it, a saved
frame would act as follows ([inferred]; "can sleep" is the tool's over-approximation):

| Hook | v0.3.7 commit | Without the merge | Really on a saved stack |
| --- | --- | --- | --- |
| `Fixes.CgbHolds` | 7737cd11e | resumes in `DsMake`, other locals: that task breaks | no, inventory test |
| `Fixes.<ApplyVehOwnership>b__340` | a3df0250a | resumes in `RcPick` | no, only runs a sweep |
| `UaHook.DespawnHook` (dev/master only) | 817eff8c4 | resumes in `DhTick` | no, only `UaAround(false)` |
| `OmlFeastHook.HungerHook` | 6c2128be3 | resumes in occult wolf `RemoveHook` | unlikely, motive update |
| `PlrHook.ContinueHook` | f71da92b8 | resumes in `InitHook` | unlikely, pregnancy step |
| `ScGateHook.StrayHook` | 77e71adf0 | same method, other call: stray visit pick | unlikely, lot pick |
| `Fixes.RhHolesOfType` | not traced | other callees: rabbit hole list | unlikely, list build |

Worst case for a frame that cannot go on is a dropped or restarted task, not a save that does not load (ReadTask returns null and the
task restarts, docs/handoff/hookbodies-oldframes-1224.md) [inferred for wrong-body resumes]. Frames that only drop (367 v0.3.7
methods against the merge, 363 v0.3.6 against dev/master) stay under Rodney's once-on-first-load decision of 2026-12-24, not triaged.

The merge also had one real `oldframes` FAIL against v0.3.6: `ScGateHook.StrayHook` calls `SepPick` (strayemptypick, 77e71adf0) where
v0.3.6 called `StrayOrig`. Own name and checksum win, so the frame goes on in the new body, not in the kept `StrayHook_v036`.
`SepPick` wraps the same `StrayOrig` call and returns the same type; locals and stack are equal. Harmless, allowed with its own line.

### 6.1 Static review (2026-12-28, of `git diff 197243240..80459ec61`)

Checked by reading the diff and the sources at v0.3.7 and the branch head; no full `oldframes` run in this review.

- No product code changes: `tools/selftest/oldframes`, saved hook names, docs, PLAN.md, fix ledger only.
- `FtaNoChaperone` / `NoChaperone` and `FtaCarpool` / `Carpool`: bodies identical.
- `AgeUpSwapCheck`, `LhEnsureTask`, `OutfitWaitCheck`: the changed `GetProxy` calls looked at are null tests only. `FarHubEnsure` not read
  line by line; its allow line is the same reason as the existing `@v0.3.6` one.
- `ScGateHook.StrayHook`: `SepPick` returns `StrayOrig`'s pick unchanged; it only adds a catch for one `ArgumentException`.
- `unlisted`: only plain `vX.Y.Z` tags count, compared numerically; pre-release and rc tags are ignored. A new release tag FAILs
  the selftest on every line until added to BASES (intended). It sees local tags only: an unfetched tag is not noticed.
- `saved-hook-names.txt`: additions only, apart from the `# tags:` header line (read as a set, so its order does not matter).
- `run.ts --self-check`: exit 0.

### 6.2 On the final merge head (2026-12-28)

The branch now holds merge/v037-into-master-1227 at 2889e88e80 (7 commits after 197243240). One conflict: both sides had added the
same `StrayHook@v0.3.6` allow line; one copy kept. Full `oldframes` run on the merged tree: v0.3.5, v0.3.6 and v0.3.7 with 0 FAIL and
0 unused lines (17, 7 and 6 allowed rows) [verified].
The gate PASS of 2889e88e80 is the Alienware's report (2026-12-27); no gate note for it is on dev.
