For Duet: Read 2 (reply to 7835764038)

**Read 2, opacity 0 (F2).** Static read of the Steam 1.67 script DLLs (decompiled locally; file:line below refers to that local decompile, which is not in the repo). The opacity calls go into native code, and nothing was read in TS3W.exe for this answer. Markers: verified = read in EA's script code; [inferred] = reasoning, not read; **test** = only a short in-game check can settle it.

**1.67 vs 1.69.** Only the 1.67 script DLLs were read. We have no decompile of the EA app 1.69 script DLLs. Our managed hooks on these members (GameObject fade, SimUpdate, Sim reset) load unchanged on 1.69, so the members exist there [inferred]. Their bodies were not compared, so treat everything below as 1.67 until someone diffs them.

### How the call works
- `GameObject.SetOpacity(opacity, time)` and `SetOpacityTransition(from, time, to)` are virtual and go through `TombRoomManager.SetOpacity/SetOpacityTransition` to the native `World.ObjectSetOpacity(Transition)` (GameObject.cs:3028, 3033; TombRoomManager.cs:1231, 1239) [verified]. The tomb step records or blocks the opacity only for "foggable" objects on tomb lots. `Sim` implements `IDoNotGetFogged` (Sim.cs:85), and so do objects parented to a Sim, because the check walks the parent chain (TombRoomManager.cs `IsObjectFoggable`). For a Sim the call goes straight to native [verified].
- `Sim` overrides `SetOpacity` (Sim.cs:54832). With Seasons on and weather active, an opacity of 0 first detaches the Sim's auto-destroy weather effects without destroying them, then calls the base method [verified]. The override does not cover `SetOpacityTransition`, which skips that detach [verified].
- Script has no getter for opacity. Neither EA's code nor ours can read the current value back [verified, no getter in ScriptCore, SimIFace or GameplaySystems]. Keep your own flag.
- `FadeIn` clears `HiddenFlags.Model` and then sets opacity 1. `FadeOut` only sets opacity 0 and does not set any hidden flag (GameObject.cs:3048, 3104) [verified]. Script waits in `FadeIn`/`FadeOut(yield)` count the time in sim minutes, while the tomb manager names its fade constant "seconds", so the native unit of `time` is unclear [inferred; a test settles it].

### What still shows at opacity 0
- **Thought and speech balloons:** the script gate in `ThoughtBalloonManager` (ThoughtBalloonManager.cs:843) suppresses balloons for low-LOD Sims, dead Sims and the headline cheat. It does not check opacity or hidden flags [verified]. A high-LOD Sim at opacity 0 still asks for balloons. Whether native draws them on an invisible parent: **test** ([inferred]: yes, they are separate headline effects).
- **Map tag:** `MapTagManager` has no opacity or visibility check [verified]. The tag stays unless you remove it.
- **Plumbbob:** this is shown only for selectable Sims [inferred, not read], and F2 targets NPCs. Whether it hides with opacity: **test**.
- **Sounds:** the route-start locomotion sounds for ghosts and fairies (SimRoutingComponent.cs, `OnAboutToStartFollowingRoute`, about line 1880) are started with no opacity check [verified]. Footstep and animation sounds come from native clip events [inferred: opacity does not mute them]. **Test.**
- **Shadow, hover name and tooltip, picking or clicking the Sim:** all native. **Test.** [inferred] EA pairs opacity with `HiddenFlags.Model` where it wants a full hide, which hints that opacity alone is visual only.
- **Carried objects:** EA's object-fade helper (`FadeOutThisAndChildren`) fades contained objects one by one, and `Terrain` teleport fades a horse's rider on its own (Terrain.cs:12006). This suggests that children do not inherit the parent's opacity [inferred]. Also fade the carried prop, or check it in a **test**.

