# Handoff: save-stack-map-1214 (docs/1016 §9, step 1 of 2)

State: the pure core (`mods/ts3fixes/src/SaveStackMapCore.cs`) is written and **tested offline**; `SaveStackDump.cs` (log only) compiles in the full package build and is **not called yet**. No hook, no switch `savestackmap`, no registered package. Nothing in the game changes yet. The next agent does points 2 to 7 below; step 2 (harness arms, game test) starts after that.

## Done: test and dump (part 1b)

- `node tools/selftest/savestackmap/run.ts [seeds]`: shapes, all 15 reasons, 20,000 random stacks (default) against a model of the load check. 61 of 61 mutants killed. Result rule: unchanged, or the model takes the stack; without a fault the mapped stack equals the unmodded one field by field. The model uses the same position formula as the core, so it does **not** prove the formula.
- The writer calls `SaveStackMap.Decide(frames, out why)`, not `Plan`: it counts the reason and turns an exception into `Error` (point 3, last line). `null` = write EA's context.
- **Dump**: `Fixes.SaveStackDump(id, ref context)`, switch `savestackdump` (unknown names are off by default). Call it in the `GetTaskContext` hook after EA's body, only with `methodsOnly` false and only while `Write` runs, before any frame is changed. It also works with `savestackmap` off. At most 300 stacks per session, one line per frame of at most 470 characters (`DiagLine`), types only.
- Reading it: `fits` = the save has the position the formula gives, `OFF, wanted ...` = the formula is wrong for this frame, `unknown` = struct layout or method not known. The last `savestackdump: stack` line has the session totals. The formula holds when `off=0` with `fits` above 0 for frames other than #0, which always fit. Run this game job BEFORE `savestackmap` is turned on anywhere.
- `HasOurs` must include the frame's `this` object; the core looks at `This` only to compare hook and body.

## What was checked for this (Steam 1.67 disassembly; docs/1016 §9.1 found the save functions equal in EA 1.69, the interpreter parts below were read in 1.67 only)

- Frame 0 is the outermost, the last frame the innermost [verified, `0xD83F40` loop].
- `mSPOffset` is a depth in cells of 8 bytes. `GetTaskContext` itself compares it with the depth from the code for every frame and fails otherwise (`0xD8416E`) [verified].
- Return and argument offsets are bytes in the memory of the frame above, taken from the running frame (`0xE53675`); 0 and 0 for the outermost frame [verified].
- A call takes the return slot first, then pops the arguments, then `this` (`0xE54801` to `0xE54838`) [verified]. So `ret - args = 8 * parameters` (without `this`), and `args - (this ? 8 : 0) = argument area of the caller + 8 * depth of the caller` [inferred from the two above, never compared with a real save]. A wrong formula only leads to "wrong position" counts, the stack is then written as today.
- Argument area: the parameters (without `this`) laid out by size and alignment, rounded up to 8 (`0xE64A12` to `0xE64A7D`) [verified]. Struct sizes in `SizeOf` assume plain sequential layout [inferred].
- `SetTaskContext` writes the caller's value stack address through the return offset for every frame but the first (`0xD84524`), void calls included, so a wrong offset damages memory [verified].

## Build it like this

1. Done (see above).
2. `Patch` (Fixes.cs, after `StubDirect`): record per target its stubs, level and hook classes. Compare the stub's types with `SaveNames.Target.Types` BEFORE the swap.
3. Hooks, put in right after `ApplySaveNames()` (before anything compiles the serializer), all or none (`SaveStackMap.Refused`):
   - `TaskStateCollection.Write`: holds a dictionary task id -> plan for the length of the call (try/finally), and passes a forwarding `IPersistWriter` whose `WriteReference` turns the stub of a MAPPED task into `SaveNames`' `SavedMethod`. Switch off = straight to EA's body.
   - `TaskControl.GetTaskContext` (`methodsOnly` false only), `GetFieldValue`, `ResolveFieldReference`: act only while that dictionary exists and holds this id; frame numbers written -> real, and the resolved reference real -> written. Keyed by id, so a stack trace made during the save stays consistent.
   - On any exception in the plan: count `Error`, return EA's context unchanged.
