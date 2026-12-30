# 924. WeatherStone: full lifecycle and one design for clouding (2026-12-11, static RE, no game run)

Status 2026-12-11: §4 built on `feature/clouded-stone-pin-1211` (docs/370 §215), NOT RUN; native row scan not built (no pre-skip reader, docs/51 §988).
Status update 2026-12-11 (Rodney): §4 whole-lot pin replaced by a keep row (docs/414, docs/370 §215.1): the stone stays live in place, the rest of its lot clouds; the pin stays only as the fallback (busy, exempt, switch off) and for re-cloud (gap K3). NOT RUN.

Scope: EA's Seasons/Supernatural weather stone (`Sims3.Gameplay.Objects.Environment.WeatherStone`, Sims3GameplayObjects) and how
every clouding symptom so far (docs/370 §17, §33, §63, §90, §91, §104, §186/§188, §194, §202, §202.2, §205) follows from it.
Source: decompiled script DLLs in `game-copy/decompiled` (local only; Steam 1.67 set, the class is managed so EA 1.69 is assumed the
same [inferred, not diffed]). File:line refs are to that local tree: `WS` = `Sims3GameplayObjects/Sims3.Gameplay.Objects.Environment/WeatherStone.cs`.
Markers: [V] read in the decompiled code, [I] inferred.

## 1. Lifecycle

### 1.1 Singleton and persistence (corrects docs/370 §17.4, §33, §91, docs/404 O14)

- `sInstance` (`WS:648`) carries `[PersistableStatic(false)]` [V]. `PersistStatic` (SimIFace `PersistStatic.cs`) is attached to the global
  object group (`ObjectGroupCreated`, `:147`); on load `Read` (`:21`) restores each such static with `persistReader.ReadReference()` and
  `FieldInfo.SetValue` [V]. The `false` argument is `LoadFromMainMenuOnly = false` (`PersistableStaticAttribute.cs:17`), so the field is
  restored on every load, in-game loads and travel returns included (`IsFieldSerializable`, `:155`) [V].
- **So vanilla rebinds `sInstance` to the saved stone at load. The claim "`sInstance` is set only by `TrySpawnWeatherStone`, never on
  load" (docs/370 §17.4, repeated in §33, §91, docs/404 O14 and the `kWeatherStoneBind` design) is wrong.** There is no vanilla
  duplicate-stone-after-load bug of that shape [V for the mechanism; no vanilla save was counted].
- The stone object itself is an ordinary world object on whatever lot `FindGoodLocation` put it on; it is saved with the world/lot
  objects like any other object [I: standard object persistence; docs/370 §202 found one in a `Rivervue.sims3` save, none in world files].
- `ExportContent` / `ImportContent` return false (`WS:948-956`) [V]: the stone never travels with a lot export or the library.
- When the referenced stone object is not created at load (our born-lot skip), `ReadReference` yields null and `sInstance` stays null
  [I: what `ReadReference` returns for an object id whose object was never instantiated is native; not traced].

### 1.2 Creation: `TrySpawnWeatherStone` (`WS:796`)

Callers [V]: only by reflection through `Responder.TrySpawnWeatherStone` (Sims3GameplaySystems `Responder.cs:482`, `Delegate.CreateDelegate`
by name), which is called from:
- `LiveModeState.Startup` (`LiveModeState.cs:175`), inside `if (PlumbBob.SelectedActor != null)`: every entry into live mode with a selected
  Sim (world load, and [I] every return to live mode from build/buy/CAS/edit-town, since each re-enters `LiveModeState`);
- `IntroTutorial` end (`IntroTutorial.cs:457`).
No alarm, season change, travel callback or world-start pass calls it [V: grep of all decompiled DLLs].

Guards [V, `WS:798`]: `ShouldSpawn` (`WS:771`: EP7 installed **and** `SeasonsManager.Enabled`), not a travel world, tutorial not running,
and **no live instance** (`sInstance == null || sInstance.HasBeenDestroyed`). With a live instance it returns at once: **one stone per
world, ever, while the singleton lives**.

