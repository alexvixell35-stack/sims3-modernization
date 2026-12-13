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

### 10.1 Static review (diff vs this section)
- `EvrQueue` runs inside the `RequiredHook` try after `RequiredOrig()`; its own try logs a throw and never skips EA's placement.
- `EvrStep` returns before any work while `sRcJob` holds our op; it never writes `sRcJob` while another op holds it (`EpHand` jobFree).
- `sEvrFirst` / `sEvrLost` reset only on a fresh lot (`sEvrDue == 0`), so the 60 s retry cap and the one lost-answer retry span the retries of that lot.
- World reset: the mark clears every field; a world change mid-op leaves `sEvrRunning` until the next mark clears it (the re-cloud job itself is cleared by the world reset in CloudedRecloud.cs).

### 10.2 Pre-mortem
- EA's placement may not return on loads where `ShouldPlaceRequiredEPVenues` is true but the hook is not bound (EA 1.69 binding): no queue line, the park stays in (today's behaviour).
- Central Park can be refused by `RcOut` (a household Sim near it on a new game): "stays in", counted 6274; correct, not a defect.
- A harness op that reuses the exact string `recloud:0x7D6F001A00D62480` while ours runs is read as ours (same op, same answer).
- The festival page-in right after the re-cloud costs one page-out + page-in on a new game.
