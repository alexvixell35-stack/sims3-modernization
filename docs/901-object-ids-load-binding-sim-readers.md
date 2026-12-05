# 901. RX-3, RX-4, RX-6: object create and destroy, ids over save and load, readers that need a Sim object (2026-12-04)

Static only, nothing built or run. Steam 1.67: the installed `TS3W.exe` (the `BinBase` copy the harness runs) read with
Capstone, no Ghidra project; every address docs/344 cites that was re-read here matched byte for byte. Managed: ilspy
over `game-copy/assemblies` and the call-graph index of `tools/managed-callgraph.ts`. EA 1.69 not checked. No EA code
is quoted; methods and addresses only. Ledger: docs/51 §952. Data: `docs/data/rx6-createdsim-readers.csv`,
`docs/data/clouded-hot-type-pins.csv`.

Packages: RX-3, RX-4 and RX-6 of docs/340 §4 / §6.1, for RX-9 (go / no-go per lazy stage). docs/344 (§2, §4) and
docs/349 (§2) answered most of the three already; this doc re-reads their key claims, closes their open points that
matter for RX-9 (docs/344 §7 Q2-Q4, docs/349 §4 Q1-Q3), and adds the clouded-load view (docs/370 on
`wip/feature/clouded-load-1204`). Markers: [verified] = read in the disassembly or the decompile (method given);
[inferred] = follows from verified rows, not read end to end.

## 0. Short answer

| Package | Done-when question | Answer |
|---|---|---|
| RX-3 | Can we create an object with a given id? | **Yes natively, no from script** [verified]. `ObjectService_CreateObject 0x93A1E0` (thiscall, 5 stack arguments, `ret 0x14`) and the factory `0x937F60` (thiscall, 4 stack arguments, `ret 0x10`) take the id pair as their last two arguments; `ReserveId 0x9399F0` returns that id unless a live object holds it, then the create fails (null). Every script create reaches the native side with the pair 0 / 0 (host `0xD7BAC8` for one prototype type, `0xC6F170` for the rest), which draws a random unused id (`0x939680`). No managed call carries an id. |
| RX-4 | Are ids stable over save and load? | **Yes** [verified]. The lot object stream stores each id and the stream create `0x939B60` (only caller `0xC71067` in `LotObjects_LoadFromStream`) passes it to `ReserveId`. Managed references between objects are indices into one save-wide script stream, not ids; id-valued fields are plain numbers and resolve again because the id comes back. |
| RX-4 | What does a managed reference to an object that is missing at load become? | A **dead reference** [verified]. The whole script stream is deserialized first (`LoadSaveManager.BeginLoadObjects`); the native drain `0x94EF80` binds an entry only when the native object exists (`0x939560` lookup, skip at `0x94F04B`). An unbound instance never gets a proxy: `ObjectId` is invalid, `HasBeenDestroyed` is true, no `OnLoad` / `OnStartup`, absent from every query, but its `IPersistPostLoad` still runs. EA's own `GameObject.Init(postLoad)` prunes such entries from `mRoutingReferenceList`. |
| RX-4 | Can a load skip objects? | **Per object yes, per lot only by refill** [verified mechanism, inferred consequence]. A failed stream create is tolerated (message `0x7E44AD3`, load goes on). But a skipped lot's saved script state is read anyway and dropped when `EndLoadObjects` disposes the reader, so it can never be bound later: a `.sims3` lot can be skipped only if its content can be rebuilt from the world file. That is the docs/370 manifest scheme (save the pending lot empty, refill at page-in). The global byte `0x11E90F4` is EA's config switch `ResetScriptState` (all saved script state ignored), not a per-lot hook. |
| RX-6 | Reader table | 9 systems, 50 reader rows (`docs/data/rx6-createdsim-readers.csv`). **7 sites throw** for a resident with no Sim, all in careers: the 3 of docs/349 (C-a .. C-c) and **4 new ones on the level-change path** (C-d .. C-g: ProSports, Journalism, LawEnforcement, Astronomer). 3 sites leave a wrong state (2 beepers, C-h). Ageing, death (description kill), relationship decay, NPC parties, school, bills: null-safe. Services read only instantiated household members: a resident with no Sim counts as away. |