Body [V]: candidate list = every lot in `LotManager.AllLotsWithoutCommonExceptions` that is a community lot and not an EP10 port
(no other filter: venues, parks, rabbit-hole lots all qualify; never a residential lot). `sInstance` is set to a new out-of-world
`WeatherStone` **before** placement (`WS:815`). Up to 10 tries: random lot, `FindGoodLocation` from the lot's `Position` (its corner)
with `PreferEmptyTiles | Routable | LocatorMustBeOnGrassDirtOrSand | AllowOnSlopes`, then `SetPosition`, `SetForward` (facing away from
the lot origin), `AddToWorld`. All 10 fail: `Destroy`, `sInstance = null`. The spot may fall outside the drawn lot (FGL searches
outward from the corner), so the stone's `LotCurrent` can be a neighbour or the world lot [I].

### 1.3 Creation-time effects and parts

- `OnCreation` (`WS:860`) [V]: hides the model and starts a one-shot `AnimateRiseFromGround` (`WS:891`): sound sting, TNS, camera shake,
  state machine `mWeatherStoneSMC` (RiseFromGround, then OpenEyes = ReadyForSummoning), `DisableFootprint("weatherStone_ftp_placementShape")`,
  map tags for the active household. The one-shot skips when the SMC exists. Whether `OnCreation` runs for a loaded stone is [I: no,
  load does not call it]; a loaded stone gets its SMC from `DoReset` / summon paths.
- Script-made effects [V]: `mEyesGlowEffect`, `mElectrifiedEffect` (`VisualEffect.Create`, `WS:1003`, `:1023`) only after a successful
  summon (`AnimateChangeWeatherStoneState(AfterSuccessfulSummon)`, `WS:1186`); one-shot effects at success/failure (`FireOneShotEffect`);
  arc effects on the summoning Sim (`WS:302`). Eclipsing-fog summons make fog emitters on `LotCurrent` (`WS:1199`, `GhostHunterJob.CreateFogEmittersOnLot`);
  Hunter's Storm spawns collectables (`SpawnHuntersStormCollectables`).
- **No child script object is made at spawn** [V]. Native-only effect objects (type `0x2DA18F83`) on a stone lot are the model's own
  resource effects, made by the native object, not by script [I, matches docs/370 §104 for other classes; I-752-2].

### 1.4 Startup, alarms, listeners

- `OnStartup` (`WS:866`) [V]: interactions; `mMidnightResetAlarm = AddAlarmDay(0.01, all days, OnMidnightReset, NeverPersisted)`;
  re-adds a saved `mWeatherChangedEventListener`. The alarm is never saved: it is rebuilt at every startup (load, page-in).
- `OnMidnightReset` (`WS:913`): Resting -> ReadyForSummoning. `DoReset` (`WS:958`) restarts the SMC and the alarm.
- Weather listener `kWeatherStarted` while summoned weather runs (`WS:1210`), cleared at `:1344`; docs/594 / docs/615 cover its leak.

### 1.5 Destruction

- `Dispose` (`WS:982`) [V]: fog emitters, glow and arc effects go; **`if (this == sInstance) sInstance = null`**; the pending destroy
  one-shot is removed. Any destroy of the bound stone (debug delete, NRaas out-of-world cleanup, **our re-cloud page-out**) unbinds the
  singleton, so the next live-mode entry spawns a new stone.
- `PostWorldInit` (`WS:846`, a world-start static, docs/370 §36 list) [V]: if `!ShouldSpawn && sInstance != null`: `SetToDestroy()` and
  `sInstance = null`. `PostWorldShutdown` (`WS:855`): `sInstance = null`.
- `SetToDestroy` (`WS:1425`) [V] acts **only when EP7 is not installed**: it hides the stone and queues `ResetUsersOneShot`
  (`WS:600`: reset users, then `Destroy`). With EP7 installed it does nothing. EA consequence: Seasons turned off with EP7 installed
  leaves the stone in the world, unbound (minor EA bug, not clouding).
