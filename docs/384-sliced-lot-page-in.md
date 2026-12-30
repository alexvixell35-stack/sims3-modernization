# 384. Sliced lot page-in: freeze, ETA-paced budget, predictive ring (2026-12-07, design only)

Rodney 12-07: big lots take too long to page in during one tick. The page-in must be spread over several ticks, with the lot frozen
until it is whole. A household Sim travelling to a clouded lot gives a time window: pace the work from the ETA. Lots near household
Sims page in ahead of need. If a household Sim arrives early, the lot may load while the Sim waits at the edge, never a one-tick
flush. Rodney first asked for 2-3 s, then raised the edge-wait cap to 5 s. The §5 numbers were worked for 3 s; M0 confirms the
per-frame budget for 5 s.

Inputs: docs/370 §112-§115 (sliced re-cloud drop, `bugfix/recloud-sliced-1207`), Atlas docs/023 (page-in steps, slicing levels
L0/L1/L1b/L2, half-loaded lot rules, build A), docs/381 (cloud cap), docs/373 (progressive routing, `feature/progressive-routing-1204`).
Tags: [verified] = read in code, log or decompiled scripts; [inferred] = not proven.

## 0. Verdict

- **Most of the page-in can be sliced, but two pieces stay whole without native work.**
  - The native create (EA `0xC70320`, Atlas 023 steps 1-7) is one call: 55-245 ms on a dense lot [inferred].
  - Inside it, EA's managed read of the lot's script stream is one call: 20-150 ms dense [verified structure, Atlas 023 §3.2].
  - Everything managed after the create (script init, our checks, EA's post-load step) can be sliced in ts3fixes.
- So max tick under 16 ms needs:
  - native L1: our own create loop, a port of Atlas build A;
  - L1b: spreading the binds;
  - later, a cursor reader for the stream.
- Managed-only slicing (stage P1) already removes the long tail after the create. Its max tick is the create call. M0 measures it
  first (§7).
- **Freeze:**
  - The native clouding row stays, with a new state Loading. `HpClouded` answers yes, so the spawn gate stays shut and NPCs route
    around the lot.
  - Objects get the native hidden flags Model and Footprint (`World.ObjectSetHiddenFlags`) [verified decompiled].
  - `VnQueue.InsertHook` / `VnInst.RunHook` refuse NPC interactions. Household Sims wait.
  - One activation tick at the end.
- **ETA:** the page-in starts at queue time (`VnQueue.InsertHook` / `VnDest`) and at the route plan (a `DoRoute` pre-hook). ETA comes
  from `Route.GetEstimatedTravelTime` [verified API]. Lots in flight are ordered earliest deadline first, at 2-10 ms per frame.
- **Early arrival:** Rodney decided 12-07: **accept the delay** (option B, §5). The Sim waits at the edge, capped at 5 s, with the game running, at about 35 ms per frame. The clock hold was the recommendation; Rodney chose the delay over
  "accept the delay" (§5).
- **Preload ring:** 60 m in, 120 m out, 120 s dwell, at most 8 lots or 64 MB, stopped when memory is tight. The ring is shared with
  the near rule of re-cloud on demand.

## 1. The page-in steps today

Path: `CbPageIn` -> `CloudedIc.PageIn` -> native `ClLayerRun` (clouded.cpp:945) -> lot vtable `+0x24` = EA `0xC70320`. Then script
init on the next simulate pass. Then the `CbRunChecks` passes and `CbFinish`. One lot starts per frame (`CbStep`) [verified source].

| # | Step | Sliceable? | Native work? | Must wait for the whole lot? |
|---|---|---|---|---|
| 1 | Page file open, read, CRC (`ClLayerRun`) | Yes, on a worker read-ahead | Small | No [inferred] |
| 2 | Script stream begin + managed read (`BeginLoadObjects`, `PersistReader.Load`) | **No**: one call, references pull their targets in recursively | Cursor reader (Atlas 023 §9.9) | n/a [verified] |
| 3 | Native create per object (`0x939B60`) | Only with L1 (own create loop, N per frame) | **Yes**: port build A A1 | No [verified structure] |
| 4 | Bind (`0xD7EC50`) + `EndLoadObjects` / `IPersistPostLoad` | Bind: yes (L1b). Post-loads of one stream: no | Yes (L1b) | Post-loads once, after all binds [verified] |
| 5 | Lot cell lists (`+0x30`) | Yes, with L1 | Part of L1 | No [verified] |
| 6 | Script init (`OnLoad` / `OnStartup` / components, portals) | Only with L1b (N proxies per tick); one `OnStartup` stays whole | Yes (L1b). Not a detour on `0xD80BC0` (S3PP and HostMapIterFix own it) | Keep EA order: all binds, then all post-loads, then all inits [verified] |
| 7 | Our check passes (replays, `CbWbdNote` / `CbWbdSweep`, arch twins) | Yes: add a time budget per pass | No | The sweep: yes [verified] |
| 8 | EA `LotManager.PostLoadLot` (`PostWorldLoad` + `EnsureLotObjects`); ours: slots, cached values, metrics, caches, venue, inventories | No | No | **Yes**: activation tick [verified] |
| 9 | Census check against the mark (`CbStateMk`) | Walk N objects per frame | No | Compare at the end [verified] |
| 10 | Catch-up: lot alarms, `ObjectSpawner.TriggerSpawn`, `SgPagedIn` | No (small) | No | **Yes**: spawners must see the whole lot [verified §54, §106] |
| 11 | `MtSweep`, `RhTick`, ImposterVeto off | n/a | No | **Yes**: end only [verified] |
| 12 | Routing footprints (`0x946E90` -> `0x833680`, also from `IC_World_ObjectSetHiddenFlags` via `0x947590`), lot routing rebuild `0x835110` | Flushes are per object; the rebuild is whole | Not needed: footprints off while Loading | End [verified Atlas 023 §9.8.3] |
| 13 | Scene add / models (EA lot streaming, S3SS / Apex) | Not part of page-in | No | The lot stays on its imposter until activation [verified] |

**Cost today:**
- `CloudedCore.kMsPerObject = 0.85`, so 726 objects is about 620 ms [inferred constant].
- Atlas 023: 95-455 ms of sim-thread time for native + script, dense [inferred].
- Steps 7-11: not measured.
- The 1.95 s drop and the 1.1-1.8 s steps before it are for the **out** direction, not the page-in.

M0 (§7) replaces all of these.

## 2. The freeze

States: `Clouded -> Loading(step k) -> Activating (one tick) -> Loaded`. One lot is in flight at a time; EA's `LoadSaveManager`
statics allow one stream.

1. **Row.** Native keeps the row through the page-in, with a new state Loading.
   - `HpClouded` gets `|| CbLoading(id)` (as `RcSlicing` in §114). So the spawn gate blocks spawns into the lot, and NPC
     route-around applies.
   - Native work: the row state plus `CloudedIc.Loading(lo, hi)`, behind the `CbLive()` guard (§113, selftest
     `cloudednativeguard`).
2. **Hidden, no footprint.**
   - Each object gets `World.ObjectSetHiddenFlags(id, Model | Footprint)` (`Model = 1`, `Footprint = 2`) [verified decompiled]:
     in the create loop with L1, or right after `PageIn` returns with L0.
   - Native call only. `GameObject.SetHiddenFlags` also writes the saved `mHiddenFlags` field (GameObject.cs:2843) [verified].
   - Activation restores each script object from its own script flags (including flags its `OnStartup` set). Native-only
     objects get back the value read with `ObjectGetHiddenFlags` before hiding.
3. **No interaction.** `VnQueue.InsertHook` and `VnInst.RunHook` also check `CbLoading` of the target's lot.
   - NPC: the insert returns false and counter 6030 rises. Autonomy picks again next cycle.
   - Household, selected or unknown scope: vanilla insert. The lot jumps to the queue head with deadline "now". `RunHook` waits
     for Loaded per §5 (pattern `RhHhWaitBound`).
4. **Spawn gate:** stays shut through `HpClouded`. `SgPagedIn` runs in the activation tick.
5. **Activation tick:**
   - Restore the hidden flags. This flushes the footprints: about 726 calls, cost measured in M0. If it goes over 16 ms, defer the
     flush through the dirty bit [inferred].
   - Then in `CbFinish` order: drop the row, `PostLoadLot` group, census compare, catch-up and `SgPagedIn`, map tags, rabbit-hole
     rebind, imposter off.
   - Same order as today's `CbFinish`, so the result equals the one-call page-in by construction.

Today a lot is already half there for 1 to 61 check passes with no freeze [verified §99]. The freeze closes that too.

## 3. ETA and budget

| Source | Hook | ETA |
|---|---|---|
| Interaction queued on a lot or its object | `VnQueue.InsertHook`, `VnService.CreateHook`, `VnServiceSit.RouteHook`, `VnGig.ShowHook` -> `VnDest` -> `CbFirst` (exist) | distance / `RouteSpeed` [inferred] |
| Route planned to a point on the lot | new pre-hook on `SimRoutingComponent.DoRoute(Route)` (pattern `BuRouteHook`); lot = `LotManager.GetLotAtPoint(route end)` | `Route.GetEstimatedTravelTime(0, simId, spec)` (as Sim.cs:35282) [verified API; units inferred] |
| Following a route | `OnAboutToStartFollowingRoute`; `GetDistanceRemainingOnRoute()` every 30 frames | remaining / speed [verified API] |
| Car / taxi / bike | `DoRouteWithFollowers`, the vehicle route | vehicle time [inferred] |

**Budget:**
- `W` = estimated remaining ms: from M0's per-step model, times 1.5 until measured.
- `T` = ETA in real ms (sim seconds through the game speed), minus 1 s.
- `F` = `T / frame_ms`.
- `b = clamp(W / F, 2 ms, 10 ms)`. Preload, which has no deadline: `min(10, slack)`.

Order is earliest deadline first: household, then camera / active lot, then the ring by distance.

**Never a one-tick flush.** Save, quit and Edit Town finish across frames behind EA's own modal or loading screen (§6).

## 4. Preload ring

- **Triggers:** every 1 s (`CbScan` slot):
  - lots within 60 m of a household or selected Sim;
  - lots within 80 m of the camera target;
  - the active lot.
- **Hysteresis:** a lot leaves the ring only when:
  - it is beyond 120 m of all of these,
  - it has been Loaded for at least 120 s real, and
  - `RecloudDecide` accepts it.
  - 120 m is the same constant as re-cloud on demand's near refusal, so the two cannot fight.
- **32-bit cap:** at most 8 preloaded lots beyond the docs/381 cap, or 64 MB (estimated as objects × 60 KB) [inferred].
  - No preload while native reports memory tight (op 7 `CpTightOp`).
  - Destination page-ins are never capped.
- **Re-cloud:** never picks a lot that is Loading or within its dwell. A sliced drop is flushed (`RcSliceFlush`) when its lot enters
  the ring.

### 4.1 P4 built (2026-12-07, `feature/preload-ring-1207` on `merge/clouded-1207`, not run)

- **Switch:** ts3fixes `kCloudedPreload` (default off, needs `cloudedborn` and native `[Clouded] Born=1`). Files `CloudedPreload.cs`
  (live), `CloudedPreloadCore.cs` (pure rules, selftest `tools/selftest/cloudedpreload`), `CloudedPageInSeam.cs` (request seam).
- **Change to the §4 radii [verified in source]:** the born live scan (`CbScan`) already pages in, at once, every clouded lot within
  `kCldFarM` = 250 m of a household Sim or the camera (`kHouseholdNear` / `kCameraNear` in `CloudedCore.Decide`), any lot a household
  route crosses (`HpMust`, docs/376 §11.6) and a queued destination (`VnQueue.InsertHook`). A 60 m ring inside that would never fire.
  So the ring sits **outside** the must-load radius: in at `kCldFarM + 60` (camera `+ 80`), out at `kCldFarM + 120`. It starts the
  page-in before the must-load would, and the must-load then finds the lot in.
- **Anchors:** household-scope Sims (`IsPlayerSim`: household, selected, selectable, unknown scope), the end of each one's current route
  (planned destination, `GetSegmentEndPoint(n - 1)`), the camera target. NPCs never anchor.
- **Hysteresis:** a requested lot beyond the out radius before it is in is cancelled (`PsCancel`, the household turned away); a
  loaded member stays while inside the out radius or for 120 s after it came in. Re-cloud refuses every member (`RcOut` -> `PlHeld`).
- **Cap:** docs/381 `[Clouded] Level=` off / light / normal / aggressive = 0 / 45 / 30 / 15 members (light 45 is ours: docs/381
  names no number), `PreloadCap=N` overrides. Native reads the ini (compaction.cpp, with Compaction off too) and answers UserDiag op 7
  lo `0x20100 + bit`; no answer = 30. New joins go earliest ETA first (`(d - kCldFarM) / 2 m/s` plus the Sim's own travel for a route
  end). No new joins while the memory gate (op 7 `0x20000`) says tight; requested members finish.
- **Gating:** no work while `SimFrozenOrNotLive`, CAS, Buy/Build, Edit Town or a save; queued requests wait (counter 6044 per gated second).
  **Changed 12-07 (Rodney: load during a pause, show at unpause; docs/384 §13.2 on `feature/sliced-pagein-1207`):** a player pause
  (`PlPlayerPaused`: speed Pause, `Gameflow.GameSpeedLocked` false, live, not travelling or shutting down) is not gated: the ring
  keeps judging and requesting. Every pause that is not the player's holds the speed lock (Build / Buy, CAS, pausing dialogs, save
  menu; verified, decompiled `LockGameSpeed` callers), so it still gates, as do a still clock while running and CAS / Buy-Build /
  Edit Town / save. The one-call seam fallback (`PsStep`) starts nothing in a pause because it cannot hide a lot; after the merge the
  seam maps onto P1's `SpiRequest`, which loads hidden in a player pause and reveals at unpause. Repro `clouded-preload-ring-sv`: the
  60 s pause expects `flat ok gated=0`. Build `ts3fixes.package.preload-ring-paused-1207`; queue repinned.
