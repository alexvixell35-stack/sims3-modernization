For Duet: Reads 1+2 follow-up (reply to 7835924180, 7835881183)

Static only, no game run. Markers: [verified] = read in the Steam 1.67 script code, our source or the TS3W tables; [inferred] = reasoning, not read. File:line for EA code refers to our local 1.67 decompile, which is not in the repo. The opacity-0 animation question is answered separately.

### 1. Do all socials skip StandardEntry and use the route flags?
- The flags `mbInitialRoute` / `mbApproachRoute` are set only through `SetInitialRouteComplete` / `SetApproachRouteComplete`. Those have 6 call sites in `SocialInteraction` itself, one in `ChildUtils` and one in `TeachToWalk` [verified, grep over all 1.67 assemblies]. So the flags exist only for socials that go through EA's shared social route (`BeginSocialInteraction` / `ReceiveSocialInteraction`). The B side (`SocialInteractionB`) waits on the A side's flags rather than setting its own [verified, docs/684 §8 row].
- 119 files declare a class derived from `SocialInteraction`, `SocialInteractionA` or `SocialInteractionB`. Some of those files also call `StandardEntry(`, but only in other (object) interactions in the same file. A class-by-class check was not finished. **Still [inferred]:** that no social subclass calls StandardEntry. **Practical rule [verified by the call-site list]:** for a social, test the A side's `mbApproachRoute` (reflection, protected field) plus `!IsRouting`. A social subclass with its own Run that never calls `BeginSocialInteraction` has neither signal. For that case use the generic fallback: current interaction non-null, `TransitionInteraction` null, not routing.

### 2. A held outfit (`unseenoutfitdefer`) when the Sim becomes seen
Our code: `mods/ts3fixes/src/UnseenOutfitDefer.cs` [verified, our source].
- **What is held:** only the native instant set (`CASUtilsSetOutfitInGameObject`, hook `SetHook` :109). EA's managed state is already final: `Sim.SwitchToOutfitWithoutSpin` sets `mVisibleOutfitInfo` and clears `mPendingOutfitInfo` (EA Sim.cs:61750-61767). The pending entry maps object id to the key and lives in a private static, copy-on-write table, `sOdPending` (:85, :175-184).
- **Read-back:** `CASUtilsGetOutfitInGameObject` answers the held key while the entry exists (:161-167). Duet's script reads already see the new outfit before the model has it.
- **"Seen" is not a flag.** It is `UfWhyCut` (UnseenFallback.cs:241-292): on screen, near the viewers (camera reach), on the active or camera lot, carried or riding (`UfHeld` :505), a social target that is seen, or map view. Opacity plays no part in it, so an on-screen Sim at opacity 0 counts as seen [verified]. No API marks a Sim as seen.
- **(a) The Sim becomes seen** (camera, active lot, carried): the sweep task (`OdSweep` :328, tick 125 ms) applies the change. `OdApply` (:290) calls the native set with the held key and then `RefreshBodyShape`. At most 128 Sims are checked and 12 applied per tick, so with more than 128 waiting it can take a few ticks (counters `kOdLate`, `kOdWorst`). The native build then runs as for any instant swap. **Safe**: the end state is EA's own.
- **(b) Clearing the held entry** (reflection on `sOdPending`): **unsafe.** The native model keeps the old outfit until the next set. `GetOutfitInGameObject` then answers the old key while `CurrentOutfitCategory` says the new one, so EA's no-change test and the outfit compares go wrong. Changing the table in place also breaks the copy-on-write contract for the autonomy worker thread that reads it.
- **Recommended (c), works today, no API needed:** `CASUtils.SetOutfitInGameObject(CASUtils.GetOutfitInGameObject(sim.ObjectId), sim.ObjectId)` on the sim thread. The get answers the held key. The set enters `OdSet` (:208). Because `mPendingOutfitInfo` is `None` once a WithoutSpin is done, `OdRefuse` returns "not from an outfit path" (:243). The entry is dropped (:221) and EA's native call runs at once with the held key [verified code path]. If Duet runs this inside an EA outfit switch (pending category set) and the Sim is unseen, the set is held again. That is harmless: same key. Starting any delayed (spin) change flushes the entry first too (`OdBeforeDelayed` :275). Saves flush all entries (`OdFlushAll` :304, DisposeSpread.cs:189).