### Saved or reset on load
- For a Sim, script never stores opacity: no tomb record, because a Sim is not foggable [verified]. Whether native writes the scene opacity into the save: **test** ([inferred]: no, it is render state).
- `Sim.WasHiddenForLowAutonomy` (Sim.cs:45067) is a plain public field with no non-persist attribute, so it is saved with the Sim [inferred]. No load fixup reads it [verified: its only uses are SimUpdate and SimRoutingComponent].

### Does EA reset opacity by itself? Yes, on these paths [verified unless marked]
1. **LOD (the main risk):** in low-LOD `SimUpdate`, a non-selectable NPC that is not routing, is indoors on a residential lot other than the active home, and does not already have the flag set gets opacity 0 over 1 and `WasHiddenForLowAutonomy = true` (SimUpdate.cs:288-294). When it is next picked for a high-LOD update it gets opacity 1 over 0.2 and the flag is cleared (SimUpdate.cs:153-156). The same restore runs at every route start (SimRoutingComponent.cs:1890). It restores only when the flag is set, so your opacity 0 alone is not undone. But if EA's low-LOD hide sets the flag while your Sim is hidden, EA later makes it visible at the next high-LOD tick or route start. Docs/341 §1.5, docs/211 and docs/630 describe this hide.
2. **Outfit:** `SwitchToOutfitWithHiding` sets opacity 0, and its ready callback sets 1 (Sim.cs:61733-61741). This path is used by `GoToCommunityLot`, by the naked fallback in `Sim.DoReset`, and by the store spellbook. A plain `SwitchToOutfitWithSpin/WithoutSpin` has no opacity call in script [verified]. Whether the native outfit rebuild keeps opacity: **test** ([inferred]: it keeps it, or EA's hide-then-swap would be pointless).
3. **Reset:** `Sim.DoReset` runs `Posture.OnReset` (Sim.cs:54629 onward). `InRabbitHolePosture.OnReset` sets opacity 1 (InRabbitHolePosture.cs:122-124). Other postures do not touch it in script.
4. **Placement and travel:** `AttemptToPutInSafeLocation` clears hidden flags and sets opacity 1 (Sim.cs:54465-54474, ledger V-611-11). Teleport with fade, service-car arrival and vehicle route actions call `FadeIn` (Terrain.cs:12008, DriveToLotInServiceCar.cs:134/140, GetInVehicleRouteAction.cs:86).
5. **Posture change:** no generic opacity call on posture change in script [verified]. An LOD change is the case in item 1.

### SetOpacityTransition(0, 1, 1) while routing
Nothing in script blocks it. A Sim takes the native path directly [verified]. EA itself changes a routing Sim's opacity inside route actions (`GetInVehicleRouteAction` fades out and in, lines 77 and 86) [verified], so a mid-route call is an EA pattern. Two things can override it [verified]: the route-start restore when the flag is set, and the 0.2 restore at high LOD. Clear or own `WasHiddenForLowAutonomy` around your fade. Whether a transition started mid-route keeps going across route segments: **test**.

### Our repo
- Sim fades already in use: `mods/ts3fixes/src/CrowdPort.cs:220/223/229` (FadeOut/FadeIn around a move), `ElevSkip.cs:250/253`, `DisposeSpread.cs:224` (fade-and-destroy), `Batch582iLogic.cs:363` (`SetOpacity(1,0)` on placement). Car fades: `CarTrip.cs:204/206`.
- Findings: docs/341 §1.5 and line 207, docs/211 line 23, docs/630 line 17 (the EA low-LOD hide), docs/51 V-611-11 (safe-location placement sets opacity 1), docs/51 I-660-52 (tomb opacity is saved with the lot, for objects only). docs/04 has no opacity entry.

### Short in-game test settles
Shadow, hover name and picking, balloon drawing, footstep audio, plumbbob; whether carried props follow the Sim; whether native saves opacity or a plain outfit switch resets it; the time unit; whether a mid-route transition runs on.

🤖 Assisted with AI together with @rodneypantonial