- **Seam (P1/P3 interface, assumed):** `PsRequest(lot, reason, etaS)`, `PsCancel(lot)`, `PsStep(tickMs)` (true = a page-in started this
  frame). Until P1/P3 lands it falls back to today's one-call `CbPageIn(lot, "preload")`, one per frame within its own slack bank
  (`CloudedCore.SlackStep`, as the fill). On a machine whose frames never drop under 33 ms the fallback never starts and the
  must-load does the page-in as before.
- **Merge with P1/P3 (§12.2 on `feature/sliced-pagein-1207` 4d403dfcc, published after this lane started):** the seam bodies become
  `PsRequest` -> `SpiRequest(lot, CloudedSlicedCore.kPrioRing, -1, distM, why)` when `kCloudedSlicedPageIn` is on (fallback kept
  when it is off), `PsCancel` -> `SpiCancel`, `PsStep` -> false while P1 drives its own step; the `RcOut` -> `PlHeld` refusal moves
  into `SpiRecloudRefusal`. Done detection stays `!CbNotDone(lot)` (a Loading lot keeps its row, so it is not done before activation);
  `SpiLoadedAtUs` can replace the ring's own loaded time. The ring orders its joins by ETA itself, so it passes no deadline (-1).
- **Counters** 6041 requests, 6042 done, 6043 cancels, 6044 gated seconds, 6045 lots capped. **Lines:** `clouded-preload: start /
  done / cancel / release / cap / memory gate`.
- **Build:** `ts3native.asi.preload-ring-1207` (0.36.313-pr1207), `ts3fixes.package.preload-ring-1207` (47 kClouded* of clouded-1207m +
  kCloudedPreload). **Queue** `clouded-preload-ring-1207` (correctness, repro `clouded-preload-ring-sv`, dry-run OK, NOT RUN).
- **Not done:** the active-lot trigger (the active lot is never clouded: `kActive`), the 64 MB estimate (the cap is a lot count),
  `RecloudDecide` as a leave condition (re-cloud makes its own decision once the lot leaves the ring). Ledger §702.
- **Fix 2026-12-08 (`bugfix/preload-ring-gate-1208`, preload-ring-sv-1207 c1207r2f failed twice), both verified in the logs:**
  (1) not a gate: the ring did page the armed lot in (`clouded-preload: start ... why=dest`, `recloud in-why ... why=preload`), but it
  was the last clouded row, and `CbStep` returns on `n <= 0` before `PlStep`, so `PlDone` never ran (`requested=1 done=0`, no
  `clouded-preload: done` line; `gated=2` was counted at load, before the arm). `CbStep` now runs `PlStep` with no rows too (counts
  done, releases members; nothing joins). (2) rerun: the sliced re-cloud drop stalled at `at=1/190` for 7978 steps (`slice
  over-budget ... ms=15-19`): `RcSliceAbsorb` walks every object token (12660 on SV) inside the 10 ms budget, so no Destroy fit.
  `RecloudCore.SliceMore` now always drops one object per step (selftest case added).
- **Fix 2026-12-08 r2j (same branch, built, NOT RUN): absorb index.** With one object per step a 190-object lot takes 190 steps of
  ~16 ms (absorb + one Destroy). `RcSliceAbsorb` now walks an index built once per lot drop (`RcSliceIndex`: the token map's
  GameObjects not dead at the drop's start) and `RecloudCore.TakeDead` moves a dead one to the baseline and out of the index
  (swap-remove), so the per-step pass no longer enumerates the dictionary, casts, or allocates the dead-set dictionary, and an
  object is never tested again once dead. Same baseline set as the full pass: the token map is only added to (`RcTokenFor` during
  a write) or replaced / dropped whole, so the index is rebuilt by the full pass whenever the map instance or its count changed
  [verified, code: the only writes are `RcTokenFor` and the `new Dictionary` / `RcDropTokens` assignments]. Drop order, pacing
  (`SliceMore`) and the end checks are unchanged. **Limit:** each step still asks the engine once per live outside object
  (`HasBeenDestroyed` = `Simulator.GetProxy(id) == null`, an internal call); death has no managed notice at the moment it happens
  (`ScriptProxy.Dispose` runs later as its own engine task, docs/74 §12.1), so an O(objects dropped) step that keeps the exact
  gap-vs-slice attribution needs an engine-side destroy record (native wrap of `Simulator_DestroyObjectImpl` plus any native-only
  destroy path) [inferred, I-715-1]. The over-budget line now carries `absorb-ms=` and `live=`, so the next run splits absorb from
  Destroy cost, and the `recloud: sliced` summary gains `max-slice-ms=` (budgeted slices only: not a flush, not the end checks) and
  `max-absorb-ms=`. The r2j copies of the 4 r2 queues first forbade `max-slice-ms` at 15 ms or more; Rodney 12-08: LOG ONLY, the forbid and its regexCases are gone and the number is read with `node tools/harness/pagein-cost.ts <log folder>` (`sliced:` line, worst `max-slice-ms` / `max-absorb-ms`).
- **r2k 2026-12-08 (`feature/native-destroy-record-1208`, built, NOT RUN): native destroy record, `[Clouded] DestroyRecord`
  (default 0 in the shipped ini; the r2k queues set it 1; needs Born=1).** Answers I-715-1.
  - **Where a script object dies** [verified capstone, Steam 1.67]: `IC_Simulator_DestroyObjectImpl 0x76D120` -> host slot +0xC
    `0xD70B80` -> (world object: `ObjectService_DestroyById 0x939420`) -> interface vtable `0x108B690` slot +0x10C (`0x108B79C`) =
    `0xD745A0`. That only queues the id on the pending-destroy list (iface +0xBFC = host +0xC04) when the id has a handle in iface
    +0x1658 / +0x1678 (or marks a pending-add entry, +0xBDC byte +0x2D) and returns 1 then. `HasBeenDestroyed` = `GetProxy` =
    `0x76CA60` -> `0xD74240`, which reads exactly those maps (+0x1660/+0x1680/+0xBE4 host-relative); `0xD803B0` (slot +0x12C,
    called last) changes the task map +0xB80 and the scheduler maps, not these (docs/51, batch 40). So **an object reads as dead only after the next ScriptTick drain**
    (V-631-10), never right after `Destroy()`. No E8/E9 call and no absolute reference to `0xD745A0` exists in `.text`; the other
    +0x1658/+0x1660 users in `0xD70000-0xD90000` are finds (`0xD726F0`) or the object-list exclusion filter `0xD74C00` [verified].
    Consequence for r2j: a death our step N caused drains between steps and step N+1's absorb booked it as the game's (masked),
    and a game death drained after the last absorb read as the drop's (false FAIL).
  - **Native** (`clouded-destroyrec.inl`): a 6-byte detour at `0xD745A0` (prologue `sub esp,8; push ebx; push ebp; push esi`,
    no relative operand; no Apex / S3SS asi names the address, byte scan). After the game's call returns 1 it writes
    {seq, id, ours} into a 4096-record ring (64 KB). Gated by clouding: no ring write unless Born is live and a clouded world is
    open (`ClOpen` .. `ClQuit`). `ours` = the sim thread inside ts3fixes' drop window (icall op 2, a depth counter so a nested
    flush cannot close it early). Icalls `DestroyRec(op, arg)` (0 head / -1 off, 1 record flags, 2 window, 3 capacity) and
    `DestroyRecId(seq)`, ic version 7 (stubs -1 / 0). One line per world at quit: `clouded: destroy-ring world end records= ours=`.
  - **Managed**: `RcRingStart` at the index takes the head (`Seq0`) and starts reading `kRingPreWindow` (256) records back, so a
    game request made earlier in the same tick (drains after the index) is still explained. Each step `RcRingRead` reads the
    records since the last one: outside object ids only (token map), first record per id decides, ours only from `Seq0`. No engine
    call per object. The destroy loop of `RcSliceTick` runs inside the window. `RcSliceEnd` reads once more, then per outside
    object dead now: `RecloudCore.OutByDrop(ours, baseline, ringLost, game)` = ours, or (not in the baseline and (ring lost/off,
    or no game record)). A death with no record at all counts against the drop (conservative, logged `unexplained=`).
    Ring lost (head - seq > capacity, or a record overwritten mid-read) = `overflow` +1 and the r2j full walk for the rest of
    that drop. Ring off or ts3native ic version < 7 = r2j unchanged (same answers as before, selftest mutation-checked).
  - **Logs** (light, one line per lot drop): `recloud: destroy-ring lot= overflow= records= max-step= max-absorb-us= ours= game=
    unexplained=`; the `absorb-ms=` over-budget line and the `recloud: sliced` summary (`max-absorb-ms=`) stay. No timing queue:
    the r2k copies of the 4 r2 queues measure it in normal play (r2j runs first as the baseline arm).
  - **Not a gameplay change**; the household rules are untouched (the check refuses re-clouds, it never moves or destroys).
    Expected difference vs r2j: an outside object our drop really destroyed is now caught even when it drained between steps
    (new `FAIL outside destroyed`), and a game death after the last absorb no longer fails the drop. [inferred, I-716-1..3]

