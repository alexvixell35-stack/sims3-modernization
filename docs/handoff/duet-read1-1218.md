For Duet: Read 1 (reply to 7835764038)

**Read 1, "interaction running" (F2 step 6).** Static read of the Steam 1.67 script assemblies (Sims3GameplaySystems, SimIFace), no game run. Names and behaviour in our own words. [verified] = read in the 1.67 code; [inferred] = our reading, not yet checked.

**1.67 vs 1.69:** no difference for anything below. The EA 1.69 managed layer is 1.67 recompiled; token-normalized IL differs in only 14 methods (constructors and constants, among them `Sim::.ctor()`), none of the members named here (docs/235 §2) [verified, earlier diff]. Field order inside `Sim` may differ, so look fields up by name in reflection, never by index.

### 1. Has the interaction really started on its target?

The queue has four states that are easy to confuse:

- `InteractionQueue.GetHeadInteraction()` / `InteractionList` / `Count`: the head entry and the whole list. The head sits there while it is only queued, during its posture transition and while it runs. It says nothing about running [verified].
- `InteractionQueue.TransitionInteraction`: the posture-transition interaction the queue runs *before* the head (stand up, route to a slot and sit, and so on). It is non-null only while that transition runs, and null again before the head starts [verified].
- `InteractionQueue.GetCurrentInteraction()`, also `Sim.CurrentInteraction`, which only forwards to it: the head, but only once the queue has set its private "head is active" flag. The queue sets that flag after the posture transition and the head's test have passed, just before it calls the head's run method. It clears it when the head is dequeued or the queue resets. So non-null means "the head's Run has been entered", not "the Sim is at the target" [verified]. `InteractionQueue.IsInteractionRunning()` is true for an active head *or* a running transition, so it cannot tell the two apart [verified].
- `InteractionQueue.RunningInteraction`: the top of a private stack. `InteractionInstance.RunInteractionWithoutCleanup` pushes on entry and pops in its finally block. Immediate interactions are not pushed. Transitions and nested child interactions are pushed too, so the top can be a child and not the head [verified].

Many EA interactions route *inside* their own Run (route to slot, route near the target), so an active head is not enough. The best "on target" signal for ordinary object interactions:

- `InteractionInstance.StandardEntryCalled` true and `StandardExitCalled` false. Run calls `StandardEntry()` once its approach is done; that call sets the state and, by default, adds the Sim to the target's use list. `StandardExit()` sets the exit state. The getters compare a private state enum (None < Entry < Exit), so `StandardEntryCalled` stays true after exit. Read both [verified].
- Also `Target.IsActorUsingMe(sim)` (`GameObject.ActorsUsingMe`): true after `StandardEntry(addToUseList: true)`, the default [verified].
- And `Sim.IsRouting` false (RoutingComponent: route actions pending) [verified].
- `InteractionInstance.InteractionStartedAt` (DateAndTime) is stamped when the run begins, so it is a "Run entered" time, not an "on target" time [verified].

Gaps:
- Socials (`SocialInteraction` and subclasses) never call StandardEntry. They route in `BeginSocialInteraction` and then set the protected flags `mbInitialRoute` and `mbApproachRoute` (through `SetInitialRouteComplete` / `SetApproachRouteComplete`). Reading those needs reflection. For a social, "approach route done and not routing" is the closest signal [verified that SocialInteractionA has no StandardEntry call and that the flags are set after the route; that this holds for all socials is inferred].
- Some interactions never call StandardEntry at all, and some call `StandardEntry(false)` (no use list). For those, fall back to "current interaction non-null, TransitionInteraction null, not routing" [inferred].
- Idle: queue `Count == 0` (CurrentInteraction null) means the Sim idles outside the queue [inferred].

Suggested test (all on the sim thread): `ci = sim.CurrentInteraction`; `ci != null && sim.InteractionQueue.TransitionInteraction == null && !sim.IsRouting && ci.StandardEntryCalled && !ci.StandardExitCalled`, with the social fallback above.

### 2. Has the outfit finished loading?