RX-9 hints (§4): L1 no-go (unchanged), L2 objects no-go on EA worlds (unchanged; ids are not the blocker, managed
identity and destroy side effects are), L2 Sims go with one widened rule (no EA career level change on a description
with no Sim), L3 no-go by skip, go only by refill for world-file lots (= clouded P2).

## 1. RX-3: the object instantiation path end to end

### 1.1 Create, step by step [verified unless marked]

| # | Step | Where | Notes |
|---|---|---|---|
| 1 | Managed entry | `GlobalFunctions.CreateObject*` -> `Sims3.SimIFace.Simulator.CreateObject(key, overrides, initData)` | pushes the init parameters, calls `ISimulator.CreateObject`, then `World.AddObjectToObjectManagers(id, initData)` (position, level, facing, lot group) or `AddObjectToObjectManager`; a failed add destroys the object again |
| 2 | Script host call | `ScriptCore.Simulator.CreateObject` -> `Simulator_CreateObjectImpl(instance, group, type, override bytes)` | the override hashtable is packed as name / string, name / key, name / uint triples; no id field exists |
| 3 | Native host | the host create (branch at `0xD7BAA8`): prototype type `0x2DC343F` -> factory `0x937F60` (call `0xD7BADB`) with id 0 / 0 pushed at `0xD7BAC8-0xD7BAC9`; any other type -> `0xC6F170`, which zeroes the id pair (`0xC6F173-0xC6F176`) and calls `0xC6EB10` | the `0xC6EB10` -> `0x93A1E0` (call at `0xC6EBF4`) link goes through a virtual call and was not traced instruction by instruction [inferred] |
| 4 | Id | `0x93A1E0` -> `ReserveId 0x9399F0`: pair 0 -> random 64-bit id from `0x939680`, redrawn until the id hash (`this+0x10`, lookup `0x939100`) misses; pair != 0 -> returned if no live object has it, else 0 | create returns null on 0 (`0x93A1FF`) |
| 5 | Native object | `Object_Allocate 0x9361D0(id, descriptor, a3)` -> one block with all components (docs/344 §2.1), init `0x9358E0`, register in the service `0x939830` | |
| 6 | Proxy binding | native host creates a `ScriptProxy` and calls `CreateLogic(className)` (method handle kept in host field `+0x164C`; the create-time call site was not read [inferred]) -> `TryCreateLogic` over all loaded assemblies (logic replacement map and failure callback first) -> `SetLogic(obj, postLoad false)` -> `Init(false)`; `InitFailed` throws [verified managed] | host field map in §2.2 |
| 7 | `OnCreation` / `OnStartup` | `GameObject.Init(postLoad)` (sealed): product lookup, `OnCreation` (or `OnLoad` when `postLoad`), `LotManager.PlaceObjectOnLot`, `OnStartup`, then each object component's `OnLoad` (post-load only) and `OnStartup`, owner lot | docs/344 §2.3, re-read |
| 8 | Add to the simulator | the proxy is registered in the host maps that the queries walk (`+0x1658`, `+0x1678`, docs/344 §3.1); a script logic that is not an object goes through `ScriptCore.Simulator.AddObject` -> `Simulator_AddObjectImpl(proxy, id)` | scheduling by the `ScriptExecuteType` that `Init` returns [inferred] |

### 1.2 Create with a chosen id [verified]

- **Native: yes.** `0x937F60` (thiscall on the factory; arguments out pointer, key pointer, id low, id high; `ret 0x10`)
  forwards its arguments 3 and 4 as the last two arguments of `0x93A1E0` (`0x937F9E-0x937FB8`). `0x93A1E0` (thiscall
  on the object service; descriptor, `a2`, `a3`, id low, id high; `ret 0x14`) hands them to `ReserveId`. The stream
  create `0x939B60` does the same with its arguments 3 and 4, the id read from the lot stream (`0x939B7D-0x939B94`). docs/344 §7 Q4 is closed:
  the conventions are the ones above; the two factories were not diffed beyond the key lookup.
