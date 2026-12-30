## For Duet: Read 1b round 2 (reply to 7836200895)

TS3W Steam 1.67, Ghidra headless on the repo's game-copy project (REA not used). Settled points from round 1 are not repeated.

### 1. Request `+0x18` bit 0 = "SimOutfit resource still loading" in EA's AsyncLoader
- **Setter** [verified]: the request constructor `0x5A9AF0` (called from `IC_CASUtils_SetOutfitInGameObjectDelayedImpl 0x5A9E90`) zeroes `+0x18`, then calls `[0x11D3C84]` vtable `+0x34` with (outfit key, interface id `0x025ED708`, `&req+0x18`, 0, 0, callback `0xD4B150`, 0, 1) at `0x5A9B5B..0x5A9B6B`. `[0x11D3C84]` is the AsyncLoader (vtable `0xFFD388`, installed by `0x727290` from `resource_m04_StartSystem 0x738670`); slot `+0x34` = `0x729E10` (AsyncLoader_RequestResource, docs/39 §1.4). `0x025ED708` is the SimOutfit interface id (QueryInterface `0x5E4E10/0x5E4F00/0x5E4F40`; resource type `0x025ED6F4`, see `0x5E4BE0`).
- `0x729E10` writes the slot [verified]: cache hit = resource pointer at once; create-load failure = `2` (bit 1, the "no outfit" case the handler treats as done); otherwise it links a client node into the load and writes `node | 1`.
- **Clearer** [verified]: `0x7294F0` (AsyncLoader completion: factory create via factory slots `+0x18/+0x1C/+0x24`, cache, then a walk over every client node of the load) writes the resource pointer, or `2` on a failed interface query, into each client slot under `g_AsyncLoaderLock 0xFFD2DC`, then fires the client callback. Other writers: Cancel `0x7291E0` and Dispose `0x728760` (both call Notify `0x727DD0`) [verified callers of Notify; their slot writes not read this round].
- **What gates completion** [verified for the steps, docs/39 §2.2]: read on the RW file-system I/O thread (queue sorted by priority, then file offset), decode on the AsyncLoader job thread, issue gated only by bytes in flight vs `MemoryUsageLimit` (`0x727D20`). The request passes no camera, LOD or distance argument, and none of `0x729E10`, `0x7294F0`, `0x727DD0` reads one [verified]. The only other ResourceSystem gate, `ThrottleKeyFilter` + `Debug/ThrottledDeviceDriver` (`0x738670`), is created only behind a debug config check `0x72AD90` [verified creation; inferred off in retail].
- **Texture compositing is not on this path** [inferred, strong]: the SimOutfit factory's load `0x5E9AA0` calls `0x5E55B0`, which issues *async* part-compositor requests (`0x5E53E0` -> the same `+0x34`, docs/539 §"Load step") and returns; completion of the outfit does not wait for those children. Compositing/model build happens after the swap in the model component (`[0x11E90FC]`, `0x5E03C0` from `0x5ADD40`), and the handler fires the ready callback (`0x5AF160`) right after applying the swap, not after the build [verified for the handler order].
- **Who services `0x7294F0`** [not traced]: its only caller is a 3-instruction thunk at `0x7297C0` (no Ghidra function). docs/39 marks the servicing thread [inferred]. If completions are pumped only from a frame/render step, a stalled or throttled frame would delay all of them equally, still with no per-Sim visibility test.

**Answer 1:** bit 0 is the AsyncLoader's pending tag on the SimOutfit handle. Nothing on the set/clear path depends on camera, LOD, visibility, distance or opacity [verified for the request/complete code; inferred for the pump thread]. An opacity-0 or off-camera Sim's spin change should not stall on this gate; a stall would mean a load that never completes or is cancelled (Dispose/Cancel writes not read yet).

### 2. Listeners of object event `0x1A`
- `0x936BC0` is subscribe(eventId, callback, 0), cdecl, sorted list per id at `0x11DC2A8[id]`. It has exactly **13 call sites, all in two static-init blocks that Ghidra did not define as functions** [verified, XrefsTo + bytes]: `0x953100..0x953168` (ids 0,7,1,2 -> `0x952EE0`; `0x13` -> `0x952F10`; `0x0E` -> `0x953030`; `0x18` -> `0x953060`) and `0x951130` (registered via data `0x117BA88`: ids 0,7,1,2 -> `0x950D70`; **`0x1A` -> `0x950910`**; `0x1C` -> `0x950940`). No data refs to `0x936BC0`.
- **The only `0x1A` listener is `0x950910`** [verified]: if the object has component `[0x11E90FC]` (the model component the swap handler applies the outfit to), it calls `0x9507F0` -> `0x960870(component+4 sub-object, arg)`. `0x960870` is not decompiled yet [open]. The sibling id-0/7/1/2 listener `0x950D70` -> `0x9509D0` re-requests the model through the same AsyncLoader, so `0x960870` is most likely the model's alpha/visibility update (draw side).
- No `0x1A` listener touches the Animation component or the swap request [verified: only `0x950910` subscribes].

### Ledger rows proposed (docs/51, docs branch later)
- V: swap request `+0x18` = AsyncLoader handle; set `node|1` by `0x729E10`, cleared by `0x7294F0` (resource or 2); no camera/LOD input.
- V: event `0x1A` has one listener, `0x950910` (model component `[0x11E90FC]`, `0x960870`); subscribe table filled only from static init `0x951130` / `0x953100`.
- I: compositing does not gate the swap's ready callback (`0x5E55B0` async children). Check: decompile `0x5E53E0` for a blocking `+0x40` wait.

### Open
`0x960870` body; the thread behind thunk `0x7297C0`; slot writes in Cancel `0x7291E0` / Dispose `0x728760` (a cancel that leaves `node|1` would loop the handler forever). Not read this round, context limit: (a) the writer at `0x6FEE8D` of the outfit component's applied key (`+0x10..+0x1C`), assumed to be model setup but unconfirmed; (b) which lot `GameObject.LotCurrent` reports for a Sim inside a rabbit hole.

### Narrowed live check
One opacity-0 townie off camera and one in view: start a spin change and log in `0x5ADD40` each re-post with the raw `+0x18` value, plus a hit counter on `0x7294F0` for that node. Prediction: bit-0 re-posts end within a few frames for both Sims; a Sim stuck with the same `node|1` value and no `0x7294F0` hit means a cancelled/lost load (check `0x7291E0` / `0x728760`), not visibility.

🤖 Assisted with AI together with @rodneypantonial