## 5. Household arrives early: edge wait

1. **Trigger:** a household Sim whose ETA to the Loading lot's boundary drops under 1 s, or `VnInst.RunHook` at interaction start.
   - **A, clock hold:** the Sim stands where it is.
   - **B, no clock stop:** needs a first leg to the boundary, a wait, then a re-plan from the edge. That path differs from vanilla.
2. **Budget:** throughput = `b / (f0 + b)`, where `f0` is the live frame (about 25 ms) or the paused frame (about 10 ms) [inferred].
   Work loaded in 3 s:

   | b | Live (B) | Paused (A) |
   |---|---|---|
   | 10 ms | 0.86 s | 1.5 s |
   | 35 ms | 1.75 s | 2.3 s |
   | 50 ms | 2.0 s | 2.5 s |

   With the 5 s cap these scale by 5/3: at 35 ms, A gives about 3.8 s and B about 2.9 s of work. 35 ms keeps about 20 fps: a dip,
   not a freeze. Pick 35 ms.
3. **Household vs vanilla:**
   - **A, clock hold (recommended):**
     - `Gameflow.SetGameSpeed(Pause, Gameplay)`, only if not already paused (the call toggles: Gameflow.cs:235) and not
       `mGameSpeedLocked`. Restore the earlier speed after.
     - Outcome identical. The player sees up to 5 s of pause, with a "Loading <lot>" notice. The player's own pause or unpause
       ends the hold.
     - Exception to pause gating: the page-in may run while *we* hold the pause.
   - **B, accept the delay (CHOSEN by Rodney 12-07):** up to 5 s real later than vanilla, with a different path. Rodney granted this as a narrow exception to the household rule; it
     needs Rodney's exception.
   - With either option: at the cap with work left, keep loading at 50 ms until done. The Sim is never moved, refused or
     stranded. Logged as `sliced-pagein: hh-ceiling lot= left-ms=`.
4. **Is the cap enough?** Estimated work is 0.6-2 s for 726 objects [inferred]. A covers it at 35 ms within 5 s. Each indivisible
   piece (L0 create, stream read) stays one long frame. M0 answers this per lot.

## 6. Save, quit, CAS, build mode, pause

| Event | Rule |
|---|---|
| Save | Finish first, across frames, behind the save modal. Hidden flags are never saved. |
| Travel, quit, Edit Town | Finish first, inside the loading screen. |
| Player pause | Changed 12-07 (Rodney, §13.2): slicing goes on at 25 ms a frame; a lot that finishes stays frozen (hidden) and is shown in the first unpaused frame. A locked pause (Build / Buy, CAS, a pausing dialog, the save menu) stays gated. |
| CAS, Buy / Build | No slicing. If the mode targets the Loading lot, finish first while the mode loads. |
| Re-cloud request on a Loading lot | Refused until Loaded plus the dwell. |

## 7. M0: measuring page-in cost (do first)

**Job** `clouded-pagein-cost-1207`. Apex baseline, no frame capture.

- **SV Central Park** (`0x7D6F001A00D62480`). Festival up, filled to 726. `recloud:`; the special-due rule pages it straight back
  in.
- **OL The Campus** (`0x37020057BB38CB80`, 725). `recloud:` then `recloud-in`.
- 3 cycles each, plus one first-visit born page-in.

**Timers:**
- Native: open / read / CRC; total of `0xC70320`; EA's script stopwatch (`ctx+0x50`) around the read and the drain.
- Managed: init frames and ms; each `CbRunChecks` pass; the `CbFinish` split; catch-up; `SgPagedIn`; `MtSweep`.
- Frames: max and count over 16 ms for the 10 frames after.
- Activation-cost proxy: 726 `ObjectSetHiddenFlags` round trips.

**Line:** `pagein-cost lot= objects= path=born|recloud open= script-read= create= drain= init-frames= init-ms= checks= finish= census= catchup= tail= frame-max= over16= total=`

**Gates:**
- Correctness unchanged (`census=equal`, round trip differs 0).
- The numbers fill §1, set `kMsPerObject` per step, and answer §5.4.
- No pass or fail on time.

### 7.1 M0 built (2026-12-07, `bugfix/pagein-cost-1207` on `bugfix/recloud-sliced-1207` 096ef38a9 (flush-settle fix 69b170f33 included), not run)

Rodney 12-07: "measure first". Only M0 is built; no slicing.

**Switches (both default off, diagnostics only, no game state changed):**
- Native `[Clouded] PageInCost=1` (clouded.cpp, needs Born=1). One line per page-in:
  `clouded: pagein-cost-native lot= world|page open-us= load-us= begin-us= drain-us= create-us= names-scene-us= ea-script= objects=`.
  Read back as `OK   clouded: page-in cost timers PageInCost=1`. ts3native `0.36.312-pc1207`. New icall `CloudedNative.PageInCost(what)`,
  `CL_IC_VERSION` 3; ts3fixes calls it only when `CloudedIc.Version() >= 3`.
- ts3fixes `kCloudedPageInCost` (`CloudedPageInCost.cs`). One `pagein-cost` line per finished page-in check, 10 frames after it.

**Timers and addresses:**
- `open`: page check (header + page read, CRC) + package open + stream context, I/O set, resource table. QPC.
- Lot vtable `+0x24` call (EA `0xC70320`) total = `load-us`.
- `script-read` and `drain`: the script context (vtable `0x1043F8C`) points at a private copy of its 9-slot vtable for this one
  load. Slots `+8` (`0x950240`) and `+0xC` (`0x94FB60`) are QPC-timed thunks; both are thiscall with 2 stack args, `ret 8`
  [verified capstone]. EA's vtable goes back in the `__finally` before the set is destroyed. EA's table is never written.
  `create` = load - script-read - drain (create loop, list reads, cell lists).
- EA's own stopwatch [verified capstone]: `0x408700` (start, `this` = ctx+0x48) is called from the begin `0x94FF00` at `0x950054`.
  `0x4F3220` (stop) is called from the drain `0x94EF80` at `0x94F12B` (`this` = ctx+0x48). The drain is reached from slot `+0xC`
  `0x94FB60` at `0x94FBB4` with `ecx` = the context. The sum is at ctx+0x50 (64-bit), the mode at ctx+0x58 (1 = `rdtsc`, else
  QPC). So `ea-script` spans begin start to drain end, the native create included: a cross-check of script-read + create + drain,
  not of the managed part alone. Mode 1 is logged as raw ticks (`tsc`).
- `names-scene`: `0xC71740` + `0xAC1130` after the load.
- Managed:
  - `init-frames` / `init-ms`: PageIn's return until `CbRunChecks` first passes `CheckReady` (no proxy of the lot waits for
    init). `init-work` = those frames' time over f0.
  - `checks`: our `CbRunChecks` time for the lot, with `checks-max` and `passes`.
  - `finish`: `CbFinish` up to the census (inventories, `EnsureLotObjects`, cached values, metrics, venue).
  - `census`: the census and its compare. On re-cloud this is `RcFinish` (reattach + census); no catch-up runs on that path.
  - `catchup`: `CiPageIn`, day replay, `CxCatchUp`, time statues, `SwPageIn`.
  - `tail`: `SgPagedIn` + the `MtSweep` of the finishing frame.
- `frame-max` / `over16`: `CbStep`'s frame time for the 10 frames from the finishing frame.
- `f0`: median of the last 30 frames with no page-in in flight.
- `total` = PageIn + checks + finish + census + catchup + tail (init excluded; see `init-work`).
- `act` / `act-n`: activation proxy. One `World.ObjectGetHiddenFlags` + `ObjectSetHiddenFlags` (same value) per object of the
  lot, after the 10 frames. Net zero. Never on a household lot, the active lot or a Sim.

**Queue** `tools/harness/queues/clouded-pagein-cost-1207.json` (NOT RUN, correctness gates only, Apex baseline, no frame capture):
- `pagein-cost-sv-1207` (repro `clouded-pagein-cost-sv`): born game, fill (Central Park born page-in), spawn-gate `seed` (since 69b170f33 on a lot that is not special due; Central Park keeps
  its festival count), then 3 x
  (`recloud:0x7D6F001A00D62480`, special-due page-in or `recloud-in`, wait for the line), round trip differs 0.
- `pagein-cost-ol-1207` (repro `clouded-pagein-cost-ol`): trip 2 fill (The Campus born page-in), then 3 x (`recloud:0x37020057BB38CB80`,
  `recloud-in`, wait for the line).
- Each requires, per lot: `pagein-cost` path=recloud x3 with native values, path=born x1, the native line x3, `recloud in
  census=equal` x3, `recloud out ... left=0` x3, both switch read-backs, the version line, `scriptErrorsMax: 0`. Builds
  `ts3native.asi.pagein-cost-1207`, `ts3fixes.package.pagein-cost-1207` (47 kClouded* + kCloudedPageInCost). ETA about 1 h 10 min
  (SV ~30 min, OL ~40 min).

**Reading:** `node tools/harness/pagein-cost.ts <job folders>` prints mean / max per step per lot and path. It then answers §5.4 per
lot for b = 10 and 35 ms with f0 from the run:
- P1: the load as one frame + the rest sliced.
- L1: all of it sliced.
- Each against the 5 s cap.

## 8. Household exemptions

- The household lot is never clouded or Loading.
- A household destination always goes to the queue head.
- Any household reader of a Loading lot waits for Loaded. It is never refused, rerouted or teleported.
- Selected Sim = household. Unknown scope = household (`Fixes.HouseholdExempt`, `HhExempt`).
- NPC route-around and refusal apply only to non-household Sims.

## 9. Risks

- L0 leaves the create call whole (up to 245 ms [inferred]): P1 alone does not meet 16 ms.
- The build A port holds the create state across frames, and `lot+0xD0` is held per slice (Atlas 023 §9.8.4).
- `OnStartup` code reading siblings sees hidden siblings. EA order is kept, so every sibling exists [inferred harmless; check
  objdiff].
- Portals registered during the freeze: NPC route-around covers them, and household Sims wait.
- Restoring footprints for 700+ objects in one tick may cost more than 16 ms (M0).
- `GetEstimatedTravelTime` units and car legs [inferred]. ETA error is absorbed by §5.
- Hold-pause conflicts: other mods, `mGameSpeedLocked`, the toggle quirk.
- 32-bit: the ring cap plus the memory-tight stop. Live size per lot is not measured.

## 10. Test plan

1. M0 (§7).
2. **Freeze repro** `clouded-sliced-pagein-sv` / `-ol`, at a forced 2 ms budget.
   - While Loading: `spawngate blocked` rises, counter 6030 rises, objects sampled as hidden (`ObjectGetHiddenFlags & 3 == 3`), no
     NPC on the lot.
   - After: one `sliced-pagein: activated lot= ticks= max-tick-ms=` line, `census=equal`, differs 0.
