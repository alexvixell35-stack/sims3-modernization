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
| Player pause | No slicing; the lot stays frozen (a consistent state). The only exception is our §5 hold. |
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
6. **Gating:** pause 60 s, CAS, Buy/Build, and a save during Loading.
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
