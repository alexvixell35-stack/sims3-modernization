# 413. Clouding keep rows vs EA's world-builder data lifecycle (static RE, 2026-12-11)

**Status 2026-12-11:** §4 built as docs/370 §219 (`feature/clouded-identity-keep-1211`, set `clouded-identity-keep-1211-ea169`, NOT RUN). §213 / §214 / §209 stores are removed, and §211 collision twins run on plain rows only. Open-question 2 answered: `FindById` was already called at this hook site (§57 `RkBefore`). Open-question 4: the EA map row is 0x939920 (generated map, not byte-checked).

Static only (decompiled Steam 1.67 scripts, kept local; our sources; docs/370; NRaas initializer list copy). No game run, no code change.
Goal: one keep-row design from how EA really loads world-builder data, instead of the docs/370 §209-§214 patch stack.
Paths below: `GS/` = decompiled `Sims3GameplaySystems/` (local only, not in git), line numbers of the 1.67 decompile.
Ledger: docs/51 §971.

## 1. Lifecycle (first load of a world: new game or first vacation visit)

| # | Step | EA method (file:line) / native address | Creates / destroys / reads | Clouding state it meets |
|---|---|---|---|---|
| 1 | World file layer load | record loop 0xC70320, `ObjectService_CreateFromStream` 0x939B60 called once at 0xC71067; placeholder flag 0x93A184 / 0x93A18B; tail 0xC71206 -> `DestroyById` 0x939420 [verified, docs/370 §56.1 N1-N3] | Creates every lot object. Keep row (`CL_KEEPS`): records whose id is on the cloud list are flagged and destroyed by EA's tail; every other record loads (fail-safe) [verified, `native/ts3native/clouded.cpp` §56 comment] | Plain born row: no record loads. Keep row: kept objects **and every record the mark never listed** load, the world-builder data object included |
| 2 | `OnStartup` per object | `WorldBuilderDataObject.OnStartup` GS/Sims3.Gameplay.WorldBuilderUtil/WorldBuilderData.cs:47 | Data object deserializes its tunable blob into `WorldBuilderData`, links itself [verified] | Only loaded records |
| 3 | `StartupBegin` (first post-world initializer) | WorldBuilderData.cs:232; order: NRaas `OriginalPostWorldInitializers.xml` line 21 [verified, community copy, V-660-13] | Destroys empty data objects; on a lot with more than one, destroys all; `ReplaceWithCorrectInstanceIfNecessary` (:67) makes a new data object (new id) for an old resource key; sets mode Read [verified] | Data object of a clouded lot absent; on a keep row present |
| 4 | Lot / Sim initializers | `LotManager.PostWorldLoad` (xml 29), `Urnstone.HandleWorldBuilderDeaths` (113), `LotManager.CleanupObjectsNotOnLot` (118) | Urnstone: world-builder deaths of Sims (docs/370 §199); cleanup destroys objects off their lot | Clouded lots have no objects; §86 replays the cleanup per page-in |
| 5 | Data-keyed readers | `DonatableComponent.LoadAllWorldBuilderData` GS/.../DonatableComponent.cs:577, `TreasureComponent.LoadAllWorldBuilderData` TreasureComponent.cs:1210, `TombObjectData.LoadWorldBuilderData` (roots, TombObjectData.cs:1990), `TombRoomManager.PostWorldStartup`, `AdventureComponent` keys (AdventureComponent.cs:62, only when `HasData`); xml 131-135 | Keys are enumerated over **every** data object in the world (`GetAllAttributes` / `GetAllRoots` WorldBuilderData.cs:462/477), keyed by the **reader object's id**; each value is read through the data object **on the reader's own lot** (`GetWorldBuilderDataObject` :388 -> `SafeGetOnLot` :78, `LotCurrent == lot`, resource key checked) [verified] | A reader whose lot has no data object reads nothing: Treasure keys stay empty, Donatable types empty, tomb links unset |
| 6 | Spawners / treasure | `ObjectSpawner.CheckAllObjectSpawnersPlacement` (141), `TreasureSpawnPoint.PostWorldInit` (155, new game only, TreasureSpawnPoint.cs:245), `ObjectSpawner.PostWorldInit` (156) | Treasure spawn points pair with treasure already at their spot | Clouded lots: nothing to pair |
| 7 | Late lot readers | `SeasonalLotMarker.PostWorldLoad` (232), `CharacterImportOnGameLoad` (249) | | |
| 8 | `StartupComplete` (last) | WorldBuilderData.cs:260, xml 261; our hook `WbCompleteHook` `mods/ts3fixes/src/CloudedBorn.cs:2672` | If `HasData`: `LoadWorldBuilderData` on every `IHasWorldBuilderData` (~54 classes: doors, stairs, pools, lights, bars, front desks, tomb objects, urnstones ...); then mode None, caches cleared, **every data object destroyed**, then `PostLoadWorldBuilderData` (FloorSwitch.cs:329 subscribes) [verified] | Our hook: `HasData` flag, §214 snapshot, then EA's body, then `CbTombWorldStart`, `CbAdvKeysSeed`, load snap, **`CbMark` last** (after the destroy) [verified] |
| 9 | Play | `GetWorldBuilderDataObject` returns null once mode is None (:391-395) [verified] | Any later reader reads nothing | Our replay reopens the window per lot (`CbWorldBuilderReplay`, `CloudedReplay.cs:576-664`: StartupBegin's per-lot steps, mode Read, keyed readers for this lot, `LoadWorldBuilderData` on this lot's readers, PostLoad, destroy) |
| 10 | Travel arrival | `TreasureSpawnPoint.OnTravelComplete` TreasureSpawnPoint.cs:229 -> `SpawnTreasure` (:425) for every spawn point in the world | Rolls treasure from the point's `TreasureComponent` keys (step 5); returns at once when `mSpawnedTreasure != null` [verified] | Clouded spawn points absent; our tomb-treasure replay calls it at page-in |
| 11 | Native page-in | `ClPageInBody` / `ClPageInPrep` `clouded.cpp` ~1625-1680; keep rows `ClLayerRun(.., 2, ..)` | Cloud-list records created with their ids. Keep row: a record **not** on the cloud list is created with id (0,0) and flagged, so EA's tail destroys it as a twin (a live id would make 0x939B60 return early and desync the stream, §56.1 N4 [verified 0x9399F0]) | Every off-list record is treated as live, whether EA destroyed it at step 3/4/8 or not |
| 12 | Save / save-load | | No data object survives step 8, so saves hold none; a save-load has `HasData` false and step 5/8 readers return early or read nothing [verified, I-660-52]. Treasure keys (`mRegularTreasureInfoKey`, `mOneTimeTreasureInfoKey`, TreasureComponent.cs:1090) and `mSpawnedTreasure` (TreasureSpawnPoint.cs:154) are not `Persistable(false)`, so they ride in the save [verified fields; save semantics inferred] | World-builder data matters only for a lot whose **first** world load was clouded |