4. Facts for `Frame`: `HasOurs` = any field or stack value whose type, generic argument, or delegate target/method is ours (a delegate to a hooked EA method is EA's: `SaveNames.ForSave(m) != m`). `TypesFit` = `IsInstanceOfType` per non-null argument. `Twin` = the stub's checksum is not unique in `sStubBySum` (make the table build of `SsRemap` a shared helper). The yield callback and the yielded method must not be ours either (reason `OurObject`). Deep contents of lists are not searched.
5. Load needs no new code: the name leads to the hooked method, its checksum differs, EA clears the handle, `SsRemap` finds the stub by checksum; twins are never mapped [verified in the IL of `Read`, not run].
6. Switch `savestackmap`, default off, listed in `SwDefault` and the `CheckLiveMap.cs` case; log `SaveStackMap.Line()` after each save.
7. Check that no hook sits on one of the 8 methods with `TaskSaveSafe(false)`.

## What is skipped once after a load with the mod (read in the code)

Use a list of allowed hook classes; every other hook gives "hook not reviewed".

| Hook | After EA's body | Map |
|---|---|---|
| `VnInst`, `FvRouteHook`, `RwRadialHook` | nothing | yes |
| `SfHook` | a log line, only with `synctime` | yes |
| `LoopIdleHook` | error fallback and `QwIdleAfter` | yes |
| `SrSetupHook` | our second placement after a failed one | yes |
| `ReceiveHook` | `ActSync` end mark, `RfReceiveDone` (failed social) | yes, if the open point below holds |
| `SyncWaitHook` | `ActSync` end mark, log | yes, if the open point below holds; never with our callback |
| `BuRouteHook` | `RouteEnded` fallback; in one branch it puts `Route.DoRouteFail` back | yes, but `Held` when the `Route` argument has `DoRouteFail` false |

Open: `ActSync(me, true)` is a mark in our own memory. Check that the table behind it is cleared at world load; if not, leave both hooks out. Helper methods between hook and stub (`WaitFixes`, `RecvFixes`) are left out with the hook.

## Step 2 (game)

The removal queues of `test/save-removal-1214` per edition with the switch on: save with the mod, load without it (no reset Sims among the mapped ones), load with it, and one load of a v0.3.4 save. Pass: `mapped` above 0, `wrong position`, `position not checkable` and `error` read and explained, no new script errors, household Sims go on with their interaction. Runs wait until all v0.3.5 jobs and the save fix are done; one heavy job at a time.

## Part 1c: A is done, B and C are not started (2026-12-14)

**A, the dump** (65893fe91 and the commit of this text):

- `SaveStackHooks.cs`: hooks on `TaskStateCollection.Write` (marks that the writer runs) and `TaskControl.GetTaskContext` (calls `SaveStackDump` after the game's body, `methodsOnly` false only). `ApplySaveStacks()` runs right after `ApplySaveNames()`. Not proven in the game: that both swaps go in (a method already compiled is refused; `SaveStackMap.Refused` counts it, no log line of its own yet, the `applied` list of `patches` names it).
- Builds `ts3fixes.package.save-stack-dump-1214-ea169` and `-steam167`, registered. Both compile. The refs check inside the build skipped itself.
- Queues `save-stack-dump-1214-ea.json` and `-steam.json` (RUN FIRST, about 8 min each), repro `save-stack-dump`. Dry runs clean, fix-repro-check ok, saved-hook-names 0 lost, realism self-check ok. They use the released v0.3.4 asi and the agent `save-removal-1214`; its switch list lacks `savestackdump`, but names not in the list are passed on and reported under `unlisted` [read in `PatchHandlers.cs`].
- `UserDiag.LinesPerPrefix` is 8000 in the queues: the default of 400 would cut the dump.
- Not run: `selftest-all`, the native self-test, the swap audit (needs rows for the two new hooks), savestackmap, savenames and savedlanding suites on this code. Run them before the merge.

**What B can rely on** (read in the IL of ScriptCore 1.69, Steam has the same lines):

- `Write` writes all tasks first and the method table after them, so the set of mapped stubs is complete when the table is written. The table and the yielded method go through `IPersistWriter.WriteReference`; the interface has only `WriteReference`, `WriteField(object, Type)` and `WriteTypedField`, and nothing casts the writer back.
- One table entry is shared by all tasks. A stub that is mapped in one task and left as today in another gets the game's name for both; a load finds it by checksum either way (`SsRemap`) [inferred, not run].
- Field number = parameter number, the locals come after the parameters (the game's own stack trace reads them so): use it for `TypesFit` and for the `Route` argument of `BuRouteHook`.
- The three readers are 8 to 9 bytes of IL around a native call, not one of the shapes the game inlines.
- Level: hook k on a method gives the stub level k-1 and the method level k. A hook without a stub also counts; the game's body is then never found and the stack stays as today. `UiCaches.cs` swaps without `Patch`: no record, so "our code in the stack".
- A save can hold thousands of tasks (10,784 in one BP save): keep the facts per method in a cache and read fields only when a hooked method is in the stack.
- A method of a generic class makes `GetMethodFromHandle` throw: treat it as doubt, not as the game's.
- `ActSync`: `sAct` is created once while the delay probe is on and no clearing at world load was found in the assignments; it holds times only. Read `ActDelayCore.SyncBegin`/`SyncEnd` before `ReceiveHook` and `SyncWaitHook` go on the list, else leave both out.

**Why household Sims are not exempt** (put this in the design doc with B): the map makes the save equal to the one the unmodded game writes for the same stack. Leaving household Sims out would keep exactly the fault for the Sims the player cares about most (reset at load without the mod). The running stack is not touched. The rule applies to changes of behaviour; here vanilla is the target.

The design text (docs/1016 §9 to §11) is on `bugfix/v035-saves-1214`, not on this branch.

Build script: `ssd/build.sh` in the session scratch folder, package prefix in `ssd/name.txt`; wait for the machine's slot first (`waitfor.ts no-proc capped.ps1`).

## Part 1c, B: the hooks are written (branch `feature/save-stack-map-b-1214`, 2026-12-14)

Done, offline only:

- `SaveStackHooks.cs`: records per hooked method (`SmRecord`, called in `Patch` right before its swaps), the four hooks (`Write`, `GetTaskContext`, `GetFieldValue`, `ResolveFieldReference`), all or none. Switch `savestackmap` (`SwDefault` false, `CheckLiveMap.cs`). One line per save: `savestackmap: written=.., mapped=.., no hook frame=.., left as today=.., <reason>=.., refused=..` (a nested save adds `nested=`). The counts are per save now, `Refused` is per session.
- `SavedStacks.cs`: the table build of `SsRemap` is the shared `SsTable`; `SsFinds` answers for twins.
- `node tools/selftest/savestackglue/run.ts`: 164 checks, 59 of 59 mutants killed. It proves the glue against stand-ins, not against the game.
- The `ActSync` point is closed: `ActDelayWorldLoad` clears the marks at a world load [read in the code]. Both hooks are on the list. docs/1016 §12 has the skipped ends per class and why household Sims are not exempt.
- Swap audit: four rows (the four hooks, read by hand in the IL), gate ok.

**Not done:**

1. **Neither edition has been compiled with this code.** No package, no registration. Scripts in the session scratch folder: `ssb-wait.sh` waits for the machine's slot and then runs `ssb-all.sh` (both builds as `save-stack-map-1214-ea169` and `-steam167`, then the suites). Not started: other branches were still in line. Check first that the suite names in it exist.
2. The refs check, the core's own mutants (`SaveStackMapCore.cs` got `StartSave`, `Failed`, `Nested`), `selftest-all`, the native self-test.
3. Not proven until a game run: `SwapMovesLayout` may refuse `ValueHook` or `ResolveHook` as too small. `refused=` is then above 0 and nothing is mapped; the `applied` list of `patches` names the hook. With the switch on and a refusal there is NO `savestackmap:` line at all, so a queue must check that the line is there.
4. The game queues (EA and Steam): save with the mod and the switch on, load without the mod and with it, count Sims that start over, against a run with the switch off. Copy the shape of `save-stack-dump-1214-*.json` and the removal queues of `test/save-removal-1214`; repro entry, regex cases, fix-repro-check, dry run. The dump queue must have run first: the position formula is still [inferred].
5. Merge with `bugfix/v035-saves-1214`: docs/1016 §9 to §11 are there, §12 is here.

## Part 1c, C: removal queues (2026-12-14, written, not run)

- `save-stackmap-1214-ea.json` and `-steam.json`, 8 loads each, about 46 min [estimate]: unmodded reference (make, load), switch off (make, load without the mod, load with it), switch on (the same three). Repros `save-stackmap-make-van|off|on` and `save-stackmap-load`. Run them only after `save-stack-dump-1214-*` has shown off=0.
- The queue fails by itself on: no `savestackmap:` line with `mapped` above 0 and `refused=0`, a `wrong position`, `position not checkable` or `error` count, an `OFF` or exception line of the dump (it runs in the same save), a script error in an arm with the switch on.
- `tools/harness/save-stackmap-verdict.ts` with the eight job logs (order in its header) compares the loads: household Sims that start over although the unmodded game keeps them, missing Sims and objects, other Sims not fewer than with the switch off, anybody who starts over with the mod. Exit 2 = no verdict: fewer than 20 busy Sims, or the switch-off save restarts nobody. 10 of 10 mutants killed.
- The restart count comes from `sim_gone_load` (the game's own `ObjectStackLoadFailed` event). The dry run accepts it in jobs without our mod; that it counts there is [inferred, not run]. An unarmed counter gives no verdict.
- Limits: object types are not compared, only the total; the load of an old v0.3.4 save is in the queues of `test/save-removal-1214`, not here.

## Part 1c, D: merged, tested together, queues ready (2026-12-14)

Done on `feature/save-stack-map-b-1214`:

1. Merged `bugfix/v035-saves-1214` (83c739dfa). `save-names.ts` is that branch's version, docs/1016 has sections 9 and 12, `saved-hook-names.ts` says 1418 released, 0 lost. `VnInst` is only the landing place for old saves now; its entry in the hook list does nothing (docs/1016 §12).
2. The two `Write` hooks together: `savestackglue` runs the delegate hook of `SaveNames.cs` on a mapped stack (each alone, both, an error in one), with the engine's writer and with ours. `run.ts` fails when the order in `Fixes.cs` is not names, stacks, serializer probe; two mutants in `Fixes.cs`.
3. One package for everything: the dump queues name it too, with the dump on and the map off. The branch `feature/save-stack-map-1214` is not run.
4. `save-matrix-stackmap-1214-ea.json`: full save matrix with the map on, on three saves (`save-matrix.ts --script-on savestackmap`, read back at the start and the end). Not run.
5. The counter for Sims that start over works without our mod [read in the code, not run]: `sim_gone_load` in the test agent subscribes to the game's own `ObjectStackLoadFailed` event before the load and uses nothing of ts3fixes; a failed arming stops the job (`cycle.ts`), and `save-stackmap-verdict.ts` gives no verdict when any load reports `resets_armed` false (mutant "unarmed reset count accepted"). `save-removal-verdict.ts` (test/save-removal-1214) judges household resets only when the counter is armed: an unarmed one passes there.
6. Design doc: docs/1018.

Built from 86d0af04c, both rows in `builds.json` (`savestackmap` and `savestackdump` off by default):

- `ts3fixes.package.save-stack-map-1214-ea169` 48456b36b285, `-steam167` 3c52e4934325. Refs check 0 unresolved.
- Suites pass: savestackglue 172, savestackmap 205168, savenames 246, savedlanding, socialworker 409, plantalarms 81, vacation; swap audit ok; 0 of 1418 hook names lost.
- Mutants, all killed: core 61, glue 59, order in `Fixes.cs` 2, `SaveNames.cs` 31.

Open before the gate:

1. `fix-repro-check.ts` fails: the switch `plantalarmrepair` (from the saves branch) is missing from the agent's names list in `PatchHandlers.cs`.
2. `builds.ts --self-check` fails: the row `save-stack-dump-1214-ea169` has no `tuningDigest` (the Steam row was not reached). Nothing uses those two packages any more.
3. Dry runs with the real packages: `save-matrix-stackmap-1214-ea` complete, rc 0. The two dump and two removal queues passed the preflight and were then cut by a 30 s limit: run them again with more time.
4. The build regenerated `CheckLiveMap.cs` without the row for `savestackmap` and `savestackdump`; reason not checked.

### For the gate agent

- Base for the gate check is the merged saves branch, never local master: `node tools/harness/gate-check.ts --branch feature/save-stack-map-b-1214 --base 83c739dfa`.
- `tools/selftest-all.ts` differs from that base (two lines): run `node tools/harness/gate-check.ts --run-mutants tools/selftest-all.ts`.
- Order of the game jobs: dump (`off=0`), then removal queue with its verdict script, then the save matrix. `savestackmap` stays off by default until all three have passed.
- `queue.ts --self-check` needs `TS3_LAUNCH` unset on this machine.
- Do not rename files to get around the save rule (docs/1011 rule 25).

## Part 1c, E: merged again, built as save-stack-map2-1214 (2026-12-14, read this section first)

Replaces the pins, packages and gate base of part D.

1. Merged `bugfix/v035-saves-1214` at 052cc15cd (gated) and `test/save-removal-3-1214` at c9088cb85 (corrected planting, one removal queue, no verdict when the counter for Sims that start over is not armed). The four points under "Open before the gate" in part D are done.
2. Lost row in `CheckLiveMap.cs`: `check-live-map.ts` only read `Patch(...);`. The four hooks here are applied with `if (!Patch(...)) ...Refused++;`, which gave no row; hooks with `if (!Patch(...)) Call(...);` got a row with 0 swaps. Both forms count now (self check, two mutants). The earlier row was written by hand. `savestackdump` is found because the hook calls it as `Fixes.SaveStackDump`.
3. Packages, built from 505cc8651 (both switches off by default, not run): `ts3fixes.package.save-stack-map2-1214-ea169` 127543fd7560, `-steam167` 14b07b0a3e44; test agent `ts3agent.package.save-stack-map2-1214-ea169` 26a4ae20119a, `-steam167` 8a9ac8bf6fc6.
4. All five queues name these. The save matrix had an older test agent that does not know `savestackmap`, so it could not have turned the switch on.
5. The three `save-stackmap-make-*` repros warm the world to summer first, with the steps of `save-removal-timers-make-van`: Baseline-BP is in winter, and EA's Tend Garden refuses a dormant plant [read in the EA 1.69 code]. That the plants there would have been dormant was not seen in a game.

Order on the EA machine: `save-stack-dump-1214-ea` (one job, about 8 min), `save-stackmap-1214-ea` (8 jobs, about 52 min plus start and end), `save-matrix-stackmap-1214-ea`. Go on to the next one only when the one before has passed; the estimates are not measured. Gate base: `--base 052cc15cd`.

Checked on this content: suites savestackglue 172, savestackmap 205168, savenames 249, savedlanding, socialworker 417, plantalarms 83, vacation, cloudedcensus; `builds.ts --self-check`, `fix-repro-check.ts`, `saved-hook-names.ts` (0 of 1418 lost), swap audit. Mutants with a record: SaveStackHooks 59, SaveStackMapCore 61, SaveNamesCore 21, selftest-all 14, check-live-map 2, Fixes 2, save-removal-verdict 21, save-stackmap-verdict 10; none survived. `registry.ts check` lists 10 problems, the same number as on the base branch.

**Still to do, nothing of it was started:**

1. Dry runs of all queues with the new pins and the changed repros (no short time limit).
2. Light list checks: selftest-pure, docs index, `repros.json` order.
3. `selftest-all.ts --defer-timing` and the gate with `--base 052cc15cd` on the branch head; commit nothing afterwards.
4. Game runs only after Rodney's hold is gone.

Part 1c, E, dry runs (2026-12-14 night): all 7 queues pass `queue.ts --dry-run` (preflight ok, no P lines). Fixed on the way: the two removal queues named the older agent package (repin to save-stack-map2-1214); 5 stackmap and 4 removal repros had long `until` waits without a progress guard (rule wait-progress, a violation from 2026-12-15T04:00Z), they carry `sameMaxS` now (120 s for the warm-up, 150 s for the save wait). Light checks: builds.ts --self-check, fix-repro-check, check-docs-code, lint-repro self-check ok; registry.ts check 5 problems (base has 10). Next: selftest-all and gate on the head, nothing committed after.

Part 1c, F (2026-12-14 evening): merged `test/save-removal-3-1214` at 9ae3d0876 (runner fix, 2 to 8 Sims rule, corrected planting), conflicts kept both sides (repros.json by id: the 9ae3d0876 version of the seven shared repros). `mods/ts3fixes` is unchanged by the merge. The merged source builds the same test agent bytes as save-stack-map2 (EA 26a4ae20119a), registered again as `save-stack-map3-1214` so it is newer than removal-plant-1214 in the lineage; all queues name it. The stack dump and stack map fixed arms run the v0.3.5 asi and ini (EA earc-v035-1213b, 5308923c5fcf) with the version read-back `350-v035rc1`. The three Steam queues (stack dump, stack map, removal all) are on `test/save-stack-map-steam-queues-1214`: the Steam v0.3.5 asi and ini (`ts3native.asi.steam-v035-1213b`, `ts3native.ini.steam-v035-1213b`) are missing on this machine, so their dry runs fail the pin check. The 4 EA queues pass `--dry-run`. Gate base 052cc15cd.

## Part 1d: the removal test must prove something (branch `test/save-stack-map-value-1214`, 2026-12-14, not run)
Test and tool files only; native and `mods/ts3fixes` are those of 3041de5bf.

**Expected result on `test/stack-map-hooks-1215`: PASS [inferred, not run].** The hooks a walking or plant-tending household Sim sleeps under (`SflRouteHook`, `TsRouteHook`, and the door, stair, lane, line and trip hooks) are on the reviewed list now (docs/1016 section 13), so their stacks are mapped. The queue runs `stack-map-hooks-1215-ea169` (source 8b864e3e5). On 3041de5bf the household was expected to FAIL, because those hooks were not reviewed there. `unseenfbfinish` is off in this queue, so the `UfFinishActionHook` entry is not exercised.

- Order: the switch-off pair first (`ssm-make-off-ea`, `ssm-load-off-removed-ea`). An empty test ends after 1 job (about 8 min, fewer than 8 frames of ours in the dump) or 2 jobs (about 13 min, no household Sim or no other Sim starts over: repro `save-stackmap-load-off`).
- Household: Bo gets a Go Here to the farthest community lot right before the pause, polled until he walks and checked again in the paused game. The walk sleeps in `SimRoutingComponent.DoRoute` under `BuRouteHook.RouteHook` (`mods/ts3fixes/src/BlockedUse.cs`). Gale does Tend Garden (second case: the repro does not demand that she tends when the game saves, but the verdict judges every household Sim, so if she is busy then she must not start over and must go on with her interaction).
- New step `setup_sims` before `garden_plant`: without it both Sims stand on the street and the step refuses (seen in the removal test of the same day).
- Dump on in the switch-off save. `save-stackmap-verdict.ts --dump <make-off log> <make-off ts3native log>` prints the stacks with a frame of ours, household and others apart, and the top 10 frames. The Sim ids of `sims_activity` tell who is household.
- Verdict: ten arguments now (the eight job logs in the old order, then the ts3native logs of make-off and make-on). NOT PROVEN (exit 2) without a frame of ours on a household stack or on another one in either save, when the switch-off save restarts no more household Sims or no more other Sims than the unmodded one, or when the dump is cut at 300 stacks. 17 of 17 mutants killed.
- Minimum 8 mapped stacks and 8 frames of ours: docs/242 section 7 measured 35 (BP) and 12 (IP) refused stacks after the mod was removed; the lower one less 30 percent. That was the package of 2026-11-06; no midday dump with the hooks of today exists yet. Look at the first `--dump` before trusting the number.
- `scriptErrorsMax` 0 on all eight jobs. An error in a job without our mod then stops the queue: read it before calling it ours.
- Time: about 49 min expected (3 x 8 + 5 x 5), 110 min by the job limits (3 x 15 + 5 x 13). A make job is estimated at 7.6 min (5.5 measured for a like job, plus 2.1 min of play), a load at 5.
- The walk wait of 30 s is a cap without a measurement behind it.
- The Steam queue on `test/save-stack-map-steam-queues-1214` needs the same order, keys and `save-stackmap-load-off`.

## Part 1e: Bo's walk surely starts (branch `duet/stack-map-walk`, 2026-12-15, not run)
Queue save-stackmap-1214-ea stopped at job 1: Bo never started the walk to the far community lot (the route check failed, Go Here `FailedBecauseNoDestinationSpecified`, the second plan ended where he stood). Tools, repros and test suites only: `mods/ts3fixes/src`, `native/` and `mods/ts3agent/src` are those of ee6396a06, so the registered builds and the pinned agent stay valid. The Steam queue uses the same repros and gets the same steps.

- Target: new local step `walk_target` (`tools/harness/walk-target.ts`, run by `repro.ts`). The pinned agent has no `@madelot` root, so the harness builds the same thing from commands it has: 24 draws of `@household.LotHome.GetRandomPosition(true, true, LotTerrain)`, farthest from Bo first, at most 5 candidates at least 2 m apart. Each gets the route test before the order (`sim_route_to`, the game's planner for Bo, then `route_points` for the length). The first with a `Succeeded*` plan and a route of at least 12 m gets `go_here {exact: true}` to that very point. One log line per candidate with its result; `hollow: ...` when none passes, the lot is not the made one, or 30 s pass.
- Distance: no walking speed is measured in the repo. 2.5 m/s [guess] is the fastest documented value (docs/202: 2.5 m per Sim minute [inferred], at about 1 s per Sim minute at normal speed, docs/51 I-624-4 [inferred]; docs/697 has 1.4 m/s). The game is paused before the save, and the paused check proves Bo still walks then, so the walk must last from the order to the pause: 3 polls 0.5 s apart plus answers of up to 0.5 s [guess], then the pause, about 3.5 s; with 30 percent reserve 4.6 s, so 11.4 m: the floor is 12 m, the farthest routable draw usually gives more. The first game run logs the measured speed (`moved on 2 polls in a row: ... (V m/s)`), and the verdict prints it.
- Really walking: after the order, `sim_where` Bo until `routing` and the new until key `moves` (position changed by 5 cm or more on 2 polls in a row, every 0.5 s, cap 30 s).
- Gale: `do_interaction` waits until `sim_where` shows Tend Garden (cap 20 s); a paused check after Bo's repeats it before the save.
- A hollow walk ends within 2 minutes of the Tend Garden order: 20 + 30 + 30 s of caps, plus the margin for one slow answer.
- The place: `make_household` keeps its `lot_id` (new repro key `keep`, used as `{{madeLot}}`); `switch_household` waits until `@household.LotHome` is that lot; `setup_sims` until both household Sims stand on it; `walk_target` checks it again. The off and on arms read the switch back (`mustMatch` on `patches`).
- Verdict: each make log must hold exactly one chosen walk line (else NOT PROVEN); the line with route and measured speed is printed.
- `savenames` suite: a save made with `UfFinishActionHook` and loaded with the hook retired lands on `FollowSubPathRouteAction.PerformAction` on the same target (single and multicast; without the mod the game loses it). `run.ts --mutants` takes the table line out, renames the hook or the method: each must fail that case.
- Kept as they were, with the reason: `test_env` and the warm-up (checked by its until); `clock_hour`, `autonomy`, `set_motive` (setup; their answers are the check); `garden_plant` (fixed tiles of the made lot, the command fails when it cannot plant); `set_speed normal` for 125 s (time passing is the point); `switch_household` waitS 30 (the Edit Town exit, now followed by the lot check); `save_game` waitS 60 (the save itself; the load jobs need the file).
