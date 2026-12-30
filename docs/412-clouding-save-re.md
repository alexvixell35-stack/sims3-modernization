# 412. Clouding around saves: EA's real save and load order, and one save barrier

2026-12-11. Static RE only (TS3W Steam 1.67 addresses, EA 1.69 through the `TS3A()` map; decompiled Steam 1.67 script DLLs, kept local;
our sources). Ledger §805-§808. Branch `docs/clouding-save-re-1211`.

**Status (2026-12-11):** §3 built on `feature/clouded-save-barrier-1211` (docs/370 §218): `CloudedSaveBarrier.cs`, offline
selftest `savebarrier` (model per §2 class, 7 mutants killed), EA set `clouded-save-barrier-1211-ea169`, save-matrix queue
`ea-save-barrier-matrix-1211.json` (dry-run, not armed). NOT RUN; tests after the v0.3.4 RC. §4 questions still open.

Goal: replace the save-time patch stack of docs/370 (§53, §67, §10.2, §114, §205, §212, §54.10, b2 1208 clock) with one design that
follows how EA saves. Decompiled file:line references are to the local `game-copy/decompiled` tree (Steam 1.67); no EA code here.

## 0. Short answer

- EA's save is **one synchronous sim-thread call** (`0xAB1030`, entered only from `0x742A95`) that walks every lot's **native object
  vector**, calls back into script per lot group and per object, and then serializes the **transitive closure of script references**
  in one stream. Nothing may create or destroy world objects inside it [verified, docs/353 §1, docs/26 §1.2-1.3, this doc §1].
- Before that call EA yields at least once on every path (`Simulator.Sleep(0)` in `OptionsModel.SaveGameSynchronous` and in
  `GameStates.SwitchWorlds` / `EditOtherTownSwitchWorlds`) [verified]. Every clouding save bug so far is one of three kinds: (1) our
  background work ran in such a yield or between our own save steps, (2) a sidecar row was taken from a different moment than the one EA
  writes, (3) a lot was in a half state (page-in check pending, slice in flight) when the writer walked it. §2 maps each one.
- **Design (§3):** one save barrier in the two static forwarders we already hook (`LoadSaveManager.SaveGame` / `SaveTravel`):
  **freeze** (one flag every clouding step obeys) -> **settle** to a fixpoint (finish every in-flight transition, page in what the
  policy says, drain checks and catch-up) -> **snapshot** (clock, manifest rows, defer list, re-cloud keep data, all from the same
  settled state) -> EA write -> **commit** sidecars on success -> **thaw** (post-save re-cloud queue). Native `ClSavePre` becomes an
  assert-and-log net. Nine separate hook steps collapse into these five.

## 1. EA's save sequence (game save, travel save, quit-save)

States a lot can be in (our names): **L** loaded and settled; **B** born (never loaded, empty vector, manifest row); **P** page-in done
natively, managed check pending (twins, world-start replay, data-object sweep, kept spawns); **S** sliced page-in in flight (docs/384);
**D** sliced re-cloud drop in flight (docs/370 §114); **R** re-clouded (page file, empty vector); **F** deferred save-load lot (defer
list, docs/370 §10.2); **K** keep row (partly loaded, docs/370 §56). Non-lot state: parked catch-up alarms (§54.10), parked far Sims
and lots (docs/353), queued re-cloud jobs.

### 1.1 Game save (menu Save / Save As, autosave, Edit Town prompt, save-and-quit, move world, Passport, NRaas Saver)