- Placement failure in `TrySpawnWeatherStone` destroys the fresh stone.

### 1.6 Lot not loaded (clouded)

EA never asks which lot holds the stone. If the stone is not instantiated at load (born lot), `sInstance` is null [I, §1.1], so the
first live-mode entry spawns a **second stone** on a random community lot, which may itself be born (docs/370 §17). When the old
stone's lot pages in later, its stone comes back unbound: two stones, EA tracks only the new one. No null-ref: every EA reader of
`Instance` null-checks (`TimePortal.CanRunIntroSpawn`, `TimePortal.cs:1917`) [V].

### 1.7 Relatives (docs/370 §196, H6)

- `TimePortal.TrySpawnTimePortal` (`TimePortal.cs:2276`): same reflection entry, but its existence test is a query on the active
  household's home lot (`TimePortalExists`, `:2035`) and its statics are `PersistableStatic(true)` flags; it lives on a household lot,
  never born [V]. Not affected.
- `Meteor.MeteorCollisionCallback`: impact spawns, no singleton; tag-only handling (§196) is the right shape [V for no singleton].
- `ObjectSpawner`: per-spawner object sets, not a world singleton (docs/370 §186) [V by the cited section].

## 2. Entry points that create or destroy a stone, against clouding states

| EA / our entry | Effect | born lot | re-clouded lot | kept row | page-in in flight | save | quit | travel |
|---|---|---|---|---|---|---|---|---|
| load: `PersistStatic.Read` | binds `sInstance` to the saved stone | stone lot born: null, unbound [I] | n/a at load | lot whole: bound | n/a | - | - | travel return reloads: same |
| `LiveModeState.Startup` -> `TrySpawnWeatherStone` | spawns only if unbound | spawns 2nd stone; may land on a born lot (§17) | lot out -> stone was destroyed -> spawns (§194) | no effect while bound | drawn lot may be mid page-in (§90) | - | - | not in travel worlds |
| `IntroTutorial` end | same | same | same | same | same | - | - | - |
| our §63 hook (`CbStoneHook.SpawnHook`) | pages the drawn lot in, then places | avoids FGL on an empty lot | tags spawn (§194) | - | `CbKeepLate` (§90) | - | - | - |
| `Dispose` (any destroy) | unbinds | - | **re-cloud page-out destroys it -> unbound** | - | - | - | quit teardown: nulls, harmless | - |
| `PostWorldInit` | destroy if Seasons off | - | - | - | - | - | - | runs at each world start |
| `PostWorldShutdown` | nulls | - | - | - | - | - | yes | yes |
| `SetToDestroy` | destroy, EP7 missing only | - | - | - | - | - | - | - |
| harness `CbForceSpawn` | places a stone object of our own | adds a 2nd stone by design | idem | - | - | - | - | - |
| our `kWeatherStoneBind` (`CatchupTimed.cs:123`) | binds a loaded stone; "drop" = `SetToDestroy` | - | rebinds the paged-in old stone if EA's new one is gone | - | - | - | - | - |

## 3. Past symptoms mapped to the lifecycle

