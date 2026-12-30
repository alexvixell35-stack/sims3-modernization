# 405 Native event re-entry audit: heavy work inside EA native events and callbacks (2026-12-10, static only, nothing built or run)

Question (12-10 crash, docs/370 §203, ledger §780): which of our hooks can run heavy work (lot page-in or page-out, sliced
flush, object create or destroy, lot load) synchronously inside a native EA event or callback whose outer native frame keeps raw
pointers or iterators across the call? The model case is H8: `Sim.InternalOnSetLotCurrent` paged a lot in inside world event
`0x11`, fired from `0xC8AF30` (keeps the new lot pointer and a slot-child iterator across the event). Fixed by
`kCloudedArrivalDefer` (branch `bugfix/clouded-nested-flush-1210`). Ledger §782.

## 1. Method

- **Native to managed entry surfaces [verified, decompile].** The engine calls script code synchronously through registered
  callbacks: `World.RegisterAllCallbacks` (SimIFace `World.cs` ~1567, 79 `WorldEvent`s, each a private static `World.On*`
  method that invokes the subscribed delegates), `CameraController` (`CameraController.cs` 57-68), `VisualEffect` swarm
  events (`VisualEffect.cs` 219-228), synchronous animation (SACS) events (`StateMachineClient.cs` 1385,
  `OnSynchronousEvent`, handlers added with `Add*SynchronousScriptEventHandler`), and route callbacks (`Route.RegisterCallback`,
  `Route.cs` 1449). Object creation calls `ScriptProxy.SetLogic` -> `GameObject.Init` / `OnStartup` / `OnCreation` /
  `OnLoad`.
- **Lot dispatch [verified, decompile].** `LotManager` (Sims3GameplaySystems `LotManager.cs` 811-818) subscribes one handler,
  `OnWorldEvent` (1826), to `OnLotAdded`, `OnLotRemoved`, `OnObjectLotUpdate`, `OnObjectPendingDestruction`,
  `OnObjectVideoStopped` and `OnObjectSoundMaterialUpdated`; `DispatchMessage` (2462) runs `UpdateObjectLot` (2412: lot change
  -> `RemoveObjectFromLot` + `AddObjectToLot`, same lot -> `InternalOnSetRoomAndLevel`), `RemoveObjectFromLot(destructed)`,
  `AddLot`, `RemoveLot` and `OnObjectVideoStopped` in place. Only the display-level messages post a `OneShotFunctionTask`.
- **Reachability.** Managed call graph (`game-copy/analysis/callgraph/index.json`, `tools/managed-callgraph.ts`): each
  subscription site pairs `add_*` with the delegate it subscribes; forward closure from the handlers, depth 9-10, overrides
  expanded for the first 3-6 hops; intersected with the 1427 swap rows of `docs/data/swap-stack-audit.csv`. Then a
  source-level call graph of `mods/ts3fixes/src` (hook body keyed by its class, static calls followed) from each reached hook to
  the heavy set: `CbPageIn`, `SpiBeforeSync` / `SpiSliceRest` / `PageInSlice` / `ClSlFlush`, `RcSliceFlush` / `RcOut`,
  `FpoBegin`, `.Destroy` / `DestroyObject`, `CreateObject`. The scripts stayed local (scratch); see the open items.