- **Managed: no.** No script call carries an id for a game object. `Simulator.AddObjectWithId` /
  `AddObjectPostLoad` register a task or proxy under an id and create no native object (docs/344, re-read: they end in
  `ScriptCore.Simulator.AddObject` -> `Simulator_AddObjectImpl`).
- **The only failure** is a live object holding the id. Ids are random 64-bit values, so a clash with a recorded id
  is about n / 2^64 per create [inferred].
- **What an id does not bring back:** a native create with the old id still runs `CreateLogic` + `Init(false)`, i.e.
  a **new managed instance** through `OnCreation`, with default field values. Holders of the old instance keep a dead
  reference (§2.4). Keeping the managed instance needs the load path instead: create through `0x939B60`, then
  `ScriptProxy.Load(oldTarget)` + `PostLoad()` (what `BindLoadedObject` and the drain do, §2.2). That is possible in
  principle, but only if the managed instance was never disposed, and EA's destroy path always disposes (§1.3).

### 1.3 Destroy path and its side effects [verified]

`GameObject.Destroy` (removes it from an inventory, unparents it, destroys every object in its containment slots) ->
`ScriptObject.Destroy` (`World.RemoveObjectFromObjectManager`, `Simulator.DestroyObject(ObjectId)` ->
`Simulator_DestroyObjectImpl`) -> native destroy -> proxy `Dispose` (host field `+0x1650`, `IDisposable.Dispose`
[inferred from the field name]) -> `ScriptProxy.Dispose` (target `Dispose`, proxy id reset) ->
`GameObject.Dispose(false)`. The last step is not neutral for a lazy stage:

- every Sim in `mReferenceList` has interactions on the object purged; every Sim in `mRoutingReferenceList` gets an
  exit reason;
- the lot's (or the global) `AlarmManager.OnDispose(this)` removes the object's alarms; puddle and fire managers,
  reactions and the commodity interaction map are cleared;
- object components are disposed; `ObjectDisposed` and `kEventObjectDisposed` fire, so listeners drop their
  references.

So destroy + re-create is a visible state change for anything that referenced the object. This is the RX-3 reason
that object L2 stays limited to leaf classes (docs/344 §6.3), whatever the id.

### 1.4 Native parts that could be released while the script object lives

Unchanged from docs/344 §2.1 [verified there]: one allocation per object with every component inside; nothing can be
released alone. EA lot streaming already drops scene nodes of inactive lots. L1 has nothing to strip.

## 2. RX-4: save and load of object ids

### 2.1 What a save writes [verified]

- Per lot: the lot object list (resource `0x4D1A5589`, `Lot_SaveObjectGroup 0xC6F520`, docs/26; the script method
  `LoadSaveManager.SaveObjectGroup` is invoked by name at `0xC6F868`) with each object's id and its native component
  records.
  The script component record holds a **global index** into the save-wide script stream (host `SaveObject`, field
  `+0x1630`) and a task-stack index (`SaveObjectStack`, `+0x1634`).