| # | Step | EA method / address | Touches | Clouding states it can meet |
|---|---|---|---|---|
| G1 | Entry, async: queue `SaveGameTask`, return | `OptionsModel.SaveGame` (OptionsModel.cs:513-517, :933-941) | `mSaveInProgress` | any; our steps keep running until the task runs [verified] |
| G2 | Our prefix | `DisposeSaveHook.SaveHook` on `OptionsModel.SaveGame(bool,bool,bool)` (DisposeSpread.cs:183) | `RecloudSavePageIn`: `RcSliceFlushAny("save")`, then page-in of changed **R** lots with check passes that **yield** | D, R, P [verified, our code] |
| G3 | Gates, dialogs, pause lock, **`Simulator.Sleep(0)`**, second gate (can still cancel) | `SaveGameSynchronous` (OptionsModel.cs:944, :1047-1054) | game speed | any: a sim step runs here, so `CbStep` / `RcStep` / `ScStep` may start work unless held [verified yield; hold coverage inferred, §805] |
| G4 | Thumbnails for the active lot and household | OptionsModel.cs:1090-1091 | renderer, the active lot | household lot only, never clouded (docs/370 §167) [verified names; lot choice inferred] |
| G5 | Static forwarder, `bIsTravelling = HasTravelData or MovingWorldName != null` | `LoadSaveManager.SaveGame` (OptionsModel.cs:1109; SimIFace LoadSaveManager.cs:175) | - | our `CbSaveHook.SaveGameHook` runs here (CloudedBorn.cs:1558) [verified] |
| G6 | Script call, one native call site | `LoadSaveManager_SaveGame_Impl` `0x742A50` -> `0x742A95` -> `0xAB1030` (ts3native `SaveGameHook`, savewrite.cpp:395) | - | our `ClSavePre` (clouded.cpp:1921): `CoDrain`, `ClSlFlush`, `RkSavePre`, `ClOutAbortImpl`, imposter byte `lot+0xBA` [verified] |
| G7 | Paths, working copy `CurrentGame.sims3`, package open | `0xAB10DB`, `0xAB10F6`, header writer `0xAAC110` | files | - |
| G8 | World write: world resources, then **every lot in the world's lot vector** | `World_Save 0xC6D460` -> per lot `0xAB49C0` -> `Lot_Save 0xACB8A0` (imposter rebuild, SpeedTree merge `0x95EC10`, docs/370 §120) | lot headers, layers, routing footprints | B / R write a lot with 0 objects (W2); **P** writes twins / data objects still on the lot (S3); **S** / **D** write a partial vector [verified writer; partial-vector outcome inferred] |
| G9 | Per lot, when `lot+0x75`: `SaveObjectGroup(lotId)` -> `ObjectGroupSaving` (`LotManager.LoadSaveManager_ObjectGroupSaving` LotManager.cs:967 = `Lot.AttachSaveGroup`; Camera.cs:1323) -> group `PreSave` (running task stacks via `SaveObjectStack`) | ScriptCore LoadSaveManager.cs:427 | the lot's script group, task stacks | a task suspended inside one of our waits is saved as a stack [verified call; our-task exposure inferred] |
| G10 | Per object of the **lot's own vector** `lot+0x14..+0x18`: `SaveObject(id)` -> writer `AddObject(proxy.Target)`; record `0x939220`, script component `0x94F280` | `Lot_SaveObjectGroup 0xC6F520`; LoadSaveManager.cs:404 | each native object; a failed record rolls the managed writer back | an object not in the vector (born skip, destroyed by a drop) is never a root (docs/370 §53.1 W1) [verified] |
| G11 | World lot, then script state sections | `0x937100` | global objects | stray objects on no lot (docs/370 §156) |
| G12 | `EndSaveObjects`: task states, then `PersistWriter.End` serializes roots **and every object first reached through a field**, breadth-first; `IPersistPreSave.PersistPreSave` per new object; `AlarmManager.Write` inside | LoadSaveManager.cs:446; PersistWriter.cs:49-110, :447-490 | the whole managed graph | a managed object of a clouded lot that is still referenced (e.g. by a Sim, a role, an alarm) is written as a plain record with no native object [inferred, §806] |
| G13 | Routing world save, post listeners, package commit and close | `0xAAC110` tail, `0xAB12C1`, `0xAB12FD` | DBPF | - |
| G14 | Backup of the old save, copy of the working copy, flush, `1a5tf1l3.dat` | `0xAB134E`, `0xAB1363`, `0xAB1410` | files | - |
| G15 | Our post: `ClSavePost(r)` (manifest `ClManifestWrite`, defer list `ClDeferWrite`, imposter byte back), then managed `ScAfterSave` (post-save re-cloud queue), then `DisposeSaveHook` tail | clouded.cpp:2010; CloudedSaveAll.cs:83 | sidecar files | rows must describe what G8-G12 wrote [verified order] |
| G16 | Result switch, `SetSaveGameMetadata`, challenge save, speed restore | OptionsModel.cs:1112-1150 | UI | - |