## 2. Needed objects per EA system while a lot is clouded (from EA code)

| EA system (runs while clouded) | Needs live on the lot | Evidence |
|---|---|---|
| Careers / rabbit-hole lookups | `RabbitHole` (+ proxy position) **and its door jigs**: `RabbitHole.DeriveAndSetupDoors` (GS/Sims3.Gameplay.Abstracts/RabbitHole.cs:4810, jigs created at :4834 / :4867 as slot footprints, fresh ids) runs only from `OnCreation` (:4684), `OnLoad` (:4699) and `ImportContent` (:4725); combo parts are made out of the world by `AddComboPiece` | §56.1 M1, M2 [verified]; jig callers [verified, this doc] |
| Role givers (`FillRoleGiverObjects`, community lots only) | `IRoleGiver` objects; Piano, BarAdvanced / BarProfessional, ShowStage, VelvetRopes, PoolBar also read named lot neighbours | §56.1 M4, M5, M7 [verified; registers group inferred] |
| Seasonal lot marker | `SeasonalLotMarker` (world-start reader) | §56.1 M6 [verified] |
| World-builder data | **Nothing while clouded.** Needed only inside the read window: at step 8 for kept readers, at the page-in replay for the rest. Identity irrelevant: lookup is by lot, values keyed by reader ids | WorldBuilderData.cs:78/388/462 [verified] |
| Treasure / tomb / adventure / donatable | Nothing while clouded (all their readers run at world start or arrival, both replayed per page-in); at the replay they need the lot's data object **and** the readers at their world-file ids | steps 5, 8, 10 [verified]; ids: §65 stable ids |