- Script state: one `PersistWriter` per save (`LoadSaveManager.BeginSaveObjects` ... `EndSaveObjects`, which appends
  the `TaskStateCollection`). A field of an object type is written as an index into that one table
  (`PersistWriter.SaveObjectAsType`, `ObjectRef`); `ObjectGuid` / `ulong` fields are written as numbers. The proxy is
  not written: `ScriptObject.mParent` is typed `IScriptProxy`, which carries no `[Persistable]`, and
  `Persist.GetPersistedTypeCode` gives `Null` to a type the class database does not know [verified attribute and type
  rule; the class-database lookup itself inferred]. docs/349 §4 Q1 (is a placeholder's `mSimDescription` written) is
  answered by the same rule: `ScriptObject` and `GameObject` carry `[Persistable]`, the field type `SimDescription` is
  persistable, so it is written [inferred from the rule, not run].
- Every lot is written from live memory on every save (docs/26 §1.2). An object that does not exist at save time is in
  neither the lot list nor the script stream.

### 2.2 How a load binds objects [verified]

1. `BeginLoadObjects` (script host vtable `0x108B690` slot `+0xE8` = `0x769B80`, which invokes the managed method by
   name) reads the **whole** script stream into
   `PersistReader` object tables at once.
2. Per lot, per object: `LotObjects_LoadFromStream 0xC70320` -> `ObjectService_CreateFromStream 0x939B60` with the
   stored id. A create that fails posts script message `0x7E44AD3` (`0xC71110`) and the loop goes on.
3. `ScriptComponent_LoadFromStream 0x950280` reads the record. With an index, the ignore byte clear and host check
   `+0x3C` false (`0xD7CF90`, host `+0xA20` != 0): if the component predicate `0x94EDF0` holds, it queues
   (id, index, stack index) through `0x94FCE0`; otherwise it calls host `+0xF4` (`0xD74490` ->
   `LoadSaveManager.DisposeLoadedObject(index)`), which disposes the saved instance and nulls its slot. Without an
   index, or with the ignore byte set, it creates fresh logic by class name (`0x9501B0`).
4. **The drain** (docs/344 §7 Q2, closed): `0x94EF80`, called only from `0x94F390` and `0x94FB60`, two virtuals of
   the script-component manager (vtable entries `0x1043F9C`, `0x1043F98`). Host slots below are offsets into the
   vtable `0x108B690`. Per pending entry (16 bytes: id, index, stack index): look up
   the native object (`0x939560`) and its script component (`0x935770`); if both exist, call host `+0xEC`
   (`0xD7EC50`: new `ScriptProxy`, then `mono_runtime_invoke 0xEA1090` of `BindLoadedObject(proxy, index)`, host
   field `+0x1624`); a bind that returns no id sets object flag `0x400000` (`+0x28`); then host `+0xF0`
   (`0xD74390`, `LoadObjectStack`, `+0x162C`) with the stack index or -1. An entry whose native object is missing is
   skipped: no bind, no dispose. After the loop: host `+0xF8` (`0x769470` -> `EndLoadObjects`: `ExecutePostLoads` over
   every deserialized object, then the reader is disposed).
5. `ScriptProxy.PostLoad` -> `Init(true)` -> `OnLoad`, `PlaceObjectOnLot`, `OnStartup` for the bound ones.

Host method fields (`+0x1624` .. `+0x1650`, resolved by name at `0xD7E77A-0xD7E8C5`): `BindLoadedObject`,
`DisposeLoadedObject`, `LoadObjectStack`, `SaveObject`, `SaveObjectStack`, `Simulator.RefObj`, `Simulator.DerefObj`,
`ScriptProxy.get_Target`, `Load`, `PostLoad`, `CreateLogic`, `IDisposable.Dispose`.

### 2.3 Id stability [verified]

Same id after save and load, by step 2: `0x939B60` passes the stored pair to `ReserveId`, which returns it unless a
live object already holds it. Nothing else re-keys objects at load. Id-valued references (`ObjectGuid`, `ulong`
fields, 532 id-resolution sites, docs/344 §3.2) therefore resolve to the same object again.

### 2.4 A managed reference to an object that is missing at load [verified]

The referenced instance exists (step 1 deserialized it) but never gets a proxy (step 4 skipped it). From
`ScriptObject`: `ObjectId` is the proxy's id or `InvalidObjectGuid`, so 0; `HasBeenDestroyed` is
`Simulator.GetProxy(ObjectId) == null`, so true. It is in no host map, so no query returns it; native calls with id 0
fail. Its `IPersistPostLoad.PersistPostLoad` still runs (`ExecutePostLoads` walks every table entry). This is the
state of an object destroyed while still referenced (docs/330 dead references): EA code that tests
`HasBeenDestroyed` (371 sites) or `Objects.IsValid` (148) treats it as gone, and `GameObject.Init(postLoad)` removes
invalid entries from `mRoutingReferenceList`. An id-valued reference to a missing object resolves to null through
`Simulator_GetTaskImpl 0x76CA60`.

### 2.5 Can a load skip objects? [verified mechanism; consequences inferred]

- **One object:** yes. The loader tolerates a failed create (step 2) and the drain skips the entry (step 4); the
  saved instance becomes the dead reference of §2.4, and the next save drops it.
- **One lot from a `.sims3`:** only by refill. Its script state is in the one stream and is read whether or not the
  lot loads. The reader is disposed at `EndLoadObjects`, so a page-in after the load cannot bind that state; the next
  save would write the lot without it. A skipped lot therefore keeps its content only if a refill from the world file
  gives the same content, which is the docs/370 §4 scheme (pending lot saved empty plus a manifest, refilled at
  page-in; a lot the player changed stays must-load).
- **Keeping the instances alive** (a mod holding the skipped indices' objects past `EndLoadObjects` and binding them
  later through `0x939B60` + `ScriptProxy.Load` + `PostLoad`) is a possible L3 variant [inferred, not traced]; it
  saves only the native half (~1 KB per object) and needs every lot-stream byte kept. Not worth a package.
- **EA switches** (docs/344 §7 Q3, closed): `0x11E90F4` is written only by `0x94EE70`, called once from `0xEC9A40`
  with the config bool `ResetScriptState`; `0x11E90F5` (`0x94EE80`, from `0xEC9AB0`) is `LoadScriptStacks`. The reader
  is the option getter `0x58B100` over the options object `[0x114FAB0]` [verified; the option source (command line or
  ini) inferred]. Both are global: no per-lot or per-object load skip exists in EA code.

## 3. RX-6: readers that assume a resident has a Sim object

### 3.1 Method

1. Roots per system (the drivers that run for a resident description; regexes in the script header, listed in the
   CSV's `system` column).
2. Forward closure over the managed call graph, depth 6, virtual and interface calls expanded to every same-name,
   same-signature method inside `Sims3.Gameplay` (over-approximation). Methods in the closure that call
   `SimDescription.get_CreatedSim` are the readers.
3. Readers intersected with the 285 unguarded reads of `docs/data/createdsim-unguarded-census.csv` (docs/349).
4. Because that census does not cover reads passed on as an argument (885 rows) or wrapper properties (`OwnerSim`),
   the whole career level-change path was read by hand: every `SetLevel`, `OnPromoteDemote`,
   `GivePromotionRewardObjects`, `PromoteIfShould`, `DemoteSim`, `GivePromotionBonus` override that touches a Sim (call
   graph filter, then ilspy).

| System (driver) | Roots | Closure (depth 6) | Methods reading `CreatedSim` | Unguarded census rows reached | Verdict |
|---|---:|---:|---:|---:|---|
| Careers, work day (description-owned day alarms) | 35 | 6,680 | 192 | 8 | **3 throw sites** (C-a, C-b via end of day, C-c); the rest gated or live-only |
| Careers, level change (`PromoteDemote.Execute`, `PromoteSim`, `DemoteSim`) | 3 | 7,818 | 234 | 6 | **6 throw sites** (C-b, C-c, and new C-d .. C-g), 3 wrong-state (C-h, two beepers); 13 read by hand and guarded |
| School (day alarms) | 3 | 1,831 | 32 | 1 | safe (the one row is selectable-gated) |
| Services (`Service.Simulate`, `MakeServiceRequest`) | 9 | 2,984 | 102 | 1 | safe; the service methods that touch residents read `Household.Sims` / `AllActors` / family funds (instantiated members only) or a service Sim's own description, so a resident with no Sim is absent like one who is away [verified call graph; effect inferred] |
| Bills (`Bill`, `Mailbox` bill members) | 30 | 5,842 | 71 | 2 | safe (both rows gated) |
| NPC parties (`NpcParty`) | 86 | 7,493 | 172 | 2 | safe (gated); docs/349 read the 9 direct reads |
| Relationship decay (`Relationship.DecayAll`) | 1 | 1,593 | 58 | 0 | safe |
| Ageing (`AgingManager.DayPassedCallback`, `AgeTransitionWithoutCakeCallback`) | 2 | 3,698 | 107 | 1 | safe, but an elder with no Sim never dies (docs/349 P6) |
| Death (`KillSim.KillSimExecute`, `Urnstone.FinalizeSimDeath`) | 4 | 5,387 | 160 | 5 | safe: `KillSimExecute(desc, type)` destroys a Sim only if there is one; one row is C-c (career cleanup), one read here (`Conversation.ResetRomanticContext`: guarded by the member test) |

### 3.2 The sites that throw or go wrong with no Sim [verified code; reach for a description with no Sim inferred, vanilla residents always have one]

| # | Site | Path | What happens |
|---|---|---|---|
| C-a | `LawEnforcement.RegularWorkDayEndAlarmHandler` | work day | docs/349: beeper branch adds an alarm on the null Sim |
| C-b | `Music.SetLevel` | level change | docs/349: `CreatedSim.TraitManager` |
| C-c | `Medical.RemoveLotAlarm` | work day, death (career cleanup) | docs/349 |
| C-d | `ProSports.SetLevel` | level change | at level >= `kWorshipInteractionLevel`: `ActiveTopic.AddToSim(CreatedSim, ...)`; `AddToSim(Sim, string)` dereferences `sim.SocialComponent` |
| C-e | `Journalism.GivePromotionRewardObjects` | promotion | reward `UnlockImpressiveStory`: `AddToSim(CreatedSim, ...)` |
| C-f | `LawEnforcement.GivePromotionRewardObjects` | promotion | rewards `ImpressiveStorySocial` (`AddToSim` on null) and `RaidCriminals` (`CreatedSim.ObjectId`) |
| C-g | `Astronomer.OnPromoteDemote` | level change | level 10, SpaceExplorer branch, Simulon V travel enabled: `OwnerSim.OpportunityManager` |
| C-h | `Business.GivePromotionRewardObjects` | promotion | reward `UnlockMeetingsOnAllRabbitHoles`: a meeting interaction bound to a null Sim is added to every career rabbit hole; the add is skipped once one exists, so the real Sim never gets it [effect inferred] |
| W-1, W-2 | `Medical.SetLevel`, `LawEnforcement.SetLevel` | level change | the beeper is created out of world and kept by the career, never put in an inventory [effect inferred] |

All nine are career code reached through EA's level change or the work-day end. docs/349's rule for C-b becomes a
class rule: **never let EA change a career level on a description with no Sim**; `PromoteDemote.Execute` on such a
description promotes the Sim first or is skipped, and the model credits level changes at go-live.

Materialise sites on the Sim side stay as docs/349 §2.3 (M1 prom, M2 household switch, M3 moving) plus the 107
Sim-object enumerators of docs/356 §4.1 (9 of them write in normal play).

## 4. What this means for RX-9

| Stage | Hint | Why (this doc) |
|---|---|---|
| L1: script object kept, native parts released | **no-go** (unchanged) | §1.4 |
| L2 objects: destroy, record, re-create | **no-go on EA worlds; leaf-class pilot only on WS-0** (unchanged) | ids are not the blocker (§1.2: re-create with the same id works natively); the blockers are the new managed instance after re-create and the destroy side effects (§1.3), plus the save flush (docs/344 §4) |
| L2 Sims (T4, `SimDescription` only) | **go**, opt-in, NPC residents only | §3: description-driven systems are null-safe except the career level-change class (C-a .. C-h, W-1, W-2) and elder death (P6) |
| L3: far lots never loaded | **no-go by skip; go by refill for lots whose content equals the world file** | §2.5: saved state is read and dropped; only refill keeps content. This is clouded P2, not a separate lazy stage |

Sites that force "materialise" (object side): world-wide queries for the 88 types of docs/356 §3.3 (count sites at
`0xD74C00`, get at `0xD798F0`); a lot-scoped query naming a record lot; an id miss in `0x76CA60` for a recorded id;
`Lot_SetActive 0xAC20E0`; save, travel, Edit Town. Sim side: M1-M3, any EA career level change or work-day end for a
model-owned description with no Sim (promote first), an elder near the end of its lifespan (P6), the 9 writing
enumerators of docs/356 §4.1 if their effect must not be lost.

## 5. What clouded load can skip (docs/370 P2+)

A born-paged lot is L3-by-refill for one lot: shell and renderer load, the object layer does not, and page-in rebuilds
the objects from the world file.

- **Skippable:** objects of a lot whose content equals the world file and that the save wrote empty (manifest).
  Their ids come back unchanged at page-in, because the stream create takes the ids from the lot stream (§2.3), so
  id-valued references in saved state (career locations, opportunity targets, description fields) resolve again
  after page-in and to null before it, which EA treats as "gone for now" (§2.4) [verified mechanism; per-field effect
  inferred].
- **Not skippable from a `.sims3`:** any lot the save wrote with objects (it was live at save time). Its state is in
  the one script stream, read at load and dropped at `EndLoadObjects` if not bound (§2.5). docs/370 §4.3 (save-time
  conversion only for lots equal to the world file) is the right rule.
- **No managed reference can point into a born lot** from the save: the save writes only objects that exist [inferred
  from §2.1].
- **RX-6 does not apply to clouded:** rules 7 (any Sim on the lot) and 13 (a household lives there) keep every
  resident's Sim and home live, so clouded never creates a resident with no Sim [inferred from docs/370 §2].
- **World-wide queries while a lot is pending:** of the 88 hot types of docs/356, 29 are covered by clouded pins
  (`RabbitHole` subclasses, `IHasWorldBuilderData`, `Urnstone`, the 32 fixup classes and their subclasses), 5 are not
  lot objects, **54 are not pinned** (`docs/data/clouded-hot-type-pins.csv`, coverage by class-name match
  [inferred]). Most of the 54 are visuals, collectibles and spawn points that a pending lot simply lacks until page-in.
  Worth a pin or a page-in trigger while P3 is off by default: `IRoleGiver` (tick loop: role givers without an active
  role, such as a bar before its bartender is assigned, are not found; rule 10b covers only roles already given
  [inferred from the query's frequency class, the loop body not read]),
  `IShowController` and `UnchartedIslandMarker` (repeating alarms), `FishingSpot`, `DiveWell`,
  `IUnderwaterCaveDestination`, `IFieldTrippable` (destinations picked world-wide), `Plant` / `Soil` / `LotPond`
  (weather and garden events).
- **No EA load hook** skips a lot (§2.5): the `[Clouded]` thunk on lot vtable slot `0x0106528C` stays the only entry.

## 6. Open points

1. `0xC6EB10` -> `0x93A1E0` (virtual call) not traced instruction by instruction (§1.1 step 3).
2. The script-component manager that owns the drain (`0x94EF80`) and the event that calls it are not named; whether
   it drains once per world load or per lot decides whether a page-in could reuse it.
3. Host check `+0x3C` (`0xD7CF90`, host `+0xA20`) is not named.
4. The coverage column of `clouded-hot-type-pins.csv` is a name match; a hierarchy pass (docs/356 O1) makes it exact.
5. NPC-lot service visits (newspaper, mail) with every resident away were not traced.
6. EA 1.69 addresses.

## 7. How to re-check

- Native: Capstone over `TS3W.exe` at the addresses above; `0xD7E77A-0xD7E8C5` prints the host method names (string
  pushes before each `0xD7C660` call, result stored after the next pushes).
- Managed: ilspy on the methods named in §1-§3 (`game-copy/assemblies`).
- RX-6 table: forward closure over `game-copy/analysis/callgraph/index.json` (`tools/managed-callgraph.ts build`),
  roots and rules as in §3.1; the throwaway script is not committed (method names only in the CSV).