### 1.2 Travel and edit-other-town saves

| # | Step | EA method | Notes |
|---|---|---|---|
| T1 | Start vacation: traveller relationships, buffs, stash; travellers `SetObjectToReset`; **`Sleep(0)`**; `SaveTravel` | `GameStates.SwitchWorlds` (GameStates.cs:1580, :1636-1643) | no `OptionsModel` path, so G2 never runs (docs/370 §205) [verified] |
| T2 | End vacation: `Bin.ExportHouseholdForTravel`, `MoveToPreviousTravelerHousehold`, every Sim living in the world whose `LotHome != LotCurrent` gets `SetToResetAndSendHome`; **`Sleep(0)`**; `SaveTravel` | GameStates.cs:1666-1678 | resets are deferred; a non-household Sim may be sent toward a B / R home lot during the yield [inferred, §807] |
| T3 | Edit other town | `EditOtherTownSwitchWorlds` (GameStates.cs:1736, :1782-1785) | same shape |
| T4 | `SaveTravel` -> same `0x742A50` with `isTravelSave` true; body stops after the package commit (`0xAB1319`) | ScriptCore LoadSaveManager.cs:131 | result never read by EA: a travel save **cannot be refused** (docs/353 §1.3) [verified] |

The travel save writes the same world as G8-G12; it becomes the world's `.nhd` at the next game save (docs/353), so its rows matter as much.

### 1.3 Quit

Save-and-quit is G1-G16 and then `TransitionToLeaveInWorld` only if the save returned true; the quit cancels (`CbWorldQuit`,
`RcWorldQuit`, `ClQuitImpl`) run later from `World.OnWorldQuit`. No quit path cancels before a save [verified, docs/51 §790].
Quit without save: no write, only the cancels (docs/370 §205).

### 1.4 Load counterpart

| # | Step | World-file load (new game, first visit) | Save load | Our hooks |
|---|---|---|---|---|
| L1 | Lot records read | world mode (script flag +0x42 = 0), script index -1, records get fresh logic (`0x9501B0`) | save mode, records bind to the OBJS stream (`0x94FCE0`) | born skip at create site `0xC71067`, manifest read (native), defer list read and reader hold (save load) |
| L2 | Script stream | none | `BeginLoadObjects` -> `BindLoadedObject` per object -> group pre / post load -> `EndLoadObjects` -> `ExecutePostLoads` (`IPersistPostLoad`) (LoadSaveManager.cs:236-381; PersistReader.cs:109) | - |
| L3 | Per object | `GameObject.Init`: `OnCreation` | `GameObject.Init`: routing-reference prune, `OnLoad` (GameObject.cs:6157) | - |
| L4 | Both | `PlaceObjectOnLot` when `AddToLot`, then `OnStartup` and component `OnLoad` / `OnStartup` (GameObject.cs:6162-6180) | same | - |
| L5 | World loaded event | `ToInWorldState.OnWorldLoadFinished` only queues the scene task | same | `CbWorldLoaded` only flags the mark (docs/370 §28) |
| L6 | `InWorldState.Startup` -> `PostWorldInitializers` in fixed order: `WorldBuilderData.StartupBegin` first, `LotManager.PostWorldLoad`, services, `CleanupObjectsNotOnLot`, `PostWorldLoadDeleteInvalidObjects`, spawner placement, tombs, ..., `StartupComplete` near the end (V-660-13) | world-builder data replaced and later destroyed | same list | `WbCompleteHook`: data-object snapshot (§214), EA's body, then `CbMark` |
| L7 | Travel arrival: `LiveModeState.Startup` -> `OnArrivalAtVacationWorld` -> `LocateHomeAndPlaceSimsAtVacationWorld`; `ActiveHousehold` set after the mark | - | - | `MarkHomeGate` (docs/370 §167) |

