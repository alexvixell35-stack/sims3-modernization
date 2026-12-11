# 712: load hitch leads from the docs/698 census (ImageSha, unnamed callers, ActiveTopic depth)

Status: built, default off. Game check s2470 (off) / s2471 (on), CI ts3native run 47723994925: same verdict, hash moved to
the worker, no hitch gain measurable in that setup (§1.1). The native parts are built by CI (MSVC) only; no local
native build. The census branch (docs/698, PR #1005) measured the three leads; this doc answers them.

## 1. `imageshaasync`: the module content hash on a ts3native worker

**Cost [measured, docs/698 §1.1].** `AutShadowNative.ImageSha` (ours, docs/218 §5) is the innermost script frame of 20
main-thread hitches in 20 runs, 23.6 s in total, about 1.2 s each. The stall watch stack is inside `bcrypt.dll` (Wine's
SHA-256) under the `ImageSha` internal call. `AutShadow.ModuleCheck` hashes the full bytes of 7 game modules (ScriptCore,
SimIFace, Sims3GameplaySystems, Sims3GameplayObjects, Sims3Metadata, Sims3StoreObjects, UI) once per session, at the first
`GuardSweep`, on the sim thread.

**Why not a size/mtime cache.** The modules are S3SA resources loaded from packages into memory. There is no file per
module whose size and mtime could key a cache, and a key by size + MVID would accept a module rewritten under the same
MVID. Catching that is the reason the content guard exists (docs/215 §4, PR #112). So the hash stays a full hash of the
bytes; only the thread that computes it changes.

**Change.**
- ts3native: internal call `ImageShaAsync(image, sha)` (autshadow-run.cpp). The first call for an image queues it in a
  16-slot table and starts one worker thread (below-normal priority). The worker hashes the queued images in order with
  the same BCrypt SHA-256 and the same checks as `ImageSha` (`MZ` header, 0x200 bytes to 256 MB, `__try` around the read),
  then exits when none is left. Later calls return 0 while the hash runs, then the bytes hashed with `sha` filled, or -1.
  `Config(38) == 1` marks the call; older builds answer 0. `ImageSha` itself is unchanged (`AsImageHash`, shared).
- ts3fixes (`AutShadow.cs`): with the switch on and `Config(38) == 1`, `ModuleCheck` queues every module and returns "not
  yet". `GuardSweep` returns false without turning anything off, and `Ready` sets the probe back to 0, so the next sampled
  search asks again. Once every hash is in, the same `ContentAccepted` verdict runs on the same hashes. A hash still
  running after 30 s (`AutShadowCore.ShaWait`) counts as unreadable, which falls back to the MVID gate, the same as an
  `ImageSha` failure.
- Without the switch, or with an older ts3native (counter 8135), the hash runs on the sim thread as before.
- Behaviour while the hashes run: AutShadow does not run searches yet (it would have run them after the 1.2 s stall).
  The verdict is the same. This is why the change is behind a switch.

Counters 8130-8135 (docs/registry.md). The log line `AutShadow: module hashes on the ts3native worker took N ms (M sweeps
waited; docs/712)` gives the time.

**Proof plan.** A go-live soak, off then on: the `ImageSha` stall-watch lines and their ms (off) against none, plus
8132 = 1 and the same `accepted set` line (on). This needs the CI ts3native with `ImageShaAsync`. It has not run.

### 1.1 Game check s2470 / s2471 (2026-12-07, Isla Paradiso, one load each, same packages and ini, Caller=3)

- **Same verdict in both arms:** 7 modules hashed, 0 unknown, `accepted set 1 (by content)`, and the same G-M4/G-M5 lines.
- **On arm:** the hash moved to the worker. Counters: 8130 queued 1, 8131 waited 1, 8132 async done 1, 8133 gave up 0,
  8135 no native 0. The log has `module hashes on the ts3native worker took 9018 ms (1 sweeps waited)`. The worker runs at
  below-normal priority during the load, so AutShadow starts about 9 s later than before.
- **No measurable hitch change in this setup.** Neither arm has a stall-watch sample in `bcrypt` or `ImageSha`: the first
  sweep runs in `AutShadowWorldLoad`, under the load frames. Hitch frames: off 23 frames / 37.9 s, on 24 / 39.1 s. Both are
  dominated by load frames (1.4-9.7 s), and the frame lists match within noise.
- **Where the gain would be:** the census's 1.2 s live-mode `ImageSha` hitches are runs whose first sweep falls in live
  mode (`Ready`). There the switch takes the hash off the frame. That case has not been reproduced yet.
- **Caller=3 works:** for example, `caller of System.Reflection.Assembly.GetTypes: InitializerType.Invoke < Action.DoInit
  < Sims3.Gameplay.Utilities.Initializers.Initialize`, and `caller of ScriptCore.Route.Route_GetOption:
  RouteBackoffHook.PlanBackoffBody < ...`.
- **Script errors:** one ScriptError file was written in each arm.

Offline checks: native selftest (`autshadow-test.h`: two images hashed in parallel equal `ImageSha`, a bad image fails on
the worker, a short array is refused, the worker exits; CI runs it), `tools/selftest/autshadow` (`ShaWait`).

## 2. `[StallWatch] Caller=N`: the managed caller of engine-leaf hitches

**Gap [measured, docs/698 §1.1].** `Object.GetType` (12.8 s, 56 frames, 22 runs), `Query_GetObjects` (15.0 s) and
`Query_CountObjectsOnLot` (7.9 s) have no caller. The soak scripts run `[StallWatch] Managed=1`, which keeps only the
innermost script frame. `Managed=8` would name the callers, but it prints 8 frames on every sample.

**Change** (stallwatch.cpp, logging only, default 0). With `Caller=N` (1-8), each logged sim sample gets one more short
line:

    stall watch: sim thread T caller of System.Object.GetType: Sims3.Gameplay.Core.Lot.GetObjects < ... (k engine frames skipped)

These are the first N script frames below the innermost one that are not in `System.`, `Mono.`, `ScriptCore.` or
`Sims3.SimIFace.`. The walk reads up to 16 frames while the thread is already suspended for the sample (two memory reads
per frame). `Managed` keeps its own frame count. Stall samples start at `StallMs` (150 ms at least), so every sample is a
hitch over 100 ms. For the next census, add `StallWatch.Caller=3` to the soak MEAS strings. The census script then groups
the `caller of` lines by their first frame.

Offline check: `stallwatch-test.h` (fake MonoMethods: engine frames skipped, N frames, no line without a gameplay frame,
`Managed=1` unchanged).

## 3. `ActiveTopic.CompareTo` interpreter depth (lead, not built)

**Trace [measured, script error phase-20261202-1454].** `StackOverflowException: The maximum stack depth for the
interpreter has been exceeded` inside `ActiveTopic.CompareTo` > `ActiveTopicData.Get` > `Dictionary.TryGetValue`, under
`List<ActiveTopic>.Sort` from `SimActiveTopics.BuildUpSortedTopics`. The comparer does not recurse: the qsort adds 4
frames. The trace has 64 frames, which is the interpreter limit. The chain is EA's: Sim.Simulate > interaction >
RabbitHole route > bike `GetOut` > `LoopIdle` > SACS idle event > `ChooseBalloon` > topic sort. Ten of the 64 frames were
our hook wrappers. Four of them were the separate `Sim.LoopIdle` hooks (LoopIdleBridge, NextPlan, QueueWake, ReadWalk).
Upstream has since merged those into one `LoopIdleHook` dispatcher (EaFixes.cs), which saves 3 frames. The run predates
`[Interp] Depth128` (docs/873, on in the release ini), which raises the limit to 128 on Steam 1.67.

**Verdict.** The deep chain is EA's. It was seen once in 221 runs, and Depth128 already covers it on Steam. On EA 1.69
and retail, where Depth128 is skipped, the remaining hook frames still count. A lead, not a fix: merge stacked hooks on
the route path (`BuRouteHook` DoRoute + AlwRoute, `SflRouteHook`, `VehicleLegHook`, `RabbitHoleHook`, `RheEnterHook`) the way
`LoopIdleHook` merged the idle ones.

## 4. Propagation

The same shape is a large one-off hash on the sim thread. The other SHA-256 users (`ilpatch.cpp IlpSha256`, `monojit.cpp`)
hash single method bodies of a few KB at install time, so they are not a load hitch. `ClosureSweep`'s IL hashes (~65-110
ms, docs/128 §5.1) already run under the world load (`AutShadowWorldLoad`). No sibling to change.