- Delayed (spin) changes: `Sim.SwitchOutfitHelper` calls `Sim.SwitchToOutfitDelayed`, which asks the engine for a delayed model swap with a ready callback (`CASUtils.SetOutfitInGameObjectDelayed`). The helper's private `mReady` turns true when the engine calls back. `Sim.IsOutfitPending()` (public) is true from the request until `Sim.DoOutfitDelayedSwap` (the swap is applied) or `Sim.AbortOutfitDelayedSwap`. The Sim's active helper is the private `Sim.mActiveSwitchOutfitHelper` [verified]. So for a spin change, "loaded" means `IsOutfitPending()` false and no active helper, or that helper's `mReady` true.
- Native side: the delayed-swap message is posted again and again, never applied, while the outfit is still building *or the Sim has no animation instance*. Off-screen or low-LOD Sims can wait for hours (docs/224 §5: `0x5A9E90`, `0x5ADD40`) [verified in the TS3W disassembly; the off-screen cause is inferred]. **Open for F2:** whether a Sim kept at opacity 0 gets its animation instance. If it does not, its delayed swaps never finish.
- Instant changes (`SwitchToOutfitWithoutSpin`, the native `CASUtils.SetOutfitInGameObject`): no callback, and nothing in script can ask whether the model build is done [verified for script; the native build being asynchronous is inferred].
- **Our mod changes this:** `unseenoutfitdefer` (default ON) holds the native instant set of an unseen Sim until the Sim can be seen, and while it waits it answers the waiting key to `CASUtils.GetOutfitInGameObject` / `Sim.CurrentOutfit`. Script reads therefore cannot show the hold. `unseenoutfitnospin` (ON) turns spin changes of unseen townies into instant sets. A Sim F2 shows needs to count as "seen", or the scene must flush its entry first.

### 3. Target object and its lot

- `InteractionInstance.Target` (IGameObject; it reads `InteractionObjectPair.Target`). The generic `InteractionInstance<TActor,TTarget>` also has a public field named `Target` that hides it. Read through a variable typed `InteractionInstance` to get the base value [verified]. The target can be a `Sim` (socials) or a `Lot` (visit or go-to-lot interactions) [verified for the type].
- `GameObject.LotCurrent`: the lot the object is on. It walks up the parent chain, so a carried object reports its carrier's lot and a slotted object its container's lot [verified]. `GameObject.GetOwnerLot()` is the owning lot, which is a different thing [verified]. `Lot.IsWorldLot` marks the world lot, for objects outside any real lot [verified]. Whether LotCurrent can be null for a target being destroyed or for a just-created one is not known [inferred risk].
- `Sim.LotCurrent` for the Sim itself, `Sim.LotHome` for its home lot [verified].

### Helpers already in our repo (mods/ts3fixes/src)

- `BookHand.cs:71` `BhBusy`: current interaction, transition or routing (the "not idle" test).
- `InUseSweep.cs:212` `IusBusy`: walks InteractionList, TransitionInteraction and the private running stack (reflection), plus posture chain and parenting.
- `HouseboatWait.cs:163`, `NpcStallEndLog.cs:87`: read StandardEntryCalled / StandardExitCalled on the head.
- `CloudedVenues.cs:38` `VnLotOf`: target to lot (a Lot as itself, else `GameObject.LotCurrent`).
- `OutfitWait.cs:53-65`: reflection handles for SwitchOutfitHelper `mReady`/`mStarted`/`mAborted`/`mNoChange`, `Sim.mActiveSwitchOutfitHelper`, `Sim.mPendingOutfitInfo`.
- `UnseenOutfitDefer.cs:85` `sOdPending` (object id to waiting outfit key) and `UnseenFallback.cs:294` `UfPosUnseen` (the "seen" rule).
- Hook note: with `kCloudedVenues` on, ts3fixes patches `InteractionInstance.get_StandardEntryCalled` and `InteractionQueue.PushRunningInteraction` (`CloudedVenues.cs:108`). Reading them is safe (extra work only for immediate interactions that have not entered). Do not patch them again; chain through ts3fixes.

### Open questions
1. Does a Sim at opacity 0 have an animation instance, so that its delayed swaps finish? Needs a live check, ties to Read 2.
2. Does F2 make its Sim count as "seen" for `unseenoutfitdefer`, or should F2 flush that Sim's pending entry?
3. Is there a single "on target" signal for socials, beyond the approach-route flags?

🤖 Assisted with AI together with @rodneypantonial