The load side has one rule that mirrors the save: **every sidecar row is read before L2 and applied after L6** (rows for B / F lots page in
from the world file, then replay L6's per-lot steps). The bugs of §213/§214 and §28 were reads taken at the wrong point of L6, not save bugs.

## 2. Past save symptoms by step

| Symptom (docs/370) | Step | Kind | Status |
|---|---|---|---|
| §53 S3: save mid page-in wrote twins / data objects | G8-G10 with a **P** lot | half state | verified (code), fixed by `CbSaveFlush` |
| §53 S2: older save found no manifest | G15 commit / prune | sidecar | verified, fixed (never prune) |
| §53 S4 / §53.1: mod-off load of a save with out lots: lots empty | G8 writes B / R lots with 0 objects | design | verified (W1-W4); option A = save-complete (§67) |
| §53 S7, §205: re-cloud step / slice ran in a save yield; travel save skipped G2 | G2 yields, G3 `Sleep(0)`, T1-T3 `Sleep(0)` | yield | verified (static), fixed piecemeal (`sRcSaving`, travel flush) |
| §73: plants saved with `PlantDef` null after a re-cloud page-in, deleted at reload | G12 serializes the null field; L3 `OnLoad` deletes | half state (page restore) | verified static; root of the null open |
| §86: refused save page-in kept its page census | G2 / §67 page-in vs G15 row | sidecar | verified (log + code) |
| §91, §202: kept spawn (weather stone) written, read as extra at reload | G10 root added by a spawn made during settle | settle not at fixpoint | verified (log + code) |
| §93: data object settled after the replay, saved, gone at reload | G10 on a P lot, L6 destroys | half state | partly inferred |
| §107 / §120: Bridgeport tree twin lost (SpeedTree merge at `Lot_Save`) | G8 | EA writer rule | verified static |
| b2 1208: manifest clock older than the write | G15 row name vs write time | sidecar moment | verified (code), fixed by `CbSaveClock` |
| §54.10: parked catch-up alarm written | G12 (`AlarmManager.Write`) | in-flight state | verified (code), fixed by `CxDrainAll` |
| §156: save-side strays on no lot | G11 | EA rule | verified (log) |
| §167: `bIsTravelling` true for every save on a travel world | G5 argument | classification | verified, fixed (`TransitionSave`) |
| §189, §208: deferred lot bound no rows / read 0 objects at the save load | L1 / L2 bind of an F row | load side | §189 verified, §208 cause open |
| §207: keep branch saved the live pose, not the page-out pose | G2 keep branch vs pending check | sidecar moment | verified (log order) |
| §212: defer list staged before the save-complete page-in | `CslSaveStep` before `ScPageInAll` inside G5 | sidecar moment | verified (log + code), fixed by `CslStageStep` |
| §212 scholar rock missing after reload | G10 / G12, unknown | open | inferred (§798) |
| §203: page-in inside EA's native lot event | not a save step (arrival) | context | verified; shows why the barrier must not page in from callbacks |

Pattern: most fixed rows are "the row or the flush happened at a different moment than the write" (b2, §86, §207, §212), "background work
ran in a yield" (§53 S7, §205) or "a lot was half-done at the write" (§53 S3, §73, §91, §93, §202). Only §107/§120 and §156 are rules of
EA's writer itself.

## 3. One design: the save barrier

### 3.1 Where

Only the two static forwarders (`LoadSaveManager.SaveGame`, `SaveTravel`; CloudedBorn.cs:335-336). Every game and travel save passes
them and both may yield (they run inside the saving task: `SaveGameSynchronous` and `SwitchWorlds` already call `Sleep` before them)
[verified]. The `OptionsModel.SaveGame` prefix (G2) keeps its non-clouding work (dispose spread, far flushes, outfits) but **loses every
clouding call**; it only sets the freeze early (`SaveFreeze("options")`) so the G3 yield starts nothing new. The NRaas
`LoadSaveManagerEx` bypass (docs/353 §1.2) stays covered because the forwarders sit above the instance method.

### 3.2 Steps

1. **Freeze.** One flag `sSaveBarrier` replaces `sCbSaving`, `sRcSaving`, `sCbFreezeChecks`-for-saves and the reliance on
   `SaveGameInProgress`. Every step that can start a transition reads it: `CbStep` (born page-in), `RcStep` / `ScStep` (re-cloud),
   `SpiStep` (sliced page-in start), `CslStep` (deferred lots), catch-up scheduling, far parking. Frozen = no new page-out, no new
   page-in **start** except the barrier's own.
2. **Settle (fixpoint, bounded).** Loop until a pass changes nothing (cap 4 passes; travel: forced, never waits for frames):
   a. finish in-flight transitions: **D** -> `RcSliceFlushAny`; **S** -> `SpiFlushAll`; native slice and open page-out stay native's net;
   b. page in per policy (§3.3) in one list built from the native set: **F** lots always (no lot stays deferred into a save), **R** and
      **B** lots in save-complete mode only, changed **R** lots always (re-cloud D3);
   c. drain checks: `CbSaveFlush` (replay, twins, data-object sweep, late kills, kept spawns);
   d. drain catch-up (`CxDrainAll`) and far flushes.
   A pass that made a new object on a lot (kept spawn, stone, catch-up spawn) runs again, so §91/§202-type roots are settled before
   the snapshot. Cap reached: log `save-barrier: not settled passes=4 left=..` and continue (a save is never blocked; a travel save
   cannot be).
3. **Snapshot.** From the settled state, in one function: `CbClock` (manifest name), manifest rows (B / R lots still out, foreign flag
   by count), defer-list rows (`CslStage`), re-cloud keep census and pose (page-out values, §207), save-complete list. Staged, not
   written.
4. **Write.** `SaveGameOrig` / `SaveTravelOrig`. Native `ClSavePre` keeps `RkSavePre` and the imposter byte (both belong at the native
   edge) and turns `ClSlFlush` / `ClOutAbortImpl` into asserts: if either does work, log `save-barrier: native net fired` (a barrier
   bug, counter).
5. **Commit and thaw.** `ClSavePost(r)` writes the staged rows only for `r == 0` (as today). Managed: re-cloud queue of the lots the
   barrier paged in (save-complete mode, game saves only), then clear `sSaveBarrier`. Travel: no re-cloud (the world is leaving), the
   flag stays set until `World.OnWorldQuit` so nothing starts during the switch.

### 3.3 Policy (one switch decides, not the order of hooks)

- `kCloudedSaveComplete` off: **manifest mode**. Out lots stay out; rows say so. Mod-off load stays unsafe (§53 S4), as today.
- on: **complete mode**. Every out lot pages in in 3.2b, rows list 0 lots, the save is mod-off safe; re-cloud after.
- Either way F lots page in, P/S/D lots settle, and every row comes from step 3.

### 3.4 What goes away

| Today | In the barrier |
|---|---|
| `RecloudSavePageIn` in `DisposeSaveHook` (G2) and its own `sRcSaving` | 3.2a + 3.2b |
| `CslSaveStep` / `CslBeforeSave` page-ins and the separate `CslStageStep` | 3.2b + 3.3 |
| `ScPageInAll` before the flush, `ScAfterSave` after | 3.2b, 3.2.5 |
| `CbSaveFlush`, `CxDrainAll`, `RcSliceFlushAny("travel")` called one by one in two hook bodies | 3.2a, 3.2c, 3.2d (one loop for both kinds) |
| `CbSaveClock` | 3.3 snapshot |
| `sCbSaving`, `sRcSaving`, save use of `sCbFreezeChecks` | `sSaveBarrier` |
| native `ClSlFlush` / `ClOutAbortImpl` as fixes | asserts (stay as nets) |

Stays: `TransitionSave` (G5 classification), `RkSavePre`, imposter byte, manifest / defer formats, `ClReloadTakes`, the load-side
rules of §1.4, harness ops (`savecomplete-hold` etc. become barrier ops).

### 3.5 Household exemption

The barrier pages in and finishes transitions; it never pages out, de-sims, teleports, skips or caps anything, so household and
selected Sims see vanilla state (a paged-in lot is the vanilla lot). The only page-outs are the post-save re-clouds, which go through
`RcOut` and `RecloudDecide` (household home / property / near, selected Sim near, unknown scope refuse). Household lots are never B or R
(`MarkHomeGate`, `Held`, docs/370 §167), so they are never in the barrier's lists. Travel (T2): household Sims are exported before the
save; non-household Sims sent home are §807.

### 3.6 Risks

- **Save time** in complete mode: every out lot's page-in plus checks before each save (docs/370 §67 cost, not measured).
- **Fixpoint may not settle** (a spawner that always spawns): bounded passes, then write with a log line; the rows still match the
  write because the snapshot follows the last pass.
- **Yields inside the barrier** (check passes need a simulate step): everything that could start work is frozen, but EA's own tasks
  still run in those yields (Sim interactions, alarms). They are vanilla behaviour during G3's yield too [inferred].
- **Travel save cannot be refused**: forced settle only; a half-settled lot there is logged, never waited for.
- **EA 1.69**: managed side is the same code; native addresses come from `TS3A()`; the forwarder hook shape must pass `Fixes.Patch`
  on both builds (it does today).
- Migration: one switch at a time is not possible (the order is the fix); ship behind the existing switches, compare with the
  save matrix (memory `save-change-test-matrix`) before any default change.

### 3.7 Far Sims on clouded homes (1208y save keep, `feature/far-clouding-1208y-1211`)

What the branch changed [verified, code on dev `feature/far-clouding-1208y-1211`, commit 45e4aa05c; docs/51 §803]: the docs/353 far save flush
(FS-16: rebuild every taken far Sim before EA writes) no longer rebuilds **clouding takes** (`sUhNoPh`, no placeholder) on the save and
travel paths. `Ft4Flush(save, savePath)` passes them as a keep set to `FarSimT4Core.Flush` when `unloaddesimfarsave` is on (default on,
inert while the far gate is closed); they stay held after the save (counter 6248, line `farsimt4: N clouding take(s) kept held`). Reason
given there: a rebuild would stand the Sim on its clouded lot and page that lot in on the save's frame. The save flush runs from
`FpSaveFlush` in the `OptionsModel.SaveGame` prefix (G2, FarSimPark.cs:355 on that branch); travel goes through `FslTravel` ->
`FpUnparkAll(true)` (FarSimLive.cs:100-104), which is not inside `SaveTravelHook` [verified call sites; the travel caller's place in
`SwitchWorlds` not traced here].

In the barrier this is the far part of step 3.2d with one rule: **a held far take follows its home lot's policy.**
- Manifest mode: the home stays out, the take stays held, the Sim description is saved without a Sim; the residents come back when the
  home pages in through EA's resident path (docs/51 I-803-1, inferred, not run). This equals the 1208y keep.
- Complete mode: the home pages in during 3.2b, so the keep reason is gone; the take is reinstated (the existing desim reinstate) in the
  same settle pass, after its home's check drained, so the save holds the vanilla Sim. Without this, complete mode would write a paged-in
  home with its NPC residents missing.
- The keep set must come from the barrier's lot lists (3.2b), not from `sUhNoPh` alone, and the travel path must run inside the
  forwarder like every other flush (today it runs before `SaveTravel` in a separate hook, with a `Sleep(0)` after it: T1/T2).
- Household: takes are never household, selected or unknown-scope Sims (the far gate refuses them), so the rule cannot touch them.
- Open: I-803-1 (residents back at page-in) and I-803-3 (travel keep) are unproven; the barrier inherits them.

## 4. Open questions

1. §806: does `PersistWriter.End` write a managed object of a clouded lot (still referenced by a Sim, role or alarm) as a record with
   no native object, and what does L2 do with it? A save of a world with R lots and a harness object diff after reload would show it.
2. §807: T2's `SetToResetAndSendHome` for non-household Sims whose home is B / R: where do they end up across the travel save?
3. §212 scholar rock (§798): written under another lot or not written.
4. §208: why a deferred re-clouded vacant home reads 0 objects at the save load.
5. Does any EA `ObjectGroupSaving` / `PreSave` / `IPersistPreSave` handler (G9, G12) read lot objects of **other** lots (it would see
   B / R lots empty)? Only `Lot.AttachSaveGroup` and the camera handler were read here.
6. Does `ThumbnailManager.GenerateLotThumbnailsForGroup` (G4) ever take a non-household lot (Edit Town save)?
7. §3.7: where `FslTravel` runs relative to T1/T2's `Sleep(0)`, and whether a held take's home can be paged in by anything else in the
   save window (docs/51 I-803-2).
