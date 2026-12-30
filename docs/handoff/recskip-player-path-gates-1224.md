# RecordSkip player-path gates: census and design (2026-12-24, stopped at the context cap, no code written)

Goal: a lot whose records were skipped is fully paged in before the player can change it.
Base: 9ca3493d0a (WIP, unbuilt, see recskip-player-path-build-1224.md). merge/recskip-on-third-1224 @8eff8f481b not merged in.

## Player paths (decompiled Sims3GameplaySystems; none pages in today)
Only the background drain (`RsTick`, one lot/s, live and unpaused) pages in; no action gates on it.

| Path | Hook (file:line in decompiled) | On failure |
|---|---|---|
| Build / buy / sell / blueprint | GameStates.cs:3004 TransitionToBuildMode(), :3012 (Lot,EventArgs), :3034 TransitionToBuyMode(), :3042 (Lot,EventArgs), TransitionToBlueprintMode(Lot,bool). All UI entries go through these (BuildBuyModel, HudModel, BuyOnThisLot, BuildOnThisLot, EditTown, InteriorDesigner) | do not call original: stays where it was. lot == null: ensure all lots (EA picks the lot) |
| Bulldoze (all kinds) | Lot.Bulldoze(bool,bool,bool,bool) Lot.cs:6534 (BinCommon.BulldozeLot, PlaceLotContents, BulldozeThisLot, MoveLotToGameBin, PlayFlow all end here) | skip original. BinCommon.BulldozeLot is already patched by FpoEtBin, do not patch it twice |
| Place from library (Edit Town) | EditTownModel.BeginPlaceLotContents :1226 | return false |
| Place from library (new game) | PlayFlowModel.BeginPlaceLotContents :1105 | return false |
| Move / rotate lot | EditTownModel.BeginMoveRotateLotContents :1415 (ensure source and target, before Sims are kicked) | return false |
| Save to library / export / move pickup | DownloadContent.StoreLotContents(IExportableContent, ulong) SimIFace :164 (Bin.cs:157, :246, :790, EditTownModel :1440) | return 0 (callers test != 0) |
| Change lot type | EditTownModel.ChangeLotTypeHelper :2015 (both ChangeLotType overloads; the instance one is already patched by FpoEtHook) | return false |
| Place household / furnished household | EditTownModel.PlaceFromGameBin :2148, PlaceFromExportBin :2188 | return PlaceResult.ContentFailure |
| Move in | Lot.MoveIn, already patched: CbLotHook.MoveInHook (CloudedBorn.cs ~3406) | ensure, do not block (a skipped move-in strands the household). Only when cloudedborn patches are applied |
| Merge / split household | household only; any lot change goes through MoveIn / Place above [inferred] | none |
| Sell lot / evict | community lots are not sold; residential use needs a type change first [inferred] | none |

To check: each caller handles the false / 0 return with a visible result and no half state (Begin*, StoreLotContents,
Bin.cs:157). KickSimsOffLotAndBulldoze and KickSimsOffCommunityLot have already kicked Sims when the gate blocks.

## Shared helper (to write)
- Native: RkIcPick op 17 (free on both branches; check again): lot id, 0 = all. RkReconcileList() first, then RkPageInImpl
  per lot with records in g_rkOut; returns records still out for the lot (0 = complete), -6 busy, other < 0 = failed.
  Wrap in CL_GUARDED. Page-in already works paused and in build mode (only refuses while a save is written, -3).
- Managed: pure core `RecSkipEnsureCore.Run(step, canYield, yield, clockMs, cancelled)` so it can be tested offline:
  complete at once = allow; busy + can yield = Simulator.Sleep(0) and retry, bounded (about 5 s); busy + cannot yield = block;
  error or timeout = block; re-entry while one waits = block (repeat); world epoch changed = block (cancelled);
  paged something in: yield once so objects join and init, and if it cannot yield, block with "try again".
  CanYield: RouteBackoff.cs:956. Block message: StyledNotification (non-blocking), not a modal dialog.
- Register the patches in a new ApplyRecSkipPlayer() next to ApplyCloudedSeasonMutations etc.; helper returns allow when !RsOn().

## Count-only measurement (to write)
No new counter or switch slot needed. Op 2 log: add bytes = sum of RkFind(lot,obj)->len (eligible records, game 1, nothing
skipped). RkBefore: add the row len to a g_rkSkippedBytes total and print it in the "recskip: player ..." line. Note this is
serialized record size, not RAM; RAM needs a process memory comparison against a RecordSkip=0 arm.
Expected skipped count may be near 0 (born decides first).