3. **ETA repro:** a `venuehh` visit from about 150 m. `activated` must come before arrival, with `max-tick-ms < 16` (after L1).
4. **Early arrival:** the same visit from 20 m. `hh-wait` 5 s or less, no `hh-ceiling`; under A, the sim clock equal.
5. **Household regression:** `cloudedhousehold` selftest plus a Go Here A/B against vanilla.
6. **Gating:** pause 60 s (a player pause loads hidden and shows at unpause, §13.2), CAS, Buy/Build, and a save during Loading.
7. **Ring soak:** 1 h. No lot in or out more than once per 120 s; preloaded count within the cap.
8. **Selftests:** budget formula, EDF order, hysteresis, `CloudedIc` guard scan, hook wiring.

## 11. Stages and effort (agent wall-clock)

| Stage | Work | Agent time |
|---|---|---|
| M0 | timers, repro, queue | 45-60 min |
| P1 | freeze, sliced managed tail, activation tick, save / quit / mode rules | 2.5-3.5 h |
| P2 | native L1 create loop (build A port) + L1b bind spread | 4-6 h |
| P3 | ETA hooks, EDF budget, edge wait (A and B behind one switch) | 2-3 h |
| P4 | preload ring + hysteresis + cap | 1.5-2 h |
| P5 | cursor reader (only if M0 shows the read is over 16 ms) | 4-6 h |
| Tests | selftests, repros, queues | 1.5 h |

- **Total:** about 12-17 h without P5, 16-23 h with it. About 6-8 h wall-clock with 3 agents in parallel after M0.
- **Game runs:** about 6.5 h plus reruns:
  - M0: 1 h
  - P1: 1 h
  - P3: 1.5 h
  - P2: 1 h
  - gating: 30 min
  - soak: 1 h
  - household A/B: 30 min

**Not checked:** `GetEstimatedTravelTime` units, car-leg plans, the footprint restore cost.

## 12. Interfaces between the stages (2026-12-07, `feature/sliced-pagein-1207`)

P1 + P3 are built in ts3fixes `CloudedSliced.cs` / `CloudedSlicedCore.cs`. P2 (native) and P4 (ring) are other lanes. They meet only
here.

### 12.1 P2 (native) -> P1: `PageInSlice`

- New icall `Ts3Fixes.CloudedNative::PageInSlice(uint lo, uint hi, int budgetUs)`, registered only by a ts3native whose
  `CL_IC_VERSION` is **5** or more (3 = M0 `PageInCost` §7.1, 4 = `TreeMerge` docs/370 §120). Managed calls it only when `CloudedNative.Version() >= 5`; an unregistered icall jumps to 0
  (§113), so the version bump and the registration ship together.
- `budgetUs > 0`: run one slice of the lot's page-in (open/read/CRC, script stream, create loop, binds), stop at the budget.
  `budgetUs < 0`: run the rest now (save, mode change, a sync reader, the edge-wait hard cap).
- Return: `1` = work left (call again next frame with the same lot). `<= 0` = done, the value is the rc `PageIn` would have
  returned (`0`, `-7`, `-21`, ...). That return is the done callback: managed then runs `CbPageIn`'s post steps with that rc
  (no second native call) and `Done(lo, hi, rc, 1)` as today.
- One lot in flight. A call for another lot while one is in flight may return `-50` (busy); managed never does that (it finishes the
  flight first, `SpiBeforeSync`).
- The row stays until `Done`, as with `PageIn` (so `HpClouded` holds through the slices).
- Native does not hide objects. Managed hides the page-in's new objects (lot vector ids not present before the first slice, never
  a Sim) right after the done return, and restores them at activation. Objects made in slices before done are visible for those
  frames; the lot is on its imposter and NPCs route around it [inferred harmless; P2 may hide in its loop later, then this
  section changes].
- Without P2 (`Version() < 5`) the managed side calls today's `PageIn` once and logs
  `sliced-pagein: p2 missing (native ic version N < 5), single-call page-in` once per session (counter 6028).

### 12.2 P1 -> P4 (ring) and P3: request / cancel

All `public static` on `Ts3Fixes.Fixes`, sim thread only, no-ops unless `kCloudedSlicedPageIn` is on and clouding is live:

| Call | Meaning |
|---|---|
| `SpiRequest(ulong lot, int prio, double etaMs, float distM, string why)` | Queue a clouded lot. `prio`: `CloudedSlicedCore.kPrioHousehold` 0, `kPrioCamera` 1, `kPrioRing` 2, `kPrioFill` 3 (lower first). `etaMs < 0` = no deadline (preload: budget `min(10, slack)` only). A better prio or earlier deadline replaces the queued one. No-op when the lot is not clouded or already Loading. `prio == kPrioRing` counts 6027 and logs `sliced-pagein: preload lot= dist=` at its start. |
| `SpiCancel(ulong lot)` -> bool | Drop a lot still queued. A lot in flight or Loading always finishes. |
| `SpiState(ulong lot)` -> int | 0 none, 1 queued, 2 native in flight, 3 Loading (frozen, waiting for its check), 4 Loaded (activated this session). |
| `SpiLoadedAtUs(ulong lot)` -> long | `CbNowUs` of its activation, -1 if none (P4's dwell). |
| `SpiRecloudRefusal(ulong lot)` | Re-cloud refusal hook in `RcOut`; P1 refuses `sliced-loading`. P4 adds its ring and dwell reasons here. |

Order: earliest deadline first within the priority class (`CloudedSlicedCore.Pick`): class, then deadline, then distance. Ring
budgets come from `CloudedSlicedCore.BudgetMs(..., preload: true, slack, ...)`.

## 13. P1 + P3 built (2026-12-07, `feature/sliced-pagein-1207` on merge/clouded-1207, not run)

**Switches** (ts3fixes tunings, all default off, need the `cloudedborn` switch and clouding live):
- `kCloudedSlicedPageIn` (P1): live page-ins (must-load, fill, P3 and P4 requests) go through one queue, earliest deadline first,
  one lot per frame, nothing while paused. Native part through `CloudedIc.PageInSlice` (§12.1; single call without P2). After it
  the lot is Loading until its check's `CbFinish`: its new objects hidden (`Model | Footprint`, native flags only), `HpClouded`
  yes, NPC queue inserts and runs on it refused (counter 6024, `sliced-pagein: npc-refused lot= via=`). `CbFinish` activates
  first (`sliced-pagein: activated lot= ticks= max-tick-ms= hidden= restored= total-ms= path=`, counter 6023). Save / travel,
  leaving live mode (CAS, Buy / Build, Edit Town), a sync reader (`CbFirst`: move-in, real estate) and switching off activate at
  once. `CbRunChecks` stops after 10 ms a frame (not during a save drain). `RcOut` refuses a lot in the pipeline.
- `kCloudedPageInEta` (P3, needs P1): the venue queue insert of a household / selected / unknown-scope Sim queues the clouded
  lot with deadline = now + ETA (distance / walk speed / game speed, I-706-3) instead of today's sync page-in; a household
  route (`BuRouteHook`, successful plan) ending on a clouded / Loading lot does the same. Edge wait (option B, Rodney 12-07):
  - at the interaction run, or a route that ends under 1 s away: the household Sim waits until the lot is activated;
  - a longer route waits only while the work left (at 35 ms a frame) is longer than the trip;
  - the game keeps running; only unpaused time counts; 35 ms budget while a Sim waits;
  - at 5 s: `hh-ceiling` (counter 6026), 50 ms budget, the Sim keeps waiting only for the native part, then the lot activates
    (`path=ceiling`) and the Sim goes on; at 30 s the rest runs at once (`path=hard-cap`). Never refused, moved or cancelled.
  - `sliced-pagein: hh-wait lot= ms= why=` (counter 6025).
  - Difference from §5 B: the wait happens where the Sim stands when its run or last leg starts (no first leg to the boundary),
    so the path stays vanilla's and only the arrival time differs (at most 5 s, the granted exception). Decision for Rodney.
- `kCloudedSliceBudgetMs` (test knob, 0): fixed slice budget for deadline and preload slices.
- Counters 6023-6028 (registry fixes-6023): activated, npc-refused, hh-wait, hh-ceiling, preload starts (P4), p2 fallback.
- Household: refusals use `IsPlayerSim` (selected and unknown scope = player; not `HouseholdExempt`, because HouseholdToo must not
  lift a refusal). The wait is the only household change.
- Harness: `Ts3Fixes.Fixes.SlicedPageInCheck(op)`: `status`, `want:<hex>`, `hhvisit` / `hhvisit2` (selected Sim visits the
  biggest / second biggest clouded venue), `last` (state 0-4), `freeze` / `thaw` (page-in checks held).

**Build** `ts3fixes.package.sliced-pagein-1207` (44 kClouded* of the M0 set without `kCloudedPageInCost`, plus the two switches).
Native: `ts3native.asi.clouded-1207m` (ic version 4, so P2 is absent and the fallback line is required).

**Queue** `tools/harness/queues/clouded-sliced-pagein-1207.json` (NOT RUN, correctness, SV, Apex baseline, dry-run clean):
- `sliced-hhvisit-sv-1207` (repro `clouded-sliced-hhvisit-sv`): household visit to the biggest clouded venue; requires the
  `hhvisit queued=True` line, `activated ... hidden>0 path=single`, both switch read-backs, the p2-missing line; forbids
  `hh-ceiling`, `hard-cap`, census differs.
- `sliced-edgecap-sv-1207` (repro `clouded-sliced-edgecap-sv`): checks frozen, the visit waits; requires `hh-ceiling`,
  `activated path=ceiling`, `hh-wait ms>=5000 why=run`.
- Not built here: the preload ring queue (P4 lane) and a 150 m ETA timing job (needs P2 to mean anything).

**Selftest** `tools/selftest/cloudedsliced/run.ts`: budget, EDF, ETA, wait states, line shapes, wiring (switches off, version-5
gate, freeze / activation order, household never refused, the wait never cancels or moves), queue regexes.

**Risks:**
- The `BuRouteHook.RouteHook` body changed (one call): a Sim saved mid-route resets once at the first load with this build
  (docs/242 §2).
- Objects made by P2 slices before done are visible until the done return (§12.1).
- While paused, must-load lots wait in the queue (today they page in while paused). Fixed for a player pause by §13.2; in a locked
  pause (dialog, Build / Buy entry) they still wait.
- Ledger §706 (I-706-1..5).

### 13.1 Handoff (2026-12-07, `feature/sliced-pagein-1207`)

- **Done:** P1 freeze + P3 ETA / edge wait (§13), selftest `cloudedsliced`, repros + queue `clouded-sliced-pagein-1207`
  (dry-run clean, NOT RUN), build `ts3fixes.package.sliced-pagein-1207` registered, ledger §706, PLAN / index lines,
  interfaces §12 (pushed early for P2 and P4).
- **Left:** run the queue; read `activated hidden=` against the page-in object count (I-706-1); P2's `PageInSlice` (ic
  version 5) then a 150 m ETA job (`activated` before arrival, max tick under 16 ms); the P4 ring lane fills
  `SpiRecloudRefusal` and uses `SpiRequest`.
- **Next step:** run `clouded-sliced-pagein-1207` on a quiet game slot; FAILs through triage-diff.ts.
- **Risks:** §13 risks; the edge wait happens where the Sim stands (not at the boundary): Rodney to confirm; a rebase onto
  newer merge/clouded-1207 heads conflicts in `CbRunChecks` / `CbFinish` (M0 timers sit beside the sliced lines).
- **Update 12-07 (§13.2):** paused page-in built; the queue now has 3 jobs and pins `ts3fixes.package.sliced-pagein-paused-1207`.

### 13.2 Paused page-in: load in a player pause, show at unpause (2026-12-07, Rodney's rule, built, NOT RUN)

