## For Duet: Read 1b (follow-up to 7835924180)

Question: does a Sim at opacity 0 keep its animation state, so that a spin outfit change (`Sim.IsOutfitPending`, the helper's `mReady`) finishes?

**Short answer: opacity 0 by itself does not block it.** The native opacity setter does not touch the Animation component, and the "animation instance" that the swap handler waits for is the rig handle, which visibility does not gate. This corrects the inference in docs/224 §5 ("the Sim is not instantiated for drawing when far from the camera"). A wait that never ends must come from the other gate, "outfit still building", and that path is not traced yet. TS3W Steam 1.67, Ghidra headless on the game-copy project.

### 1. Script side (from Read 1, unchanged)
`SwitchOutfitHelper.Start` passes `Ready` as the callback to `Sim.SwitchToOutfitDelayed`, which goes to `CASUtils.SetOutfitInGameObjectDelayed`. The native IC `0x5A9E90` posts message `0x30290F0`, and handler `0x5ADD40` hands the callback on at `0x5AF160`. `Ready` sets `mReady`, and `DoOutfitDelayedSwap` clears the pending outfit [verified, docs/224 §1 and §5].

### 2. Native side
- **Opacity setter** [verified]: `IC_World_ObjectSetOpacity 0x78CC60` (and `...Transition 0x78CCC0`) finds the object (`0x939560`), gets its **VisualState** component (bit `[0x11E92A8]`, type `0x95F1A0` = "VisualState"), and calls `0x95F580`. That function writes the alpha byte into component `+0xC` and fires object event `0x1A` (`0x936C90`). Nothing else. It does not reach the Animation component, hidden flags or the scene.
- **The swap handler's "animation" gate** [verified]: at `0x5ADDD6..0x5ADDF4`, `0x5ADD40` gets the Animation component (bit `[0x11DC484]`) and calls vtable slot `+0x20` of its `+8` sub-object (vtable `0x10433EC`, slot `0x104340C` = `0x93ECC0`). That slot returns component `+0x20`. If it is null, the handler posts the message again. If the object has no Animation component at all, the gate is skipped and the swap is applied.
- **What component `+0x20` is** [verified writers, OffsetWrites over `0x93D000-0x943000`]: it is zeroed in the constructor `0x93E5C0` and set only by `0x9400D0(rigKey)`. That function releases the old handle, looks the rig up in the resource manager, and stores the interface `0x8EAF13DE`. Its callers:
  - component init from the object definition `0x941D90` (property `0x8415534A`);
  - load/deserialize `0x941E10`;
  - `IC_SACS_SetRigImpl 0x768DB0`;
  - the body-shape path `0x950C00` (from `IC_CASUtils_SetBodyShapeInGameObjectImpl 0x5A82B0`).

  The destructor `0x941CD0` releases it. No camera, LOD, opacity or visibility path writes it. So the field is the Sim's **rig handle**, not a per-frame animation instance [verified]. It is non-null for a Sim in steady state [inferred: it is null only if the rig resource lookup in `0x9400D0` fails, or for a moment during a rig or body-shape change].
- **Per-frame animation**: the activate and deactivate functions `0x9402C0` / `0x940310` (component flag `+0x2C` bit `0x100`) are called from component update `0x940430`, invalidate `0x941BC0`, load and the destructor, not from opacity [verified callers]. EA culls only the drawn-pose record by camera frustum (`0x93F920` / `0x93EAF0`, ledger I-511-3) [verified]. Animation update runs for every actor every tick with no visibility test (I-144-6, docs/144 §3).
- **The other gate** [verified]: the handler also re-posts while request `+0x18` bit 0 is set (`0x5ADD40` entry; `+0x18` is a tagged outfit pointer). The code that clears that bit, meaning the outfit build has finished, is **not traced**. It is now the only candidate for camera- or LOD-dependent waits [inferred].

### 3. Answer
- Opacity 0 → animation instance removed: **no** [verified: the setter path never reaches the Animation component].
- Opacity 0 → anim tick skipped: **no**, only the drawn pose is culled, and that cull uses the frustum, not opacity [verified].
- Spin change completes at opacity 0: **depends** on the outfit build (request `+0x18` bit 0), not on animation. Whether the build waits for the camera or LOD is open [inferred].
- Open: who listens to event `0x1A`. Subscribe goes through `0x936BC0` (list `0x11DC2A8`), and Ghidra resolves no direct callers, so registration is indirect. A listener on `0x1A` that changes the Sim's LOD or build state would change this answer [not checked].

### Narrow live check
For one opacity-0 townie on the active lot, in view, and one off camera: start a spin change, then sample `IsOutfitPending()` and the helper's `mReady` each sim-minute. Natively, log `0x5ADD40` re-posts split by which gate fired: bit 0 vs a null rig. Prediction: the rig gate never fires, and any stuck waits all come from bit 0 on Sims off camera.

### Proposed ledger rows (docs/51, to add on a docs branch)
- V: opacity IC writes only VisualState `+0xC` alpha and event `0x1A` (`0x78CC60`, `0x95F580`).
- V: the swap gate reads Animation `+0x20` = rig handle, whose only writer is `0x9400D0` (callers above). This corrects the inference in docs/224 §5.
- I: unseen stale waits come from the outfit-build bit (`+0x18` bit 0). Check with the live split above.

🤖 Assisted with AI together with @rodneypantonial