## Selftests (to write)
tools/selftest/recskipensure/{run.ts,Test.cs} (pattern: tools/selftest/saveguard): page-in fails, busy until timeout,
cannot yield, repeat during wait, cancelled. Shape pins that each hook above calls the helper. Native: op 17 per-lot count
in clouded-test.h.

## Queue (to write, not armed)
Job A: new game, count only (`recskip: player list .* written=`). Job B: second new game, `skipped=[1-9]` else HOLLOW,
then buy mode and bulldoze on a listed community lot right after load, paused; object census, save, reload, compare with a
RecordSkip=0 arm. Do not call the harness op "pick" (it overwrites the player list).

Also still open from recskip-player-path-build-1224.md: PatchCounters size vs 9710, registry rows, docs, compile check.

## State 2026-12-24 (second agent, stopped at the context cap; nothing compiled or run)
Done:
- Step 1, 4e011ebe54: count only. `recskip pick-written rows= bytes=` (eligible, game 1), `recskip: player ... bytes=` and
  `skipped-bytes=` (skipped), Stat(10). Repro `clouded-recskip-count`, queue `clouding-recskip-count-1224`. Bytes are serialized size.
- Step 2, 120d18321c: merge of 8eff8f481b. Conflicts only in clouded-recskip-ops.inl, both sides kept. Read, not compiled.
Next:
1. Build native + ts3fixes (check `track.ts status` first) as `.recskip-player-1224`, register both, dry-run the count queue
   again (today it fails only on the two missing builds; its regexCases are otherwise unchecked).
2. Steps 3-6 of the brief: none written (helper, op 17, gates, block message, selftests, main queue).
3. Main queue: ts3agent `build_mode` only takes the home lot and there is no bulldoze op. Cheapest: two ops in
   `CloudedRecSkip` (buy mode / Lot.Bulldoze on the first RsLotOk lot with records out), no agent build.

## State 2026-12-24 (third agent: count mode built)
- `ts3native.asi` / `ts3fixes.package` `.recskip-player-1224` built (0.36.376-recskipplayer1224), registered with lineage
  `recskip-player` (not `register`ed, so no queue repinned). Native selftest passes; queue dry run rc 0. Not run in game.
- The merged `clouded-recskip-ops.inl` has no lost or doubled line (line counts against both parents). The merged selftest
  had a shadowed local and a leftover-copy clash between two blocks; both fixed.
- Not run: full `selftest-all` (only the tests that name the touched files), mutants, gate-check. Skipped-bytes increment in
  `RkBefore` has no selftest (needs a fake engine stream); the queue prints it.
- Next: helper, RkIcPick op 17 (check it is still free), buy/bulldoze gates, block message, their selftests, main queue
  (needs two `CloudedRecSkip` ops: buy mode and Lot.Bulldoze on a listed lot).
- Targeted selftests: 17 of 18 pass. OPEN: `tools/selftest/householdexempt` fails on 3 sites of the player-list writer in
  `CloudedRecSkip.cs` (`RsWritePlayer();`, the `IsPlayerSim` loop, `RsHasPlayerSim(l)`) not listed in its sites.json.
  Review them and list them before selftest-all or a gate.

## State 2026-12-24 (fourth agent: gates written, stopped at the context cap)
- Done: household sites listed (code was right). RecSkipEnsureCore.cs + CloudedRecSkipPlayer.cs (build / buy / blueprint / bulldoze
  gates, block message, test ops gatebuy / gatebulldoze), native ops 17 / 18, RkNoteSkipped with its byte test, selftest
  recskipensure (13/13 mutants), repro clouded-recskip-gates, queue clouding-recskip-gates-1224. Native build + selftest pass
  (build/rsp; from PowerShell with the VS Installer folder on PATH).
- NOT done: ts3fixes package build (CloudedRecSkipPlayer.cs never compiled), register .recskip-gates-1224 (native + package),
  queue dry run, docs/index.md, PLAN.md, ledger, gate-check, full selftest-all.
- Risks: EA's Patch may refuse a small static TransitionTo* (inlined), then no player list is written. A gate may block where the
  caller cannot yield (the queue requires "allow" lines). Design-table paths still ungated: place from library (both), move /
  rotate lot, save to library / export, change lot type, place household; move-in ensure.