So the keep set derived from code is rabbit holes + role givers + `SeasonalLotMarker` + their parent / child links, i.e. today's `CloudedCore.KeepPlan`. The data object is not a "kept" object: it is world-start input that EA throws away.

## 3. Past keep / tomb symptoms mapped to the step

| docs/370 | Symptom | Step | Status |
|---|---|---|---|
| §16 | save-load tomb rooms | 12 (no data on save-load; saved manager stands) | verified (I-660-52) |
| §20 / §22 | kept line needs a forced spawn; native-only kept object | 1 (kept records), 11 | verified (log) |
| §30 | replayed data objects read as extra; kept Stairs twins | 9 (replay's data objects), 11 (twin) | verified |
| §41.9 / §41.11 | data objects left on paged lots; keyed readers skipped when other lots' objects were live | 5 (keys over every data object), 9 | verified |
| §56 | keep rows | 1, 11 | design |
| §70 / §77 | tomb lots and tomb marker held | 5, 8 (tomb readers + PostLoad) | verified (static) |
| §86 | `CleanupObjectsNotOnLot` at page-in | 4 | verified |
| §91 / §209 | kept spawn or kept originals counted as spawns | 1 vs 11 (no record of which live objects are originals) | verified (§209 code + log) |
| §141 | junkyard re-cloud: world-builder step destroyed the page's data object | 3 (`DestroyIfEmpty`) replayed on a re-cloud page | verified |
| §146 | the world file's own data object counted before world start | 1-3 (data object live only before step 8) | verified |
| §165 / §170 / §180 / §186 / §192 | tomb treasure kept, re-rolled, twins by class | 10 (`SpawnTreasure` once per point, `mSpawnedTreasure`) | verified |
| §199 | urnstone world-builder deaths | 4 | verified |
| §202 | kept stone stands in for the marked one | 11 (a live kept object vs a record) | verified |
| §210 | negative kept count (count - cloud) | 11, prep (kept derived, not known) | verified |
| §211 | doors loaded twice, id collision | 1 (loaded by a reader the mark cannot see) + 11 | verified (log); loader inferred |
| §211 tomb `made=0` | treasure came back with the layer | 10 (`mSpawnedTreasure` set) | verified |
| §213 / §214 | Nectary readers `objects=0`, `made=0` of 70, ~190 objects never made | 1 (data object record off the list, loads as kept) -> 8 (EA destroys it) -> 11 (page-in copy destroyed as a twin) -> 9 (replay finds no data object) -> 5/10 read nothing | chain verified per step in code; end to end inferred (docs/51 §971 b) |

## 4. One keep-row design: live-id twin rule

**Rule (native, page-in of a `CL_KEEPS` row).** For a record not on the cloud list, ask `FindById` 0x939560 (already used by the binding drains, §56.1 N5) whether its id is live. Live: today's path (id (0,0), flagged, EA's tail destroys the twin). Not live: create it with its own id, like a cloud-list record. Native writes the ids it found live (the row's kept originals) to the existing ops channel.

Why it matches EA: steps 3, 4 and 8 destroy some loaded records (data objects always, empty or duplicate ones, cleanup victims). The page-in replay (step 9) reruns those same steps for the lot, so whatever they destroyed must be present again before it, and with its world-file id. The twin decision becomes a fact read at page-in, not a guess made at the mark.

**Goes away**
- §213 `KeepCloudWbd` and §214 `CbWbdSnapTake` / `sCbWbdSnap` (no data-object id needs to be on any list; the §214 open question about replacement ids disappears). **Refuted 2026-12-11, snapshot back (docs/370 §219.7):** the live-id rule brings the data object back, not its data. A record off the cloud list loads at the world load, EA uses it up at `StartupComplete`, and the page-in copy is empty (France and China: tomb `made=0`; with the snapshot Nectary `made=67`).
- §209 `KeepRowOriginal` and `sCbMarkKeepNat`, including its reload shortcut: originals = native's live-id list, exact in every session.
- §211 `CiDropCollisionTwins` for keep rows (a live id is never created again, so no collision); it stays for plain born rows if those still hit it.
- §210 `ClKeptOf` clamp stays only as the pre-check; `kept` for the census becomes the native live count.

**Door jigs (Steam `feature/far-clouding-1208y-1211`, commit a9466e12f; 61facb904 is its PLAN/handoff commit).** Jigs are script-made by the kept rabbit hole at its load (fresh ids, never world-file records: a world-file jig destroys itself, §56.1 M2), so no page-in can bring them back and the kept hole does not run `OnLoad` again. Keeping them with their hole (`CbKeepKind`: `RabbitHole`, `RabbitHoleDoorJig`, `IRoleGiver`) is the EA-correct rule and fits this design unchanged: the live-id rule acts only on world-file records, jigs are live kept objects in the native live list like their hole. Generalised: the keep set is a kept object plus every object its own load creates (jigs; combo parts are out of the world and off the lot query). [verified, code of both branches; the Steam 1208x 14/14 `missing RabbitHoleDoorJig` is their log, not re-read here]

**Stays**: §41.9 / §93 data-object sweep after the replay (vanilla has none after step 8), §141 re-cloud page rule, §192 tomb-treasure kept ids, §86 cleanup replay, household and scope gates.

**Household exemption.** Keep rows are community lots without a household; `CloudedCore.Decide` refuses household, active, selected-near and unknown-scope lots before any mark or page-in, and the lot query excludes Sims. The rule changes only which world-file records a born community lot gets back; no Sim, no household lot, no save field is touched.

**Risks**
- Records EA destroyed at world start for a reason the replay does not rerun (for example `IDeletedIfOutOfWorldOnLoad` toys, docs/370 §86-§91) come back. The post-page-in census (vanilla count) fails closed as `extra`; each such class gets its replay step. Ship behind `[Clouded] KeepObjects` (already default 0).
- `FindById` on the sim thread inside the layer load: same thread and lock context as the existing create site (sim thread, inside a lot load); one lookup per off-list record.
- The replay reruns `LoadWorldBuilderData` on kept readers too (CloudedReplay.cs:642-648); idempotent for the readers checked (`SpawnTreasure` returns on `mSpawnedTreasure`), not proven for all ~54 classes (FloorSwitch `ActivateSwitch` via PostLoad not checked).
- Save path untouched (data objects are never saved), so no save-matrix run is needed for the rule itself.

## 5. Open questions
- Which reader loads the §211 doors before the page-in (they were on the cloud list). The live-id rule makes it harmless; the cause stays open.
- Whether `FindById` 0x939560 is safe to call from the 0xC71067 hook before the create (same service object assumed) [inferred].
- Kept-reader idempotence for all `IHasWorldBuilderData` classes on keep rows; list them from the keep plan per world (offline `tools/clouded-world-scan.ts`).
- EA 1.69: addresses above are Steam 1.67; the EA build needs its own map of 0x939B60 / 0x939560 / 0xC71067.