- **Native hooks.** ts3native (67 source files with detours; `node tools/hook-sites.ts`) calls into Mono only through
  `mono_runtime_invoke` at the script tick seams (`taskseam.cpp`: OneShotObjects and ScriptTick, the sim's own safe points),
  the JIT host (`monojit.cpp`) and the routing worker's managed planner calls (docs/18, worker host guarded). None of them runs
  inside a world event dispatch [inferred, comments and docs/18; not re-read in the disassembly here]. No native hook
  pages lots in by itself; heavy lot work starts only in managed code.

## 2. Results by entry family

Ratings: **crash-class** = a real EA chain reaches a heavy call of ours inside the native event and its gates pass in normal
play; **rare** = same shape, but the chain needs an unusual event; **unlikely** = the chain exists in the graph but the gate
(type filter, harness only, over-approximated virtual) stops it or the path is a graph artefact; **safe** = no heavy reach.
Every chain ends in the same choke point, `CbPageIn` (CloudedBorn.cs 1312), whose first step `SpiBeforeSync` may flush a
sliced page-in in flight, as in the 12-10 crash.

### 2.1 `OnObjectLotUpdate` (event 0x11, inside `0xC8AF30` under transform update / SetPosition / animation root motion) [verified path, docs/370 §203]

| Hook (file) | EA chain from `LotManager.UpdateObjectLot` | Heavy reach | Rating |
|---|---|---|---|
| `VnSim.SetLotHook` (CloudedVenues.cs) H8 | `Lot.Add/RemoveObjectFromLot` -> `Sim.InternalOnSetLotCurrent` | `VnDest` -> `CbFirst` -> `CbPageIn`; `CaArrive` -> `RcSliceFlushLot` | crash-class, **fixed** (`kCloudedArrivalDefer`) |
| `UdHooks.GoHomeHook` (UnloadDesim.cs 469) | same-lot branch -> `GameObject.InternalOnSetRoomAndLevel` -> `Sim.RoomChanged` -> `VisitSituation.OnSimLeavingLot` -> `Sim.MakeSimGoHome` | `BeforeEnter(sim.LotHome)` -> `CbFirst` -> `CbPageIn` | **crash-class** (a visitor walking off a lot, home clouded) |
| `AlLeaveHook.LeaveHook` (AptLeave.cs 243) | `Sim.RoomChanged` -> `VisitSituation.OnSimLeavingLot` | `RhLjEnter` -> `RhGate` -> `RhPageOwn` -> `CbFirst` -> `CbPageIn` | **crash-class** (same trigger, gate: lent job lot) |
| `RhHhSimHook.WorklotHook` (CloudedRabbitHoleHousehold.cs 951) | `AddObjectToLot` -> `Sim.LotChanged` (Sim.cs 53989) -> `IsScenarioForSetObjectWorklotBonus` (54001) | `RhHhLend` -> `RhHhDemand` -> `RhPageRows` -> `CbPageIn` | **crash-class** (every lot change of a household Sim with a parked job) |
| `RhHhLocHook.LocHook` | same, -> `Career.get_CareerLoc` | `RhPageRows` -> `CbPageIn` | **crash-class** (same trigger) |
| `CbAdvKeyHooks.CleanupHook` (CloudedSpecial.cs 438) | `Sim.InternalOnSetLotCurrent` -> `Lot.TryFailLocationOpportunity` (Sim.cs 53781) -> `Opportunity.Cleanup` | `CbAdvKeysDemand` -> `CbPageIn` (+ `DestroyObject`) | **rare** (a location opportunity failed by leaving its lot) |
| `RhLiveQueryHook.CountObjHook` | `Sim.InternalOnSetLotCurrent` -> `Lot.CountObjects<IGreetingCardPhotoBooth>` (Sim.cs 53728) | `RhCount` -> `RhqNarrow` -> `RhPageRows` -> `CbPageIn` | unlikely (photo booth is not a rabbit-hole type; narrow should drop it) [inferred] |
| `RhLiveQueryHook.GetObjectsHook`, `SpatialCacheHook.GetObjectsHook` | `Sim.RoomChanged` -> `LightGameObject.AutoLightsOn` -> `Queries.GetObjects` | `RhqStations` -> `RhqPageOne` -> `CbPageIn` | unlikely (lights, not stations) [inferred] |
| `VnQueue.InsertHook` (CloudedVenues.cs 223), `CcQueue.InsertHook` | `GameObject.InternalOnSetLotCurrent` -> `Sim.PushSwitchToOutfitInteraction` -> `InteractionQueue.InsertInteraction` | `VnDestOf` -> `CbFirst`; `RcSliceFlushLot` | unlikely (outfit switch targets the Sim itself) [inferred] |
| `VlParkHook.PickHook` (VehicleLeaks.cs 245) | `Sim.InternalOnSetLotCurrent` -> `CarOwnable.Park` (Sim.cs 53750) | none (reservation repair only) | safe |
| `WpSimHook.*`, `BSlUseHook` / `DrUseAddHook.AddHook`, `BuffAddHook`, `FestivalHiddenHook.CimHook`, `CmfHook` | various | none | safe |

`Sim.InternalOnSetLotCurrent` also invokes `sOnLotChangedDelegates` (Sim.cs 53788); subscribers of ours were not followed
(delegates are not in the graph) [open].

### 2.2 `OnObjectPendingDestruction` (native object destroy in progress) [path verified in decompile; firing context inferred]

`LotManager.RemoveObjectFromLot(destructed)` reaches nothing heavy of ours. The other handlers do:
`PlumbBob.OnObjectPendingDestruction` -> `SelectActor` -> `CheckForChangeInActiveHousehold` -> `Sim.OnBecameSelectable` /
`SetupSelectableSimManagers` -> `RhHhOppMgrHook.SetupHook` / `TargetHook`, `RhGateManagerHook.AcqHook`, `RhGateXpHook.XpHook`,
`RhGateStaticHooks.ActiveHook`, `RhqHelperHook.OfTypeHook`, `CbAdvKeyHooks.ListenerHook` / `MarkerLotHook` / `CleanupHook`,
`FhsLevelHook.XpHook`, `UdDescHook.InstHook` / `PosHook` (all -> `CbPageIn`). `PaperBoySituation.OnObjectPendingDestruction`
-> `Situation.Exit` -> `ServiceSituation.CleanUp` -> `Sim.MakeSimGoHome` -> `UdHooks.GoHomeHook`; `MapTagManager.RemoveTag`
-> `MtHooks.TargetHook` (`MtNeed` -> `CbPageIn`). Rating: **rare** (the selected Sim or a paper boy destroyed), same shape.

### 2.3 `OnLotAdded` / `OnLotRemoved` and object creation (inside EA's lot load / unload, so inside our own page-in or page-out)

`AddLot` / `RemoveLot` and the object `Init` / `OnStartup` / `OnCreation` / `OnLoad` overrides reach `CbLotHook.MoveInHook` /
`MoveOutHook`, `RhGateSimHook.CreateHook`, `RhGateHouseholdHook.AddHook`, `RhHhSchoolHook.AssignHook`,
`RhHhSimHook.GradHook`, `RhLiveLocHook.LocHook`, `RhqHelperHook.OfTypeHook`, `MiniHomeLotHook.SetLotHook`, `IpSimHook`,
`SpawnFixHook`, `NcCarHook` and the jig / pole `StartHook`s (-> `CbPageIn` through `RhGate` / `RhHhLend` / `CbFirst`), and
`PhoneGiveHook` / `InvNotYetHook` (`Destroy`). A page-in requested there is a lot load nested in a lot load. Rating: **rare**
[inferred]: our page-in counts the objects it makes as ours (`sCdOwn`), but no general re-entry refusal in
`CbPageIn` was found; whether EA fires `ScriptProxy.SetLogic` synchronously from its native create during `0xC70320` is not
re-read here.

### 2.4 Route callbacks, synchronous SACS events, VFX, camera

- Route callbacks: `LearnToDriveSkill+LearnToDrive.RouteCallbackGoHome` -> `Route.Plan` / `ReplanFromPoint` ->
  `RouteBackoffHook.PlanHook` -> `LfsAfterPlan` -> `VnRoute` -> `VnDest` -> `CbPageIn`: **rare** (driving lessons; route
  callbacks fire from the native route follow [inferred]). The `Toilet` callbacks' chains run through over-expanded virtuals
  (`BBallHoop.get_InUse`): graph artefacts, unlikely.
- SACS synchronous events: `SingerCareer+PerformSong.AnimationFinishedCallback` -> `XpBasedCareer.UpdateXp` -> `LevelUp` ->
  `RhGateXpHook.XpHook` / `FhsLevelHook.XpHook` -> `CbPageIn`: **rare** (singer level-up on a song end). The other SACS chains
  pass `InteractionInstance.RunInteraction` (virtual over-expansion): unlikely.
- VFX `OnEffectFinished`, camera events: unlikely / safe.

## 3. Recommendation: one shared native-event gate in `CbPageIn` (not built; budget)

Every crash-class and rare chain ends in `CbPageIn`, and `CbPageIn` already has a deferral queue: `sCbAfterFlush`
(`RecloudCore.AfterFlush`, drained once a frame by `CbAfterFlushStep` in `CbStep`, skipping lots already paged by another path).
So one helper fixes the class, no per-hook copies:

1. `sCbNativeEv` depth counter, raised around the EA handler by one swap on `LotManager.OnWorldEvent(object, EventArgs)`
   (covers 0x11, pending destruction, lot added / removed, video stopped), plus `PlumbBob.OnObjectPendingDestruction` and the
   route-callback and SACS-synchronous dispatchers if the rare rows matter (`StateMachineClient.OnSynchronousEvent` lives in
   SimIFace: check that the swap mechanism reaches it).
2. At the top of `CbPageIn`, before `SpiBeforeSync`: in a native event and not a harness arm -> `sCbAfterFlush.Defer(id, why +
   " native-event")`, one counter, return false (the existing "not in yet" answer every caller already handles). The same
   check in front of `RcSliceFlush` and `FpoBegin` callers outside `CbPageIn`.
3. Switch `kCloudedNativeEventDefer` (default on, crash guard); pure predicate next to `CloudedVenuesCore.ArrivalDefers` with
   cloudinggates cases and mutants. Household / selected / unknown scope: the page-in lands at the next `CbStep` (one frame),
   the same rule accepted for H8 in docs/370 §203; return-value readers (`RhCount`, `RhHhLend`, `BeforeEnter`) get their existing
   not-paged answer for that one call.
4. Then `kCloudedArrivalDefer` becomes a special case of it (keep it: H8's `CaArrive` / `FpoDirtyArrive` order stays).

## 4. Open items

- Promote the two scratch scripts (entry-handler closure, mod-source heavy reach) into `tools/native-reentry-audit.ts` with a
  self-check, so new hooks get the same gate check.
- `sOnLotChangedDelegates` and other delegate subscribers of ours inside these events (delegates are not followed).
- Verify in Ghidra that `OnObjectPendingDestruction`, `OnLotAdded` / `OnLotRemoved` and route callbacks fire synchronously
  from frames that keep pointers (only `0x11` is verified, docs/370 §203).
- Gates of the crash-class rows (`BeforeEnter`, `RhHhLend`, `RhGate`) were read as reachable, not proven to pass in a given
  save; a repro: NPC visitor walks off a lot whose home is clouded (`UdHooks.GoHomeHook` inside 0x11).

## 5. Built 2026-12-10 (branch `bugfix/clouded-native-event-defer-1210` off 3f4c32a3a, build `ts3fixes.native-defer-1210`, NOT RUN in game)

Switch `kCloudedNativeEventDefer` (default ON, crash guard; harness arms `sVnTeleArm` / `sCaArm` keep the in-place order). Counters
[6176] deferred (page-in and flush asks held back), [6177] run (held asks that ran at `CbStep`). Probe line (first 50):
`cloudedborn: native-defer kind=pagein|flush lot=0x... depth=N`.
- One swap on `LotManager.OnWorldEvent(object, EventArgs)` (public static, verified in the decompile): `NevWorld.EventHook` raises a
  plain-static depth counter (`CloudedVenuesCore.NativeEvDepth`, no `[ThreadStatic]`) and lowers it in `finally`, so a throwing
  handler cannot leave the gate on. Nesting counts.
- `CbPageIn`: inside an event, a lot that is clouded, mid-drop (`RcSlicing`) or the sliced page-in in flight is queued in
  `sCbAfterFlush` (`why + " native-event"`) before `SpiBeforeSync` / `RcSliceFlush` and answers false (the existing not-in-yet
  answer). A lot that is not born and not mid-drop answers true as before, without finishing another lot's sliced page-in there.
  The queue drains one per frame in `CbStep`; household / selected / unknown-scope Sims get the page-in at the next `CbStep`, no refusal.
- `RcSliceFlushLot` (callers `CaArrive`, the venue interaction hooks): queued per lot (cap 256), flushed by `NevStep` in `CbStep`
  before the after-flush drain. `RcSliceFlushAny` (save / quit) is never inside a world event: unchanged.
- `FpoBegin` is reached only through `RcOut`, whose callers are the recloud ops and unit steps (`RcStep`, harness, `CloudedRecloudUnit`),
  none from a hook inside a world event [verified, grep of every `RcOut(` call]: no guard added there.
- `kCloudedArrivalDefer` stays (H8's `CaArrive` / `FpoDirtyArrive` order); the new gate also covers a venue page-in H8 would have run.
- Pure predicate `CloudedVenuesCore.NativeEventDefers` + `NativeEvDepth`; cloudinggates cases: switch on / off, harness arm, depth 0 / 1 / 3
  for each audited caller (GoHomeHook, LeaveHook, WorklotHook, LocHook, CleanupHook), nesting, exception in a handler resets depth,
  Leave never below 0; 8 core mutants + 6 shape pins.
- Not done: `tools/native-reentry-audit.ts` (the two scratch scripts are not in the worktree); `clouded-objdiff.ts` does not exist on this
  base, so no regex case for the probe line; `PlumbBob.OnObjectPendingDestruction`, route-callback and SACS dispatchers are not swapped
  (rare rows; the `OnWorldEvent` swap covers the pending-destruction event only where it is the LotManager handler).
- Run needed: repro of a visitor walking off a lot whose home is clouded (`GoHomeHook` inside 0x11): `native-defer kind=pagein` > 0 and
  no crash. Correctness queue not written here (no game run allowed).

## 6. Follow-up audit 12-10: native firing context of the §2.2 / §2.4 dispatchers (static only, nothing built or run)

Question: do `PlumbBob.OnObjectPendingDestruction`, route callbacks and synchronous SACS events run synchronously inside native
frames that keep raw pointers or iterators after the managed call (the 0x11 hazard class gated by `kCloudedNativeEventDefer`)?
Method: Ghidra headless (read-only, `game-copy/ghidra`) plus a capstone byte scan of `game-copy/bin/TS3W.exe` (Steam 1.67) for
`E8`/`E9` rel32 and absolute references, decompile reads for the managed side. Scripts stayed in the session scratchpad (§4 open item).

### 6.1 Event fire table [verified]

`World_FireEvent 0x78F2B0` (cdecl: result, event id, argv, argc; handler table `0x11D6A78 + id*0x24`; calls script host slot `+0x134`
or `+0x138`, no queue) has 75 direct call sites, each with an immediate event id. Relevant ones: `0x11` only from `0xC8A290`
(`0xC8A346`), `0x13` `OnObjectPendingDestruction` only from `0xC8A3F0` (`0xC8A473`), `0x39` `OnRoutingEvent` only from `0x791510`
(`0x791B7C`), `0x3A` only from `0x796580` (`0x79674D`). Enum order from `WorldEvent.cs` (SimIFace): 0x11 = index 17, 0x13 = 19, 0x39 = 57.

### 6.2 `OnObjectPendingDestruction` (0x13): fired from the native destroy, before the erase [verified]

- Native chain: `ObjectService_DestroyById 0x939420` takes a reference on the object (`lock xadd [obj+4]`, `0x939458`), then fires
  object event 5 through `GlobalHandlerChain 0x936C90` (`0x939461`); the registration routine `0xC8B2D0` (it also registers the lot-tracker handlers `0xC8A580`, `0xC8B240`, `0xC8B2A0`) registers `0xC8A5B0` for object
  event 5 (`ObjectEvents_Register 0x936BC0`, push at `0xC8B329`); `0xC8A5B0` gets the lot-tracker component (`0x935770`, type
  `[0x11ECF08]`) and calls `0xC8A3F0` (`0xC8A5CE`), which fires world event 0x13 (`0xC8A473`) only for objects whose
  `[obj+0x2C] & [0x11E90F8]` is set (`0xC8A40C`). Neither `0xC8A3F0` nor `0xC8A5B0` has an analysed xref in the Ghidra project (rel32
  in code Ghidra never made a function); the byte scan finds them. This refutes docs/88 §2 "no handlers registered for events 5/6".
- Managed side [verified, decompile]: all subscribers of 0x13 share one dispatcher, `World.OnObjectPendingDestruction(ulong, ulong)`
  (SimIFace `World.cs` 1823, registered by `RegisterCallbackMethod` at 1588), which invokes the multicast
  `sOnObjectPendingDestructionEventHandler`: `LotManager.OnWorldEvent` (LotManager.cs 816), `PlumbBob.OnObjectPendingDestruction`
  (PlumbBob.cs 489 / 492), `PaperBoySituation` (187 / 221), `AcademicSituationBase` (197 / 242), `PieMenu` (50 / 311). So the §5 swap on
  `LotManager.OnWorldEvent` does **not** cover PlumbBob or PaperBoy: they are separate delegates in the same multicast.
- Frames held after the managed call [verified]: `0xC8A3F0` only stack locals; `0x936C90` the raw handler node `esi` (static nodes,
  never removed by script [inferred]); `0x939420` the referenced object (safe), then owner removal (`[obj+0x30]` vtable `+0x3C`),
  `0x938CA0`, `0x938D00` erase, event 6. Callers of `0x939420` (18 rel32 sites): lot owner unload loops `0xC71310` / `0xC71A90`
  (`0xC7132B`, `0xC71B81`) and `Animation_DrainDeferred 0x571A50` (`0x571AB4`) re-read begin / end every pass (pop-back, re-entry
  tolerant); `0x84CE30` (`0x84CEA4`, locomotion effect list `this+0xA4`) keeps the raw list node `edi` across the destroy (hazard if a
  handler changes that list); `IC_Simulator_DestroyObjectImpl 0x76D120` is called from managed `Simulator.DestroyObject`, so a page-in
  there nests inside whatever managed frame destroys (our own page-out and recloud destroys included).
- Verdict: **needs gate: yes** (rare trigger: selected Sim or paper boy destroyed; nested page-in inside a native destroy or inside our
  own destroy loop). Gate at the shared dispatcher `World.OnObjectPendingDestruction`, not at `LotManager.OnWorldEvent`.

### 6.3 Route callbacks (0x39 / 0x3A): fired from locomotion with raw agent pointers and a held lock [verified]

- Managed chain [verified, decompile]: `World.OnRoutingEvent` (World.cs 2231, `RegisterCallbackDelegate`, 1632) -> the
  `OnRoutingEventCallback` multicast -> `LotManager.OnRoutingEventHandler` (LotManager.cs 768, added at 852) ->
  `RoutingComponent.RoutingDelegate` (RoutingComponent.cs 1058) -> `SteeringAdaptor.HandleRouteEvent` (SteeringAdaptor.cs 155, added
  at 42) -> `CallRouteCallbacks` -> `Route.EvaluateCallbacks` (SimIFace Route.cs 1418) -> `RouteCallbackEntry.Execute` -> the callback.
  All synchronous, no task or queue. This resolves docs/82 §1 open item "managed receivers of 0x39 / 0x3A" (was name-only inferred).
- Native chain: route listener vtable `0x10047CC` slot 8 `0x7521B0` takes `Lock_Acquire 0x4E16F0` on `listener+0xB0` (`0x7521DD`),
  fires 0x39 through `0x791510` (`0x752405`) and only then releases the lock through the saved pointer (`0x75240A`, `0x752411`): the
  lock (recursive critical section) is held across the managed callbacks. Reached from the steering behaviour
  `ObstacleAvoidance 0x847390` (agent vtable `+0x64` at `0x8476AD`); 0x3A from `Locomotion_UpdateAgent 0x957210` (agent `+0x60` at
  `0x9573DB` -> `0x74B280` -> `0x796580`). `Locomotion_UpdateAgent` reads its raw agent (`esi`, not referenced) after the behaviour
  returns (`+0xC8`, `+0xE4`, `+0x10C`, `+0x94`, path link `+8`) and after 0x3A releases two referenced helpers only.
  `Locomotion_Update 0x83CED0` walks the intrusive agent list with the next cursor kept in the manager (`[mgr+0x48]`, `0x83CF3D`) and a
  fixed end sentinel; whether agent removal advances that cursor is not read [inferred: the member cursor exists for that].
- Hazard: a page-out or de-instantiate inside a route callback that frees the routing Sim's agent leaves `0x957210` on a freed agent;
  a page-in that plans routes on the routing worker while this thread holds `listener+0xB0` can wait on that lock [inferred].
- Verdict: **needs gate: yes**. Swap point: `LotManager.OnRoutingEventHandler(object, OnRoutingEventArgs)` (public static, two args;
  covers every EA route callback; the 16-argument `World.OnRoutingEvent` is the alternative that also covers mod subscribers).
  Per-tick hot path: the swap must stay a depth increment plus a `try/finally`.

### 6.4 Synchronous SACS events: fired from the SACS driver loop with a cached iterator [verified]

- Native chain: SACS driver update `0x804580` -> `0x801D90` (5 call sites in `0x804580`; 26 direct overall) -> walker queue push
  `0x742710` (`0x801E51`), which calls the script host slot `+0x134` (`0x7428B0`) when the queue delegate `[queue+8]` is set.
  `0x742710` and `0x801D90` keep only the referenced event object after the call (release at `0x7428F5`, `0x801E62`).
  `0x804580` keeps its raw `this` (`esi`, not referenced) and, in the loop `0x8046A1`-`0x80473E`, a raw element pointer `ebx` and a
  cached end `ebp` of the vector `[this+0x10]`..`[this+0x14]` across `0x801D90` (`0x8046F2`, `0x80472E`); after the call it reads
  `[esi+0x3C]`, `[esi+0x40]`, `[esi+0x140]`, `[esi+0x11C]`.
- Managed side [verified, decompile]: `EventQueue.OnNativeEvent` (ScriptCore EventQueue.cs 66) runs `PermissiveOnEvent` and, if
  set, `OnEvent` synchronously before it would enqueue; `StateMachineClient` sets `PermissiveOnEvent = OnSynchronousEvent`
  (StateMachineClient.cs 206, 1385) whenever a synchronous script-event handler exists (10 gameplay files register one, e.g.
  `SingerCareer`, `Sim`, `InteractionInstance`, `JumpOnObject`, `BoxStall`).
- Hazard: a handler that resets or destroys the actor, or changes the state machine's actor list, leaves the `0x804580` loop on stale
  `ebx` / `ebp` [inferred: which vector `[this+0x10]` is was not named].
- Verdict: **needs gate: yes** (rare: the §2.4 singer level-up chain). Swap point: `EventQueue.OnNativeEvent` (ScriptCore, private
  instance; covers both the permissive and the `OnEvent` synchronous paths) or `StateMachineClient.OnSynchronousEvent` (SimIFace,
  private instance; narrower). Both classes are already swap targets in ts3fixes (`SmcSetActor.cs`), and `Patch` binds non-public
  members (Fixes.cs 3269).

### 6.5 EA 1.69 mapping (only rows already in the repo maps)

`0x78F2B0` -> `0x790440`, `0x847390` -> `0x845DB0`, `0x957210` -> `0x957920` (`docs/data/sigmap-ea169.json`), `0x939420` ->
`0x9397E0`, `0x84CEA4` -> `0x84BAE4`, `0x571AB4` -> `0x5713E4` (`ea169-clouded-addr-map-1208.csv`). Not mapped: `0xC8A3F0`, `0xC8A5B0`,
`0x7521B0`, `0x791510`, `0x804580`, `0x801D90`, `0x742710`. The gate is managed only, so it needs no EA address.

### 6.6 Result and next step

All three dispatchers run synchronously from native frames that keep raw state after the managed call; all three need the gate.
The fix is to move the depth counter from `LotManager.OnWorldEvent` to the shared dispatchers (World event statics for 0x11 / 0x13 /
0x0D / 0x0E, `LotManager.OnRoutingEventHandler`, `EventQueue.OnNativeEvent`). Build brief: `docs/handoff/native-reentry-followup-1210.md`.
Ledger §782 follow-up rows. Open: whether `Patch` on a `RegisterCallbackMethod` target is reached when native invokes it by method
lookup (`0x7896D0` + slot `+0x138`) [inferred yes: the swap replaces the method's code, not the delegate]; the vector at SACS
`[this+0x10]`; agent removal vs the `[mgr+0x48]` cursor.

## 7. Built 2026-12-10: the §6 gate at the shared dispatchers (branch `feature/native-reentry-gate2-1210`, build `ts3fixes.native-reentry-gate2-1210`, NOT RUN in game)

- **Does the swap reach native callers? Yes [verified, disassembly]**: `World_FireEvent 0x78F2B0` calls host slot `+0x138` (`0x78F363`) =
  `0xD7D2F0`, which resolves the registered type + method name to a MonoMethod (`0xD7C660`, `0xD7D53A`) and calls `mono_runtime_invoke
  0xEA1090` (`0xD7D5AC`). `Patch` rewrites that MonoMethod in place and keeps its name, so the lookup finds the hook body. Delegate
  targets (route handlers, `EventQueue.OnNativeEvent`) go through the MonoMethod the same way. Condition: target not compiled at
  tuning time (Patch refuses and logs; the fallbacks bind then).
- **Swaps** (`CloudedVenues.cs`, same switch `kCloudedNativeEventDefer`, default as §5): World `OnObjectLotUpdate`,
  `OnObjectPendingDestruction` (0x13), `OnLotAdded`, `OnLotRemoved`, `OnObjectVideoStopped`; `LotManager.OnRoutingEventHandler`,
  `OnRoutingEvent_ObstaclesEncountered_Handler`; `ScriptCore.EventQueue.OnNativeEvent` (SACS). Fallbacks: `LotManager.OnWorldEvent` (only if
  0x11 or 0x13 failed), `StateMachineClient.OnSynchronousEvent`. Hook = `NativeEvDepth.Enter(src)` / try / finally `Leave(prev)`, nothing
  else (hot path). Log line `cloudedborn: native-gate bound=...`; probe lines carry `src=`.
- **Counter** [6206] (`fixes-6206`): defers raised by the extended sources. Harness op `CloudedBornCheck("nevforce:world13|video")`.
- **Audit tool** `tools/native-reentry-audit.ts` (+ `--self-check`, 6 mutants killed): managed call chains from each native dispatcher to
  heavy work. Real run: 44 chains, 0 FAIL, 2 REVIEWED (both from `OnRoutingEvent_ObstaclesEncountered_Handler` via overrides).
- **Selftest** `tools/selftest/cloudinggates`: 10 sources x depth / nesting / exception; 120/120 core mutants killed; shape and signature pins.
- **Queue** `tools/harness/queues/clouded-nevgate-1210.json` (correctness, BP, repro `clouded-nevgate-bp`, not started). Dry-run clean; 4 WARNs
  on regexes over run-time-joined strings (not checkable offline).
- **Pre-mortem**: Patch refused on a compiled target (`EventQueue.OnNativeEvent` if a queue fired before tuning): bound line lacks `sacs`,
  fallback `sacs-smc` binds, and the queue's bound regex FAILs on purpose.
- **EA 1.69**: managed only, no address involved.

## 8. Repro + correctness queue (2026-12-10, lane B2, harness only, NOT RUN; branch `test/native-defer-repro-1210` off dev `merge/clouded-cost-1208v` de0c4f511)

The §5 "run needed" repro, written; no game run.
- Repro `clouded-native-defer-sv` (tools/harness/repros.json): Sunset Valley, first-visit mark + Play (copy of the `clouded-rhskip-sv` game steps), then `pick_sims` (8 adult townies), `npc_home_recloud choose` (picked:1 = an NPC of another household, not selectable, own home lot that is not the household's), `setup_sims` onto the household lot (EA Teleport Me Here, autonomy off: `Sim.LotChanged` makes its `VisitSituation`), `npc_home_recloud recloud` (harness op `recloud:0x<home>` while the visitor is away; polled with `recloud-poll`), then `sim_visit_lot how=goto lot=far autonomous=false` so it walks off: `VisitSituation.OnSimLeavingLot -> Sim.MakeSimGoHome -> GoHomeHook` inside event 0x11 [inferred from the §2.1 chain, not seen live]. NPCs only; household Sims never named (the new ts3agent command `npc_home_recloud` refuses household, selectable and unreadable-scope Sims, and lot-less ones, with an error, never a force).
- New ts3agent command `npc_home_recloud {phase: choose|recloud, sim?}` (ReproHandlers.cs): test-only, calls `Ts3Fixes.Fixes.CloudedBornCheck("recloud:0x<home>")` by reflection. Agent package `ts3agent.package.native-defer-repro-1210` (1208v agent tree + this handler, registered in builds.json, sha256 d70e4514...).
- Queue `tools/harness/queues/clouded-native-defer-1210.json`, one job `sv-clouded-native-defer-1210`, `rewind: auto` (one job: fresh start), set 1208v (asi / ini / ts3fixes main `clouded-cost-1208v`, which includes `89efc5f0f`; version read-back `0.36.335-cc1208v`, switch read-back `kCloudedNativeEventDefer`), `scriptErrorsMax 0`. logRequire: `recloud out lot=` (early step check), `native-defer kind=pagein lot=0x.. depth=[1-9]` (early check 60 s after the walk-off), switch line. logForbid: the clouded crash / fault set of the 1208v sweeps plus `clouded-desim: household-touched` and `cloudedborn: household-born lot=` (household untouched). Harness arms `sVnTeleArm` / `sCaArm` stay off (they keep the in-place order).
- Hollow rule: if EA leaves the Sim by a script `MakeSimGoHome` (depth 0) the page-in runs in place, no native-defer line, and logRequire FAILs: read the job as HOLLOW (trigger missed), not as a defect of the defer. Then add a second trigger (autonomous leave at the end of a visit) before judging.
- Merger: the job carries `pinReason` (agent package); when the next agent build merges `test/native-defer-repro-1210`, repin it to that set and drop `pinReason`.

## 9. Built 2026-12-11: our own destroy loops raise the gate depth (branch `feature/clouded-reentry-cpark-1211`, build `ts3fixes.package.clouded-reentry-cpark-1211`, NOT RUN in game)

Switch `kCloudedDestroyGate` (Instantiator.cs, ON like every clouding switch since 12-10; needs `kCloudedNativeEventDefer`). Counter 6271 `kDgDeferred` (a page-in or flush deferred while `ourdestroy` was the innermost source; also counted in 6206 extended).

- Static result [verified, byte scan + capstone, Steam 1.67 TS3W.exe]: `ObjectEvents_Register 0x936BC0` has 113 rel32 call sites. Event 5 handlers: `0xC8A5B0` (push at `0xC8B329`, reaches `World_FireEvent 0x78F2B0` via `0xC8A5CE -> 0xC8A473`, event 0x13) and `0x944250` (reg `0x944B83`; component cleanup via `0x935770`, `0x862980`, `0x9441F0`, no call to `0x78F2B0` nor host slot `+0x134/+0x138` within 5 levels of direct calls). Event 6 handlers `0x942DD0`, `0x9495B0`, `0x94A500`, `0x94EA70`, `0x95B6A0`, `0x94F5A0`: none reaches managed dispatch (depth 4). So the native destroy's only managed entry is 0x13, gated by §7. [inferred] indirect (vtable) calls were not followed; managed `Dispose` runs at the next script tick (V-631-10), not nested.
- The remaining nesting is our own managed destroy loops: EA's `Sim.Destroy`, situation exits and map-tag removal run synchronously before `base.Destroy` [inferred from the decompile paths of §2.1, not seen live]. Each loop now raises `sCbNativeEv` with source `ourdestroy` (`CloudedReentryCore.DestroyEnter / DestroyLeave`): born sites `CbClearEnsure`, `CbDropArchTwins`, `CbWbdLateKill`, `CbWbdSweep` via `CbDestroyGated`; `RcSliceTick` around its drop loop (leave in the existing finally); `FpoKillAfterPageIn`. A `CbPageIn` / flush asked inside waits for the next `CbStep` (`NevDefers`, same path as §5 / §7).
- Household: unchanged decisions. The gate only moves a page-in one frame later; it skips nothing and decides nothing per Sim, so household, selected and unknown-scope Sims get the same page-in, one frame later (the §3 accepted rule). No `HhExempt` site: nothing realistic-only is lifted.
- Tests: `tools/selftest/cloudinggates` area VEN (CloudedReentryCore.cs added): off raises nothing (also inside world13: the event's depth untouched), on raises depth 1 with source `ourdestroy`, Leave restores, nested inside world13 restores world13; 7 core mutants killed; shape checks pin the four born sites through `CbDestroyGated` with its finally and the `RcSliceTick` leave in the finally. `tools/selftest/frozenpageout` pin moved to the gated kill line.
- Queue `tools/harness/queues/clouded-destroy-gate-1211.json` (NOT RUN, not armed): repro `clouded-destroy-gate-sv`, Sunset Valley, NPCs only: the §8 visitor walks to a far community lot, its home is clouded again there, then the community lot is re-clouded under it (new test-only phase `npc_home_recloud recloud-here`, refuses the household home / household-owned lots; agent `ts3agent.package.clouded-reentry-cpark-1211`). Pass: `native-defer kind=pagein ... src=ourdestroy` >= 1, switch read-backs, scriptErrorsMax 0, household-touched / household-born 0. Hollow rule: no `src=ourdestroy` line = EA de-simmed the visitor by its own fade outside our loop (trigger missed), not a defect.

### 9.1 Static review (diff vs this section)
- Every `Destroy()` in the four born loops goes through `CbDestroyGated` (shape check counts 4); the try/finally leaves on an exception.
- `RcSliceTick`: `dg` is taken before the drop loop's try and left in the existing finally after `sMgOwn--` and the ring record; `FpoKillAfterPageIn` gets its own try/finally.
- Off: `DestroyEnter` returns null and `DestroyLeave(null)` does nothing (selftest: also inside world13).
- `NevDeferPageIn` / `NevDeferFlush` count 6271 when the innermost source is ours; the `ExtendedSrc` pin line kept its neighbour.

### 9.2 Pre-mortem
- A page-in asked inside our loop now answers "not in yet" for one frame; a reader that needed the lot that frame takes the accepted §3 path.
- A destroy that throws leaves the gate in its finally; a throw between `DestroyEnter` and the try (none: one statement) would leak depth until the next world reset.
- The trigger may be rare in play (EA's fade de-sims visitors outside our loop): the queue can be HOLLOW; 6271 stays 0 then.

## 10. Built 2026-12-11: Central Park re-clouds after EA's venue placement (same branch and build, NOT RUN in game)

Switch `kCloudedEpVenueRecloud` (ON, clouding rule). Counters 6272 handed, 6273 out, 6274 refused / stays in.

- On a new game the B4 EP-venue targets are kept loaded at the mark (`CloudedCore.EpMarkKeep`: EA rebuilds them in `PlaceRequiredEPVenues`); in Sunset Valley that is Central Park `0x7D6F001A00D62480`. Before this they stayed paged in for the whole session.
- `CbMark` records the kept ids (`sEvrKept`, cleared at each mark; `sEvrPlacing` = this mark ran on a placing load). `CbEpVenueHook.RequiredHook` calls `EvrQueue()` after `RequiredOrig()` (EA's placement returned), once: the kept list moves to the queue and is cleared. `CbStep` calls `EvrStep()` before `ScStep` / `RcStep`: once the game is live, no save runs and `sRcJob` is free, it hands `recloud:0x<id>` to the re-cloud job. `RcOut` keeps every household / selected / unknown-scope refusal; nothing is forced.
- Shared re-cloud job: `sRcJob` is also taken by the save-complete feed (`ScStep`), the born second pass, lane B's auto trigger (`feature/clouded-recloud-trigger-1211`) and harness ops (`recloud-poll` refuses "busy"). `EvrStep` hands only when `sRcJob` is null (waits otherwise, never drops), remembers the op string it handed, and judges the end with `CloudedReentryCore.EpAfter`: our op still running = wait; the lot clouded (`CbIndex` / `RcIsOut`) = out; another op holding `sRcJob` = our answer was lost, hand again once, then "stays in"; else `SaveAllCore.After` on the answer (retry for "(retry)" answers within 60 s with the job's own gap). No change in CloudedRecloud.cs for this part (fold-friendly).
- No loop: the kept list is filled only by the mark and emptied by the one `EvrQueue`; a lot is handed again only on a "(retry)" answer (60 s cap) or one lost answer. A festival-due Central Park paging straight back in (`special due`) is accepted (EA needs it); nothing re-queues it. At most one re-cloud attempt per Play.
- Tests: cloudinggates VEN truth tables for `EpQueue` (16 rows + negative kept), `EpHand` (16 rows + due edge) and `EpAfter` (wait / lost once / lost twice / free answers); 14 core mutants killed; shape checks: `RequiredHook` calls `EvrQueue` right after `RequiredOrig`, `CbStep` calls `EvrStep` before `ScStep` and `RcStep`.
- Queue `tools/harness/queues/clouded-epvenue-recloud-1211.json` (NOT RUN, not armed): repro `clouded-epvenue-recloud-sv` (new game on Sunset Valley, Play, 90 s at normal speed). Pass: `ep-venue recloud queued=[1-9]`, `ep-venue recloud lot=0x7D6F001A00D62480 out`, at most one answer line for that lot (no loop), no `answer lost to`, switch read-backs, scriptErrorsMax 0, household untouched.

- Changed 2026-12-19 (clouding-recloud-slot-1219, not run in game): the lost-answer rule above is replaced. The answer is kept per op (`JobAnswers`, `RcAnswerOf`) and every queue (ep-venue, save-complete, second pass, houseboats, stone, trigger) reads its own. A due ep-venue lot goes before the next second-pass lot (`SecondYields`, 60 s maximum per second-pass lot); the second pass runs in the venue lot's retry gap. Time a due venue lot waits behind another job is given back to its 60 s retry limit, 60 s at most (`GiveBack`). Counter 9580: answers read after another job had taken the slot. "answer lost to" now means a job that ended with no answer (world quit).

- Changed 2026-12-20 (bugfix/savematrix-slot4-1220, build `ts3fixes.package.savematrix-slot4-1220-ea169`, not run in game): a save cancels a frozen re-cloud (`REFUSED frozen lot cancelled (save)`, design: restart after the save), but `SaveAllCore.After` counted it as final and `EvrStep` never handed the lot again (job sv-save-epvenue-pending-slot, venue lot stayed loaded, no data loss). `CloudedReentryCore.EpSaveCut` re-hands it after the save, at most 3 cuts per lot, wait clock restarted; counter 9586; `(household)`/`(off)` cancels stay final. cloudinggates 176/176, 25/25 mutants. Queue `save-matrix-recloud-slot-rerun5-1220`.

### 10.1 Static review (diff vs this section)
- `EvrQueue` runs inside the `RequiredHook` try after `RequiredOrig()`; its own try logs a throw and never skips EA's placement.
- `EvrStep` returns before any work while `sRcJob` holds our op; it never writes `sRcJob` while another op holds it (`EpHand` jobFree).
- `sEvrFirst` / `sEvrLost` reset only on a fresh lot (`sEvrDue == 0`), so the 60 s retry cap and the one lost-answer retry span the retries of that lot.
- World reset: the mark clears every field; a world change mid-op leaves `sEvrRunning` until the next mark clears it (the re-cloud job itself is cleared by the world reset in CloudedRecloud.cs).
- World quit reset (2026-12-20, `bugfix/lotlimit-takeout-1220`, NOT RUN): the `sEvr*` state was reset only in `CbMark` (a new game's first mark). After quit to menu and a save load, `EvrStep` still held the last world's lot and first-try time; the lost answer handed the lot again with the stale start, so the first answer read over the 60 s take-out limit (`lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=84234`, gapb2-generic-decay, EA 1.69) and an NPC route was cancelled for it. Fix 6ef3c2339: `EvrReset()` from `CbMark` and `CbWorldQuit`. Audit of the same class [verified, source read]: `Cb2Reset` (second-pass feed and due times; CloudedHouseboatsLive.cs read them unguarded), `sTsHeld` (twin-slot baselines), `sCbMsPar` (movie-set parents) now also reset in `CbWorldQuit`; `sRcHeldSince` (take-out hold start, gave time back to the next world's first job) reset in `RcWorldQuit`; `sFt4Due` / `sFt4DueCb` / `sFt4Wakes` (far-shadow due wakes holding the quit world's SimDescriptions) cleared in the far-shadow quit delegate. Kept by design: mark diag data, `sCbKeepLive`, `CiMarkClear`, `FpClear`, `CbSnapClear`, state reset at load before any step, harness probe fields. Selftest `tools/selftest/worldquitreset/run.ts` (7 source checks); the saveguard shape regex follows the new `CbWorldQuit` line. Queue `clouding-worldquit-reset-1220.json` (re-cloud, quit to menu, load a save: no session-2 hand, route cancel or queued take-out without a session-2 queue line).

### 10.2 Pre-mortem
- EA's placement may not return on loads where `ShouldPlaceRequiredEPVenues` is true but the hook is not bound (EA 1.69 binding): no queue line, the park stays in (today's behaviour).
- Central Park can be refused by `RcOut` (a household Sim near it on a new game): "stays in", counted 6274; correct, not a defect.
- A harness op that reuses the exact string `recloud:0x7D6F001A00D62480` while ours runs is read as ours (same op, same answer).
- The festival page-in right after the re-cloud costs one page-out + page-in on a new game.

### 10.3 Forced slot collision, test only (2026-12-20, branch `bugfix/epvenue-slot-force-1220`, NOT RUN in game)
- Design: agent step `slot_take` (`SlotTakeHandlers.cs`) begins the next listed lot through `RcHarness` each time a venue job has ended and the slot is free, so another job holds the slot when the owner reads its answer. Queue `recloud-slot-cand-1219-rerun2-1220`: control, fixed, pending-slot save, save matrix. A HOLLOW control stops its run, so the fixed arm is skipped.
- Static review (diff read 2026-12-20): start-up only registers the command; the watcher task starts only when a repro calls the step, and ends after its lots, after `seconds`, or when a new call replaces it. It uses the normal `recloud:0x` op, so all re-cloud refusals still apply. No shipped code changes.
- Pre-mortem: (1) the watcher polls once per `Sleep(1)`; if the owner reads its answer in the same step, no collision happens and the control is HOLLOW. (2) A refused lot is used up, so few usable lots also means HOLLOW. (3) The watcher may still be alive during the save of the pending-slot job and could be written into that harness save (not checked): on a save or load error there, suspect the watcher first. (4) It reads `sEvrJob` and `sRcJob` by reflection; a renamed field reads null and the step does nothing.

### 10.4 slot_take picks lots at run time (bugfix/epvenue-repro-collide-1220, test tooling only, NOT RUN in game)

Cause of the HOLLOW control slot-epvenue-control-rc1219d: the forced lots were household or pinned lots, so the taken job was refused or freed at once and the same venue lot never lost its answer twice (the line "stays in: answer lost to" needs two losses). `slot_take` now picks vacant lots outside the second-pass feed at run time, counts held takes per venue lot and answers a status read-back; the control repro checks `same >= 2` with a hollow reason. Queue recloud-slot-collide-1220 (control + fixed). Handoff docs/handoff/epvenue-repro-collide-1220.md.

Pre-mortem: the status read-back could still show the same count below 2 when every candidate lot is refused; the repro then ends HOLLOW with the status reason (never PASS). The pending-slot save job is not in this queue.
Static review: SlotTakeCore.cs/SlotTakeHandlers.cs read against CloudedBorn.cs EvrStep (sEvrLost retry, EpAfter second loss); reflection only, no new hook, no shipped code; selftest tools/selftest/slottake 9/9.
## 11. Gap B rerun 1: gapb-sitkeep re-cloud step and gapb-liveness force ops (2026-12-19, `bugfix/gapb-sitkeep-liveness-1219` off 75a37317a, build `ts3fixes.package.gapb-rerun-1219-ea169`, NOT RUN)
Queue clouding-gap-b-1219 (EA) gave two hollow jobs; detail in docs/handoff/gapb-sitkeep-liveness-1219.md.
- gapb-sitkeep: the re-cloud step was a plain `recloud:` with a 60 s until; a HouseParty guest routing near the lot refuses it by design. The step is now `recloud_free` (maxS 180). No fix code changed.
- gapb-liveness: 40 sim hours at fast speed ended with `held=0`, no community lot with EA demand near the viewers, so `short` grew and no wake or draw happened [verified: the hour lines, the far census]. Test-only `LivenessOp("floor-force")` (one G1 wake now: first idle T4 record LgT4 would wake, venue from LgVenue else the nearest community lot that is not out) and `LivenessOp("visit-force")` (the day's G2 draw made now, planned due now). No switch added or changed; both refuse unless `LivenessCore.ForceMay` holds (held, no Sim, not household, not selected, known scope; no active household = unknown scope = refused).
- Repro far-gapb-liveness-sv now runs at normal speed: `FarSimT4Check demote-arm 8`, farcensus until `held=[1-9]` (60 s, HOLLOW), floor-force and visit-force each polled until the first `ok` (60 s, HOLLOW; the last reply names the refusal), LivenessStatus until `wakeT[34] [1-9]` and `vDraws [1-9]`, then 20 s at fast to cross one hour so the hour line carries the counters (they are cumulative). Queue clouding-gap-b-rerun1-1219: both jobs on the new package, other pins as clouding-gap-b-1219.

### 11.1 Static review
- `LgForcePick` takes only ids from `sFt4` that `LgT4` resolves, not pending (`sLg.IsPending`) and idle (`LgIdle`), so a forced wake never doubles an LgFloor wake of the same record.
- Scope: `ForceMay` gets `IsPlayerDesc(d) || d.Household == act` as household and `c == PlumbBob.SelectedActor` as selected; `d.Household == null` or no active household counts as unknown scope and refuses. Selftest cases + 3 mutants in LivenessCore.cs (liveness selftest PASS).
- floor-force goes through the same `LgWakeT4` as the hourly floor (go-live budget, errors counted); the venue fallback skips world lots, owned lots and lots that are out (`CbOut`).
- visit-force only counts a draw when `DrawDue` allows the day's draw and plans inside `WakeNow`'s window; the wake itself stays LgVisits' (EA visitor limits apply).
- The repro calls each force op only through its `until` poll, which stops at the first `ok`: one wake and one draw per run.

### 11.2 Pre-mortem
- No T4 record within 60 s of demote-arm (every far Sim seen or near the viewers): HOLLOW at the census step, not a FAIL.
- The only T4 record is the one floor-force woke: visit-force refuses (`no T4 record to arm`), HOLLOW; demote-arm 8 is there to leave more than one.
- 20 s at fast may not cross the hour on a slow load: the log_match step (60 s at normal) still waits for the 12:00 line.
- The hour line before the force ops (11:00) also matches the reach regex; the wake and draw counters are checked by the logRequire lines, which only a line after the ops can satisfy.

## 12. Gap B rerun 2: gapb-farwake home pick and gapb-occult park point (2026-12-19, `bugfix/gapb-farwake-occult-1219` off 75a37317a via the §11 branch, build `ts3fixes.package.gapb-rerun2-1219-ea169`, NOT RUN)
Queue clouding-gap-b-1219 (EA): gapb-farwake HOLLOW (re-cloud refused `a household lives here`), gapb-occult FAIL (`nothing parked`, every farsim hour line `goFar=0`); detail in docs/handoff/gapb-farwake-occult-1219.md.
- gapb-farwake (e84dc3449, test op only, no switch): `UhPlaceNpc` asks `UhHomeRefusal` first and takes only a home `UD.PlaceHomeOk` accepts (NPC home, not the player's, scope known, `RcPickOk` accepts); else `farnpc <lot> none accepted (<why>)`. farnpc-visit asks again after the visitor. Run 1 had taken the `any` fallback of `RcRankNpc`, a home the re-cloud refuses (kOccupied) [inferred: no `recloud refers` line is written for kOccupied].
- gapb-occult (e271d3961): the live `LoopIdleHook.IdleHook` calls `FpIdle(me)` again after `QwIdleAfter(me)`. Merge 401741db5 (clouding line into the v0.3.5 main sync, 12-16) put the far stack's `FpIdle` line into the frozen `IdleHook_v034` instead of the live body, so the park point never ran [verified: `git show` of e4e77ddca and HEAD].
- 0919b52f3: `IdleHook_v034` without `FpIdle` again, equal to v0.3.4's released `IdleHook` [verified: diff against the v0.3.4 tag]. `IdleHook_v035` equals release/v035-final-3's `IdleHook` [verified: diff]. v0.3.5 had no far park point at all: no `FarSimPark.cs` and no `FpIdle` in tag v0.3.5 or release/v035-final-3 [verified: git grep], so this is not a shipped regression.

### 12.1 Static review
- No game path or default changes in the farwake fix: test op only; household, selected and unknown-scope homes are refused by `PlaceHomeOk` before any change.
- `FpIdle` runs for every Sim after EA's idle, as in the far stack's own design (docs/355 §3.1). It returns at once unless the far model `sFs` exists and the Sim has a far record in `GoFarPending` (FarSimPark.cs 128-133) [verified]; household Sims never get such a record (far-set admission guard) [inferred, not re-read here].
- hookbodies PASS against release/v035-final-3 (IdleHook changed, released body kept as IdleHook_v035); unloaddesim selftest PASS with the live-FpIdle pin and its mutant.

### 12.2 Pre-mortem
- No accepted NPC home in the save: gapb-farwake HOLLOW with `none accepted (<why>)`, not FAIL; the reason names the next fix.
- The forced go-far Sims may still not reach a park point within 240 s (suspect (a) in the handoff: `set FarRadiusM 200` shrinks R_far, speed before step 12). Then `goFar` should now be >= 1 in the hour line while `parks` stays 0: the next triage reads speed and the GoFarPending lines.
- FpIdle back on the live path is new code in play for every far Sim: a throw there would show as a ScriptError (`scriptErrorsMax: 0` catches it).
- The kOccupied refusal still writes no `recloud refers` line (diag not added: it needs a new build); a farwake HOLLOW at the re-cloud step stays unnamed.

## 13. Gap B2 rerun 1: gapb2-homeskeep relationship compare and gapb2-generic-decay re-cloud retry (2026-12-19, `bugfix/gapb2-homeskeep-decay-1219` off e271d3961 plus the §12 merge, package `ts3fixes.package.gapb-rerun2-1219-ea169` sha 5e16d6cd, NOT RUN)
Queue clouding-gap-b2-1219 (EA): gapb2-homeskeep FAIL, gapb2-generic-decay hollow; detail in docs/handoff/gapb2-homeskeep-decay-1219.md. Harness and repro only, no mod code. Rerun queue clouding-gap-b2-rerun1-1219 (the two jobs, other pins as b2).
- gapb2-homeskeep: the held baby Sam lost two `Stranger 0` relationships after the load; the strict compare printed `-> none`. EA reads a missing relationship as Stranger 0, so nothing is lost; `check()` now treats a missing one that was exactly `Stranger 0` as equal, any other lost one still fails [verified: ledger line and handoff, self-check cases + mutant]. The proving condition (homes-kept=17, held 1) did happen.
- gapb2-generic-decay: the guard flushed the re-cloud (`guard act=flush ... E3`, then `frozen cancel why=guard-E3`), so the lot was paged back before the clock jumps [verified: ts3native.log lines in the handoff]. Repro now settles 5 s, requires the last `recloud: frozen` for the picked lot after its last `recloud out` to be `done`, and re-sends catchuprecloud on a `why=guard-*` cancel (retryOn, 100 s) [inferred that the TerrariumLizard slot-parenting is the E3 source].

### 13.1 Static review
- No game path, switch or default changes; household, selected and unknown-scope handling untouched (the mod guard stays the safety design, its flush is the expected answer).
- log_match cost on a 16 MB log: one lookahead scan per `recloud out` line of the pick. A retry while the page-back is pending gets a refusal and the next poll retries again. repro-loop --self-check PASS, npc-ledger self-check PASS (both mutants killed by hand).
- repro.ts and npc-ledger.ts change: merge between game runs.

### 13.2 Pre-mortem
- A non-guard cancel ends hollow at maxS 150, not at once; the hollow text carries the last answer.
- The retry may never find the lot clouded (guard fires every time): hollow with the guard name, next fix is the E3 source object.
- Soft step 19 (`chocolatespoil` has no catalog candidate on this install) stays soft; not a cause.
- A lost non-zero relationship is still a FAIL; a real loss of Stranger 0 is invisible by design (no gameplay effect).

## 14. Gap B2 rerun 2: gapb2-homesatload household-rule fix (2026-12-19, `bugfix/gapb2-recskip-homesat-1219`, package `ts3fixes.package.gapb2-rerun2-1219-ea169`, NOT RUN)
gapb2-homesatload FAIL: Shang Simla Base Camp (0xADE5002963814510), where the travelling active household lands, was marked born at China visit 1 (`marked-venue ... sub=kEP1_BaseCamp`, household unknown at the mark) and at visit 2 its page-in was refused (`before-objects before=4 kept=0: -7`, sticky foreign), `left` stayed 1 for 669 s [verified: job ts3native.log]. **Household-rule bug**: a travel home is a household (or unknown-scope) lot and must never be born. Only with `kCloudedHomesAtLoad=1` (default OFF; on in no release or RC set, only in the §216 test jobs `ea-homes-at-load-1211` and `clouding-gap-b2*`): the OFF path (`CloudedCore.MarkHomeGate`) already kept every travel home loaded.
- Fix: `CloudedHomesCore.MarkGate` on-path returns `kHomeUnknownHh` for every travel home (`CbTravelHome`: base camp, kEP1_PlayerOwnable vacation home, dorm, apartment, residential on a travel world), as the OFF path does. §216 keeps only empty homes on base worlds (Lot.MoveIn pre-hook).
- No bounded skip for a refused `left` lot: a household-scope lot that stays born is the bug itself, not a case to skip; the gate removes the cause. The 4 before-objects stay unnamed (open, [inferred] arrival objects).

### 14.1 Static review
- Only the switch-ON gate changes and only toward "stays loaded"; switch OFF untouched. householdexempt selftest PASS, new mutant `homes: travel home (base camp) born` killed (135/135); 11 pre-existing scope-site FAILs in CloudedGapsA2.cs / Liveness.cs (files not touched here, sites.json unchanged).
- Job gapb2-homesatload-r2 proof changed: arrival `candidates=0 born=0 left=0`, forbid `marked-venue ... sub=kEP1_BaseCamp`, need `homesBornAtArrival` dropped; regexCases updated.

### 14.1b Unknown-household deed lots (follow-up, same branch)
- [verified, code] With the active household unknown the mark gate kept travel homes and (switch OFF) homes loaded, but a lot any household holds a deed on (venue, rabbit-hole share, owned empty home) was still born: `hhLot` was only computed with the household known. Now `AnyHhDeedHolds` answers while unknown and both gates return kHomeUnknownHh for it (unknown scope = household). Mutants killed; householdexempt inventory now also lists 6 base sites (CloudedGapsA2, CloudedCatchUpCoop) and 5 Liveness force-op sites.

### 14.2 Pre-mortem
- A born list written by an older build (before this gate) still bears the base camp; the job clears `lw/clouded/skip` only, so stale `lw/clouded` China lists could replay it: then `unfinished scope=household` fails the job (forbid), not silent.
- The arrival line may not print at visit 2 if HlArrivalWorldStart skips on an empty born list: then logRequire misses = FAIL with no household harm; fix the require, not the gate.


## 11. Gap2 rerun set: tied-Sim re-cloud, save-matrix --recloud-first, save-guard plant fruit (2026-12-19, `test/clouding-gap2-rerun-1219`, built, NOT RUN)

Scope: harness `recloud_free` cancels the queue of a tied NPC (`clouddesimtied`: pregnant, or tied to the household) that refuses a re-cloud, then asks again; `save-matrix.ts --recloud-first` takes one lot out through it before the first case (the slot matrix saved with no lot out, carried=0 everywhere); `queue-rewind.ts` stepKey ignores an until's read-only `progress` key; repro.ts runs `value_mark` / `value_check` locally (as profile-world.ts); far-away-sv homes use `recloud_free` (farawayhomes selftest reads `args.op` / `args.accept`); save-guard (b1071e9ce) leaves the born census's random objects (`CbRandomObj`: plant fruit, auto shrooms, pedestal stock, transients, late pieces) out of the doubled check. No switch default changed; the save-guard check is log-only (no save refused by it). Set `clouding-gap2-rerun-1219-ea169`, queues `clouding-gap2-rerun-1219.json`, `save-matrix-recloud-slot-rerun1-1219.json`, both hollow/recloud rerun1 queues, dry runs exit 0.

Household: `recloud_free` cancels only a name absent from `household_where`; an empty or failed member list (unknown scope) is hollow, nothing cancelled [verified, recloud-free.ts and its self-check, save-matrix self-check asserts `cancel_interactions` is never sent for household or unknown]. The selected Sim is a household member, so it is covered by the same list. The re-cloud op itself keeps its household / selected / unknown-scope refusals (CloudedRecloud.cs, unchanged). Save safety: no save data written by any of these; the save-guard change only narrows a log line.

Pre-mortem (how this fails in game):
- A tied Sim's queue is cancelled every ask and the Sim re-queues the same route (pregnancy keeps the tie): the step stays blocked to `maxS` (60 s, matrix 120 s) and reads hollow with the ask count, never PASS.
- `cancel_interactions` resolves the name with `Util.FindSim` (first match): a second, non-household Sim with the tied Sim's name gets its queue cancelled instead. A household Sim of that name is refused before the call. Test-only, no save.
- `--recloud-first` leaves the game at normal speed and the lot out for the cases; a case that assumed a paused start reads differently. The cases set their own speed (save-matrix.ts case code).
- `keptAt` reads the last 16 MB of ts3native.log (save-matrix) instead of the run's own part: an older `desimrefs: kept` line for the same Sim name could name a stale lot; `situation_clear` then finds nothing and the step reads hollow, not PASS.
- Save-guard: a real doubled pedestal stock item or transient is now not logged as doubled (it is in `CbRandomObj`, not only plant fruit). Log-only check; the born census and its mark already skip the same set, so the three agree.
- A queue keyed on `progress` differences now shares one rewind snapshot; `progress` only reads the stall watch, so the game state at the cut is the same.

Static review (2026-12-19, diff `test/clouding-combined-1219...HEAD`): read recloud-free.ts, save-matrix.ts, repro.ts, queue-rewind.ts, CloudedSaveGuard.cs, CloudedRecloud.cs, the agent's `CancelInteractions` (ControlHandlers.cs) and both selftests. Finding fixed (dd971dd80): a hollow `--recloud-first` called `process.exit(1)` before the restore block, so `--script-on` switches, autopilot and speed stayed as set and no results file was written; it now records a FAIL row `recloud-first`, runs no case and leaves through restore + writeMd (exit 1). Listed, not fixed: the FindSim name collision and the 16 MB log window above (test-only, both fail hollow, not PASS).

## 15. Gap2 rerun 2: destroy-gate busy slot, festival late kick, claims-tied rebuild (2026-12-19, `bugfix/gap2-rerun2-fixes-1219`, package `ts3fixes.package.gap2-rerun2-1219-ea169` sha fab719f8, NOT RUN)
- gap2-destroy-gate (hollow repro): the release ep-venue re-cloud holds the single slot between retries; `recloud_free` now waits 1 s and asks again on `recloud: REFUSED busy with X` until maxS (180 s), then `hollow: slot held by X` [verified: recloud-free.ts self-check with the real line; mutant killed by hand].
- gap2-festival (hollow repro): EA's kick ran late (hour 1.49), FestivalTNS re-armed, refusal `festival notice pending`; repro jumps to 0:00 again and waits (120 s, bounded) for `kick=0 ... window=0` before the first re-cloud; regexCases from the real line.
- gap2-claims-tied (our bug): the run's build lacked e271d3961 (FpIdle); this package is built from a head that has it. No mod code changed on this branch.
- Queue `clouding-gap2-rerun2-1219.json` (3 jobs), dry run exit 0. gap2-far-away also FAILed (hollow: `situation_clear refused: lot: unknown scope (no household)`): not in this queue, needs its own triage.

### 15.1 Static review
- Harness-only diff; no switch default, no Sim-affecting code. The busy wait sends only the same re-cloud ask; household/unknown handling of `recloud_free` unchanged (existing self-check cases still pass).
- 12 of 13 log texts without a source literal are built by format/concat (handoff list); the dead forbid `far gate closed \(first missing stood down\)` on gap2-claims-tied never matches: harmless, left.

### 15.2 Pre-mortem
- The ep-venue job retries for longer than 180 s (route cancel keeps coming back): destroy-gate reads `hollow: slot held by recloud:0x7D6F...`, never PASS.
- The second 0:00 jump makes a new day where the kick again runs late: the until times out and reads hollow with the notice text.
- claims-tied still WRONG on the new build: then FpIdle is not the whole cause; check `farsim: hour ... goFar=0` lines first.

## 16. Gap2 far-away: recloud_free skips a home whose blocker may not be ended (2026-12-19, `bugfix/gap2-faraway-1219`, harness only, package unchanged `ts3fixes.package.gap2-rerun2-1219-ea169`, NOT RUN)
- Cause (clouding-gap2-rerun-1219 gap2-far-away, HOLLOW): step 2 asked NPC home 0x6C11001AE960E9F0; refused "a Sim a running situation names routes to the lot: sim=Miraj Alvi"; his kept situation was `desimrefs: kept sim=Miraj Alvi situation=GoHereWithSituation lot=0x6C11001C113080A0 home=0` (Varg's Tavern, a community lot). situation_clear refused "lot: unknown scope (no household)". That refusal is correct (unknown scope = household; and it ends VisitSituation only). The repro's lot list is fine: the scope lookup ran on the blocker's lot, not on the home.
- Fix: tools/harness/recloud-free.ts: on a refused clear with a `recloud:a,b,..` list, the refused home goes last and the next home is asked; each home once, then hollow "every home blocked: <lot> <refusal>; ..."; a single lot stays hollow at once. Self-check with the real lines; mutant on the bound. No mod code, no clear weakened.
- FpIdle (e271d3961): not needed by this job: the away brings take unload takes and stub claims (`src=(take|claim)`), not parked far Sims [inferred from Liveness.cs]; the pinned package has it anyway.
- Pre-mortem: (1) all six homes blocked by unendable blockers: hollow naming each, not a pass; (2) skipping leaves fewer than 3 homes out: the away-arm gate is HOLLOW, as before; (3) a household Sim's blocker: still never ended, the home is skipped; (4) maxS still bounds the step (120 s); timeoutMin raised 35 to 45.
- Static review: rotation only when the refused lot is in the op list (no growth), bound `skipped + 1 >= ids.length`, no change to the tied/busy/party paths.

## 17. Save matrix re-cloud slot rerun 2: travel label, ep-venue mark, busy slot (2026-12-19, `bugfix/savematrix-slot-1219`, harness and repro only, package unchanged `ts3fixes.package.gap2-rerun2-1219-ea169`, NOT RUN)
- Source run: save-matrix-recloud-slot-rerun1-1219 (build 89e78070b, ts3native 0.36.370-rc1219n), 3 HOLLOW jobs; handoff docs/handoff/savematrix-slot-1219.md.
- Save damage: none. sv-travel-in-recloud-slot `save_lot same=yes objects=82 of 82 more=0` (ref 82). The 8 `recloud save page-in lot=0x6C11001CBF267060 objects=0 ms=.. rc-fail` lines are a deferred page-in, not a lost lot [verified in source and log]: CloudedRecloud.cs RcSaveFinish (line 2653) prints `rc-fail` when no born check exists (`k == null`), because CbPageIn (CloudedBorn.cs 1687) deferred the page-in (`cloudedborn: pagein-after-flush ... deferred cause=both handles=40`: the drop had just been flushed); `objects=` is the native count beside the page, 0 while out. Each pass first logs `recloud save paged lot=.. page=82 beside=0 saved=82`: the lot stays out and is saved as its page (§86, RecloudCore.PagedSaveCensus). The settle loop then pages it in for real before the barrier ends: `clouded: in lot=.. objects 82 (vanilla 82) from its page`, `recloud in ... census=equal objects=82/82`, `recloud save page-in ... objects=82` (no rc-fail), then `save-barrier: passes=2 ... kind=travel hold`; EA's travel write (`kind=travel save`) comes after. All 8 are in the travel-hold barrier, none in the travel save. Lot: residential NPC lot, `spawngate ... hh=0` (not household) [inferred from the log, the re-cloud refuses household lots]. Optional later (needs a build): a deferred page-in logs `deferred` instead of `rc-fail`.
- sv-travel-in-recloud-slot: harness regex. The repro's drop was held (`quitstate ... at=40 hold=1`) and flushed by the travel-hold barrier, which runs SbRunOnce with travel=false (CloudedSaveBarrier.cs SbPass `RcSliceFlushAny(travel ? "travel" : "save")`): `recloud: sliced lot=0x6C11001CBF267060 ticks=3 total-ms=5363.6 ... flushed-by=save` before EA's travel write. Earlier agent read the born-second-pass drop (`total-ms=132.6`, no flushed-by). Fix: logRequire `flushed-by=(travel|save)\b` plus `desimsave: held [1-9]\d* .* kind=travel hold ` (the flush happened inside a travel); regexCases with both real lines.
- sv-save-epvenue-pending-slot: repro bug. `page_files mark` named the venue lot 0x7D6F001A00D62480, whose re-cloud has by construction not written a page at the save (`recloud refused ... route cancel in flight 1 (retry)`). Fix: page-files.ts `mark` without `lot` takes the single game folder of the world with any page newer than the run start; the repro drops `lot`. Self-test: named lot without a page fails, no lot passes, no new page anywhere fails (hollow).
- bp-savematrix-recloud-slot: `recloud: REFUSED busy with recloud:0xF5900033BA9E8C60` (the game's own re-cloud of Marina Field retrying after `recloud frozen user-cancel ... scope=npc`). recloud-free.ts waits out a busy slot since cd370dddf (in this base, not in 89e78070b); save-matrix.ts --recloud-first maxS 120 -> 180 like destroy-gate.
- Pre-mortem: (1) the travel hold barrier no longer runs (hold refused): `kind=travel hold` missing, job FAILs, not a silent pass; (2) a later drop flushed by a plain save would match `flushed-by=save`: the repro holds only one drop and the hold require ties it to the travel; (3) lotless mark picks a folder of an older run: only pages newer than the run start count, and 2+ folders fail; (4) the Marina Field re-cloud retries past 180 s: hollow naming the holder, not a pass; (5) mod code unchanged, so household, selected-Sim and unknown-scope handling is as in fab719f8.
- Static review: page-files.ts keeps WORLD/GUID validation for a given lot, `pre` is `page.` only when lot is absent; no mod or agent change; queue pins unchanged except fixesPackage and gateBranch; dry run exit 0.

## 18. Gap A2 time statue: portal intro through EA's own task (2026-12-20, `bugfix/gapa2-timeportal-1219`, package `ts3fixes.package.gapa2-timeportal-1219-ea169` sha c889c9b9, NOT RUN)
- Source run: clouding-gap-a2-rerun1-1219 gapa2-timestatue HOLLOW `no time portal exists (gapa2-portal: before=0 spawned=0)`; EP11 installed (registry pack list). Our bug in a test-only op, not EP11 or the world.
- Cause [verified, IL of EA 1.69 Sims3GameplayObjects]: `TimePortal.TrySpawnTimePortal` (public static, no args) = ClearIntroAlarm; exists? return; !CanRunIntroSpawn? SetupIntroAlarm, return; CreateObjectOutOfWorld ... `Simulator.Sleep` ... AddToWorld. Op `gapa2-portal` called it inline from reflect_call (no sim task): once CanRunIntroSpawn held, Sleep threw TargetInvocationException after the alarm was cleared, so EA never spawned and one out-of-world portal leaked per poll.
- EA 1.69 members [verified, ildasm]: `.field private static int32 kPortalIntroStartTime` (tunable), `private static void SetupIntroAlarm()` (CanRunIntroSpawn true: `Simulator.AddObject(new OneShotFunction(TrySpawnTimePortal))`, else 10-min `RepeatSpawnPortalAlarm`), `private static void ClearIntroAlarm()` (removes `sRepeatUntilSpawnedAlarm`).
- Fix: repro game 1 (steps 5-7) sets kPortalIntroStartTime=0, ClearIntroAlarm, SetupIntroAlarm. Game 2 still polls the op, so `Ga2Portal` (CloudedGapsA2.cs) now does the same by reflection and never calls TrySpawnTimePortal itself; it queues again only after a sim hour or when the clock went back (new game), so a spawn still sleeping is not doubled. Reply format kept (`before=1 spawned=0` once EA made the portal), so mustMatch and hollow text are unchanged. Future-world refusal unchanged; the op touches no Sim.
- Queue clouding-gap-a2-rerun2-1219 repinned to the new package, dry run exit 0 (41 ok, 0 warn, 0 fail).

### 18.1 Static review
- One spawn task: ClearIntroAlarm runs first, SetupIntroAlarm with CanRunIntroSpawn true queues one OneShotFunction and leaves the alarm null; TrySpawnTimePortal rechecks TimePortalExists.
- Test tuning only: kPortalIntroStartTime is an in-memory static (reset at restart), set only by the test op or repro; no fix behaviour changes. The portal lands where EA puts it (active household lot, EA's own intro): household untouched beyond EA's own intro.
- refs-resolve-check ran against game-copy/assemblies (Steam); the three members were checked in the EA 1.69 IL by hand.

### 18.2 Pre-mortem
- CanRunIntroSpawn still false at the first poll (HoursUntil(day 1 00:00) < -2 needs 02:00 of day 1; new games start 08:00): SetupIntroAlarm then re-arms EA's 10-min alarm and the op queues again after a sim hour. HOLLOW, not FAIL, if no portal within 1500 s.
- Game 2 first poll inside [game-1 queue hour, +1 h): waits up to one sim hour; ultra speed covers it.
- reflect_set mustMatch `^0$` on game 1 fails loud if Describe output differs.

## 19. Gap A2 protest page-in compare and holiday lights re-cloud (2026-12-20, `bugfix/gapa2-protest-lights2-1219`, package `ts3fixes.package.gapa2-protest-lights3-1219-ea169` sha 16ea902a, NOT RUN)
- Source run: clouding-gap-a2-rerun1-1219. protestpage MISMATCH: EA ImprovedProtestSituation places Podium + ProtestBanner after our protest-start page-in; the born compare counted them as extras. holidaylights HOLLOW: a legit `frozen cancel why=household`, answer lost by the repro.
- Fix 1 (CloudedBorn.cs, CloudedCore.SitPropsOut): ids owned by the lot's protest situation (FindProtest: SetupJig + `mObjects`), absent at check start and not in the mark, leave the compare via CbSpawnOut; log ` situation-props=`. Rides `cloudedborn`, no new switch.
- Fix 2 (CloudedGapsA2.cs): lights-out = normal re-cloud job, poll op, next candidate on a household cancel (max 5, then HOLLOW). Repro steps 15-16 changed.
- Queue clouding-gap-a2-rerun3-1219 (gapa2-holidaylights + gapa2-protestpage), pins as rerun2 except this package; dry run exit 0. refs-resolve-check vs assemblies-ea169: 0/0/0/0. repro-loop and fix-repro-check self-checks pass.

### 19.1 Static review
- Household: SitPropsOut only removes objects the protest situation itself owns and that were created after check start; same-class objects not owned still differ. Lights retry never skips the household guard (FpoFCancel / FarLotExempt unchanged); candidates exclude TlHousehold, FarLotExempt and HhLinkedNpc lots, unknown scope counts as household.
- CbSitOwned throws are caught: null = origin unknown, nothing dropped (fails toward reporting a difference).

### 19.2 Pre-mortem
- FindProtest returns null at judge time (situation ended): props stay in the diff, FAIL as before; the queue shows it.
- Props were placed before the check start: in SitPre, kept (differs honestly, not hidden).
- All 5 candidate homes cancel for household: HOLLOW with the lot list, not FAIL.
- Re-cloud job answer text differs from the regex: mustMatch fails loud; regexCases built from real lines.

## 20. Gap2 rerun 3: destroy-gate, festival, claims-tied repros (2026-12-20, `bugfix/gap2-rerun3-1219`, harness, repro and agent only, ts3fixes unchanged `ts3fixes.package.gapa2-protest-lights3-1219-ea169`, NOT RUN)
- gap2-destroy-gate (HOLLOW, not a gate fault): `npc_home_recloud` picked a pregnant visitor; farrebuild kept her tied (`why=pregnant`) and the home re-cloud was refused (`a household lives here (desim kept: ...)`), so no destroy ran under the visitor. The gate itself fired (`native-defer kind=flush ... src=sacs`). Agent fix: the pick skips pregnant Sims (ReproHandlers.cs). Agent `ts3agent.package.gap2-rerun3-1219-ea169` sha 1d90c92d (EA 1.69 refs; refs-resolve-check 0/0/0/0 vs assemblies-ea169).
- gap2-festival (HOLLOW): `recloud: REFUSED lot ... is held by the preload ring (docs/384 sec. 4)`; the household was 302 m away (inside kCldFarM+120 m), so waiting never helps. The repro now calls the harness-only `CloudedPreloadCheck ["off"]` before its first re-cloud and `["on"]` at its end (as p2gc-recloud-sv-1207); one span, as an "on" between cycles would let the ring page the out lot back in. Ring code unchanged; the ring has its own repros. regexCases for both lines.
- gap2-claims-tied (HOLLOW control half): recloud_free `clearKept` ends the visit that keeps the tied host (household lots refused), see docs/handoff/gap2-rerun3-1219.md.
- Queue clouding-gap2-rerun3-1219 (3 jobs, independent), asi/ini rc1219d-fold-1219-ea169; dry run exit 0. Correctness only.

## 20. Gap B liveness + farwake rerun 3 (2026-12-20, `bugfix/gapb-liveness-farwake3-1219`, package `ts3fixes.package.gapb-liveness-farwake3-1219-ea169` sha f68aec24, NOT RUN)
- Source runs: clouding-gap-b-rerun1-1219 gapb-liveness, clouding-gap-b-rerun2-1219 gapb-farwake (EA 1.69). Both HOLLOW.
- gapb-liveness: `floor-force: REFUSED no T4 record to arm (t4 18, viewers 5)`, `farsim: hour far=0 held=18 goFar=0`. Its build (9cb96c492) lacks e271d3961 (live IdleHook FpIdle), so no far record reached FarHome/FarVenue and LgIdle refused every T4 record. No code change: rerun on a package with e271d3961.
- gapb-farwake: `clouded-desim: farnpc lot=0xF5900033F11ED680 none accepted after visitor=Lenny Shutter (a household lives here)`. The household reference walk (complete=True) reaches the moved visitor, so DesimClear is no and Occupied (14) refuses. Fix (FarTake.cs UhPlaceNpcVisit, test-only op, no switch): put the refused visitor back at its old position, try the next unseen eligible NPC, max 8; all refused answers `none accepted after N visitors, last visitor=...` (HOLLOW, not FAIL).
- Queue clouding-gap-b-rerun3-1219 (gapb-liveness + gapb-farwake), other pins as rerun1/rerun2; dry run exit 0. refs-resolve-check vs assemblies-ea169: 0/0/0/0.

### 20.1 Static review
- Household: visitor candidates still pass UhEligible + TownieUnseen (never household, selected or unknown scope); the re-cloud facts and ClearArea are unchanged, so a household-reached visitor still refuses the lot in play.
- Moving a refused visitor back uses its own earlier position; it was unseen there and its queue was already cancelled.

### 20.2 Pre-mortem
- Every visitor within 8 is reached by the household walk (small town, related NPCs): HOLLOW with the last reason, not a fix result.
- Liveness still refuses with FpIdle in: goFar in the farsim hour line tells if parking ran; if goFar>0 and still REFUSED, LgForcePick (pending/idle) is next.

## 21. Gap B liveness + farwake rerun 4 (2026-12-20, `bugfix/gapb-liveness-farwake4-1220`, package `ts3fixes.package.gapb-liveness-farwake4-1220-ea169` sha 1c626224, NOT RUN)
- Source run: clouding-gap-b-rerun3-1219 (build 6a51a8553, noise high: other apps 55-77 % of game CPUs). Both HOLLOW; triage in docs/handoff/gapb-liveness-farwake4-1220.md.
- gapb-liveness: FpIdle works (`farsim: hour far=0 held=20 goFar=34`); the natural floor woke first (`wakeT4 2`, `vDraws 12`), then `floor-force: REFUSED no T4 record to arm (t4 22, viewers 5)`. Fix b4d388035 (Liveness.cs LgForcePick, test-only op): the refusal names per-filter counts (`lgT4 n pending n busy n forceMay n`) and `natural wakeT4 N` / `natural vDraws N`; repro far-gapb-liveness-sv steps 18/19 accept a refusal only when the natural counter is >= 1 (regexCases added). The second FAIL line (`lot-limit ... ms=15256 limit-ms=15000`) is the sliced page-in under machine noise [inferred]; the queue.ts rule stays.
- gapb-farwake: `farnpc ... none accepted after 9 visitors` (kScriptRefers, lot-level). Fix b4d388035 (FarTake.cs UhPlaceNpcVisit, test-only op): re-asks UhHomeRefusal after the resident placement and re-picks up to 3 homes; the placement reply is kept; tries count fixed. Household guards (UhHomeRefusal, UhEligible, TownieUnseen) unchanged.
- householdexempt: the two inherited CloudedGapsA2.cs sites (Ga2Pinned `!TlHousehold(l)`, Ga2LightsPick `FarLotExempt(l)`) are valid exemptions (TlHousehold: no active household = household; FarLotExempt: household / selected / unknown scope or an exception = exempt), only unlisted; sites.json lists them. Same FAIL on bugfix/gapa2-protest-lights4-1220 @ceb755bc1: its incremental selftest-all (base 75a37317a) selected householdexempt but deferred it with the timing class (40 deferred), so it never ran.
- Queue clouding-gap-b-rerun4-1220 (gapb-liveness + gapb-farwake), gateBranch the lane, other pins as rerun3; dry run exit 0 (4 WARN: interpolated liveness hour strings, as rerun3). refs-resolve-check vs assemblies-ea169: 0/0/0/0.

## 22. Gap2 far-away rerun 2 (2026-12-20, `bugfix/gap2-faraway2-1219`, harness and repro only, ts3fixes unchanged `ts3fixes.package.gapa2-protest-lights3-1219-ea169`, agent `ts3agent.package.gap2-rerun3-1219-ea169`, NOT RUN)
- gap2-far-away (HOLLOW, not a fault): every re-cloned home paged back in within seconds (`guard act=flush entry=E3`, preload ring, residents on or heading to the lot, `native begin -7` = a page-in in flight [inferred]). Protective design; household and unknown-scope rules unchanged. Repro: `recloud-free.ts` retries `native begin -7` / `desim kept: desim in flight` 3 times at 3 s, and with `settleS` rotates to the next home when `recloud in-why` follows an out; far-away-sv turns the preload ring off first (harness-only). Details: docs/handoff/gap2-faraway2-1219.md.
- Queue clouding-gap2-faraway-rerun2-1219 (1 job), asi/ini rc1219d-fold-1219-ea169; dry run exit 0. Correctness only.

## 27. Far claims-tied: cancel non-household situation routes before the re-cloud (2026-12-21, `bugfix/far-claims-tied-wake-1221`, ts3fixes `ts3fixes.package.claims-tied-cancel-1221-ea169`, queue `far-claims-tied-rerun9-1221`, NOT RUN)

Replaces the read-only `RcRouteHold` of 29e49047f (Rodney 2026-12-21: do not hold the lot, cancel the routes and cloud). `RcRouteCancelEarly` (CloudedRecloud.cs, before ClearArea, gate `unloaddesimfar` via UhOn, no new switch) calls EA's `InteractionQueue.CancelAllInteractions` (the RcRouteClear path) on every non-household router a running situation keeps (`DhKeeps`), counter 9590 (`fixes-9590`), debug line `recloud route-cancel-early` (DiagLine, off unless diagnostics). `RcRouteClear` no longer returns the "a Sim a running situation names routes" retry for a non-household Sim (`RecloudCore.RouteCancelsKeeper(household, on)`; household, selected and unknown scope = `RcRouter.Household`, via `UdPlayer`, keep refusal + retry). Tied Sims (`UdTied`) and the recloud-trigger rule (`RtOurs`) still hold: [inferred] cancelling a tied Sim drops the tie by design. Selftest `RecloudTest.cs` + 2 mutants (`RecloudCore.cs` markers: household cancelled; cancel off).
Static review: the only new write is the cancel on non-household Sims, same call as the existing NPC path. Pre-mortem: (1) the situation re-routes the Sim after the cancel: next pass cancels again (record kept per op), 2 s ceiling fade as before; (2) cancel fails (queue null): logged `cancel=none`, op retries; (3) DhKeeps memo stale: the Sim is cancelled anyway only when it still routes (RcRouters come from the live census).

## 31. Far claims-tied rerun 13 FAIL: a visitor take woke while its take lot's drop still ran; the control counts a home wake from the lot (2026-12-22, `bugfix/far-claims-tied-rerun13-1222-fix-1222`, queue `far-claims-tied-rerun14-1222`, ts3fixes `ts3fixes.package.far-claims-tied-rerun14-1222-ea169`, NOT RUN)

Rerun13 step 25 WRONG `Molly French body False, lot loaded False, taken False` [verified by log + source]: Molly (a visitor on the tied lot 0x6C11001CBF267060, VisitSituation; rerun7 and §29 name her own home elsewhere) was far-taken (native:5603), the re-cloud retried (`route cancel in flight`, frozen pre-write cancel 5659), then `far-wake-home` (5697) came 8 lines before that lot's `recloud out` (5705). The resident path cannot wake there (her take lot never went out and back in), so it was the §29 visitor path: `VisitorOut(CbIndex(from) >= 0)` reads the take lot out from OutWrite on (CloudedRecloud.cs `rc = CloudedIc.OutWrite(...)`, "the row is written and the lot is out for every reader from here on"), while the drop still runs in slices (`sRcSlice`) until RcSliceEnd logs `recloud out`. recloudrefusalrelease played no part (no release of this lot; take to out took seconds).
- Mod: `UnloadDesimCore.VisitorOut(visitor, fromOut, fromDropping)`, Ft4Frame passes `RcSlicing(from)`: out = row written and drop ended. Log `far-wake-home ... take-lot=0x.. out`.
- Check: with unloaddesimhomewake ON the visitor is woken at home within a second of the lot going out, before the control runs (recloud_free polls once a second), so `tied-control` read a woken take as not taken. `sUhWokeFrom` (FarTake.cs, written only by the home wake, cleared per world and by `tied-clear-arm` for the tied Sim) lets `FarReproCore.TiedControlOk(lotLoaded, taken, wokeFromLot, hhHeld)` count a home wake from the tied lot; the line adds `held X, woken home from the lot Y`.
- Household, selected and unknown scope: never held (MustWake), untouched; no new switch or counter.
- Selftests: unloaddesim 4 visitor cases + 2 mutants (135 killed), farrepro 2 new control cases (fail on the old rule), pins updated.
- Build (EA ea169 refs): sha256 864aa1c15affc7fcb27c4267c05fe88c3a83ea5fa5d7ce45a60b7685bfd049b9, 0 unresolved, no source change needed; queue dry run without a failure.
- Known red at the base 764de7436 as well [verified]: desimrefs shape "keep K2: the re-cloud route fade ...". RcRouteClear got `RecloudCore.RouteCancelsKeeper` before `DhKeeps` in this lane and the text pin still asks for the old line. desimrefs is a TIMING check, so the lane stamp defers it; the pin must be updated at the fold.

## 30. Far claims-tied rerun 13: a final re-cloud refusal gives the lot's far takes back (2026-12-22, `bugfix/far-claims-tied-rerun13-1222`, ts3fixes `ts3fixes.package.far-claims-tied-rerun13-1222-ea169`, NOT RUN)

Switch `recloudrefusalrelease` (kRecloudRefusalRelease), default ON. Code: `RefusalRelease` (UnloadDesimCore.cs), `UhRefused`/`UhStale` (FarTake.cs), hooks RcOutTry, RcStep, FpoFCancel and the trigger pre-refusal. Design, risk review and results: docs/handoff/far-claims-tied-rerun13b-1222.md.
- A final refusal (not `(retry)`, not ` in flight`; the ended 60 s wait is final) while the lot is loaded marks its takes once; Ft4Frame wakes them, one a real second, never while their home is out. Counters 9678 (releases) and 9679 (Sims woken); log `clouded-desim: refusal-release lot=0x.. sims=N why=..`.
- Loop guard: for 10 min after a release no re-cloud takes that lot's Sims; asking the lot again is refused ("asked again later"). It only keeps a lot loaded, it stops no wake.
- Stale rule: a lot still loaded 5 min after its first take gives its takes back (`why=still in after 300 s (stale)`).
- Selftests: unloaddesim 133 killed, recloud 203/203 + wiring 44, recloudtrigger 184 killed (NOT valid for the source-shape mutants: the unmutated tree already failed one shape pin, so each counted as killed; rerun at the fold), householdexempt 139/139. The merger run found 3 checks with outdated text pins (farsimt4, frozenpageout, recloudtrigger); the pins now follow UhStale, RcOutTry and RcBeforeTakes, mod code unchanged. Static review: no teleport or fake, no save change: no household exemption needed (the release only wakes Sims through the existing wake path, which keeps its own exemptions).
- UNPROVEN in game: the release was never seen; the refusal may never be final in rerun 13 (counters are reported, not required). Class of object FFD200F68991EE10: UNKNOWN (the refusal line names class and lot). Known limit: the 5 min rule runs in real time, so a long pause can release takes early and the lot stays loaded 10 min longer.
- Pre-mortem: (1) takes kept after a job that threw: stale rule; (2) wake loop: 10 min guard; (3) control re-ask refused in the queue if step 18 released takes of the tied lot (expected none).

## 29. Far claims-tied rerun 12: a visitor take wakes only once its take lot is out (2026-12-21, `bugfix/far-claims-tied-wake-1221`, switch `unloaddesimhomewake` (OFF), ts3fixes `ts3fixes.package.claims-tied-visitor-1221-ea169`, queue `far-claims-tied-rerun12-1221` (the repro patch turns unloaddesimhomewake ON), NOT RUN)

Rerun11 HOLLOW cause [verified, log far-claims-tied-rerun11 gap2-claims-tied-0603 ts3native + source]: Gus Hart was taken (`far-take reason=2`) as a visitor from lot 0x6C11001CBF267060 (vacant, census line `vacant=True`; Gus there on a VisitSituation, romance tie). `sUhHomeOut` has two writers: FarSimT4.cs Ft4Frame (`CbIndex(home) >= 0`) and FarTake.cs (gap2-rerun7: `VisitorTake(home, from)` = from != home, set at the take). The second fired at the take, so the next Ft4Frame saw home in + wasOut and woke him (`far-wake-home ... held=0min`) while the take lot's re-cloud was still in flight (frozen, pre-write: CbIndex(lot) never >= 0). He went live, walked back, `clouded-arrive: far-declined refuse=2` and `frozen cancel why=first-arrive-deferred`. The brief's hypothesis (CbIndex(home) >= 0 during the frozen page-out) does not fit: the frozen cancel is pre-write and the lot is not his home [inferred for his home id; the take lot is vacant].
Fix: FarTake records the take lot (`sUhFrom`) instead of setting wasOut; Ft4Frame sets wasOut once `UnloadDesimCore.VisitorOut(true, CbIndex(from) >= 0)` (the take lot is out). Molly French (rerun7) still wakes: her take lot went out. A take lot whose re-cloud ends refused keeps the visitor held until the normal T4 wake (pre-rerun7 behaviour).
- Pre-mortem: (1) take lot out and back in between two frames: wake missed, T4 wake still applies; (2) sUhFrom leak: removed with sUhHomeOut on release, wake and Clear; (3) switch off: the block is not entered; (4) household: takes are NPC-only (IsPlayerDesc keeps), unchanged.
- Static review: no new write path; only the moment wasOut is set changes; household, selected and unknown-scope exemptions untouched.

## 28. Far claims-tied rerun 10: RtCrosses also covers the feed op (2026-12-21, `bugfix/far-claims-tied-wake-1221`, ts3fixes `ts3fixes.package.claims-tied-cross-1221-ea169`, queue `far-claims-tied-rerun10-1221`, NOT RUN)

Rerun9 FAIL cause: NPCs only passing the lot were cancelled on every retry of the §187 feed op (Cb2Feeding), because the route-cross pass-by check (`RtCrosses`, switch `cloudedrecloudroutecross`) covered `RtOurs` only; the feed op kept retrying and the lot-limit of 60 s refused. Fix ca914df93: `RcRouteClear` applies `RtCrosses` to the feed op too, and `RtFeedScan` gives it a fresh scan and the lot box. Household, selected and unknown-scope Sims unchanged. Selftest: recloudtrigger pin + 3 mutants; householdexempt lists the two RouteCancelsKeeper sites. Handoff: docs/handoff/far-claims-tied-rerun10-1221.md. Not covered: the t4 ep-venue re-cloud (EvrQueue) has the same pattern and needs the same `cross` term.
- Pre-mortem: (1) a Sim that crosses the lot box and stops inside: next scan sees it as ours, cancelled as before; (2) a stale scan box: RtFeedScan is taken fresh per attempt; (3) switch off: old behaviour (cancel all non-household routers); (4) the feed op never ends: the 60 s lot-limit still refuses, readable in the log.
- Static review: the only change is a wider condition on an existing non-household cancel (same CancelAllInteractions call); household, selected and unknown-scope Sims return before it (RouteCancelsKeeper); no new write, no new switch.

## 26. Gap2 rerun 7: the born-second-pass feed op slices its walk (claims-tied lot-limit 15135 ms) (2026-12-20, `bugfix/gap2-rerun7-1220`, ts3fixes `ts3fixes.package.gap2-rerun7-1220-ea169`, NOT RUN)
- Finding [verified by source + log count, docs/handoff/gap2-rerun7-1220.md]: claims-tied `lot-limit: load lot=0x6C11001BA7277F80 ms=15135` was our own starvation, not the repro. In the 69-tick page-in window 20 `clouded: cost rcwalk-house n=~41300` walks summed to 9990 ms: 10 refused re-cloud attempts of the §187 feed, each with two unsliced household walks (RcPreDecide, then RcFacts), each walk one 300-750 ms sim-thread call.
- Cause [verified by source]: RcOutIter took the sliced walk (RcSlicedWalk, shared by both checks through sRcOp, docs/416 §5) only for `stepped && RtOurs(id)`. The feed runs its op through RcHarness, and RcStep gives every frozen step a fresh RcWalk, so the pre-decide and the facts each walked again in one call.
- Fix: `CloudedCore.RecloudSlicedWalk(stepped, trigger, feed)` = `stepped && (trigger || feed)`; RcOutIter passes `Cb2Feeding(id)` (id == sCb2FeedLot). Cb2FeedStep now sets sCb2FeedLot before RcHarness (the first drive runs inside RcHarness and can reach the choice within its budget) and clears it when the op does not begin. No new switch: the feed is behind the §187 switch and RecloudOn; only the walk schedule changes.
- What stays RtOurs-only (unchanged): RtBudget (drive budget), RtNpcHold, the route-cross rule (docs/416 §1, §8). Refusal rules are the same; an incomplete sliced walk counts as unknown scope (refuse), and RcStale adds a "walk stale (retry)" refusal for feed ops too.
- Household: unaffected. The household, selected-Sim and unknown-scope refusals read the same walk data, now one shared read instead of two; household lots are refused before and after. Controlled Sims see no change.
- Pre-mortem: (1) the feed op refused as stale more often (the walk spans several steps): the candidate stays loaded, same as any refusal; the feed takes one answer per candidate, so a lot may stay live where it would have gone out [inferred, low: the gap window is a few steps]. (2) sCb2FeedLot set while RcHarness throws: the next Cb2FeedStep sees sRcJob != op, logs the answer and clears it (existing path). (3) Another op on the same lot while the feed holds sCb2FeedLot: the feed waits for any running op (SecondFeedDue jobBusy), so only the feed's own op runs. (4) Walk never ends: RcSlicedWalk returns 2 on a throw (refuse, unknown scope); phases are bounded by Sims and household counts.
- Static review: callers of RcOutIter = RcOutBody (stepped false, unchanged) and RcOut's frozen path (stepped true); RtOurs callers unchanged; sCb2FeedLot readers = Cb2FeedStep, the status line, Cb2Reset, Cb2Feeding. FrozenPageOutCore.Drive stops on `yield return false`, so each walk slice ends the sim step.
- Selftest: HhTest 4 cases (feed sliced, trigger sliced, one-call op not, harness op not); run.ts mutants "feed op walks unsliced (pre-rerun7 lot-limit)" (the old condition) and "one-call op sliced", both killed (139/139); wiring shapes for the RcOutIter call and the early sCb2FeedLot set. Pre-existing, not from this change: run.ts lists 3 unlisted scope sites in CloudedRecloud.cs (RcHomeRefusal / npcHome, from 3dd3dc9f9).
- Expect in the rerun: no `lot-limit: load` at world start on claims-tied, feed ops log `walk-sliced` / `walk-sliced-end` and no `stage=walk-house` pair.
- Rerun7 pre-mortem (rest of the lane; builds `ts3fixes.package.gap2-rerun7b-1220-ea169`, `ts3agent.package.gap2-rerun7b-1220-ea169`): (1) festival keep-season jumps: the 3:00 crossed in jump 2 may sit at DaysElapsed < 1 with no kick pending; if the log shows replay=kick missed=1, adjust the logRequire counts [inferred]. (2) tied-where: only the success text changed (`as expected: where ...`), repros.json mustMatch and regexCases moved with it; a stale pin elsewhere would show as a hollow step. (3) far-away: LaForce REFUSED text now counts skips per reason (diagnostic only, prefix unchanged) and two keep-season jumps precede the visit re-cloud; EA's gate untouched, may still stay hollow, then the counts name the reason. (4) dgprobetest: test-only probe, default off (no SwDefault entry, not in any shipped ini, set only by the destroy-gate repro `patches` step); ts3agent lists it in the patch names and the default-off list so the read-back does not report it on when unset. If the switch were left on, the probe still refuses (household, selected Sim, unknown scope).
- Rerun7 static review: DgProbe refuses switch off, bad or no lot, not clouded (CbIndex<0), no active household (unknown scope), a lot with no home or the active household's home, any IsPlayerSim on the lot; then CbDestroyEnter / CbPageIn / CbDestroyLeave in try-finally; no new counter (6271 kDgDeferred). Lot-limit shared walk: see above (RecloudSlicedWalk). Tied-where, festival, far-away changes are repro/diagnostic only; household results unchanged. householdexempt run.ts 0 FAIL, 139/139 mutations killed; sites.json lists the probe sites.

## 25. Gap2 rerun 6: destroy-gate teleport, festival 3:00 pass + neverLogAllow, claims-tied on-lot, far-away away-arm first (2026-12-20, `bugfix/gap2-rerun6-1220`, repro/harness + FarReproChecks only, NOT RUN)
- Source run: clouding-gap2-rerun5-1220 (EA 1.69). Handoff: docs/handoff/gap2-rerun6-1220.md (evidence lines and log paths there).
- destroy-gate (HOLLOW 5th): the visitor's walk made EA spawn a generated NPC car; with the home clouded, HpNpcCars dropped it and faded the visitor (designed GC-12 cleanup) [verified by log]. Fix: repro step `setup_sims near:"@far"` (Teleport Me Here) instead of `sim_visit_lot how=goto`. No mod change.
- festival (HOLLOW): the second 0:00 jump re-arms kick=1 and EA swaps the set only at its 3:00 alarm [verified by log, hour 0.60]. Fix: `test_env hour 3` after each second 0:00 jump. Forbidden `lot-limit: queued-take-out ... end=refused` = correct refusal: NPC Claire Ursine (not household/selected/unknown, CloudedRecloud.cs RcAddRouter) routed to the lot for 60 s, the ceiling ended the op [verified by log + source]. New queue.ts job key `neverLogAllow` (line + same-lot earlier cause + why; validation, regexCases via fixes-require.ts jobRegexKeys, self-check on the real rerun5 lines, 2 mutants).
- claims-tied (FAIL): FarReproChecks `tied-clear-arm` cancels interactions and sets the NPC on its lot entry point; new `tied-where` read-back step. far-away (HOLLOW): `away-arm` before the nine re-clouds, same venue kept while EA wants Sims there (`sFnrAwayLot`), re-clouds rotated.
- Build ts3fixes.package.gap2-rerun6-1220-ea169 (sha 58ed194f, refs-resolve-check 0/0/0/0 vs ea169); ts3agent stays gap2-rerun5-1220-ea169. Queue clouding-gap2-rerun6-1220 (4 jobs), dry run exit 0. Correctness only. No switch default changes; unloaddesimhomewake stays OFF.
- Pre-mortem: (1) Teleport Me Here onto the far lot centre may land the visitor off-lot near a building: step 18 sim_where shows it, step 20 refuses readably (hollow, not a false PASS). (2) The 3:00 kick may re-arm the FestivalTNS notice: recloud_free fails fast with "festival notice pending". (3) neverLogAllow could hide a real lot-limit overrun: it only drops the line when an earlier `recloud refused lot=<same lot>: a tied Sim routes ... (retry)` exists, only for the named NEVER_LOG key and only in the festival job; a take-out that ends `finished` or on another lot still FAILs (self-check cases). (4) away-arm venue reuse may hold a venue EA no longer staffs: the reuse ends when EA wants 0 Sims there. (5) Household scope: all changes are repro/harness or test-only FarReproChecks ops on NPCs picked outside the household; no live gameplay path, no cap/skip/teleport of household Sims (household gate PASS).
- Static review: diff 057729b37..HEAD read: FarReproChecks.cs changes are harness ops only (reached via the repro check dispatcher, no switch, no hook); queue.ts neverLogVerdict filter is per key and per job, unknown keys rejected by neverLogAllowBad; fixes-require.ts only adds `neverLogAllow` to jobRegexKeys. queue.ts --self-check ok, fix-repro-check ok, selftest-all incremental 98 PASS.

## 24. Gap2 rerun 5: homewake only after the home was out, destroy-gate by id, festival season 5, claims-tied control, far-away homes (2026-12-20, `bugfix/gap2-rerun5-1220`, ts3fixes + agent rebuilt, NOT RUN)
- Source run: clouding-gap2-rerun4-1220 (EA 1.69). Handoff: docs/handoff/gap2-rerun5-1220.md.
- Wainwright/Goth/Sekemoto lot-limit: the same homewake loop (home never out, take woken every frame). Fix: `HomeInWake(..., wasOut)`, FarTake `sUhHomeOut`, counter 9587 `kUhWakeHomeNoOut`; selftest + mutant.
- destroy-gate: npc_home_recloud keeps the chosen Sim by id (`picked:1`), hollow if that Sim left. festival: second festival-out had season=5 (ConstructionFestival): rule `season=[1-5]`.
- claims-tied control: refused `near a household Sim` (guard correct, docs/51 I-872-1): clock Saturday 06:00, household_where before the control, control maxS 180. far-away: 9 NPC homes rotated.
- Builds: ts3fixes.package.gap2-rerun5-1220-ea169, ts3agent.package.gap2-rerun5-1220-ea169 (EA 1.69 refs, refs-resolve-check 0/0/0/0). Queue clouding-gap2-rerun5-1220 (4 jobs): golive `kind=3 wakes>=6 held=0min` forbidden on all jobs (UdLog stops at 200 lines, so far-wake-home lines cannot bound the loop). Correctness only.

## 23. Gap2 rerun 4: destroy-gate would-check, festival waits, claims-tied home wake, far-away gate (2026-12-20, `bugfix/gap2-rerun4-1220`, ts3fixes + agent rebuilt, NOT RUN)
- Source runs: clouding-gap2-rerun3-1219 (build 834bfa153) and clouding-gap2-faraway-rerun2-1219 (build f0b8c6969), EA 1.69. Handoff: docs/handoff/gap2-rerun4-1220.md.
- gap2-destroy-gate (HOLLOW): the agent skipped pregnant Justine but took Marty Keaton of the same household; farrebuild kept Justine tied (`why=pregnant`) and the home re-cloud was refused (`a household lives here (desim kept: keep Justine Keaton)`). Guard correct [verified by log]. Fix: ts3fixes read-only harness op `recloud-would:0x<lot>` (CloudedRecloud.cs RcHarnessOp) answering `accept|refuse <why>` from the same predicate RcRankNpc uses (`RcHomeRefusal` = RcPickOk then UdOn+UdKeepers; pure core `UnloadDesimCore.HomeRefusal`, 7 selftest cases). Agent `npc_home_recloud` choose asks it per candidate and skips refusals (old mod without the op = old behaviour; none accepted = first refused candidate, reply key `would`). repro clouded-destroy-gate-run-sv step 11 pick_sims 16.
- gap2-festival (HOLLOW): case 2 met `festival notice pending (markers=1 sub=kEP8_Festival)` (CloudedFestivalCore.Hold, guard correct). Repro: a second 0:00 jump + bounded festival-state wait (copies of steps 13/14) before case 2 and before case 3.
- gap2-claims-tied (FAIL, our bug): `Gobias Koffi (held): record but no Sim, home 6C11001A7D98EA10`. A clouding take (no placeholder, sUhNoPh) woke only on approach (clouding radius) or an EA alarm, never when its home paged back in (home re-clouded, then `pagein must-load: a Sim refers to the lot`, `sliced-pagein: done`), so the record stayed without a Sim [verified by log, FarSimT4.cs Ft4Frame]. Fix: switch `unloaddesimhomewake` (Instantiator.kUnloadDesimHomeWake, default OFF): Ft4Frame wakes a held clouding take whose home is in (`CbIndex(home) < 0`) as a KNear wake (paced one a real second, unseen spot via FrbWaits); counter 9584, log `clouded-desim: far-wake-home sim=..`, status `wake-home=<on>/<n>` in the farstate line; pure core `UnloadDesimCore.HomeInWake` (5 selftest cases). Household / selected / unknown scope: MustWake wakes them at once (IsPlayerDesc), they are never held, so no new exemption is needed. Repro far-claims-tied-sv: step 3 patches `unloaddesimhomewake: true`, step 11 reads back `wake-home=True/`, step 31 waits (120 s, soft) for `wake-home=True/[1-9]` before the check. Inference I-871-1 (docs/51 §871).
- Switch timetable: OFF in code until this rerun's claims-tied PASSes (rerun ~11:00-12:00 PHT 2026-12-20); right after a PASS it goes ON in the v0.3.6 release ini (ship-on rule: our fix with counter + offline tests), no extra game test. A FAIL: fix and rerun before the switch moves.
- gap2-far-away (HOLLOW): the gate was read 20 s after the brings and the forced homes paged back in. Repro: step 22 waitS 20 -> 0; new step 25 (soft) re-asks the six homes (copy of step 15, maxS 120) right before the brings. Risk: a must-load page-in (a Sim refers to the lot) may still empty the set before the gate [inferred].
- Static review: the home-wake branch runs only when MustWake said no (`k < 0`), the Sim is a clouding take (sUhNoPh) and the switch is on; household Sims never reach it (MustWake wakes them first); the existing far-wake counter 6275 is not bumped for home wakes. recloud-would is read-only (no state written).
- Pre-mortem: home wake every frame for a Sim whose home flips in/out (paced by the KNear one-a-second rule and FrbWaits); a home id read throwing (caught, hid 0 = no wake); the agent's reflection on Ts3Fixes.Fixes.CloudedBornCheck missing on an old mod (old behaviour).
- Queue clouding-gap2-rerun4-1220 (4 jobs, independent), gateBranch the lane, asi/ini rc1219d-fold-1219-ea169. Correctness only.
- Gate fix (2026-12-20): selftest-all failed on `swap-stack-audit --self-check`: `CloudedCatchUpCoop.cs:190` (harness op `catchupplace:<item>`, from 36230b48d) bound the item's alarm callback with `Delegate.CreateDelegate(type, target, method)`. That binds the exact method with no virtual dispatch; on an abstract or interface method the game dies at 0x00E6463F (docs/51 §531, verified). Now `Fixes.Bind` like every other ts3fixes instance delegate. The method there comes from a DeclaredOnly walk up from the concrete object's class, so it is the most-derived declaration and was concrete already [inferred]; the change makes the gate pass, no behaviour change. Harness op only (no player path); not in the v0.3.6 rc4 kit (the file does not exist at f9dbb491f). ts3fixes rebuilt as gap2-rerun4b-1220-ea169 and pinned in clouding-gap2-rerun4-1220.

## 21. Gap B2 rerun 3: homeskeep T4 placeholder, generic-decay chocolatespoil (2026-12-20, `bugfix/gapb2-rerun3-1220`, harness, repro and agent only, ts3fixes unchanged `ts3fixes.package.gapb-rerun2-1219-ea169`, NOT RUN)
Queue clouding-gap-b2-rerun1-1219 (EA): both jobs FAIL; detail in docs/handoff/gapb2-rerun3-1220.md.
- gapb2-homeskeep: not an NPC loss. The three "record but no Sim" NPCs came back from desim, then the far-Sim T4 hold (Ft4Demote) replaced their Sims with an EA Sim.Placeholder [verified: ts3native log `farcareer: detach` per name]. Agent npc_records now sends `sim_placeholder`; npc-ledger accepts a missing body only with that flag (self-check + 2 mutants). Repro adds a paused save before the no-allowance check. Agent `ts3agent.package.gapb2-rerun3-1220-ea169` (sha ab652dbb). Whether the query sees T4 placeholders: docs/51 I-870-1.
- gapb2-generic-decay: the chocolatespoil step was already soft; `tried=0` = no catalog product named "chocolate" (ChocolateFountain is a Store object, docs/51 I-870-2). Left as is. The job FAILed on a never-allowed `lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=84234` (Central Park, not the picked lot; re-cloud refused while an EA route cancel stayed in flight). Not fixed on this lane: it may FAIL again.
- Rerun queue clouding-gap-b2-rerun3-1220 (the two jobs, ts3fixes/asi/ini pins as rerun1, agent = new build).

## 21. Save matrix re-cloud slot rerun 3: held drop begin, ep-venue paused hand (2026-12-20, `bugfix/savematrix-slot2-1219`, harness and repro only, ts3fixes unchanged `ts3fixes.package.gap2-rerun2-1219-ea169`, agent `ts3agent.package.gap2-rerun3-1219-ea169`, NOT RUN)
- Source run: save-matrix-recloud-slot-rerun2-1219 (ts3native 0.36.370-rc1219n), 2 HOLLOW jobs.
- sv-travel-in-recloud-slot: the drop of 0x6C11001CBF267060 never began (`recloud: quitstate lot=0x0000000000000000 at=0 hold=1` for 180 s). Every begin was refused pre-write by correct safety refusals [verified in its ts3native]: running-situation routes, a tied Sim (`(retry)`), `route cancel in flight N (retry)` and 8x `a household lives here (desim kept: keep Cora Francisco; )` from a farrebuild tie (`why=guest`, then `why=carried`), with no `desimrefs: kept` line. The plain resend cleared nothing. Fix: the step is `recloud_free {clearKept, held, maxS 240}` (recloud-free.ts, 6cad096b5: asks recloud-quitstate while the held job is "running", asks retry refusals again, sends a kept non-household guest home with sim_go_home; household_where members and unknown scope = hollow), then a `recloud-quitstate` mustMatch proof step.
- sv-save-epvenue-pending-slot: repro timing. CloudedBorn.cs CbStep runs EvrStep (hands while paused) then RcStep (waits while paused) in one step; unpaused, the hand and the whole job (~1.2 s) ended before `set_speed pause`, with the correct final `festival window` refusal. Fix: `set_speed pause` straight after Play, so the job is handed and held. Open [inferred]: if EA's Play unpauses, the race remains; the `done`/`refused` atMost 0 hollow checks catch it.
- Pre-mortem: (1) recloud_free sends home a Sim the player controls: household_where members and unknown scope are refused (hollow); (2) the held drop is read as an answer before it began: accept needs `at=[1-9]`; (3) a pause after Play blocks the hand: value_check handed atLeast 1 untilS 60 goes hollow, not a pass.
- Queue save-matrix-recloud-slot-rerun3-1219 (2 jobs), pins as rerun2 except agentPackage and gateBranch; dry run exit 0. Correctness only.

## 22. Save matrix re-cloud slot rerun 4: route blocker retried, page mark after the re-clouds (2026-12-20, `bugfix/savematrix-slot3-1220`, harness and repro only, packages as rerun3, NOT RUN)
- Source run: save-matrix-recloud-slot-rerun3-1219 (sec. 21), 2 HOLLOW jobs.
- sv-travel-in-recloud-slot: recloud_free ended after 9 s on `situation_clear refused: ["lot: unknown scope (no household)"]` for blocker Agnes Crumplebottom (`route=near (retry)`, GoHereWithSituation on no lot after the repro's vacate_home) [verified in the run log]. The guard is right. Fix: recloud-free.ts asks a refused route `(retry)` blocker on a single-lot op again each second until maxS 240 (nothing ended); other refusals stay hollow at once. Risk: a route that never ends goes hollow at 240 s; then run vacate_home after recloud_free.
- sv-save-epvenue-pending-slot: `page_files mark` ran paused right after Play, before any re-cloud wrote a page (0 folders). Fix: the mark step moves to just before `main_menu`. EvrReset (EP-venue state across a world quit) is not the cause here [inferred: fresh launch, no earlier quit]; it may matter at the job's quit + reload.
- Queue save-matrix-recloud-slot-rerun4-1220 (2 jobs), pins as rerun3 (builds.json "reused by" notes), gateBranch bugfix/savematrix-slot3-1220; dry run exit 0. Correctness only.
## 26. Gap2 rerun 7: the born-second-pass feed op slices its walk (claims-tied lot-limit 15135 ms) (2026-12-20, `bugfix/gap2-rerun7-1220`, ts3fixes `ts3fixes.package.gap2-rerun7-1220-ea169`, NOT RUN)
- Finding [verified by source + log count, docs/handoff/gap2-rerun7-1220.md]: claims-tied `lot-limit: load lot=0x6C11001BA7277F80 ms=15135` was our own starvation, not the repro. In the 69-tick page-in window 20 `clouded: cost rcwalk-house n=~41300` walks summed to 9990 ms: 10 refused re-cloud attempts of the §187 feed, each with two unsliced household walks (RcPreDecide, then RcFacts), each walk one 300-750 ms sim-thread call.
- Cause [verified by source]: RcOutIter took the sliced walk (RcSlicedWalk, shared by both checks through sRcOp, docs/416 §5) only for `stepped && RtOurs(id)`. The feed runs its op through RcHarness, and RcStep gives every frozen step a fresh RcWalk, so the pre-decide and the facts each walked again in one call.
- Fix: `CloudedCore.RecloudSlicedWalk(stepped, trigger, feed)` = `stepped && (trigger || feed)`; RcOutIter passes `Cb2Feeding(id)` (id == sCb2FeedLot). Cb2FeedStep now sets sCb2FeedLot before RcHarness (the first drive runs inside RcHarness and can reach the choice within its budget) and clears it when the op does not begin. No new switch: the feed is behind the §187 switch and RecloudOn; only the walk schedule changes.
- What stays RtOurs-only (unchanged): RtBudget (drive budget), RtNpcHold, the route-cross rule (docs/416 §1, §8). Refusal rules are the same; an incomplete sliced walk counts as unknown scope (refuse), and RcStale adds a "walk stale (retry)" refusal for feed ops too.
- Household: unaffected. The household, selected-Sim and unknown-scope refusals read the same walk data, now one shared read instead of two; household lots are refused before and after. Controlled Sims see no change.
- Pre-mortem: (1) the feed op refused as stale more often (the walk spans several steps): the candidate stays loaded, same as any refusal; the feed takes one answer per candidate, so a lot may stay live where it would have gone out [inferred, low: the gap window is a few steps]. (2) sCb2FeedLot set while RcHarness throws: the next Cb2FeedStep sees sRcJob != op, logs the answer and clears it (existing path). (3) Another op on the same lot while the feed holds sCb2FeedLot: the feed waits for any running op (SecondFeedDue jobBusy), so only the feed's own op runs. (4) Walk never ends: RcSlicedWalk returns 2 on a throw (refuse, unknown scope); phases are bounded by Sims and household counts.
- Static review: callers of RcOutIter = RcOutBody (stepped false, unchanged) and RcOut's frozen path (stepped true); RtOurs callers unchanged; sCb2FeedLot readers = Cb2FeedStep, the status line, Cb2Reset, Cb2Feeding. FrozenPageOutCore.Drive stops on `yield return false`, so each walk slice ends the sim step.
- Selftest: HhTest 4 cases (feed sliced, trigger sliced, one-call op not, harness op not); run.ts mutants "feed op walks unsliced (pre-rerun7 lot-limit)" (the old condition) and "one-call op sliced", both killed (139/139); wiring shapes for the RcOutIter call and the early sCb2FeedLot set. Pre-existing, not from this change: run.ts lists 3 unlisted scope sites in CloudedRecloud.cs (RcHomeRefusal / npcHome, from 3dd3dc9f9).
- Expect in the rerun: no `lot-limit: load` at world start on claims-tied, feed ops log `walk-sliced` / `walk-sliced-end` and no `stage=walk-house` pair.

## 23. Save matrix slot rerun 9: race hold before the owner read (2026-12-21, `bugfix/savematrix-slot4-1220`, build `ts3fixes.package.savematrix-slot4-1220-r9-ea169`, NOT RUN in game)
- Cause of the rerun8 HOLLOW [verified in log]: a must-load page-in flushed the owner's sliced drop at the tail of `CbStep`, after `Cb2FeedStep` had run, so the owner job ended before any competitor could begin; `EvrStep` then read its own answer.
- Change: `CloudedReentryCore.EpRaceHold` makes `EvrStep` hold the owner read up to 10 s until another job holds the slot, plus diag lines in `RcSliceFlush` and `Cb2FeedStep`. Test only: switch `Fixes.sEvrRaceTest` (public static bool, default false, set by the repro step `reflect_set`, same way as `sSwCacheOff`); off = identical code path. cloudinggates 176/176 core mutants killed.
- Pre-mortem: (1) competitor never begins in 10 s (feed blocked: recloudOn/hh/live/saving): the feed-wait line names why, the round ends as a real HOLLOW; (2) the competitor answered at once (begin failed): owner read sees its own answer, HOLLOW, read the feed line; (3) `reflect_set` on a static field fails: step error, FAIL early, not hollow.
- Static review: the hold is bounded by `CbNowUs` and the 10 s ceiling, runs only on the sim-thread step already used by `EvrStep`, touches no save data and no household path (no teleport, fake or save change); flag off returns before the new branch. Queue `save-matrix-recloud-slot-rerun9-1221`, correctness only.

## 35. Save matrix slot rerun 12: feed op slices its walk, race-test read line (2026-12-22, `bugfix/savematrix-slot4-r12-1222`, build `ts3fixes.package.savematrix-slot4-r12-1222-ea169`, NOT RUN in game)
- Cause of the rerun10/11 FAIL [verified in the rerun11 log]: no plant was lost. The lot file has the same script classes after the reload (`save_lot same=yes`, 726 of 726); only the live catalog names changed. The FAIL that is left is ours: `lot-limit` load of 15156 ms, limit 15000 ms, with 20 unsliced household walks (10.4 s) in the window.
- Change 1: the fix of section 26 (`CloudedCore.RecloudSlicedWalk`, feed op) is picked into this lane; it was missing in the rerun9 to rerun11 package.
- Change 2 (test only): `CloudedReentryCore.EpRaceRead` logs one line per owner read under `Fixes.sEvrRaceTest` with the slot holder and whether the owner's own answer was kept. In rerun11 the feed took the slot in the same step in which the owner job ended, so the hold of section 23 was never needed and its line cannot be required [verified in code and log]. The queue now requires the new line for both owner lots, with another lot in the slot and `own-answer=yes`.
- Open risk, not fixed here: about half of the walk time (roughly 5.5 s, by the preceding `stage=census` line) belongs to the ep-venue op on 0x7D6F001A00D62480, which still walks unsliced. That slice is its own lane. That this pick alone brings the load under 15000 ms is [inferred].
- Household: no change. Refusals read the same walk data; the new line writes the log only. No teleport, no fake result, no save data.
- Pre-mortem: (1) `lot-limit: load` again, a little over 15000 ms: the unsliced ep-venue walks, wait for that lane, do not raise the limit; (2) no job takes the slot in 10 s: the line says `slot=none` and the job fails, which is right; (3) `own-answer=no`: a real lost answer, our bug; (4) the feed op is refused as stale more often, so a lot stays loaded (section 26).
- Static review: `EpRaceRead` is pure and has one caller, `EvrStep`, after `RcAnswerOf`, behind `sEvrRaceTest && !ours` (default false, no ini key). The answer it prints is the one `EvrStep` goes on to use, and it is not changed. cloudinggates covers the text (2 cases) and the call site (1 shape mutant); the function has no core mutant of its own.
- Selftest reds of the first slot run (2026-12-22, tests only, no mod change): recloudtrigger pinned the old condition text `if (stepped && RtOurs(id))`; it now pins the `RecloudSlicedWalk` call of section 26, and two mutants (no slicing, our jobs left out) are killed. cloudedidentity compiled 71 mutants over one exe that had just run, with csc output thrown away. A held exe gives CS0016 there [verified by holding it open]; that this is what happened in the slot run is [inferred]. It now has a folder per process, a file per mutant, prints the csc error, and runs in 4 shards.
- Queue `save-matrix-recloud-slot-rerun12-1222`, correctness only, agent, asi and ini as rerun11.

## 32. Far claims-tied rerun 14 FAIL: farnpc picked a home under the refusal-release hold (2026-12-22, `bugfix/far-claims-tied-rerun15-1222`, queue `far-claims-tied-rerun15-1222`, NOT RUN)

Rerun14 stopped at step 21: farnpc picked a home whose far takes had just been given back (refusal-release, stale), so the tied re-cloud answered the release hold before ClearArea could keep the tied Sim. Fix (Redemptor, 0e6eddb9a): the NPC home pick (`UnloadDesimCore.HomeRefusal`, new `held` argument) and farnpc (`UhHomeRefusal`) refuse a home under the hold (`RcBeforeTakes`, read only; off with `recloudrefusalrelease`). No new switch, no counter, nothing saved; the active household and unknown scope are refused before the hold is asked, as before. Static review of the diff: only refusals are added.

Pre-mortem: (1) every NPC home held: farnpc answers none accepted with the hold text; (2) hold expires between the pick and the re-cloud: the re-cloud decides as usual.

Package `ts3fixes.package.far-claims-tied-rerun15-1222-ea169` (0 unresolved on assemblies-ea169). In-game behaviour unproven.

## 33. Far claims-tied rerun 15: the home wake waits for the page-in; load and placeholder holds wake too (2026-12-23, `bugfix/claims-tied-fix-1223`, `ts3fixes.package.claims-tied-fix-1223b-ea169`, queue `far-claims-tied-rerun17-1223`, NOT RUN)
Cause [verified: native log order + code]: the home read "in" while its sliced page-in still ran, the woken Sim was taken again on arrival and held for good.
Design (switches `unloaddesimhomewake`, `recloudrefusalrelease`; no new switch or counter): a home is not in while it is born or loading (`HomeNotIn`). Holds with no out-then-in page-in to wait for (load, direct-save load, orphan placeholder, placeholder take, take while the home was not in) start as "was out". No wake while a re-cloud job clears the home.

### 33.1 Static review
- `sUhHomeOut[id]` is read only after `HomeInWake` returned true, which needs the key.
- DirectSave.cs: one line on the load path (direct-save load hold), runtime maps only; nothing new is written to a save.
- Takes from the Sim's own loaded home are not marked, so the wake loop guard stays.
- Scope and age gates (`MustWake`) unchanged; `FarHoldState` is a test read-back.

### 33.2 Pre-mortem
- A queued but not started page-in is not "loading": the wake may run early; the born row still reads out, so it waits [verified: review in the handoff].
- Many load holds wake at once: the shared near gate starts at most 1 Sim per real second.
- A maker of held Sims missed by the audit stays held: the ledger diff line now names why, age and home-out.
- Load holds are not forced by the save matrix; in game unproven.
## 34. Far child/beeper census 1221 FAIL: census line cut at the log cap, second-pass wait too short (2026-12-22, `bugfix/far-child-beeper-census-rerun1-1222`, queue `far-child-beeper-census-rerun1-1222`, NOT RUN)

Both jobs failed. (a) bp: our mod, the one census line passed the 470 characters `DiagLine` keeps, so it was cut inside the alarm names. `FarCbCensusCore.LogLines` writes the names on separate `farcbcensus: top` lines; the step's answer is unchanged. (b) sv: the second-pass feed was still answering when the 600 s wait ran out; `maxS` 1800, `sameMaxS` 150 kept. Fix by Redemptor (5fa195a4f7). Read-only census, no new switch, nothing saved. Static review of the diff: log output only.

Not fixed: the two never-allowed `lot-limit` lines of the sv job; the lot-limit rule is unchanged.

Package `ts3fixes.package.far-child-beeper-census-rerun1-1222-ea169` (0 unresolved on assemblies-ea169). Not run in game.

## 35. Sliced take-out hits the 15 s cap: the pinned ini left the destroy ring off (2026-12-29, `bugfix/slice-absorb-1229`, queue `drafts/slice-absorb-1229-ea.json.draft`, NOT RUN)

[verified, logs of chain121-stereo, EA 1.69, lot 0x08F3005501B73BF0] The job ini (`ts3native.ini.v037rc3-1226-ea169`) has no
`[Clouded] DestroyRecord` row and the native default was 0. `RcSliceAbsorb` then asked the engine about every live outside object
(~11,140) once per slice: 10-25 ms against the 5 ms budget, so one owner note or destroy per tick, 441 ticks, 15.4 s.
Same lot with the ring (gap2 runs of 12-26): 15 and 27 ticks, 0.7 and 1.0 s, max absorb 0.8 and 0.3 ms. Not machine load.

Fix: the native default is 1 (0 switches it off), `cloudedini` fails if it goes back, the sliced line carries `item-ms`.
The objects dropped are unchanged [inferred: same ring as the 1226 runs]. Still walking every object per slice: retail 1.67
(address unresolved), a ring overrun, an ini with `DestroyRecord=0`.

Static review: one native default, one log field. Pre-mortem: the detour 0xD745A0 now installs for any ini without the row
(Born=1 only; shipped ini already set 1); the draft queue needs the stereo repro's package; 1.67 retail stays slow.

## 36. Stereo state port to the clouding release line (2026-12-29, `bugfix/stereo-keep-1229`, built, not run)

- Ported from `bugfix/gap2-festival-fix8-1227`: `8b5aeaf10`, `8fb56b44c`, `ff5cbd87c` (the section 33 fix). Not ported: the season lane's `CloudedStereo.cs` (`kCloudedStereoKeep`), and section 33's harness ops and repros.
- Switch `kCloudedStereoState` (tunable, default ON, needs `cloudedborn`). OFF: the replay switches every community stereo by time at each page-in, as before.
- Scope: `StereoCommunity` objects on the paged-in lot only. Home stereos and Sims are not touched. No household exemption: keeping or switching a stereo's state is no teleport, no faked result and no change to how save data is written.
- Game results of section 33, read from the chain logs: due case (`recloud-stereo-due-ip`) PASS in `clouding-gap2-rerun30-stereo-1226`; kept case (`recloud-stereo-kept-ip`) PASS in `chain-clouding-gap2-rerun28-festival-1226`, not in rerun27. In rerun27 both cases were hollow (no stereo playing before the page-out). In rerun28 the due case FAILed on a `lot-limit:` never-allowed line.
- Open: whether music is audible after the page-in with this build (game job not run).

### 36.1 Rerun 2 prepared (2026-12-29, built, not run)

`bugfix/slice-absorb-1229` (section 35) and `bugfix/takeout-endframe-1229` (section 37) are merged in. Builds:
`ts3native.asi.stereo-keep-1229c-ea169` (EA native self-test passed), `ts3fixes.package.stereo-keep-1229c-ea169`,
`ts3agent.package.stereo-keep-1229c-ea169`. Queue `stereo-keep-rerun2-1229-ea`: `stereo-due` first (destroy ring line, sliced
take-out of lot 0x08F3005501B73BF0 under 10 s), `stereo-kept-off` as the control, then `stereo-takeout-capped-ringoff`
(`Clouded.DestroyRecord=0`: cap reached, scan deferred, no `static=sync` end frame; only this job allows the lot-limit
line). No control arm with the defer off: the chain121 logs already show the 168-240 ms frames. The forbid on
`recloud tolerated ... ponds-liquid` is removed: that line is not written by this build.

Static review: the merges change no stereo code; the only hand-merged managed line keeps `sRcStereoOff.Clear()` beside
section 34's saved-record test; the section 37 switch needed its row in the package tuning XML (added). Pre-mortem: the
take-out can still be slow on a loaded machine (10 s bound, ring runs were 0.7-1.0 s); the ring-off job is hollow if the
machine finishes the take-out under the cap (its require then fails); hollow when no stereo is playing before the page-out.

## 37. End frame of a time-capped take-out: the static-holder scan ran at once (2026-12-29, `bugfix/takeout-endframe-1229`, draft queue `takeout-endframe-1229-ea`, NOT RUN)

[verified, chain121-stereo logs] lot 0x08F3005501B73BF0: `sliced-end ... static-ms=156.6 / 164.7 / 222.7 static=sync`,
total-ms 168.5 / 178.8 / 240.3, equal to max-tick-ms. All three drops ended `flushed-by=limit` or `frozen-timeout`.
Cause: `RcSliceFlush` called `RcSliceEnd(s)` (scan at once) for every reason. Not the commit step of the re-cloud commit lane
(that is before the drop: seed, native write, detach).
Fix: switch `cloudedtakeoutenddefer` (`kCloudedTakeoutEndDefer`, ON): for the two time-cap reasons the scan uses the existing
deferred path of a normal end (`CbStep`, 10 ms a step; `CiFlushScan` finishes it before any gate that reads its pins).
Reader flushes (page-in, run, queue, save, travel) are unchanged. Objects dropped, saves and household guards are unchanged.
Expected: end frame about 12-20 ms (end total minus static-ms) plus one 10 ms scan step [inferred from the three lines].
Static review: one argument at one call site. Pre-mortem: a page-in during the pending scan reads statics the same way as after
a normal end; a world quit drops the scan as before.
Draft queue needs a package from this branch merged with `bugfix/stereo-keep-1229` (the repro ops are there).

## 38. Save matrix asked for a line that cannot appear (2026-12-30, `bugfix/stereo-matrix-keepline-1230`, harness only, NOT RUN)

- Cause [verified]: `RecloudCore.Unchanged` returns false (docs/370 §75.10), so every re-clouded lot is a page row and `RcSaveLoad` pages it in before a save. `recloud save keep` is never written.
- Second fault [verified]: no job armed the Sims-gone-at-load census, so the reload case failed with "save_census gave no armed counter".
- Fix: queue `stereo-keep-savematrix-rerun3-1230-ea` requires `recloud save page-in`; `save-matrix.ts` arms `sim_gone_load` and re-clouds before the reload case's ON save, failing by name when no lot is out. No shipped code, switch or default changes.

### 38.1 Static review

- Diff: `tools/harness/save-matrix.ts`, the new queue, docs. Test-only; no game-side code. The re-cloud runs only with `recloud-first` set and reuses the put-out step the run already starts with.

### 38.2 Pre-mortem

- No lot can be put out again after the save (visitor, reservation): the job fails by name, not hollow.
- Only the reload case re-clouds; the other cases still save with the lot already paged in.
- The clouded lot's objects are not compared after reload (open).
- Also (triage of chain142): `recloudFirst` counted a re-cloud still running at 180 s as refused and asked another lot, so a late success was lost. Now waits 600 s, and a job still running then fails the case with no further lot asked (self-check added). Job timeout 40 min still covers it.

## 39. Save matrix did not compare the clouded lot (2026-12-30, `bugfix/matrix-lot-compare-1230`, harness only, NOT RUN)

- Gap [verified]: the reload case's "missing objects" reads the selected Sim's lot (`takeCensus` with lot `''`), never the clouded one. A save that dropped or doubled that lot's objects passed.
- Fix: with `--recloud-first` the reload case takes `list_objects` (id, class) of every lot before its put-out (which lot goes out is known only after the pick), and again of that lot right after loading the ON save. Check `clouded lot objects`: FAIL on a missing, extra or doubled id, lot id and at most 10 named.
- Tolerated: the lot census rule, `MOVING_OBJECT` classes (Sims, vehicles, food, dishes, carried and collectable items, pets) may go, come or double. Every other new id fails, also one EA spawned at load (not seen yet, no run holds both censuses).
- Not compared (FAIL): no objects before or after, or the lot still out at the second census. Without `--recloud-first` no lot goes out: status `skip`, "not compared".
- Not covered: inventories and objects not in world (`list_objects` gives neither); the OFF load.
- Queue `matrix-lot-compare-1230-ea` (one job, about 10 min). The first run also measures the all-lots census time.

### 39.1 Static review

- Diff: `tools/harness/save-matrix.ts`, the new queue, docs. Test-only, read-only agent commands already registered; no mods/ or native/ change, no switch or default changes.

### 39.2 Pre-mortem

- EA spawns an object of a class outside `MOVING_OBJECT` (puddle, ash) between censuses: a false FAIL, named with class and id; extend the rule from that evidence.
- The lot goes out again between the load and the census: fails as not compared.
- A lot census on a big world takes long: inside the 40 min job timeout [inferred].

## 40. Save matrix counted page-in lines (2026-12-30, `bugfix/matrix-pagein-count-1230`, harness only, NOT RUN)

- False FAIL [community-reported: chain162-lot-compare triage, log not re-read here]: the queue required `recloud save page-in` twice, but a Sim going home can bring the lot back before the second save.
- Fix: `lotsInCheck` in `tools/harness/save-matrix.ts`, one check per save (`lots in at save`). For each `save: start #` of that save, the last `recloud (out|in)` of every lot before it must be `in` with `census=equal` (other value or none: FAIL, naming lot and line). Events before the last `recloud: world quit with` line before that save are forgotten. A lot put out but no start line for the save: FAIL. The save's part of the log is `off` to `end` (new `SaveRec.end`), so a later save's start line cannot stand in.
- PASS names, per start line, the lots out since the start before and back in. A run with no lot out passes this check; the queue's `recloud in lot=... census=equal` count 2 still fails it as hollow. A save with no lot out since the save before (or none ever) is `skip`, never `pass`: it proves no page-in (clouding-final merge, 2026-12-30).
- Queue `matrix-pagein-count-1230-ea` (one job, about 10 min): count 2 of `recloud in ... census=equal`, forbids `save-barrier: .*not-settled`.
- Same count in other branches' queues, change the line the same way (matrix jobs require 2, trip jobs 1): `stereo-keep-savematrix-rerun3-1230-ea`, `recloud-commit-savematrix-rerun1-1230-ea`, `othersims-savematrix-rerun1-ea169-1230`, `matrix-household-pick-1230-savematrix-rerun1-1230`, `quit-reload-join-1229-savematrix-ea`, `release-1-matrix-ea`.

### 40.1 Static review

- Diff: `save-matrix.ts`, the new queue, docs. Test-only; no mods/ or native/ change, no switch or default changes. The log lines read are `CloudedRecloud.cs` `recloud out`/`recloud in` and `userdiag.cpp` `save: start`.

### 40.2 Pre-mortem

- `[UserDiag]` or `[SaveWrite]` off: no start line, so a run with a clouded lot fails as not provable.
- A lot left `out` in the log by a load of another save inside one game session: a false FAIL, named with lot and save number.
- A lot goes out again between the start line and the save writing it: not seen by this check [inferred]; the reload's object compare covers the content.

## 40. stereo-kept-off control FAIL on the field order (2026-12-30, `bugfix/stereo-order-1230`, test only, not run)
Rerun 3 job `stereo-kept-off-r3` FAILed on one forbidden line; the other three jobs PASSed. Test fault, not product.
The control (fix off) showed the fault [verified: job log]: stereo on=1 ref=1 playing=1 before the re-cloud, on=0 ref=0 playing=0 after,
`refs-lost ... lost=3` with mSoundHandle, mSoundBroadcaster, mPlayingStationsData. The allow pattern fixed one order
(Handle, StationsData, Broadcaster: rerun 1). `RcRefs` fills a dictionary in `Type.GetFields` order and `RcNulled` walks it;
`GetFields` order is not specified, and two real runs printed two orders [verified].
Fix: the pattern allows the three fields in any order, on one object, each once, nothing else; 13 forbidden and 6 allowed lines
in the queue `stereo-keep-rerun4-1230-ea` (only this job, same pins). Over the finished rerun 3 log: 0 forbidden hits, all required
lines present; evidence only, rerun 4 is the proof. The save matrix queue has no order-dependent pattern.
Static review: queue JSON only; no code, package or switch changed. Pre-mortem: (1) EA nulls a fourth field: the job FAILs, as wanted;
(2) the stereo keeps one of the three: lost=2 FAILs, as wanted; (3) a second stereo on the lot loses its refs: lost=6 FAILs.
- Also (triage of chain142): `recloudFirst` counted a re-cloud still running at 180 s as refused and asked another lot, so a late success was lost. Now waits 600 s, and a job still running then fails the case with no further lot asked (self-check added). Job timeout 40 min still covers it.

## 39. Save matrix did not compare the clouded lot (2026-12-30, `bugfix/matrix-lot-compare-1230`, harness only, NOT RUN)

- Gap [verified]: the reload case's "missing objects" reads the selected Sim's lot (`takeCensus` with lot `''`), never the clouded one. A save that dropped or doubled that lot's objects passed.
- Fix: with `--recloud-first` the reload case takes `list_objects` (id, class) of every lot before its put-out (which lot goes out is known only after the pick), and again of that lot right after loading the ON save. Check `clouded lot objects`: FAIL on a missing, extra or doubled id, lot id and at most 10 named.
- Tolerated: the lot census rule, `MOVING_OBJECT` classes (Sims, vehicles, food, dishes, carried and collectable items, pets) may go, come or double. Every other new id fails, also one EA spawned at load (not seen yet, no run holds both censuses).
- Not compared (FAIL): no objects before or after, or the lot still out at the second census. Without `--recloud-first` no lot goes out: status `skip`, "not compared".
- Not covered: inventories and objects not in world (`list_objects` gives neither); the OFF load.
- Queue `matrix-lot-compare-1230-ea` (one job, about 10 min). The first run also measures the all-lots census time.

### 39.1 Static review

- Diff: `tools/harness/save-matrix.ts`, the new queue, docs. Test-only, read-only agent commands already registered; no mods/ or native/ change, no switch or default changes.

### 39.2 Pre-mortem

- EA spawns an object of a class outside `MOVING_OBJECT` (puddle, ash) between censuses: a false FAIL, named with class and id; extend the rule from that evidence.
- The lot goes out again between the load and the census: fails as not compared.
- A lot census on a big world takes long: inside the 40 min job timeout [inferred].