Rodney 12-07: "They should load in during a pause but only update the display when pause ends. That way we get work done when
user pauses the game itself." Part of `kCloudedSlicedPageIn` (no new switch: the rule replaces "nothing while paused").

**Player pause** (`SpiPlayerPaused`): game speed Pause, `Gameflow.GameSpeedLocked` false, live mode, not travelling, not saving.
Every pause that is not the player's takes the speed lock: Build / Buy (`LotManager.EnterBuildBuyMode`), CAS (`CASModeState`),
a pausing modal dialog (`ModalDialog` `PauseMode.PauseSimulator`), the save menu (`OptionsModel`), thumbnails and
`MiniSimDescription` [verified, decompiled callers of `LockGameSpeed`; I-706-8]. CAS / Build / Buy / Edit Town also leave live mode,
so `SpiModeGate` flushes as before. The harness `set_speed pause` is a player pause (`SetGameSpeedContext.User`).

**Built** (feature/sliced-pagein-1207):
- `SpiStep(tickMs, paused)`: in a player pause the lot in flight gets `PausedBudgetMs` = 25 ms a frame (frames are idle; the
  `kCloudedSliceBudgetMs` knob only lowers it), the slack rule for preloads is skipped, the EDF order is unchanged (household
  first). A unit lot (docs/370 §44, paged whole, never frozen) waits for unpause. Without P2 (ic version < 5) the page-in is one
  uncapped call; the next paused start then waits 3x that call's time (`sSpiPausedNextUs`, UI keeps >= 75 % of the frames;
  shortcut until P2 caps the slice).
- `SpiPark` (in `CbRunChecks`, right before `CbFinish`): a check of a Loading lot that passes during any pause (not a save drain) is
  parked: the lot stays Loading (hidden Model | Footprint, no footprint, `HpClouded` yes, NPC queue / run refused) and its
  `CbFinish` waits. Counter **6064**, line `clouded-sliced: paused-load lot=0x... ms=<start to loaded>`. A parked check is
  skipped by later passes (no pass count, no data-object late kill).