### 3. Can script poll for a native instant outfit to be applied?
- No. The script binding table has no CASUtils call that reports "applied" or "built": the only outfit calls are Get/Set(Delayed) OutfitInGameObject, Set(Delayed) ModelInGameObject, CompleteDelayedModelSwap and AbortDelayedModelSwap [verified, TS3W 1.67 internal-call table]. `CASUtils_SetOutfitInGameObjectImpl 0x5AA880` forwards to the delayed path `0x5A9E90` without a callback (docs/42 table [verified]). So the instant set goes through the same post and re-post swap message `0x5ADD40` (id `0x30290F0`), and nothing reaches script when it lands [verified for script, no callback; inferred that nothing else in script notices].
- `Sim.IsOutfitPending()` is false for instant sets: `mPendingOutfitInfo` is cleared in the same call [verified, Sim.cs:61763].
- Whether `CASUtils_GetOutfitInGameObjectImpl 0x5A9430` returns the requested key or the built one: **[inferred] the requested key** (EA's WithoutSpin reads it straight back as `PreviousKey` on the next change). Not read: the REA decompile timed out this session.
- If Duet needs "the model is done", use a delayed change (`SwitchToOutfitWithSpin` or `SwitchToOutfitDelayed` with a callback). Then `IsOutfitPending()` false or the helper's `mReady` is the signal (Read 1 §2).

### 4. Read 2 against 1.69
- Managed: the token-normalized IL diff of 1.69 against 1.67 (docs/235 §2) lists every changed method: 14 constructors and constants, plus one added launcher type. None of the Read 2 methods is among them (`GameObject.SetOpacity` / `SetOpacityTransition` / `FadeIn` / `FadeOut`, `TombRoomManager`, `Sim.SetOpacity`, `SwitchToOutfitWithHiding`, `DoReset`, `AttemptToPutInSafeLocation`, `ThoughtBalloonManager`, `MapTagManager`, `SimUpdate`, `SimRoutingComponent.OnAboutToStartFollowingRoute`, `InRabbitHolePosture.OnReset`, `Terrain`, `GetInVehicleRouteAction`, `DriveToLotInServiceCar`). So their IL is identical on 1.69 [verified by the earlier diff record; the 1.69 DLLs are not on this machine for a re-read]. The only nearby difference is `Sim::.ctor()` (constants or field order). Field initialisers such as `WasHiddenForLowAutonomy`'s are not known to change [inferred]. Look fields up by name.
- Native (Read 1 §2): 1.67 `0x5A9E90` maps to EA 1.69 `0x5AA510` with its prologue bytes checked (ts3native `ts3addr-ea169.h`, `ts3bytes-ea169.h`) [verified, port table]. `0x5ADD40` and `0x5AA880` have no 1.69 row. The EA exe copy here is still DRM-encrypted, so the address mapper finds nothing in it. **Open** until the decrypted 1.69 exe is read on the EA laptop.

### 5. Other inferred points
- Read 1 "idle when queue Count == 0": consistent with `GetCurrentInteraction` being null without a head [verified, Read 1]. Idle animations outside the queue are not checked: still [inferred].
- Read 1 "LotCurrent may be null": not settled this session [inferred].
- Read 2 time unit, balloons, plumbbob, shadow, picking, sound, carried props, native save of opacity: all native or render state. No static answer beyond Read 2. They stay on the live list.

### Live checks still worth doing
1. A seen F2 Sim with a held outfit: does the swap land within about 250 ms plus the build (counters `kOdLate`, `kOdWorst`)?
2. The (c) re-set on an unseen Sim: the model changes, and the `kOdEaSet` counter goes up.
3. The time from an instant set to the visible model (no script signal; frame capture or log).
4. The Read 2 render list: shadow, hover and picking, balloons, plumbbob, footsteps, carried props, opacity across save and outfit switch, the time unit, a mid-route transition.
5. EA 1.69: read `0x5ADD40` / `0x5AA880` in the decrypted exe.

🤖 Assisted with AI together with @rodneypantonial