| Symptom (doc) | Step | Mark |
|---|---|---|
| §17: stone spawned on a born lot at load (`foreign ... WeatherStone`) | §1.1 + §1.2: saved stone's lot born -> `sInstance` null -> live-mode spawn on a random community lot | mechanism V, null-on-skip I |
| §17.4 / §33 "second stone each load, `sInstance` not set on load" | wrong premise; the second stone exists only because the first was not instantiated (clouding), §1.6 | V (premise refuted) |
| §90: stone placed right after its lot's page-in read as content | §1.2 placement inside our §63 page-in | V (by the cited log order) |
| §91: kept stone read as extra after reload | stone is ordinary saved content after the save (§1.1); only our kept-set is per session | V |
| §194: EA spawns a stone during a re-cloud-out | §1.5: page-out destroys the bound stone -> `Dispose` unbinds -> next `LiveModeState.Startup` spawns | Dispose V, live-mode trigger I |
| §104 / §186 / §188 / I-752-2: native-only "hidden" entries (`2DA18F83`) with a stone; script-less stone | native resource effects of the stone model, and a stone native row whose script object was not made at page-in (its static reference was consumed at load) | I |
| §202: kept stone stands in for the marked stone | the marked stone is the save's own stone (persisted, §1.1); after page-out/in EA's replacement (or the harness stone) is the live one | I |
| §202.2 / ledger §800: "EA's world-start stone in the mark" | there is no world-start spawn; the marked stone is the save's persisted stone from an earlier live-mode entry | V (no world-start caller) |
| `stone-paired` / `stone-made` never fired on EA | a world has exactly one stone while bound; the sweep only re-clouds random lots, so EA spawns only if the stone's own lot went out | V (guard), I (which lots the sweep drew) |
| harness spawn answered `existing` on China `0xADE5002A5306D280` | `CbForceSpawn` returns `existing` when the born lot already has a non-architecture spawn: that lot already held the world's stone, either EA's replacement spawned at load (saved stone's lot born) or kept beside the layer through the re-cloud | I (log not on this machine) |
| `kWeatherStoneBind` "second stone destroyed" | `SetToDestroy` is a no-op with EP7 installed, which `ShouldSpawn` requires: the drop counts (6168) but destroys nothing | V |

## 4. One design: pin the stone's lot (the stone never leaves)

**Rule:** the lot that holds a `WeatherStone` is never born and never re-clouded. The singleton then lives for the whole session, so
EA's `TrySpawnWeatherStone` is a no-op after the first spawn, exactly as in vanilla.

1. **Load:** before the born skip, the lot holding a saved stone is kept whole. Source of the lot id, in order: our sidecar
   (`<save>.ts3m` style, per save, written at save from `WeatherStone.Instance.LotCurrent`, never in the .sims3), then the first-visit
   mark (`sCbMarkIds` `.WeatherStone`), then a native class scan of the layer rows for the stone's resource keys
   (`319E4F1D:08000000:...98B0AA` / `...98997C`, docs/370 §186/§202) [I: needs the pre-skip row reader]. A stone whose `LotCurrent`
   is the world lot needs nothing (world lot is never born).
2. **Re-cloud:** `RecloudDecide` refuses a lot holding any live `WeatherStone` (same refusal slot as household / selected / unknown).
3. **First spawn** (new save, Seasons just enabled, or an unbound world): keep the §63 hook (page the drawn lot in, then EA's
   placement); afterwards the drawn lot is pinned by rule 2 and written to the sidecar at save.
4. **Old saves with two stones** (made by older clouded builds): at world-loaded, keep `sInstance` (or bind the first idle stone if
   null), `Destroy()` (not `SetToDestroy`) every other stone that is idle, not in use and not on a household / unknown lot. Counter + log line.

**Replaces:** `kWeatherStoneBind` (premise wrong; its drop is a no-op), the stone cases of the §17 kept-spawn rule (stays for other
spawns), §90 `CbKeepLate` for stones, §194 `sWsTags` stone-made tagging, §202 / §202.1 `StonePair` and harness stone pairing, the
§186/§188 hidden-stone carry for stone lots (the lot never pages), and the `stone-force` repro. Meteor (§196) and `ObjectSpawner`
(§186) keep their own tag handling.

**Household exemption:** the stone is only ever on community lots (§1.2); the rule only keeps a lot loaded (vanilla behaviour) and
never moves, skips or fakes anything. Household / selected / unknown-scope paths are not touched.

**Risks:** one more community lot always loaded (memory, one lot); a save where none of the three lot sources finds the stone
falls back to today's behaviour (unbound -> EA spawns a second stone); the native row scan needs verifying on EA 1.69; a summoning
Sim on the stone lot was already a must-load reason.

## 5. Correct forced repro

There is one stone per world while it is bound, so a forced spawn on a born lot tests a state the design removes. Repro instead:
1. `stone-pin` (clouded save that has a stone): after load, `WeatherStone.Instance` id == the id saved (sidecar), its lot is not born,
   `findclass WeatherStone` n == 1; toggle buy mode and back 3 times (each runs `LiveModeState.Startup`); n still 1; re-cloud sweep
   never picks the stone lot (refusal line); save, reload: same id, n == 1.
2. `stone-first`: destroy `WeatherStone.Instance` with a debug delete (unbinds via `Dispose`), call `Responder.TrySpawnWeatherStone`
   with born lots present: EA places one stone, its lot is pinned, save/reload keeps the same id, n == 1.
3. `stone-legacy`: a save made by an older clouded build with two stones: after load n == 1 and the bound one is kept.

## 6. Open questions

- What `ReadReference` returns for a stone whose object was skipped by the born skip (null, or a script object without a native row
  -> the "script-less stone" of §186)? Decides whether the old stone's script half survives the load. [I]
- Does page-in of a born lot run the stone's `OnStartup` (rebinding via our bind hook)? [I]
- Pre-skip native row scan for the stone resource key on EA 1.69: exists, or must be added.

## 7. Relatives in full: ObjectSpawner and Meteor / space rocks (scope add 2026-12-11)

`OS` = `Sims3GameplaySystems/Sims3.Gameplay.Abstracts/ObjectSpawner.cs`, `MT` = `Sims3GameplaySystems/Sims3.Gameplay.Objects.Miscellaneous/Meteor.cs`.

### 7.1 ObjectSpawner lifecycle [V unless marked]

- **Not a singleton.** Each spawner is lot content (a placed object, e.g. `DigSite`, rock/gem/insect/fish spawners) holding its own
  `mObjectSet` (`OS:77`, spawned object -> data; persisted with the spawner [I: default field persistence, no `Persistable(false)`]).
- **Startup** `OnStartup` (`OS:294`): unless vacation / future pre-spawning, `UpdateSpawnAlarm`; then subscribes to every listed
  object's events (`SubscribeSpawnedObjectsToObjectEvents`, `OS:431`) and `OnStartupSpawner`.
- **Alarms** (`UpdateSpawnAlarm`, `OS:483`): both handles are `Persistable(false)` (`OS:79-83`) and the spawn alarm is `NeverPersisted`:
  rebuilt at every startup. Below `MaxSpawnCapacity`: one alarm at a random `SpawnFrequency` hours (gatherer Sims on the lot shorten it)
  -> `TriggerSpawn` -> `TrySpawnObject` (`OS:351`, chance roll, `SpawnObject`, `AddObjectToSpawner`). At capacity: a
  `DeleteUntakenObjectAlarm` -> `DeleteOldestUntakenObject` (destroys the oldest). No lot in `LotCurrent` -> alarms removed.
- **Removal from the set** only through `RemoveObjectFromSpawner` (`OS:398`), from the `ObjectDisposed` handler (`OS:478`) and the
  inventory event (`OS:473`); `DeleteOldestUntakenObject` / `ClearSpawnedObjects` only `Destroy` (docs/370 §186 [V]).
- **World start** `PostWorldInit` (`OS:330`): only on a new travel game (vacation pre-spawn): `kInitialVacationRolls` = 2 rolls per
  spawner, then `UpdateSpawnAlarm`. `ImportContent` (`OS:228`) re-reads the set and destroys listed objects on failure (§186 coin re-roll).
- **Lot not loaded:** the spawner itself is lot content, so a born spawner lot has no spawner, no alarms and no spawns: EA spawns nothing
  there until page-in (catch-up: docs/370 §47 / §165). A spawner on a loaded lot whose spawn landed on a now-clouded lot keeps a
  listed object that the re-cloud destroyed until the deferred `ObjectDisposed` runs (§186).

### 7.2 Meteor lifecycle [V unless marked]

- **Not a singleton, not lot-bound.** `TriggerMeteorEvent(pos, ...)` (`MT:660`) from `RandomMeteorCallback` (`MT:738`: global repeating
  `NeverPersisted` alarm every 15 sim-min, EP2, only when the **selected Sim is outside**, 1 % / 10 % with a telescope, at the selected
  Sim's position), `Terrain.cs:3260` (cheat / debug) and `AlienUtils.cs:777` (alien event).
- Creates a `MeteorImpactJig` and a `Meteor` shadow object at the impact point (`MT:668-675`); the meteor's own alarm is
  `AlwaysPersisted` (`StartAlarm`, `MT:321`): a meteor in flight survives a save, `OnStartup` (`MT:290`) resumes it.
- **Impact** `MeteorCollisionCallback` (`MT:401`): destroys destructible outside objects within 3.5 m, kills Sims there (household
  included, vanilla), crater at level 0, a social jig, 5-10 fires and 1-4 small + 1-4 medium space rocks via `CreateAtGoodLocation`
  inside the 15 m blast zone (`MT:495-544`), then destroys the meteor. Blast-zone spots can fall on a neighbouring lot, clouded or not [I].

### 7.3 Entry table (relatives)

| Entry | Effect | born lot | re-clouded lot | kept row | page-in in flight | save | quit | travel |
|---|---|---|---|---|---|---|---|---|
| spawner `OnStartup` / `UpdateSpawnAlarm` | alarms rebuilt | none (spawner not there) | page-out drops spawner + alarms | runs | at page-in: alarms from now, missed time lost (§47/§165 catch-up) | alarms not saved | - | vacation pre-spawn (`PostWorldInit`) on new travel game |
| spawner `TriggerSpawn` -> `SpawnObject` | new object near spawner | - | - | spawns | spawn may land on the lot being loaded (§171 unlisted spawn) [I] | - | - | - |
| spawner `DeleteOldestUntakenObject`, `ClearSpawnedObjects` | Destroy, set cleaned later via `ObjectDisposed` | - | our clear leaves stale set entries (§186, fixed by `SgUnspawn`) | - | - | stale entry written if save runs before `Dispose` [I] | - | - |
| `RandomMeteorCallback` -> `TriggerMeteorEvent` | meteor at selected Sim | selected Sim's lot is loaded; blast zone may cover a born neighbour [I] | rocks land on a lot being re-clouded (§196) | - | rocks may land on a lot in flight [I] | meteor in flight saved (`AlwaysPersisted`) | - | - |
| `MeteorCollisionCallback` | destroys, rocks, fires, crater | rocks on a born neighbour = kept spawns | tagged by `sMtTags` (§196) | - | - | rocks are ordinary content after save | - | - |

### 7.4 One design for the relatives

Neither relative has the stone's failure mode (an unbound singleton that EA re-creates elsewhere), so pinning does not apply:
- **ObjectSpawner = lot content with session-only alarms.** Keep today's model: the spawner lot clouds and pages like any lot, the spawn
  gate (`SgClear` + `SgUnspawn`, §186) keeps the set clean, catch-up at page-in (§47/§165) replays missed rolls, and spawns that land
  beside a born layer are kept spawns by id (`sSpMadeBy`). One addition: page-in should call EA's own `UpdateSpawnAlarm` order only after
  the catch-up rolls, so capacity is read once [I, check against §165 code].
- **Meteor = one-shot world event at the selected Sim.** Tag-only (§196) is the whole design: rocks and fires made inside the impact are
  attributed by id (`sMtTags`), never by class; an impact within 15 m of a born lot should page that lot in before `CreateAtGoodLocation`
  only if a kept rock reads `differs` in practice (none seen yet).
- Both stay household-exempt by construction: the spawner path never touches a household lot (born lots are community lots), and the
  meteor path changes nothing EA does, it only tags.