- `SpiRevealAtUnpause` (in `CbStep`, before the checks run): the first frame with speed not Pause hands every parked check back,
  household-needed first (a household Sim waiting on the lot, then request class household / camera / ring / fill;
  `CloudedSlicedCore.RevealAppendOrder`). `CbRunChecks` walks from the end and stops after 10 ms, so the first lot is shown in the
  first unpaused frame and the rest follow a frame each when many finished. Each lot comes back whole in its own `CbFinish`
  (`SpiActivate` path `unpause`, then EA's post-load step, census, catch-up as before). Counter **6065** (lots revealed), line
  `clouded-sliced: reveal-at-unpause n=<parked>`.
- A save / travel flush, a sync reader (move-in, real estate), the edge-wait ceiling or the hard cap activate a parked lot at once
  (`SpiActivate` clears the park; the check finishes as usual). Hidden flags are never saved.
- Edge wait: a household Sim waiting on a lot parked in the pause keeps waiting until the reveal; wait time counts only unpaused
  frames (unchanged), so the 5 s cap is not used up by the pause.
- Harness `SlicedPageInCheck`: `pausewant` (in a player pause, request the biggest clouded community lot, camera class, deadline
  now; refused when not a player pause), `hidden` (that lot's state, park, objects still carrying Model | Footprint), `status`
  adds `paused-load= revealed= parked=`.

**Household:** the paused load changes no Sim; it only moves page-in work into the pause. Results for controlled Sims: a household
Sim reaches a lot that was loaded while paused with no wait (better than §5); the arrival rules of §13 stay.

**Nothing in the paused path advances sim time or runs a Sim interaction** (I-706-9):
- [verified, code read] the managed path that runs in a pause: `SpiStep` / `SpiStart` -> `RcSliceFlush`, `RcBeforePageIn`,
  `CloudedIc.PageInSlice` or `CbPageIn` (native page-in, `CbClearEnsure`, `BsBind`, `SgPagedIn`), `SpiFreeze`, the check passes
  (`CbDropArchTwins`, `CbWorldStartReplay`, `CwtReplay`, `CbOowCleanup`, `CbWbdLateKill`, `CbWbdSweep`, `PcInitDone`). A scan of
  these bodies and their Cb / Rc / Sg / Bs / Cwt / Hb / Pc / Cd callees for clock writes, game speed, `Simulator.Sleep`, alarms,
  interaction queues / `CreateInstance`, autonomy, routing and `SetPosition` finds: `BsBind` re-adds held world-file alarms to
  `AlarmManager.Global` (they fire only when sim time moves), `CbWorldStartReplay` moves an end table into its bed slot
  (`TableEnd`, never a Sim) and adds art-pedestal interactions to the displayed object (registration, nothing runs),
  `CbOowCleanup` removes out-of-world objects. No Sim is queued, run, moved or timed.
- `CbFinish` (EA's post-load step, census, catch-up) now runs only unpaused, except the forced flushes above.
- [verified, code read] today's page-in path already ran in a pause: a must-load called `CbPageIn` before the pause test in
  `CbStep`, and `CbRunChecks` / `CbFinish` ran in every pause. Object startup scripts that EA's create loop runs inside the native
  page-in (`OnStartup`, script init) are the same as today [inferred: unchanged code path, now also reached by fill / ring /
  camera requests in a player pause].
- [inferred, I-706-6 / I-706-7] the CloudedBorn task (`CbStep`) runs every frame of a pause, and a page-in check (script init done)
  can pass while paused: the existing pause tests in `CbStep` only make sense if it does; the queue job proves both
  (`hidden ... parked=1` while paused).

**P4 ring** (feature/preload-ring-1207, separate commit): `PlGated` lets a player pause through (`PlPlayerPaused`, the same
predicate); every other freeze still gates (counter 6044). The ring keeps judging anchors and requesting while paused. Its one-call
seam fallback (`PsStep`) starts nothing in a pause, because it cannot hide a lot; after the merge the seam maps onto `SpiRequest`
(§4.1) and the request loads hidden as above. Ring repro `clouded-preload-ring-sv`: the 60 s pause now expects `flat ok gated=0`
(not gated, no request since the armed lot stays outside the ring while the Sim stands, nothing started). Build
`ts3fixes.package.preload-ring-paused-1207`.

**Queue** `clouded-sliced-pagein-1207` job 3 `sliced-paused-sv-1207` (repro `clouded-sliced-paused-sv`, NOT RUN, dry-run clean):
pause (player), `pausewant`, wait until `hidden` shows `state=3 parked=1 objects=N still-hidden=N paused=1`, 15 s more paused and
the same again, `status ... paused-load>=1 revealed=0 parked=1`, unpause, `last` state=4, `status ... revealed>=1 parked=0`;
log requires `paused-load`, `reveal-at-unpause n>=1`, `activated ... restored>=1 path=unpause`. All three jobs repinned to
`ts3fixes.package.sliced-pagein-paused-1207`.

**Selftest** `cloudedsliced`: paused budget, reveal order (household first, stable), the line shapes, wiring (player-pause
predicate terms, park only for a Loading lot in a pause and never in a save drain, parked checks skipped, park before
`CbFinish`, reveal before the checks, `SpiActivate` ends a park, unit lots wait). `cloudedpreload`: the gate's player-pause
exception and the seam's pause stop.

**Risks:** without P2 a paused page-in is one uncapped call (a 0.1-1 s UI stall per lot while paused, duty-cycled); the reveal
of many lots spreads over frames at 10 ms each (household first); a `CbFinish` that throws for a parked lot leaves it as
before (logged).

### 13.3 Handoff (2026-12-07, §13.2 paused page-in)

- **Branches:** `feature/sliced-pagein-1207` (this commit, §13.2) and `feature/preload-ring-1207` (ring gate commit on 4c3c9e5a4).
- **Done:** §13.2 code, selftests `cloudedsliced` / `cloudedpreload` pass, queue job `sliced-paused-sv-1207`, both queues dry-run
  clean, ledger I-706-6..9, packages parked in game-copy (`ts3fixes.package.sliced-pagein-paused-1207`,
  `ts3fixes.package.preload-ring-paused-1207`).
- **Left:** full `selftest-all` was cut by the usage stop (all PASS so far except two load flakes that pass alone:
  `offload3-closure`, the pre-existing repros order now fixed); register both packages in builds.json
  (`node tools/builds.ts add game-copy/ts3fixes.package.sliced-pagein-paused-1207 --name ts3fixes.package.sliced-pagein-paused-1207 --commit <this>`;
  same for the ring package on its branch); run both queues.
- **Next step:** `node tools/selftest-all.ts`, then the builds.ts adds, then run `clouded-sliced-pagein-1207` on a quiet slot.
- **Risks:** §13.2 risks; ring branch rewind toy selftest has one pre-existing FAIL (`gone != nullptr`), not touched here.

## 14. P2 native slicing: the create loop sliced on a fiber (2026-12-07, `feature/sliced-pagein-p2-1207`, built, not run)

Renumbered §14 at the P1 merge (it was §13 on `feature/sliced-pagein-p2-1207` and §13.2 the GC plan; code comments say §13). Earlier renumbered from §12 so it does not collide with P1's §12.x (`feature/sliced-pagein-1207`). The native entry is P1's §12.1
`PageInSlice`; the design text below is the plan, §13.1 what was built and where it differs.

M0 (SV Central Park, 694 objects) [verified log]: `load-us=761109` = `begin` 320 ms (script stream read + managed read) +
`create` 434 ms, all inside the one lot vtable `+0x24` call (EA `0xC70320`). P2 cuts the 434 ms.

**Why not the L1 port.** `0xC70320` is 0xC70320..0xC712FF (about 1,040 instructions, frame 0x334). Its create loop
(`0xC70FF4..0xC71164`) passes 11 arguments to `0x939B60`, five of them pointers to its own frame (`esp+0x1F`, `+0x22`,
`+0x37`, `+0x84`, `+0xD8` before the pushes) filled by the preamble (version table `0x93C130`/`0x93C2E0`, reference table
`0x7D47B0`, the 0x70 and 0xC0 locals) [verified capstone, Steam 1.67]. A port re-creates that frame in C: a large,
unrunnable-before-test surface. Atlas build A (Atlas docs/023 §9.10) never built the own create loop either (gap 2).

**Design: run the vtable call on a fiber, keep EA's code and frame unchanged.**
- The sim thread becomes a fiber once (`ConvertThreadToFiberEx`, lazily at the first sliced page-in; reuse
  `GetCurrentFiber` when it already is one). The page-in fiber (`CreateFiberEx`, 1 MB reserve, `FIBER_FLAG_FLOAT_SWITCH`)
  runs only `CL_T4(CL_VT(lot, 0x24), ...)`, under `__try/__except(ClFault)`. `SwitchToFiber` swaps the TIB stack bounds and
  the SEH list, so EA's stack probes and our `__try` work on it. Same OS thread: TLS, `GetCurrentThreadId`, critical
  section ownership and the `LoadSaveManager` statics behave as in the one-call load.
- **No managed code on the fiber** (Mono/Boehm scans the sim thread from its current sp to its recorded stack base: a GC
  with sp on the fiber would scan the wrong range). Every callee that can reach the script VM is **proxied**: the fiber
  posts a request and switches to the main fiber; the step loop runs the call on the main stack (arguments that point into
  the fiber's frame are plain memory) and switches back with the result:
  1. script context slot `+8` `0x950240` (begin: stream read + `BeginLoadObjects`) and slot `+0xC` `0x94FB60` (drain: binds,
     `EndLoadObjects`), through the private vtable copy M0 already uses (`g_clCtxVt`), swapped in for every sliced load;
  2. the create `0x939B60` at `0xC71067` (the existing `ClCreateGate` site; patched for sliced mode too);
  3. the progress callback `0xC5FB60` at `0xC7112C` (calls a global callback `[0x11ECBC8]`) [verified];
  4. the tail's destroy `0x939420` at `0xC7122A` (thiscall, 2 stack args, `ret 8`) [verified];
  5. the tail's lot vtable `+0x30` (`call eax` at `0xC71239`, 2 bytes, not patchable): the lot object's vtable pointer points
     at a private copy (RTTI slot `-4` included, every slot EA's, `+0x24` our thunk as in EA's table, `+0x30` a proxy that
     passes straight through when not on our fiber) from the drain's return until the fiber ends.
  Left on the fiber, native only [inferred]: the preamble's package and version reads, the header read `0x4DD660`, the
  stream status `0x7D77C0`, the object vector growth `0x8621C0`, the object ref release, and the create-failure script
  message (`[0x11D4BC0]` vtable `+0x18`, message `0x7E44AD3`, only when a create returns 0): logged
  `sliced-pagein: create-fail-msg-on-fiber` if it ever runs (counted, see below).
- **Refused** (one-call page-in instead, logged once; `[MonoThread] Mode>=1` no longer refused since §14.4): (was: a worker could start a
  collection while the sim thread's sp is on the fiber), no fiber (`CreateFiberEx` failed), or a fault in an earlier
  sliced page-in this session.
- **Slices.** `PageInStep(budgetUs)` switches into the fiber and services requests until the fiber ends or the slice
  passes its budget; the check runs after each create (so the create loop splits per object, about 0.6 ms each) and before
  a begin or drain request (each runs at the start of a slice of its own: the begin is one piece, P5 cuts it). The ctx
  vtable swap stays across slices (our I/O set only). Between slices: `lot+0xD0` is left completely (its recursion count
  on this thread saved and re-entered at the next slice: Atlas 023 §9.8.4, the render thread reads under it),
  `g_clGate`/`g_clGateLot`/`g_rkMode`/`g_rkLot` are saved and zeroed (an EA lot load between slices sees the vanilla
  gate), `g_clReq` stays (it names the lot in flight).
- **Flush** (finish now, infinite budget): a lot vtable `+0x24` call by anyone else while a sliced page-in is in flight
  (`ClThunk` off our fiber), `ClSavePre` (last net, logged `sliced-pagein: flush at native save`), `ClQuitImpl`, a sync
  `PageIn` asked while in flight, and the managed save / travel / quit / Edit Town hooks (first net).
- **Managed half (ts3fixes `kCloudedSlicedPageIn`, default off; needs native `[Clouded] SlicedPageIn=1`, default 0).**
  Only `CbStep`'s scan path may slice (`CbPageIn` called with slicing allowed). `CbPageIn` calls `PageInBegin`; 1 = in
  flight: the lot keeps its row (`HpClouded` true: spawn gate shut, NPC route-around), `CbPageIn` returns false with no
  backoff. Each frame before anything else `CbStep` calls `PageInStep(budget)`; its final rc runs the rest of today's
  `CbPageIn` (Done, `BsBind`, `SgPagedIn`, the queued check), so `CbFinish` and the census are unchanged. Budget: 8 ms
  (`kCloudedSlicedBudgetMs`), 35 ms (`kCloudedSlicedEdgeMs`) when the page-in reason is a household, selected or
  unknown-scope Sim (destination, near, referred: the edge wait of §5, Rodney 12-07), never below 2 ms. Every other
  caller (save, Edit Town, move-in pre-hooks, real estate, re-cloud save page-in) flushes the lot in flight first and
  pages in in one call as today.
- **Household:** the household lot is never clouded (§8), so a household page-in is a destination: it gets the larger
  budget and never waits for the slice queue; a household reader that needs the lot now (`CbPageIn` outside the scan)
  flushes. Nothing is refused, moved or teleported. Controlled Sims see the same objects as the one-call load.
- **Counters** (reserved through `tools/agent-merge.cjs`): slices, sliced page-ins done, flushes, refusals, max slice us,
  create-fail messages on the fiber.

**Still whole after P2:** the begin (320 ms on Central Park, P5 cursor reader), the drain (binds + `EndLoadObjects`, L1b),
the tail's per-object `+0x30` (microseconds each). P2's gain is the create share only (about 57% of Central Park's call).

### 14.1 Built (2026-12-07, not run)

- **Native** (`clouded-sliced.inl` fiber core, `clouded-sliced-ops.inl` page-in side, `clouded-stubs.inl`; ts3native `0.36.314-sp1207`,
  `CL_IC_VERSION` 5). Switch `[Clouded] SlicedPageIn=0` (default), needs Born live; refused at start with one `SKIP` line when
  `[MonoThread] Enabled=1` and `Mode>=1`. When on: the create site `0xC71067` (shared with KeepObjects / RecordSkip, one patch),
  progress `0xC7112C` and destroy `0xC7122A` patched (pass-through off our fiber) [verified capstone: `0xC5FB60` cdecl no args,
  `0x939420` thiscall `ret 8`]. Start line `OK   clouded: sliced page-in SlicedPageIn=1 (create 0xC71067, progress 0xC7112C, destroy
  0xC7122A patched and read back; ...)`. `[Clouded] TreeDropDiag` patches the same destroy site: with both on, the second patch
  refuses (logged), no chaining.
- **Icall** (P1's §12.1 contract): `PageInSlice(lo, hi, budgetUs)`: budget > 0 one slice (the first call begins), < 0 the rest now;
  `1` work left, `<= 0` PageIn's rc, `-50` another lot in flight or its rc unread. `PageInSliced(what)`: 0/1 in-flight lot,
  2 slices, 3 max slice us. Internally Begin / Step / Flush as planned above.
- **Refactor**: `ClLayerRun` = `ClLayerPre` / the call / `ClLayerPost` / `ClLayerTeardown` over one `ClLayerState` (sync: a local, same
  order and timers as before; the record-skip caller unchanged); `ClPageInBody` = `ClPageInPrep` + `ClPageInEnd` (the row is
  found again at the end, a sliced load spans frames).
- **Slices**: the budget is checked after each create, begin and drain served; a begin or drain that comes after work starts a
  slice of its own; budget 0 (flush) never cuts. The tail after the drain (destroys, `+0x30`) runs in one slice, so the lot's
  vtable copy is only installed inside a slice; `ClCollect` (and so `ClFindLot`) accepts the copy as a lot vtable.
- **Flushes**: `ClThunk` off our fiber, `ClSavePre` (`sliced-pagein: flush at native save`), `ClQuitImpl`, a sync `PageIn`
  (`ClPageInSyncImpl`); a flush asked inside a served call is refused and logged (the nested load runs as a sync one would).
- **Faults**: a fault on the fiber or in a served call drops the fiber (EA's frame on it is not unwound), tears the I/O set down,
  returns -99 and turns sliced page-ins off for the session.
- **Hidden objects (P1 §12.1)**: native does not hide. The scene add `0xAC1130` still runs once, after the fiber ends
  (`ClLayerPost`), as in the one-call load; whether a create alone registers an object with the renderer between slices is
  not read [inferred, I-384-13-3], and an imposter rebuild between slices is not blocked (`lot+0xBA` untouched).
- **Managed** (ts3fixes `kCloudedSlicedPageIn` false, `kCloudedSlicedBudgetMs` 8, `kCloudedSlicedEdgeMs` 35): only `CbStep`'s
  must-load loop and fill pass a reason and may slice (`CbPageIn(id, why, reason)`); 1 = in flight, the lot keeps its row, no
  backoff; `CbSlStep` steps it first every frame; its final rc runs `CbPageInRest` (today's tail, unchanged). Budget
  `CloudedCore.SlicedBudgetUs`: edge for household, selected, unknown-scope and Sim-driven reasons (unknown scope counts as
  household), plain for the fill and lot-only reasons, floor 2 ms. Every other `CbPageIn`, both save hooks, travel and world quit
  flush first; a must-load of another lot flushes the one in flight (never waits); the fill waits. P1's branch has its own
  managed side on the same icall: the merge keeps one (P1 is the designated consumer); this one exists so P2 can be tested alone.
- **Counters** native v233 (`spDone`, `spSlices`, `spFlushes`, `spRefused`, `spMaxSliceUs`, `spCreateFailFiber`, 0x6CD8),
  after a hold `resV230_232[64]`.
- **§113 follow-up** (docs/370): with clouding off every CloudedNative icall is registered to a stub returning the CloudedIc
  fallback (`kClStubs`), at the first viewer code 38 ask (Mono up, before any CloudedNative call). Selftests: native
  `TestClSliced` (stub table == live table), `cloudednativeguard` (stub value == wrapper fallback, every extern has a row).
- **Tests**: native `TestClSliced` (budget decisions, CS leave/enter count, real-fiber round trip with order and results, slice
  count at a 100 us budget with 300 us serves = creates + 4, flush mid-way, fault reset, vtable copy pass-through and removal);
  `cloudedcensus` (budget function); queue `clouded-sliced-pagein-p2-1207` (correctness, not run).
- **Open risks**: I-384-13-1 (a callee left on the fiber reaching managed: the create-fail message is the known one, counted),
  I-384-13-2 (a collection started by another Mono thread while the sim thread's sp is on the fiber), I-384-13-3 (objects visible
  mid-slice).

### 14.2 P2 gaps: GC, re-cloud, visibility (2026-12-07, `feature/sliced-pagein-p2gc-1207`; plan, built as §14.3)

The static pass and the plan; §14.3 says what was built and where it differs.

**GC verdict [verified, capstone on Steam 1.67 `TS3W.exe`; docs/29 §3.1, docs/30 §2-P2]:**
- Boehm here never reads a thread's recorded stack base when it pushes stacks. `GC_push_roots` `0xE4D910` ends at `0xE4D9DC`
  with `jmp [0x11949CC]` (EA's `0xD71820`): `VirtualQuery(esp & ~0xFFF)`, then `GC_push_all_stack 0xE4CEE0(esp+8, page + RegionSize + 1)`.
  So it scans only the collecting thread, from its current sp to the end of that stack's committed region. The exe does not import
  `GetThreadContext`; only the sim thread collects (docs/29 §4.5: 0 foreign allocations). `[MonoThread] Mode>=1` is already refused.
- The real gap: a collection on the sim thread **between slices** (any managed code, or any served call on the main stack) scans only
  the main stack. The fiber's dormant stack (EA's `0xC70320` frame and our proxy frames) is never scanned. A collection **on the fiber**
  (the create-fail message, I-384-13-1) would scan only the fiber and miss the whole main stack.
- `GC_all_interior_pointers` = 1 (`[0x11949B4]`), so `0xE4CEE0` takes the lazy path `0xE4CAA0`. That path only puts the range on the
  mark stack, and an incremental GC may scan it in a later step. Any stack range we push must stay readable after that: **never
  `DeleteFiber` the page-in fiber.** Create it once and reuse it (the fiber proc loops over bodies). After a fault, abandon it and
  do not free it.
- The fiber is created with 64 KB committed and 1 MB reserved; `[sp, top)` stays committed.

**GC fix (planned, not built):**
1. Chain `[0x11949CC]` (read the old value at `ClSlApply` and call it first). While a body is in flight:
   - On the fiber (`GetCurrentFiber() == g_clSlc.fiber`): also push the main stack `[mainSp, mainTop)`.
   - Otherwise: push the fiber stack `[fiberSp, fiberTop)`.
   - On a foreign collector thread: push `[simTeb->StackLimit, fiberTop)` while the sim thread is on the fiber.
   No allocation, Log or lock in the hook. MonoThread's quit restore only puts `[0x11949CC]` back when it still holds MonoThread's
   own hook, so ours stays chained; this is harmless.
2. Make both directions of `SwitchToFiber` go through a naked asm `ClSlSwitch(to, &sp)`: push ebx/esi/edi/ebp, store esp, switch,
   pop. That spills the callee-saved registers, which `SwitchToFiber` otherwise keeps only in the heap fiber record, onto the stack
   that gets pushed. Record `mainTop` / `fiberTop` from the TIB `StackBase` (main at `ClSlStart`, fiber at the fiber proc's entry).
3. Reuse one fiber and never call `DeleteFiber` (see above).
4. Selftest in `clouded-sliced-test.h` with a fake push recorder:
   - A collection from the main side covers a marker local on the fiber and a register value spilled there.
   - A collection from inside the fiber covers a marker local on the main stack.
   - A second load reuses the same fiber.
5. Stress knob `[Clouded] SlicedGcStress=0` (diagnostic): `GC_gcollect 0xE4A0B0` after each served create (fiber dormant) and once
   per slice inside `ClSlCall` before the switch (sp on the fiber).
6. Counters (reserve through `tools/agent-merge.cjs`): hook pushes per direction, stress collections.

A collection started by a worker thread is not a P2 case: vanilla scans only the collector's own stack, so it is unsafe without
P2 as well, and Mode>=1 stays refused.

**Re-cloud slicing:** `CloudedRecloud.cs:1478` calls `CbPageIn(id, "recloud-in")` without a reason, so it never slices. Native
already slices keeps (`s.keepGate`). The fix belongs in the kept consumer, P1 (`CloudedSliced.cs`): route recloud-in through
`SpiRequest`. That branch is shared with the pause-load agent. P2's duplicate managed consumer (`CloudedBorn.cs` `CbSl*`,
`CloudedCore.SlicedBudgetUs`, `Instantiator.cs`) is still to be removed here: keep the icall and the native slicer only.

**Visibility [verified in part]:**
- A create (`0x939B60`) does not reach `AddLotObjectsToScene 0xAC1130` or `UpdateObjectSceneNode 0xABFAC0` (direct-call BFS,
  depth 5). It does fire object events `0x27` and `1` through `0x936C90`. Their listeners are not traced [inferred: no scene node].
- `Lot::SetActive` between slices (the camera) can post `0xAC1130`, which adds the objects created so far to the scene.
- Plan: in the create serve, hide Model only with `IC_World_ObjectSetHiddenFlags 0x78D360` (cdecl `lo, hi, flags`). Read the old
  value with `0x78D400` (cdecl `lo, hi`; both pure native [verified capstone]). In `ClSlFinish` before `ClLayerPost`, restore each
  object whose flags still equal old | Model. P1's `SpiFreeze` then reads the real flags at done, as today. Footprint is not
  hidden: it would mean per-object routing flushes, and NPCs already route around the lot through `HpClouded`.
- `g_clInPageIn` stays set between slices. It names the lot in flight, as `g_clReq` does, and is cleared in `ClSlFinish`.

### 14.3 Built (2026-12-07, `feature/sliced-pagein-p2gc-1207`, NOT RUN)

Branch = P2 (`e4cf5b94d`) + P1 (`f9e3e8ad1`, merge `313af83ea`). P1's managed consumer (`CloudedSliced.cs`) is the one kept; P2's
duplicate (`CloudedBorn` `CbSl*`, `CloudedCore.SlicedBudgetUs`, `kCloudedSlicedBudgetMs` / `kCloudedSlicedEdgeMs`) is gone. Kept from
P2: the native slicer, the icalls `PageInSlice` / `PageInSliced` (the latter only for the §113 stub table) and the stubs.

- **Hook sites re-read [verified capstone, Steam 1.67 `game-copy/Bin/TS3W.exe`]:** `0xE4D9DC` = `mov eax,[0x11949CC]; test; je; jmp eax`;
  `[0x11949CC]` = `0xE4EF90` -> `jmp 0xE51350` -> `jmp 0xD71820`; `0xD71820` = `VirtualQuery(esp & ~0xFFF)`, then
  `0xE4CEE0(esp+8, page + RegionSize + 1)`; `0xE4CEE0` = `cmp [0x11949B4],0` then the lazy (`0xE4CAA0`) or eager push (cdecl lo, hi);
  `0xE4A0B0` GC_gcollect (cdecl, no args); `0x78D360` Set (cdecl lo, hi, flags: bit 0 or 2 hides the model component, bit 1 the
  footprint), `0x78D400` Get (cdecl lo, hi; bit 0 from the model component, both null-checked).
- **GC root hook** (`clouded-sliced.inl` `ClSlGcPush`): installed at the first sliced page-in (sim thread, after every Apply, so it
  chains `[MonoThread]`'s hook when that one is in), only when the tail and push-head bytes match (else the page-in is refused, one
  call, logged `refused why=GC root push ...`). Calls the old value first; while a body is in flight: on the fiber it pushes the main
  stack `[mainSp, mainTop)`, on the main side the dormant fiber `[fiberSp, fiberTop)`; a foreign collector (not expected) pushes the
  dormant side and, if the sim thread is on the fiber, the fiber's whole committed range. No allocation, Log or lock.
- **Register spill**: every switch goes through naked `ClSlSwitch(to, &sp)` (push ebx/esi/edi/ebp, store esp, `SwitchToFiber`, pop).
  `mainTop` / `fiberTop` from the TIB `StackBase` (main at `ClSlStart`, fiber at the fiber proc's entry).
- **One fiber per session**: the fiber proc loops over bodies; `ClSlEnd(abandon)` never calls `DeleteFiber`. A fault (on the fiber
  or in a served call) abandons that fiber (not freed) and, as before, turns sliced page-ins off for the session.
- **Model hide**: each object a served create returns gets `Get | Model` unless Model is already set; `ClSlFinish` restores, before the
  scene add (`ClLayerPost`), each one whose flags still read `old | Model`. Footprint is not touched. The `done` line now ends
  `hidden=N restored=N gc-main=N gc-fiber=N gc-stress=N` (the gc ones are session totals).
- **Stress** `[Clouded] SlicedGcStress=0` (diagnostic): `GC_gcollect` after each served create and once per slice on the fiber.
- **Re-cloud**: `recloud-in` (CloudedRecloud.cs) queues the lot through P1 (`SpiWantLot`, camera priority, deadline now) when
  `kCloudedSlicedPageIn` is on, so its native part slices; else the one call as before.
- **Counters** v234 (0x6CF0-0x6D0F): `spGcHook`, `spGcPushMain`, `spGcPushFiber`, `spGcPushForeign`, `spGcStress`, `spHidden`, `spUnhidden`,
  `spFiberReuse`. ts3native `0.36.315-gc1207`, `CL_IC_VERSION` 5 (no new icall).
- **Tests**: native `TestClSliced` adds fiber reuse (same fiber on the second load, a new one after a fault), the hook from the main
  side (marker local on the fiber and a value only ebx held, spilled by the switch), the hook from the fiber (main-stack marker), EA's
  push called first and nothing extra with no body in flight, stress once per slice, hide / restore (already hidden kept, script-set
  kept). Queue `tools/harness/queues/clouded-sliced-pagein-p2gc-1207.json` (correctness, NOT RUN): household visit (path=sliced),
  GC stress, paused page-in, re-cloud slicing (`clouded-pagein-cost-sv`: 4+ sliced loads of Central Park, census equal x3), BP 10 min.
- **Household**: unchanged rules. The household lot is never clouded (§8), the hide is undone before the scene add, nothing is
  refused, moved or teleported; a household reason still gets P1's edge budget.
- **Still open** (docs/51 §709): I-384-13-1 (a callee left on the fiber reaching managed; the hook now pushes the main stack if one
  collects there, but a managed frame on the fiber is still outside Mono's own stack walk), I-709-1..3 below. **Not safe to turn on
  for players** until the queue is green; safe to run the queue.

### 14.4 With `[MonoThread] Mode>=1` (2026-12-08, `bugfix/r2-sliced-reds-1208`, set clouded-1207r2d, NOT RUN)

Chain clouded-1207r2c: every P2 job logged `SKIP clouded: sliced page-in SlicedPageIn=1 refused why=[MonoThread] Enabled=1 Mode=1`
and never sliced, because the release ini has `[MonoThread] Enabled=1 Mode=1` (docs/222 §11.6). The refusal (§14.1) meant the sliced
page-in could never run in the shipping set. Removed; what a worker's collection now pushes while a body is in flight:
- **`MtPushOtherRoots`** (monothread.cpp): the suspended sim thread's 7 registers always; its stack `[ESP, base)` only when ESP lies
  in the same reservation as `base - 4` (`MtEspOnStack`, VirtualQuery `AllocationBase`), else the whole committed registered stack
  (the old fallback, counted in `mtCtxFails`). Before, an ESP on the fiber within 64 MB below the main base made `[fiber ESP, base)`
  one range across unrelated memory.
- **`ClSlGcPush`** foreign branch: the fiber's whole committed range and the dormant main side `[mainSp, mainTop)`, whichever side runs
  (a thread suspended inside `ClSlSwitch` has `onFiber` / `fiberSp` one switch stale).
- Start line `OK   clouded: sliced page-in with [MonoThread] Mode=N: ...` when both are on. ts3native `0.36.315-c1207r2d`.
- Tests: native `TestMonoThread` (ESP on / off the registered stack; a victim on a fiber: registers + whole main stack, the fiber not
  read), `TestClSliced` (a foreign thread collects with the sim thread on each side: fiber marker, spilled ebx, main marker).

## 15. Chain clouded-1207r2d: the first real P2 runs (2026-12-08, `bugfix/r2-p2-fiber-1208`, set clouded-1207r2e, NOT RUN)

### 15.1 `create-fail-msg-on-fiber`: EA's missing-object message, not a fiber failure

p2gc-gcstress-sv / p2gc-paused-sv logged `sliced-pagein: create-fail-msg-on-fiber` for the same three records in both runs (Sacred
Spleen `0x6C1100229223EE60` object `0x6C110026A1AB44B0`; Fort Gnome `0x0908001FD5991D50` objects `...4060`, `...4070`) and, in
p2gc-recloud-sv, for two native-only records of Central Park (`0xF87500F617A82030`, `...2040`).
- **The create runs on the main fiber** (the served `CL_SL_CREATE`); it is EA's create `0x939B60` that returns 0. **What runs on the
  fiber** is the loader's reaction to that 0 [verified, capstone on Steam 1.67]: `0xC710C6` tests the record's report byte
  (`[esp+0x1E]`, create arg 10, the byte docs/370 §57's `RkBefore` clears "no missing-object message"), `0xC710CD` gets the script
  message server (`0x7692C0` -> `[0x11D4BC0]`) and `0xC7111D` calls its vtable `+0x18` = `EAMessageServer_Send 0x44D5A0`
  (synchronous, docs/61) with message `0x7E44AD3` and a 5-dword payload {lot id lo/hi from the loader `+0x48/+0x4C`, the record id
  lo/hi, the loader}. The only reference to `0x7E44AD3` besides the send is `RoutingWorld_OnMessage 0x835300` (`0x835885`; branch
  `0x835987`: loader `+0x10` vtable `+0x40` == 1, then `0x82C120(...)` with the ids, flags `+0x976/+0x97E/+0x97F`): native routing
  bookkeeping, no script VM [verified: byte scan of the exe for the id: three hits, the send, the handler compare, one data dword
  `0x1021D8C`]. No managed handler: the script server has no wildcard handler (docs/61 §1, [inferred from the empty handler sets]).
  Same thread, same TLS; 1 MB fiber reserve; Mono not reached, and with the §14.3 hook a collection there would still push the main
  stack. I-384-13-1 is closed for this callee.
- **Not new with P2**: these lots lose the same records in every one-call page-in since 12-05 (`born pagein-native ... rc=-21
  objects=5 vanilla=7` Sacred Spleen, `objects=11 vanilla=13` Fort Gnome, 200+ lines over the c1205-c1207 queues), and the managed
  page-in check counts them back (`clouded-ids: ... remade=2 remade-classes RabbitHoleDoorJig`, census equal). Which record fails and
  why (an id still live, or EA refusing the class) is now logged on both paths: `clouded: create-fail lot= object= live= report=`
  (one-call) and `sliced-pagein: create-fail-msg-on-fiber lot= object= live= report=` (fiber), first 20 per session.
- **rc=-21** in `sliced-pagein: done` is `ClPageInEnd`'s "native object count != the row's count" (refill path off). It is the
  normal native result for these lots and for every re-cloud page-in of Central Park (row 726 / 711, native 694: native-only objects
  the page does not carry), one-call or sliced; correctness is the managed census. The p2gc forbid `done ... rc=-` becomes
  `rc=-(?!21 )` and the requires accept `rc=(0|-21)`; the forbid on the create-fail line is dropped.

### 15.2 p2gc-recloud-sv: the done lines were capped

`sliced-pagein: begin` / `done` / create-fail logged the first 5 per session (`ClSlLogOk`); the born fill used all five before the
three re-cloud page-ins, so the job showed `begin 5 done 5` and three `activated ... path=sliced` for Central Park with no native
line. These three codes now log every line (one per page-in / failed record). The require for Central Park is 3 done lines (it is
refused at mark, `pinned object`, so it has no born page-in), not 4.

### 15.3 Repro fixes
- **p2gc-hhvisit-sv hollow** (`hhvisit no clouded venue`, `left 0` after Play): the weather stone drew the last non-must-load venue
  (`0x090800218A79BDF0 why=weather stone`), the rest are must-load at Play. New harness op `SlicedPageInCheck hhvisit-arm` (polled
  until `arm ready`): ready when a clouded venue is left, else re-clouds the two nearest community lots outside the must-load radius
  of every household Sim (+90 m, as the preload arm), asking again at most every 10 s.
- **sliced-paused-sv** (`paused-load=4 revealed=3 parked=1`): the status counters are per session; the three earlier ones are Play's
  own paused page-ins, revealed at its unpause (`paused-load lot=0x7D6F0014C9E07310`, `reveal-at-unpause n=1`, `path=unpause`). The
  parked lot was hidden and not revealed (`state=3 parked=1 objects=18 still-hidden=18 paused=1`). New op `pausecount` (deltas since
  `pausewant`); the step requires `paused-load=+N revealed=+0 parked=1`.
- **preload-ring-sv** (`req=0 done=0` 5 s after unpause): the step polled `done=[1-9]` with an until (600 s) but also carried
  `mustMatch`, which `profile-world.ts reproStep` applies to the step's own first answer before the until runs [verified]. The wait
  and the check are now two steps (until with a hollow text, then a status step with the mustMatch).
- **Seen, not fixed here**: p2gc-recloud-sv cycle 1 `recloud in ... census=differs objects=711/726` (FirePit.mPlaced x5,
  Stereo.mLastPlayedStation x4; cycles 2-3 equal). Also in c1207r2c, where P2 was refused: a re-cloud issue, not slicing.

## 16. World quit cancels the page-in in flight; dropped fibers freed after the collection (2026-12-10, `bugfix/quit-cancel-stone-pair-1210`, 0.36.336-qc1210, built, NOT RUN)

Source: dev PR #3 report (EA quit crash, a freed StateController state after the world-quit flush). Decision 12-10: cancel, not flush, at quit; no fiber leak.

- **Cancel:** `ClQuitImpl` calls `ClSlCancel("quit")` instead of `ClSlFlush("quit")`. Finishing ran EA's lot load to its end and the post, creating objects while the world was torn down. The cancel removes the vtable copy, leaves lot+0xD0 (already fully left between slices), tears the layer down, and drops the fiber (`ClSlEnd(true)`): no post, no creates, no unhide, `g_clSlBad` untouched. Log `sliced-pagein: cancelled lot=... why=quit slices=N (fiber dropped: no post, no creates; freed N)`. Nothing is saved at quit; the next load reads the save.
- **Managed:** `CloudedSlicedCore.QuitCancels`; `SpiModeGate` drops its records (`SpiReset`) at world/game shutdown.
- **Fiber free (no leak):** a dropped fiber is never switched to again and waits in `ClSlCore.dropped`, a growable list (process heap, doubles from 4, kept for the session). `ClSlStart` reserves room for one more drop before a body begins (`ClSlDropReserve`; refused with "no memory for the drop list" otherwise), so `ClSlEnd(true)` never allocates and never fails: any number of drops inside one collection stay listed and are all freed after it (the first WIP kept a fixed 4-slot list, so a 5th drop inside one collection stayed allocated).
- **Free gate:** `ClSlDropFree` (cancel, `ClSlStart`, `ClSlBeginImpl`; sim thread, main fiber, outside a slice; never the fiber in flight) DeleteFiber's every listed fiber when the mark state `[0x11F3078]` is 0 **and** the mark stack is empty (`[0x1234340]` top < `[0x1234338]` base). State 0 alone already implies the empty stack [verified 1.67 static, docs/51 §790]; the stack test is belt and braces for the `[MonoThread]` worker collector. `ClSlEnd` issues `MemoryBarrier()` after clearing `fiber`/`fiberTop`, so a foreign `ClSlGcPush` never pushes a dropped fiber after the gate read.
- **Counter:** v235 `spFiberFreed` +0x6D10 (block 6981 int32). `ClSlBeginImpl` logs `sliced-pagein: dropped fibers freed n=N total=T` when its free pass frees any (the queue reads it; the cancel line's `freed N` covers a free at the cancel itself).
- **Selftest (clouded-sliced-test.h):** kept while marking, freed after; cancel mid-body then a new fiber runs whole; a stale entry naming the fiber in flight is kept; **7 drops inside one collection**: all listed (list grows past 4), none freed while marking or while the mark stack holds an entry with state 0, all 7 freed after, the next body runs whole.
- **Queue (dry-run OK, not started):** `quit-cancel-1210`, 4 jobs: `quit-sliced-sv-1210` (quitwant/quitstate), `quit-recloud-sv-1210` (recloud-quithold/quitstate), `quit-travel-recloud-sv-1210` (`flushed-by=travel`), `quit-stone-china-1210` (STONEMADE). Needs rewind-spike.exe built (preflight).
- **Next run:** queue `quit-cancel-1210` (SV quit during a sliced page-in and during a re-cloud drop): `sliced-pagein: cancelled ... why=quit` once, no crash, next load clean.

### Verdict note 2026-12-18 (rc1219b fold)
`tools/harness/verdict.ts` no longer reads an `Stereo.mLastPlayedStation` state group as a census mismatch (bugfix/rc1219-ol-stereo-1218; the A-ol / A2-ol rerun queues run it on the EA 1.69 kit). Harness only, no game code.

## 17. An abandoned sliced page-in destroys the objects it made (2026-12-30, `bugfix/slcancel-leftover-1230`)

Fault: quit to menu during a sliced page-in, load the same world again in the same process: 87 identity collisions on that lot.

- **Cause [verified, EA 1.69 disassembly]:** the loader `0xC6F690` creates each record (`0x939F20`, call `0xC703A3`), keeps the raw pointers in a local vector and hands them to the lot (vtable `+0x30`, `0xACD710`; placeholders destroyed, `0x9397E0`) only after the record loop. A dropped fiber never gets there: the objects stay in the id hash, in no lot, and §16's "die with the world" was wrong (`DestroyAll` `0x9398D0` is called only from the object service's shutdown slot `0x939BC0`).
- **Fix:** every served create is noted (service, object, its own id). `ClSlCancel` and `ClSlDrop` (lot gone between slices, pending quit) destroy them by id, newest first, after the layer teardown. Skipped: an id that now finds another object or none, and an object whose manager (`+0x30`) is neither null nor this lot. The faulted-fiber path destroys nothing (the world may be damaged).
- **Logs:** quit: `sliced-pagein: cancelled lot=0x<X16> why=quit slices=N made=N destroyed=N zero-record-skips=N owned-elsewhere=N faults=N when=mid-create|after-drain|before-create (fiber dropped: no post, no creates; freed N)`; lot gone: `sliced-pagein: dropped lot=0x<X16> why=.. slices=N` plus the same fields and `(lot not touched)`. `clouded: identity collisions=..` is per page-in (sliced ones included), `session=` holds the total. A fault in one destroy is counted and the rest still run.
- **Harness:** `quitwant:<n>` holds after n slices, `quitwant:drain` right after the script drain (log `sliced-pagein: holding after drain lot=0x<X16> slices=<n>`); without the call no hold bit is passed to native.
- **Open (read only, not fixed):** after a mid-session drop the remap pairs stay in `g_clRemapOld/New` until the next page-in's `CiResPageIn`, which would remap released refs and urns to a destroyed id; needs an identity collision (expected 0) and no quit.
- **Offline proof (2026-12-30):** native selftest ok; removing `ClSlReap` in `ClSlCancel` fails at clouded-sliced-test.h:305, in `ClSlDrop` at :333.
- **Static review:** destroys use EA's own `DestroyById` (the call its loader tail uses), on the sim thread outside a slice, under SEH. No save format or lot source change.
- **Pre-mortem:** (a) create leaves a non-null manager on a new object: all kept, `owned-elsewhere=N`, collisions remain; the live repro must require 0. (b) a destructor of a not yet post-loaded script object throws at quit: repro with quit mid-slice. (c) out of memory: that object is left, as before. (d) something took a reference between slices: it holds a destroyed object, as for EA's placeholders.
- **Live proof, not run:** `tools/harness/queues/slcancel-leftover-1230-ea.json`, EA set `slcancel-leftover2-1230-ea169`: repros `slcancel-leftover-drain-sv` (quit after the drain; its control, a full page-in after a clean quit, must keep the ids) then `slcancel-leftover-mid-sv` (quit after 30 slices, save, reload). Lot 0x6C11001CC6D05A30. `quitwant:<n|drain>@0x<lot>` picks the lot; `CloudedBornCheck recloud-auto:ids-diff:0x<lot>` compares object ids with the `counts-snap` of game 1. A control miss is a hollow repro and stops the queue. A HOLLOW-PRE drain row does not: if the control did not run before it, the ids verdict of mid does not count.
- **Not done:** live repro, gate.