## State 2026-12-24 (fifth agent: compiles; ungated-path census done, no new gate code; context cap)
- 24ebbb1848: ts3fixes package compiles (the game's mscorlib has no Func / Action(): own delegates in RecSkipEnsureCore).
  recskipensure ok after it (13/13 mutants, 12 shape pins). The package in build/ is from that source, not registered.
- Offline patcher check (ReflectionOnly IL read of EA targets and RsGateHooks against InlineShape): the five TransitionTo*
  methods are 44 bytes, Lot.Bulldoze(4) 446, hooks 19-30 bytes: all shape 0, so docs/293 refuses none. Static only; the
  runtime "already compiled" refusal cannot be checked offline.

### Census for the open gates (decompiled Sims3GameplaySystems; write these next)
Refactor RsGate to take a lot id (0 = all); add a quiet mode for move-in.
1. EditTownModel.BeginPlaceLotContents(UIBinInfo, ulong, out int) bool: false, rot 0. UI EditTownPlaceTool.cs:345
   (AutoPlaceLotTask, forced EP venue) ignores the result: on block also set mPlacementLot = null so it cannot place on a
   stale lot (EA then NREs in that task; it is a sim task, so the gate can wait and normally allows).
2. PlayFlowModel.BeginPlaceLotContents(IExportBinContents, ulong, out int) bool: false. Caller checks.
3. EditTownModel.BeginMoveRotateLotContents(UIBinInfo, ulong, out int) bool: page in info.LotId and lotId before EA kicks
   the Sims; false. EditTownMoveRotateTool.cs:213 checks.
4. SimIFace DownloadContent.StoreLotContents(IExportableContent, ulong) static: return 0. All 4 callers handle 0
   (Bin.cs:157 ExportHousehold, :246 ExportLot, :790 StoreLot, EditTownModel:1440). Shape-check it offline.
5. EditTownModel.ChangeLotTypeHelper (private static, 6 args) bool: false. Note: EditTownController.cs:888 reads false as
   "has invalid objects" and asks to delete them; a block there shows that dialog after ours.
6. EditTownModel.PlaceFromGameBin(UIBinInfo, ulong, PlaceAction) and PlaceFromExportBin(.., .., .., bool):
   PlaceResult.ContentFailure. New game also needs BinCommon.PlaceFromExportBin(Household, ExportBinContents, Lot,
   PlaceAction, bool, ref Sim) (PlayFlowModel.cs:849 and :1140 bypass the model).
7. Lot.MoveIn is already CbLotHook.MoveInHook (CloudedBorn.cs:3407): page in with `if (!bOnLoad)`, ignore the answer
   (blocking strands the household), no message. Only there when the cloudedborn patches are on.
- Why upstream gates matter: Lot.Bulldoze is also called inside place / move / cancel (BinCommon.cs:823, EditTownModel
  :1379 :1479 :1563). A block there leaves EA placing onto an unbulldozed lot. With 1-6 paged in first, those calls see
  nothing out and pass.
- Still to do: gates 1-7 + tests/mutants, register .recskip-gates-1224, queue dry run, docs/index.md, PLAN.md, ledger,
  selftest-all, gate-check.

## State 2026-12-24 (sixth agent: all census paths gated; code and targeted tests only)
- Gated (CloudedRecSkipPlayer.cs, 15 patches): place from library (EditTownModel and PlayFlowModel Begin), move / rotate
  (source and target), StoreLotContents (returns 0), place household (game bin, export bin, BinCommon for a new game), change
  lot type (at EditTownController.ChangeLotTypeTask, so EA's "delete invalid objects" dialog is never reached), forced venue
  (at EditTownPlaceTool.AutoPlaceLotTask; blocked = UI restored, wizard step prompts again). Move-in: quiet page-in in
  CbLotHook.MoveInHook, never blocks. Records that stay out remain listed: the 1/s drain retries (stops after a hard
  page-in fail), and a game save still lacking them is refused once, then written after a safety copy (read in code, not run).
- Verified: ts3fixes package compiles; recskipensure 13/13 core mutants, 18/18 wiring mutants, 24 pins; householdexempt ok
  (no new filter site). Patcher check (offline, `powershell.exe` 5.1, not pwsh): all 15 EA targets and hooks have inline
  shape 0. One dependency failed to load ReflectionOnly there; every target was still listed.
- Not gated: RealEstateManager resort purchase calls the static EditTownModel.ChangeLotType in live mode and deletes invalid
  objects without a page-in [verified call, effect inferred].
- Not checked: in-game behaviour; callers' UI answer to false / 0 / ContentFailure was not re-read beyond the census; the
  venue restore is untested at runtime.
- Next: register `.recskip-gates-1224` (rebuild package), queue dry run, docs/index.md, PLAN.md, ledger, selftest-all,
  gate-check.

## State 2026-12-24 (seventh agent: resort purchase gated)
- c0a2a02947: `RealEstateManager.BecomeResortOwner` gated whole (lot 0 = every skipped record) before the lot picker and the
  payment; `ConvertToResort` gated on its lot. 17 patches. Callers of BecomeResortOwner: Computer and Phone interactions.
  Blocked = EA's method not called, no money moved, the free-resort prompt is not used up.
- BuildBuyModel's resort-desk prompt also changes the lot type, but only from build mode, gated on entry [inferred].
- Not gated: plain venue purchase (changes ownership only). Its price may read lot objects [inferred].
- Smoke queue stays `clouding-recskip-gates-1224` (buy, bulldoze, "gates NOT all patched" forbidden). The resort path is a
  dialog: no test op, not run in game.
- Built and registered (`builds.ts add`, lineage `recskip-player`, no repin): `ts3native.asi.recskip-gates-1224`
  (d2808d0631d7, 0.36.376-recskipgates1224) and `ts3fixes.package.recskip-gates-1224` (212578e2e742), from c0a2a02947.
  Native selftest ok, queue dry run done, recskipensure (13/13 core, 20/20 wiring, 26 pins) and householdexempt ok.
- Next: docs/index.md line, PLAN.md, fix ledger, docs/51 (the two [inferred] above), full selftest-all, gate-check, run the queue.

## State 2026-12-24 (eighth agent: rule review FAIL; analysed item 1 only, stopped at the context cap, no code changed)

Six review items to fix in this order. Player.cs = mods/ts3fixes/src/CloudedRecSkipPlayer.cs.

1. MAJOR, confirmed by reading: `RkLoadPick` (clouded-recskip-ops.inl:62) accepts a saved player list whether or not this
   session's gates installed; `sRsGates` only stops `RsWritePlayer`. Design (not written):
   - Order: `Instantiator` static ctor -> `Fixes.Apply` -> `ApplyCloudedBorn` -> `ApplyRecSkipPlayer`, at script load, before
     any world. `RkLoadPick` runs in `RkWorldLot` at the first lot load. The ICs may not be registered at script load
     (`ClReadyMsg`, clouded.cpp:4022), so report over the viewer channel, not an IC.
   - Native: `if (code == 39) return RkGatesMsg(lo);` in `UtViewerMsg` (unseen.cpp, next to code 38; 39 looked unused on both
     sides, check again). It sets a process-lifetime `g_rkGates = lo` (never cleared by `RkQuit`).
   - Managed: end of `ApplyRecSkipPlayer`, if ok: `ViewerSend(39, stamp)` in try/catch, stamp = nonzero 32 bits of
     `ModuleVersionId` (pattern AutShadow.cs:547). Retry from `RsTick` while not acknowledged; DiagLine
     `recskip: gates reported=1|0` and make the queue require 1. [inferred: the channel and `sYieldProbe` work at script load;
     if not, the first world skips nothing, which is fail closed. The queue line proves it.]
   - Stamp: list line becomes `p es et icver rk gates`; `RkPlayerList` takes `g_rkGates` and returns -1 when it is 0 or
     differs (this also rejects old 4-field lists and lists from other ts3fixes builds). Op 2 writes it. Update
     clouded-test.h:669-671. The harness pick list (no `p` line) stays ungated: test only.
2. MAJOR: Player.cs `BulldozeHook` comes too late: Edit Town bulldoze, `BulldozeThisLot`, `MoveLotToGameBin` kick Sims and
   move objects before `Lot.Bulldoze`. Gate the callers before side effects, keep the inner gate. Decompiled sources:
   game-copy/decompiled/Sims3GameplaySystems (main checkout). Not read yet.
3. MAJOR (inferred): no `lot.UpdateCachedValues(true)` after page-in (gate and `RsTick` drain), as CloudedBorn.cs:2348 does;
   only when `RsOutOf(lot) == 0`. Gate `PurchaseVenue` before payment. Check EA's own callers of the refresh while records
   are out. Not read yet.
4. MINOR: CloudedRecSkip.cs `RsHasPlayerSim` (line ~247) is a household exemption on a skip. Drop it (and its
   householdexempt sites.json rows), or keep only if a refusal touches save data, reason in a comment and docs/1024.
5. MINOR: RecSkipEnsureCore.cs:22 `sWaitAt` refuses every gate while one waits; a complete lot must pass at once (e.g. run
   `step` first, or check out == 0 before the repeat test). `step` pages in, so check the re-entry case.
6. Player.cs `RsGate(null, ...)` (resort purchase, lot-less build / buy): one lot that never pages in blocks them town-wide.
   Document; narrow only if small.

Ruled out: RecordSkip on save loads, a ThWait hold, blocking lot retries that refuse all saves, per-field save state.

Then: each fix gets a shape check + killed mutant; build native + fixes; native selftest; register; repin queue
`clouding-recskip-gates-1224` (add object census and price check if test ops exist); dry run; recskipensure, householdexempt
and other selftests reading changed files. No selftest-all, gate-check, game run, push or PR post in this leg.

## State 2026-12-24 (ninth agent: item 1 done)
- Item 1 fixed: ts3fixes sends a build stamp (viewer code 39) after patching every gate, 0 if one is missing; `RsTick`
  retries until ts3native acknowledges (`recskip: gates reported=1|0`). The list's `p` line has a 5th field (the stamp).
  `RkPlayerList` returns -1 (skip nothing) with no stamp this session, another stamp, or an old 4-field list. Retail: stub.
- Builds `.recskip-gates2-1224` (ts3native 0.36.376-recskipreport1224 + ts3fixes), lineage `recskip-player`; queue
  `clouding-recskip-gates-1224` repinned and requires `gates reported=1`. The count queue still pins the older pair.
- Verified: native selftest, package refs check, 15 targeted selftests, recskipensure 13/13 core and 22/22 wiring mutants.
- [inferred] the viewer channel answers at script load; if not, the first world skips nothing (fail closed).
- Not run: in game, selftest-all, gate-check, mutants. Next: items 2-6 above.

### Rule review of 6620aa596f: FAIL (not fixed, context cap). Do these first
- MAJOR (reviewer verified): `CloudedBorn.cs:374` drops the `Patch` result of the `Lot.MoveIn` hook, the move-in gate.
  `sRsGates` excludes it, so a failed patch still sends a nonzero stamp and the list is used without move-in page-in.
  Fix: fold that result into `sRsGates` (check it runs before `ApplyRecSkipPlayer`), add pin + mutant in recskipensure,
  rebuild and register a new pair, repin the gates queue.
- MINOR: queue `clouding-recskip-gates-1224` line 128, the `gates NOT all patched` match example is the old log text
  (real line ends "written or used").

## State 2026-12-24 (tenth agent: review FAIL fixed, items 2-6 written; not run in game)
- 51d534de41: the move-in patch result feeds `sRsGates`; stale regex example fixed.
- b142e7ae44 items: (2) gates on `EditTownModel.BulldozeLot` and `BulldozeThisLot.Run`, inner `Lot.Bulldoze` gate kept;
  `MoveLotToGameBin` needs none (`Bin.StoreLot` hits the store gate before any side effect). (3) `RsRefreshPaged` refreshes a
  completed lot's cached values (gate and drain); `PurchaseVenue` gated when not free. (4) household filter removed from the
  player list (test op keeps it). (5) a complete lot passes while another waits. (6) lot-less build / buy gate only EA's mode
  lot (selected Sim's `GetBuildBuyLot`). Still town-wide by design: resort purchase (its picker reads every lot), and
  lot-less build / buy when EA's lot is null. 20 gates.
- caac0b50fb: `.recskip-gates3-1224` (package from b142e7ae44, ts3native same file as gates2), gates queue repinned, dry run
  0 fail. The 2 warnings: the `gate buy|bulldoze ... allow` lines are joined at run time, so the checker cannot match them;
  the format was read in `RsGateId` and matches. The count queue still pins the older pair.
- Tests: recskipensure (17/17, 30/30, 41 pins), householdexempt, the one other selftest naming the touched files. Not run:
  selftest-all, gate, game. The new hooks' inline shape was not checked offline (`Run`, `BulldozeLot`, `PurchaseVenue`).
- Not covered by a queue: the new gates, the value refresh. `KickSimsOffCommunityLot` still runs before the build gate.
- Next: rule review verdict, docs/index.md, PLAN.md, ledger, selftest-all, gate, run the queue.

### Rule review of a59c4b5101: PASS. Open MINORs
- `CheckLiveMap.cs:166`: `CbLotHook` swaps fell 2 to 1, the checker skips `sRsMoveInGate = Patch(` (`CloudedBorn.cs:374`). Add
  `// live-swaps: CbLotHook 2`, regenerate (needs a new package).
- [inferred] `CloudedRecSkipPlayer.cs:92`: a second gate during another lot's join yield can refresh that lot before its
  objects join. Defer the refresh while a gate waits.
- [inferred] `RecSkipEnsureCore.cs:27`: the second-caller pass trusts `peek()==0` even if the drain paged that lot this tick.
- No `docs/index.md` line, gates not in `PLAN.md`.

## State 2026-12-24 (eleventh agent: stopped at the context cap; WIP, no new build)
- Inline shape of the three newest targets, Steam 1.67 (`game-copy/assemblies`, il bytes): `BulldozeThisLot.Run` 262,
  `EditTownModel.BulldozeLot` 107, `RealEstateManager.PurchaseVenue(Lot,bool)` 116: shape 0 [verified]. The one-argument
  `PurchaseVenue` (9 bytes, a forwarder) is not patched. EA 1.69 not checked: `game-copy/assemblies-ea169` is absent here.
- Live check: `// live-swaps: CbLotHook 2` added, `CheckLiveMap.cs` regenerated (expects 2 again).
- Window "second caller refreshes before objects join" was real [verified by reading]: any gate or drain tick during a
  gate's join yield refreshed that lot early and it was not refreshed again. Fixed: `RsRefreshPaged` returns while
  `RecSkipEnsureCore.Waiting`.
- Window "lot paged by the drain this same tick passes the gate": real by code order, one sim tick wide, the join delay is
  [inferred]. Not changed: a fix needs a per-lot time stamp, and a time window would block non-yielding callers during the
  drain. Consequence: buy mode shows the objects a tick late; a bulldoze, move or store in that tick could miss them.
- Item 6 (not built): resort purchase (`RsGate(null)`) and build / buy when EA's lot is null page in every skipped lot at
  once: a pause on the first click that grows with the number of skipped records; one lot that never pages in blocks these
  actions town-wide with the "still loading" message. Narrowing resort (gate after the picker; `ConvertToResort` is already
  gated on its lot) is about 30-60 min of agent work plus one game run [inferred estimate].
- Not done: build + register `.recskip-gates4-1224` (the queue still pins gates3, which has neither change above), queue
  repin and dry run, rule review of the delta from a59c4b5101, queue jobs below.
- Queue jobs to write (test ops in `CloudedRecSkip`, community lots only, no save):
  - `gatevenue`: `PurchaseVenue(lot, false)` on a lot with records out; require `gate purchase .* allow`, `outafter=0`.
  - `gatemovein`: last step, `lot.MoveIn(Household.Create(), false)` in try/catch; require `gate move-in`, `outafter=0`
    (EA may throw on a community lot).
  - refresh: count refreshed lots, print `refreshed N` in `status`; require `[1-9]` after `gatebuy`.
  - `gatepair`: queue a `OneShotFunctionTask` that gates a complete lot (ActiveLot) and logs `waiting=1 allow`, then gate a
    lot with records out; HOLLOW on `waiting=0`.
- Note [inferred]: the player list holds community lots without a household only, so move-in reaches a skipped lot only
  after a lot-type change, which is itself gated.

## State 2026-12-24 (twelfth agent: same-tick window analysed, NO code changed, stopped at the context cap)
The patch script never ran (a stray `cat > /dev/null` blocked the shell). Apply this design:
- Cause [verified by reading]: the drain runs in `CbTask` (`CbStep` -> `RsTick`, `Sleep(0)` loop) and removes records from
  `g_rkOut` at once, so a gate later in the same tick passes: early `Stat(2)==0` return, or `pagedIn()==before` in the core.
  `RsRefreshPaged` at the top of the gate also refreshes that lot too early. The join delay is [inferred].
- `CloudedRecSkipPlayer.cs`: `static int sRsSeen, sRsJoined;` and `RsFrame(now)` (return if `!RsNative()`; `sRsJoined = sRsSeen;
  try { RsTick(now); } finally { sRsSeen = Stat(3); }`). `CloudedBorn.cs:2786` calls `RsFrame`. Early return needs
  `Stat(2)==0 && Stat(3)==sRsJoined`. The yield delegate: `int n = Stat(3); Simulator.Sleep(0); sRsJoined = n;`.
  `RsRefreshPaged`: return while `Stat(3) != sRsJoined` (before the `moved` check). Pass `delegate { return sRsJoined; }` to the core.
- `RecSkipEnsureCore.Run`: new last parameter `IntFn joined = null`; `before = joined != null ? joined() : pagedIn()`.
  Second-caller pass also needs "nothing of its lot unjoined": record the waiter's `pagedIn()` after its step, only if
  nothing was unjoined before it (`sWaitPaged`, else -1); pass when `peek()==0 && (joined==null || pagedIn()==joined() ||
  pagedIn()==sWaitPaged)`. A plain `pagedIn()==joined()` test would make the planned `gatepair` job block.
- Selftest: case "step 0, pagedIn constant 3, joined 0" yields once, and is blocked when it cannot yield (fails today);
  second-caller cases for both halves; update the core mutant `&& peek() == 0;` and the pins `nothing out`, `refreshes
  before the nothing-out answer`, `passes its lot to the core` in `tools/selftest/recskipensure/run.ts`.
- Then: test ops (`gatevenue`, `gatemovein`, `gatepair`, `refreshed N` in `status`) with repro steps and `logRequire` rows,
  check the 2 `CbLotHook` swaps, build/register `.recskip-gates4-1224`, repin, dry run, rule review from a59c4b5101.

## State 2026-12-24 (thirteenth agent: same-tick window fixed; not run in game)
- Item 1 done (f986a5232d fix, 9aa80c1c7d selftest): `RsFrame` in CbStep, `joined` argument of `RecSkipEnsureCore.Run`, value
  refresh waits. Fields are `sRsPgSeen` / `sRsPgJoined` (`sRsSeen` was taken by CloudedReadSlice.cs).
- [verified] recskipensure 23/23 core mutants, 37/37 wiring, 46 pins; householdexempt ok; ts3fixes package compiles. The new
  cases against the old core (with an ignored `joined` argument) fail 5 of them.
- Bound [verified by reading]: `sRsPgJoined` is a count of CbStep runs, no signal from any lot: it equals `Stat(3)` at the second
  CbStep after the last page-in, whether or not a lot ever joins. A gate that can yield sets it itself. So a gate is not left
  closed for ever; only page-ins on every tick could hold it (the drain pages one lot a second).
- [inferred] one tick is enough for the objects to join; CbTask keeps ticking in Build/Buy and pause (the gate's own yield
  already relies on `Simulator.Sleep(0)` returning there). The live gate jobs must show both.
- Next: the live gate jobs (test ops `gatevenue`, `gatemovein`, `gatepair`, `refreshed N` in `status`, repro steps and
  `logRequire` rows; 2 `CbLotHook` swaps), build and register a new build (`.recskip-gates4-1224`), repin (the queue still pins
  `.recskip-gates3-1224`), dry run, rule review from a59c4b5101.

## State 2026-12-24 (fourteenth agent: live gate jobs written; not run)
- Test op `recskip_gate` (RecSkipGateHandlers.cs; package `ts3agent.package.recskip-gates-1224`, registered, pinned).
  ts3fixes and native unchanged. Queue `clouding-recskip-gates-1224`, 1 job: join (one tick, refresh, tick while paused),
  lot-less build, build, buy (tick in Build/Buy), pair, venue, bulldoze, move-in. Asserted by repro step mustMatch.
- Repin done (last state below).
- Dry run: preflight ok, 0 warnings; test-audit `--at write` printed no finding. The old 2 warnings (confirmed: the gate
  lines are concatenated at run time) went with their `logRequire` rows.
- Not driven: `EditTownModel.BulldozeLot` and `BulldozeThisLot.Run` (Edit Town / UI-only objects; an op is larger),
  lot-type, place, store, household, resort, blueprint gates.
- Risks: needs 7 listed community lots with records out (else HOLLOW). `recskip: ... threw` lines go to the ring only, so
  the `tick threw` logForbid cannot fire; the op counts them (`ringthrew=0`).
- Next: rule review of the delta from a59c4b5101, build/register/repin, docs/index.md, PLAN.md, ledger, selftest-all, gate.

## State 2026-12-24 (rule review of eb310d3d0b = FAIL, four findings fixed)
- Value refresh: an allowed gate refreshes its own lot itself (`RecSkipEnsureCore.Gated` / `RsRefreshGated`), also while another
  gate waits or the drain has unjoined page-ins; id 0 refreshes every listed lot with nothing out. Behaviour tests in
  `tools/selftest/recskipensure/Test.cs`.
- A refusal for anything but busy / still joining says "This lot could not be loaded, so the action was not done."
  (`RecSkipEnsureCore.Failed`). Native unchanged; -3 (world not ready) also gets this text.
- `ThisLotHook` and `VenueHook` refuse and log on a throw; `RsVenueBlocked` restores the UI ahead of the reflection steps.
- recskipensure (32/32 mutants, 43/43 wiring, 51 shape), householdexempt and the package compile pass. Not run: game,
  selftest-all, gate, run-mutants. Not registered.
- Next: resort purchase narrowing (approved by Rodney 2026-12-24: load only the lots the purchase needs; build / buy with no
  game lot stays as it is). Waits on a static check of which lots. The gate takes one lot id (0 = all): `RsGateId` is the
  place to change. Then registered build, repin, rule review.

## State 2026-12-24 (resort purchase narrowed; not run in game, not registered)
- `BecomeResortOwner` pages in only its targets (`RecSkipEnsureCore.Target`: not this household's, and a community lot, a lot
  nobody lives in, or the free resort). A target that cannot load no longer refuses the purchase: it is blocked for that call at
  `EditTownModel.ChangeLotType` (new hook, silent) and `PurchaseVenue` (message). Busy and -3 refuse the whole purchase with
  "try again in a moment". `PurchaseVenue` for free pages in quietly and never blocks.
- Free offer: EA sets the flag before it buys, so the hook sets it back when the free lot was not loaded and the flag was clear.
- 21 patches (the queue holds no swap count to update). recskipensure (40/40 mutants, 49/49 wiring), householdexempt, hookbodies,
  check-live-map and the package compile pass.
- Next, not built: `EvictAndBulldozeTask` (EditTownController.cs:590) evicts before the BulldozeLot gate can refuse; ungated
  uses of cached cost as price (RealEstateManager.cs:352, 405, 416, 885); for-sale list RealEstateModel.cs:160; rabbit hole
  buy / upgrade RealEstateManager.cs:296, :323; EA 1.69 unchecked.
- Then: registered build, repin, queue dry run, rule review of the delta from a59c4b5101.

## State 2026-12-24 (evict-and-bulldoze gated; not run in game, not registered)
- `EditTownController.EvictAndBulldozeTask` gated ahead of the eviction (22 patches). Refused = EA's task not called (nothing
  opened yet), usual message. Allowed = the lot passes the later gates for that task while nothing of it is out
  (`RecSkipEnsureCore.Pass` / `Passed`).
- [verified, offline IL, Steam 1.67] all 22 targets: inline shape 0, hook signatures match; hooks shape 0. Includes
  `EditTownModel.ChangeLotType` 49 bytes, `EvictAndBulldozeTask` 122, hooks 33 and 70. EA 1.69 unchecked.
- Seen, not changed [read in code]: `MoveLotToGameBin.Run` stores the lot, resets and moves its Sims, then calls
  `Lot.Bulldoze` and returns true. A refusal there would leave a standing house with a copy in the bin. The store gate runs
  first on the same lot, so it needs records to be out again, or another gate waiting [inferred: rare].
- Done in d29bf73366 (next state): three minors from the rule review of 56190471df (PASS):
  1. `tools/selftest/recskipensure/run.ts`: pin `RsResortTargets(rem, targets)` and `targets == null ? page(id) : Several`,
     with mutants.
  2. `ResortOwnerHook` finally: reset the free offer only when it was accepted and blocked. Known without a new hook: set a
     flag in `VenueBuyHook`'s Blocked branch for `ResortManager.kFreeLotId`.
  3. Resort targets with 0 records out should skip the purchase gate: `Pass` every `Target` lot after the resort gate,
     `Unpass` in finally; in the `Passed` path call `RsRefreshGated(id, 0)` for the value refresh.
- Then: registered build, repin, queue dry run, rule review.

## State 2026-12-24 (minors done, reviewed, registered, queue repinned; not run in game)
- d29bf73366: the three minors (pins and mutants; free offer given back only after a refused purchase of the free lot; the
  resort purchase clears its complete target lots, `Passed` refreshes their values). Rule review of d29bf73366: PASS.
- 113aa6fd7b (after that review, not re-reviewed): a target that could not load is never cleared (review minor).
- Not taken: a join check in the `Passed` branch. The join total is town-wide, so an unrelated drain page-in could refuse
  after an eviction. Left [inferred]: a lot that got records out again and was drained while a dialog yields would pass early.
- recskipensure (44/44 mutants, 64/64 wiring), householdexempt, hookbodies, check-live-map, package compile pass.
- Build `ts3fixes.package.recskip-gates4-1224` (d0260683f215, lineage `recskip-player`, no auto repin). Native unchanged:
  the queue keeps `ts3native.asi.recskip-gates3-1224`. Queue dry run 0 warn 0 fail, test-audit `--at write` silent.
- The count queue still pins the older pair.
- Left for the merger: `PLAN.md` line (gates not listed there). Also open: selftest-all, gate, game run, EA 1.69.

