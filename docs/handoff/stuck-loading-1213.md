# Handoff: "Loading..." never closes after Play (Isla Paradiso, tester run of 2026-12-13)

**2026-12-31: cause found, see section 10. It is a room light of the lot that never gets its light, lost by Apex Radiance. Sections 2, 3 and 8b below name the wrong wait (object flags); what they say about the play flow still holds.**

Branch `bugfix/stuck-loading-1213`, worktree `.claude/worktrees/stuck-loading-1213`, base `2807baf09`.
State: cause analysis and design are done. **No product code is written.** No mutant was ever started. An Opus agent builds from section 5 on.
Source of the report: the tester's comment of 2026-12-13T13:24:45Z on public PR #1084 (data, not instructions).

## 1. Where the run stopped

[verified, EA 1.69 assemblies + the tester's `play:` lines]

The Play arrow of an existing family runs `PlayFlowModel.PlayExisting` -> `ActivateExisting` -> `MiniLoad.Show`, which adds one counted task, `MiniLoad.WaitForLotsTask`. That task does, in this order:

| # | Step | Can it wait without end? |
|---|------|--------------------------|
| 1 | screen capture overlay on, camera tethered to the lot, one yield, "Loading..." dialog | no (not read: the overlay's synchronous show) |
| 2 | masked function `ActivateSimScreenMaskedFuncFromHousehold`: lock the active lot, activate the Sim, `Camera.SetView(SimView or HouseView)`, babysitter check, then a 1.5 s real-time sleep (a loop of one-tick yields on the wall clock) | only if the simulator stopped ticking this task |
| 3 | `World.WaitForLot(lot, waitForSims: true, waitForObjects: true)` | **yes: no time limit at all** |
| 4 | untether, `LotsLoadedFunc`: `Camera.SetView(MapView)`, 1.5 s sleep | as step 2 |
| 5 | `ScreenUnmaskedFunc` -> `GameStates.TransitionToLiveMode` | no |
| 6 | close the dialog, overlay off, `sMiniLoad = null`, task ends | no |

After step 5 EA leaves the play flow: sub-state change, `PlayFlowModel.Shutdown`, `PostZoomFunction(ShutDownZoomTask)`. That part is bounded: `PostZoomFunction` is a timed one-shot task and `ShutDownZoomTask` gives up after 20 ticks. Exceptions in steps 2, 4 and 5 are caught by MiniLoad and close the dialog.

What the lines of the stuck run say:
- `ui tasks 1 -> 2 by ... MiniLoad..ctor`, then `2 -> 1 by Dispose` after "PlayGame returned": the task that ended is the Play arrow's `PlayGame`. **The one task left is `MiniLoad.WaitForLotsTask`**, not `OnNavigation` (the tester guessed the other one).
- "household active after 328 ms" and the Skewer line: step 2 got past `ActivateSim`.
- one `OnCameraMapViewEnabled`: map view went off, the `SetView` of step 2.
- the second `OnCameraMapViewEnabled` (map view on, step 4) and the sub-state change (step 5) never came, the dialog stayed, the count stayed 1: the task was alive and blocked.

So the task stopped after the `SetView` of step 2 and before the `SetView` of step 4: in the sleep of step 2 or in `World.WaitForLot`. Our own tasks kept writing `diag:` lines, so the simulator was ticking, which leaves **`World.WaitForLot`** [inferred, strong: the only step in that window without an end while the simulator runs].

Hypothesis A (zoom never finished): **ruled out** [verified]. The zoom task is only posted in `PlayFlowModel.Shutdown`, which was never reached, and it is bounded.
Hypothesis C (swallowed exception): **ruled out** [verified]. A caught exception sets the flag false and MiniLoad closes the dialog and ends the task; the dialog stayed and the task stayed.
Hypothesis B: the step is right, the "unloaded lot" part is wrong, see section 2.

## 2. What `World.WaitForLot` waits for

[verified, Steam 1.67 exe, read from the disassembly; EA 1.69 addresses not mapped yet]

- Managed `ScriptCore.World.WaitForLot` builds a mask (`0x200000` Sims, `0x1000000` objects), calls the internal call `World_WaitForDetailedLots` (`0x78F1A0`) and blocks the script task until a native callback answers.
- Native: a waiter object (ctor `0x789100`) starts a poller (`0x7892A0`). The poller's handler (`0x7891C0`) runs once per frame on message `0x76B1945`: it calls `0x700DC0(lotId, mask)` and posts the message to itself again while the answer is true.
- `0x700DC0`: looks the lot up in the lot table (`+0x1074` of the lot manager). **Lot not in the table: answer false, the wait ends at once.** Otherwise for each level of the lot it calls `0x6EDBB0`.
- `0x6EDBB0`: gathers the level's scene objects from its quadtree (`0x6E4EF0`), and answers true if any object whose type mask (`+0x44`) meets the wait mask has flag bits `0x42` set at `+0x40`.

So the wait ends when **no Sim and no object on the chosen lot has flag `0x02` or `0x40` set**, or when the lot is not in the native table. It never times out and has no progress test.

Consequences:
- A lot that is unloaded, clouded or empty cannot hold this wait: fewer objects means fewer flags [verified for "not in table"; inferred for "objects missing"].
- One object or Sim on the lot whose flag never clears holds it forever.

Not known [inferred only]: what the two bits mean. The likely reading is "model or detail not loaded yet" (the camera is tethered to the lot to force its detail in). I did not find the writer: the bits are not set by a plain `or [x+0x40], imm` anywhere in the exe, and the two generic setters at `0x594300` / `0x594330` belong to another object. This is the open question. Add it to docs/51 as an inference when the code is built.

## 3. Can our code cause it?

- Unloading the chosen lot during the flow: no path found. `Household.ActiveHousehold` is null in the play flow, so re-cloud (`CloudedRecloud.cs:2836`) and frozen page-out (`CloudedFrozenPageOut.cs:855`) refuse every lot as unknown scope [verified at these two sites; other page-out paths not read].
- Page-in during the wait: while `GameStates.IsPlayFlowState` is true (it stays true until step 5), `CbTick` runs `CbPageAll("play flow", vacantOnly: true)` (`CloudedBorn.cs:2540`, body at 2248). That creates objects on vacant lots only, not on the chosen lot, so it cannot set a flag there [verified, code]. An inhabited home is not clouded at a new game's mark (docs/370 sec. 217) [earlier note, not re-checked].
- A sliced page-in of the chosen lot in flight would only make the wait longer, not endless, unless one of the objects it creates keeps its flag [inferred].
- Not excluded: an object of ours on the chosen lot that never gets its model (a twin, a proxy, a born object created while the lot was at low detail). Needs the pending-object line of section 5.2.
- Not excluded: Apex Radiance. The access violation at `ApexRadiance.asi+0xF934A` happens during the household change in every run; if it sometimes hits while a model load for this lot is in flight, that load is lost and the flag stays [inferred, a race would fit "1 run in 5"].

Verdict: **EA's wait is endless by design [verified]; who leaves the flag set is not known.** Players without clouding can get it too if any object or Sim on the home lot never finishes loading [inferred]; the wait itself is vanilla code on both editions.
Nothing found in CloudedBorn.cs `CheckReady`, the passes or `EnsureLotObjects` (the other agent's parts were not edited and are not named as the cause).

## 4. What to ask the tester (text for Rodney, do not post from an agent)

1. All `clouded:` and `cloudedborn:` lines of the stuck run that contain `08F3005284FC98B0` (the lot id 644859526062577840 in hex), and the `clouded: cost` line before Play.
2. Was it a new game or a save? If a save: was it saved by a build with clouding?
3. If it happens again: a hang capture (stacks) while "Loading..." is up, and the run's full `ts3native.log`.
4. Does it happen with Apex Radiance off? (One try is enough; not a request to bisect.)
5. After the build of section 5: the `play: wait` lines.

## 5. Build plan (Opus)

Three parts. Each is small. Both editions in one source (`#if` not needed: only managed EA API that exists in 1.67 and 1.69; check with both `TS3_REF_DIR`s).

### 5.1 Pure core: `mods/ts3fixes/src/PlayWaitCore.cs` (new, no game types)

```
enum PlayWaitStep { NotStarted, Masked, LotWait, AfterLot, Done }
struct PlayWaitFacts { bool miniLoad; bool householdActive; bool inLotWait; bool lotWaitDone; bool mapView; bool live;
                       int lotObjects; int lotSims; int pending; bool oursBusy; }
static PlayWaitStep Step(PlayWaitFacts f)
static bool LogDue(int elapsedMs, int lastLogMs)                  // true at 10 s, 30 s, 60 s, then every 60 s, at most 8 lines
static bool Moving(PlayWaitFacts prev, PlayWaitFacts now)         // any of lotObjects, lotSims, pending changed, or oursBusy
static bool EndDue(bool guardOn, PlayWaitStep step, int inLotWaitMs, int stillMs, int minMs, int stillMinMs)
```
Rules:
- `Step`: `!miniLoad` -> Done; `inLotWait && !lotWaitDone` -> LotWait; `lotWaitDone` -> AfterLot; `householdActive` -> Masked; else NotStarted. Without the wrapper of 5.3 (`inLotWait` never true) the logger falls back to: `householdActive && !mapView` -> "LotWait or sleep".
- `EndDue` is true only if: guard on, step is LotWait, `inLotWaitMs >= minMs` (default 120000), `stillMs >= stillMinMs` (default 60000; time since `Moving` was last true), and `!oursBusy`. Any movement resets `stillMs`. Unknown (`pending < 0`) does not count as movement and does not block.

### 5.2 Logging, always on: `PlayTrace.cs`, `PlayWatch` (lines 267-296)

Today `PlayWatch` returns when the household is active, right before the part that hung. Change: after "household active", keep the loop while `Sims3.UI.GameEntry.MiniLoad.Loading` is true (no upper time limit, one cheap test per frame; ends when `sActionGen` changes or the world shuts down). When `LogDue`, write one line:

`play: wait <step> <elapsed> s, lot 0x<id> "<name>", table <in|out>, row <none|born|out|slicing|loading>, objects <n>, sims <n> (<names of household Sims not on the lot>), pending <n|?>, camera <view> tether <lot|none>, lot locked <bool>, substate <x>, speed <x>, ui tasks <n>, ours busy <bool>`

Sources: `LotManager.GetLot`, `CbIndex`, `RcIsOut`, `RcSlicing`, the Spi queue test used at `CloudedBorn.cs:2551`, `lot.GetObjects` count, `Household.AllActors`, `CameraController` view and target, `LotManager.ActiveLotLocked`, `GameStates.GetCurrentSubState`, `UIManager.TaskCount`. `pending` is `?` until 5.4 exists. Wrap every read in try/catch like the rest of the file. When the loop ends: `play: wait ended after <ms> ms, step <last step>`.
Counters (reserve through `tools/registry.ts`, never by hand): `playwait lines`, `playwait longest ms`.
No switch: logging only, at most 8 lines per Play. Household: nothing is changed, text only.

### 5.3 Guard: tuning `kPlayWaitGuard` (switch `playwaitguard`), default OFF until the repro of section 7 passes

Decision for Rodney: ship it on once the forced repro passes (rule "rare fixes on by default"), or keep it off because nothing proves the cause yet.

Place: patch the managed instance method `ScriptCore.World.WaitForLot(ulong, bool, bool)` (ScriptCore.dll; it is called through the `IWorld` interface, so it is never inlined and is not compiled before the first Play). Apply it in `ApplyPlayHooks` (`PlayTrace.cs:95`) with the existing `Patch(...)` helper, hook class `PlayWaitHooks`, `WaitForLotHook` / `WaitForLotOrig`. If `Patch` refuses ScriptCore, say so in the report and stop: do not patch `MiniLoad` or `ActivateSimScreenMaskedFunc` (an earlier patch of the latter hid it from reflection).

Hook body:
- Switch off, or the caller is not inside a MiniLoad (`!MiniLoad.Loading`): call the original, unchanged.
- Else: start a `LoopTask` (not counted in `UIManager.TaskCount`) that calls `WaitForLotOrig` and then sets `done` and the result. The calling task loops `Simulator.Sleep(0)` until `done`, feeding `PlayWaitCore` each second. When `EndDue`: count it, write `play: wait ENDED by guard after <s> s: lot 0x<id>, still for <s> s, pending <n|?>, first pending <object or ?>`, return true. The EA flow then continues exactly as in a good run (steps 4 to 6, live mode, Shutdown).
- The helper task stays blocked in the native wait. It is not counted, holds nothing, and only sets a flag if the native side ever answers. Log `play: late native answer after <s> s` in that case. Counter: `playwait guard fired`, `playwait late answers`.

Why not finish the flow from another task: the blocked `WaitForLotsTask` would stay counted (the Play arrow and Edit Town single tasks only run at count 1), and if the native wait answered later, EA's tail would run a second time in the middle of play (map view, live transition).

Household rules: the chosen lot is the household's own. The guard only fires after 120 s in the wait with 60 s of no movement and none of our work in flight, where vanilla would never continue; before that the result is vanilla's. It never fires while anything moves. `HouseholdToo` does not apply (no exemption is lifted). State this in the switch comment.

Open risk to check in the build: `GetCallbackResult` uses the calling task's callback delegate. Confirm from the ScriptCore code that a wait started on the helper task answers on the helper task (it is how every task waits), and that two tasks may wait at once.

### 5.4 Optional, native, RUN FIRST for the cause (only if Rodney wants a native build now)

A read-only export in ts3native, `PlayWaitPending(lotId, mask, out count, out firstObject, out flags)`, that walks what `0x700DC0` / `0x6EDBB0` walk, on the sim thread. It fills `pending` and names the object. Needs the EA 1.69 addresses (`tools/exe-addr-map.ts`, `tools/exe-port-diff.ts`), `tools/hook-sites.ts --check` (no detour, read only), a native selftest on a dummy. Without it the guard still works on the managed signals, with less proof.

### 5.5 Prevention on our side (small, safe)

In `PlayExistingHook` and `PlayBinHook` (`PlayTrace.cs:231`, `:238`), before the original: `CbFirst(LotManager.GetLot(lotId), "play")` inside try/catch. A chosen lot that has a clouded row is whole before EA activates the Sim and waits. No-op when the lot has no row. `CbFirst` already exists (`CloudedBorn.cs:2394`); do not change it. This is not the proven cause; it closes the case "chosen home is clouded" (old saves, docs/370 line 1274 has the same worry for `LiveModeState.WaitForLotLoad`).

## 6. Self-test and mutants

`tools/selftest/playwait/run.ts` + `PlayWaitTest.cs`, same shape as `tools/selftest/blanktns` (csc, `PlayWaitCore.cs` only). Cases:
1. Steps: each of the five, plus the fallback text without the wrapper.
2. `LogDue`: true at 10, 30, 60, 120 s; false at 9.9, 29, 59 s; never more than 8.
3. `EndDue` false: guard off; step Masked; step AfterLot; 119 s in the wait; 59 s still; `oursBusy`; an object count change at 110 s (must push the earliest end to 170 s).
4. `EndDue` true: 120 s in the wait, 60 s still, pending unknown; the same with pending 3 unchanged.
5. A model run: a fake native wait that never answers; with the guard on the flow reaches Done at 120 s; with it off it never does (this is the test that fails without the fix). A second model where pending falls by one every 50 s for 10 min: the guard never fires.
6. Late answer after the guard fired: counted once, flow not run twice.

Mutants (`tools/harness/run-mutants.ts`, one run per machine, check `git diff` after it): `>=` to `>` on both thresholds; drop the `!oursBusy` term; drop the step test; `Moving` ignores `pending`; `Moving` ignores `lotObjects`; `LogDue` 10 s to 5 s; reset of `stillMs` removed. All must be killed.

Compiles: `node tools/setup/build-fixes.ts` once with `TS3_REF_DIR=game-copy/assemblies-ea169` and once with `game-copy/incoming-steam167/x/assemblies-steam167` (main checkout paths), through `capped.ps1`, one at a time. No build registration until the fold.

## 7. Repro queue draft (do not start; correctness only; no save, no travel)

`tools/harness/queues/play-wait-ip-1213-ea.json`, Isla Paradiso, Apex + bridge, the EA laptop's tested set plus this build. Template: the `picker_play` jobs in `tools/harness/repros.json` (step `picker_play`, until `picker_state` live + target_active).

- Job A, natural, 6 loads: new game, pick the same household as the tester (Alto, "Luxury Villa"), `picker_play`, wait for live with a 180 s limit (the harness limit must be longer than the guard's 120 s). Checks: `scriptErrorsMax: 0`, household untouched, switch read-back `playwaitguard`.
  - pass: `^ts3fixes: play: wait ended after \d+ ms, step (AfterLot|Done)` once per load
  - info, not a fail (events-not-fired rule): `play: wait LotWait (30|60) s`
  - fail: `play: wait ENDED by guard` with `pending [1-9]` falling in the lines before it (a moving load was cut)
- Job B, forced, 2 loads: debug tuning `kPlayWaitTestStall` (default off, never in a release set; the helper task does not report the native answer) with `kPlayWaitGuardMinMs=20000`, `kPlayWaitGuardStillMs=10000`. Pass: `play: wait ENDED by guard after 2\d s`, then live and `PlayFlowModel.Shutdown` in the `play:` lines, UI task count back to its value before Play. This is the repro action of the guard; label it as a stress case.
- Job C, the chosen lot not whole: only if a save with a clouded home exists on this machine; else leave it out and say so (no forced repro of a case normal runs show by themselves).

regexCases (each regex needs a matching and a non-matching line in the queue file):
- match `ts3fixes: play: wait ended after 5321 ms, step Done`; no match `ts3fixes: play: wait LotWait 30 s, lot 0x08F3005284FC98B0 ...`
- match `ts3fixes: play: wait ENDED by guard after 21 s: lot 0x08F3005284FC98B0, still for 11 s, pending ?, first pending ?`; no match `ts3fixes: play: wait ended after 21000 ms, step Done`
- read-back: match `playwaitguard=1`; no match `playwaitguard=0`

Dry run: `node tools/harness/queue.ts --dry-run tools/harness/queues/play-wait-ip-1213-ea.json` (check the flag name in queue.ts first).

## 8. Docs to write with the build

New doc number through `tools/agent-merge.cjs` / `tools/registry.ts`; index line in `docs/index.md`; docs/51 entries: "flag bits 0x42 mean not loaded" [inferred], "a wait on the helper task answers on the helper task" [inferred until read]; PLAN.md "Where things stand" line. Addresses above are Steam 1.67.

## 8a. Build risks checked (second agent, 2026-12-13) and two corrections to sections 2 and 5.4

Addresses are Steam 1.67. The managed classes `ScriptCore.World`, `ScriptCore.CallbackObject` and `MiniLoad` decompile to identical text on Steam 1.67 and EA 1.69 [verified].

**Risk 1, can `ScriptCore.World.WaitForLot` be patched: yes by precedent [inferred, static].** The shipped mod already patches three methods of the same class through the same `Patch` helper (`FindGoodLocation`, `FindGoodLocationOnWorld`, `FindPlaceOnRoadOffScreen`), and `Patch` keeps the vtable slot of virtual methods. The body has locals, so the inline-shape guard does not refuse it. Not seen: a log line `World.WaitForLot: ok`, because nothing was built. Only `MiniLoad` and `PlayFlowModel` (near line 1146 of the decompile) were found as callers in the types read, so it should not be compiled before the first Play. The hook must be an instance class with an instance stub.

**Risk 2, does a wait started on a helper task answer on that task: yes [verified, disassembly].**
- `World_WaitForDetailedLots 0x78F1A0` reads the current task id (host slot `+0x118` = `0xD70E90`, field `+0xBC8`), stores it in a waiter object allocated per call, registers the wait under that id (`+0x120` = `0xD77F30`, map at host `+0x1720`) and yields only that task (`+0x11C`).
- The answer (`0x78E8F0` -> `+0x124` = `0xD77FB0`) uses the id in the waiter. An id that is no longer in the map is ignored. Managed results are keyed by the same id.
- So two tasks can wait at once.
- Open: what a save does with a helper task still blocked in the native wait after the guard fired. Other `LoopTask`s are live at every save (docs/247), but none of them is blocked in a native wait. Check it before the switch goes on, or destroy the helper when the guard fires (then no late answer exists).

**Correction 1: there is a second endless condition before the 0x42 test [verified, disassembly].** The waiter's own loop (`0x792FB0`, message `0x55AF20C7`) asks `0x789370` for the lot. While lot `+0xC1` is set and lot `+0xC2` is clear it keeps waiting and never starts the object poller. Only after that are the flag bits 0x42 tested. `+0xC1` is the active/detailed byte (docs/1007, lotstream.cpp); `+0xC2` is likely "the lot's objects are in the scene", so the stuck part could be the lot's scene add `0xAC1130` [inferred]. `0xC6A020` applies the same two tests to every lot, which supports "still loading" as the meaning [inferred].
The probe must report both bytes; with only the 0x42 count a lot stuck here reads "pending 0". `PlayWaitFacts` needs the two bytes and `Moving` must count a change in them.

**Correction 2: the object poller does not run on the sim thread.** It is posted to `MessageServer 0x44C470`, which docs/94 calls the main server; our internal calls run on the sim thread. Section 5.4 ("on the sim thread") would walk the tree while another thread changes it. Either run the walk as a message on that server, or make it a guarded bounded read that answers "?" on any doubt. Decide this first.

Layout for the walk [verified, disassembly]: manager `[0x11D1CF8]`; hash table at `+0x1074` (buckets `+4`, count `+8`; entry: lot id `+0/+4`, value `+8`, next `+0x10`); value vtable `+8` (level, 0, 0) gives the level node, levels from 0 until null; node `+0x10` -> `+0x1C` = layer (null ends the loop); layer `+8` = tree; tree `+4` = object array; node `+0x20..+0x24` = index list, children from `+0x18` (entry minus 8, next at `+8`). Object: flags `+0x40`, type mask `+0x44`. EA's `0x6EDBB0` also flushes the tree (`0x6E4130`) and writes a static list, so do not call it from another thread.
Not found yet: the class behind the value's vtable `+8` (whether the call is free of side effects), and the object id offset needed to name an object. EA 1.69: nothing mapped.

## 8b. Managed half written, NOT COMPILED (third agent, 2026-12-13)

Written: `PlayWaitCore.cs` (tested: `tools/selftest/playwait/run.ts` ok, 11 mutants killed), `PlayWait.cs` (wait lines, guard, `PwLotWhole`), wiring in `PlayTrace.cs`, `Instantiator.cs`, `Fixes.cs`, `CheckLiveMap.cs`, the tuning list of `build-fixes.ts`, the swap row in `docs/data/swap-stack-audit.csv` (gate passes). No compiler has seen `PlayWait.cs` or the wiring: another agent's selftest-all held the machine the whole time.

Differences from sections 5 to 7:
- The clock counts at most 2 s per sample, so a frozen game or a sleeping laptop is not waiting time. A lot whose object count cannot be read never counts as still.
- "Our work in flight" is `sSpiFlight != 0 || sRcSlice != null || SpiLoading(lot)`. Not `SpiAny()`: it is always true while the sliced page-in is on, so the guard would never fire. Clouded rows, queued page-ins and open checks count as movement when their number changes.
- `kPlayWaitGuardMinMs` and `kPlayWaitGuardStillMs` can go under 120 s / 60 s only with `kPlayWaitTestStall` (test only).
- No late-answer counter: the helper is destroyed when the guard fires.
- EA has no call to read the camera tether: the line gives the distance from the camera target to the lot.
- `PlayFlowModel.EndPlaceStartGame` waits in `WaitForLot` outside a MiniLoad: unchanged vanilla, no guard and no wait lines there.
- The read-back in the log is `settings on: ... kPlayWaitGuard`, not `playwaitguard=1`.

Saving after the guard fired:
- The guard destroys the helper, yields up to 10 ticks and looks its id up again. Gone: log "helper task removed". Still there: log "STILL THERE", and the guard is off for the session (`sPwOff`).
- A task blocked in a native wait is also a normal state at a save [verified, decompiled EA 1.69]: `ScriptCore` `RequestState(yield: true)` (every Sim in an animation) blocks in the same `CallbackObject.GetCallbackResult`.
- Not proven: that `Simulator.DestroyObject` also drops the native waiter of a blocked task cleanly [inferred]. The forced repro's stall ends the native wait first and then sleeps, so it does not test that case either. Only a save in the forced job tests saving live.
- Weak point: without the native probe (5.4) a slow load whose object and Sim counts do not change looks still. The guard would end it after 120 s.

Reserved: counters 9374 lines, 9375 longest ms, 9376 guard fired; docs/1016; docs/51 section 864.

Next, in this order:
1. Compile EA, then Steam: reference folders `game-copy/assemblies-ea169` and `game-copy/incoming-steam167/x/assemblies-steam167` of the main checkout, through `capped.ps1` with a script that runs `TS3_REF_DIR=<dir> node tools/setup/build-fixes.ts` (the session scratchpad has `sl-build.sh`). Wait for other builds with one `tools/harness/waitfor.ts pid-exit`; poll loops are blocked by a hook. Likely errors: name clashes on the `Pw` prefix (`PwHook` belongs to pushwaitskip) and `GetAllActors().Count`.
2. Queue `play-wait-ip-1213-ea` (not written) and two repros in `repros.json`. World file `IslaParadiso.world`, state `PlayFlow`, steps as in `rewind-s1-smoke-sv`. `picker_play` without a name takes the first household by name; whether vanilla Isla Paradiso has the tester's family was not checked. Packages: one with `--on kPlayWaitGuard`, one with `--on kPlayWaitGuard,kPlayWaitTestStall,kPlayWaitGuardMinMs=20000,kPlayWaitGuardStillMs=10000`. Add to the forced job: after the guard fired and live mode, `save_game`, then wait until `save_in_progress` is false. Regex cases from section 7, then the dry run.
3. docs/1016, its line in `docs/index.md`, docs/51 section 864, PLAN.md.
4. The native probe (5.4 and 8a), with both lot bytes +0xC1 and +0xC2 in its output.

## 9. Done / left

Second agent: section 8a only, no product code. It ran out of context on the native reading. Next, in this order: decide the probe's thread, 5.1 core plus self-test, 5.2 lines, 5.3 guard, 5.5, then 5.4. The managed steps do not depend on 5.4 (`pending` stays `?`).
Disassembly needs a 32/64-bit matching capstone: a venv in the session scratchpad works, the system Python does not.

First agent:

Done: flow read end to end, the stopping point, the native wait condition, hypotheses A and C ruled out, the review of our unload and page-in paths in the play flow, this design.
Left: all code (5.1 to 5.5), self-test, mutants, both compiles, the queue file and its dry run, the docs, and the open question of who sets the flag (5.4 or a tester capture).
Scratch (not in git, may be gone): decompiled play-flow types and the disassembly scripts were in the session scratchpad under `sl/`.

## 10. Cause (2026-12-31, Steam 1.67.2, read in the memory of a hung game)

Seen twice on Steam in a new game of Isla Paradiso, household Alto, "Luxury Villa" 0x08F3005284FC98B0 (the tester's lot): once in queue proof-j4 (`ip-water`), once at the 9th Play of a loop "load world, Play, main menu". A normal Play leaves `World.WaitForLot` after 6.4 to 6.6 s. In the loop the wait stood for 25 minutes and was read there.

1. The wait is Correction 1 of section 8a: the waiter wants lot `+0xC2` (detailed view loaded). Nothing on the lot is flagged as loading. [verified]
2. The lot's renderer stands at its last stage, 20. `0xADBBA0` needs every room light of every lit story solved once: `0x69F540` refuses `room+0x104 == 4` (never solved). [verified]
3. 28 of the 29 rooms passed. Story 0, room id 12 had state `+0xF0` = 1 (waits for its light gather), countdown `+0x168` = 5, `+0x104` = 4, and its key was in neither set of its story (changed rooms `treeLevel+8`, pending rooms `treeLevel+0x28`). The update `0x6C7250` only counts down rooms whose key is in the pending set, so this room can never go on. [verified]
4. How the key gets lost: `0x6C7250` gathers inside its walk of the pending set and erases the room's key when the gather returns (`0x6C74F9`, then `0x6C7507`). A room put back to state 1 from inside its own gather still has the old key, the new insert does nothing, and the erase takes the key away. EA's own way to send a room (`0x6C7160`) writes to the changed set, so EA's code does not do this. [verified, disassembly]
5. Who does it: Apex Radiance 4.3.18. `QueueRoom` in `features/level_light_share.cpp` calls the game's invalidate and inserts straight into the pending set, and it is reached from inside a gather (`OutdoorGather` -> `ShareRoofedOpenings` or `ShareRooflessLights` -> `DrainWarmStories` -> `RequeueInnerDoors`). Its guard against the room's own gather covers one of these ways only. [verified in its source; that this exact way was taken in the hung game is inferred: the room was marked again within its own gather, by the time stamps Apex keeps]
6. Apex knows the same loss for the outdoor room and repairs it there: `[RoomGatherQueue] Restored a missing outdoor gather entry` stood 18 times in the log of the 9 loads. Indoor rooms were not repaired.

The tester of 2026-12-13 had Apex loaded as well (the access violation at `ApexRadiance.asi+0xF934A` in section 3).

Fix: in Apex, pull request 265 of `loinyx/Sims3-ApexRadiance` (open, not released). Sends from inside a gather wait for the next room update. The same loop on Steam with that build: 12 Plays, all ended after 5 to 11 s, 0 "Restored" lines, against 9 Plays, 1 hang and 18 lines before.

For us: no clouding fault, no lot kept out, no code change. `kPlayWaitGuard` stays off: it would end the wait with the room still dark, and its forced repro was never written. Not tested: EA 1.69, and the same loop without Apex.
