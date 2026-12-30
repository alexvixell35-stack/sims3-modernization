# 1000. Clouding identity: stand-ins, twins and holders across page-out / page-in (RE)

**Status 2026-12-11:** keep-row part built in docs/370 §219 (`feature/clouded-identity-keep-1211`, NOT RUN): live ids from native replace `KeepRowOriginal` / `sCbMarkKeepNat`, and roles W/S/N are in `CloudedCore.IdRole`. §219.1: the ledger (`CloudedCore.IdLedger`) with N rows replaced `HiddenNow` / `CarriedHidden` / `sCbSaveHidden`. §219.2: one spot rule (key + level + 0.05 m, each once) replaced `SpawnTwins` / `ReplayTwins` and the `twins=` class rule. Still open: the tree count-back, the sidecar. `StonePair` is in `feature/clouded-stone-pin-1211`.

2026-12-11, static only (TS3W Steam 1.67, Ghidra headless decompile of the id functions, local decompiled script DLLs).
No game run, nothing built. Ledger: docs/51 §1000. Inputs: docs/370 §17, §30, §31, §33, §46, §48, §60, §63, §65, §75,
§95, §98, §102, §107, §120, §132, §142, §152, §156, §157, §188, §189, §192, §193, §199, §200, §202, §209; docs/344 §2-§4;
docs/385; docs/924 (WeatherStone RE). Goal: one identity model in place of the per-symptom count rules.

Markers: [V] read in the disassembly / decompiled code (this doc or the cited one), [I] inferred.

## 1. How EA names an object

| Fact | Where | Marker |
|---|---|---|
| One 64-bit id per object, stored in the native object at `+0x08/+0x0C`; the native id hash is the object chain itself (1,033 buckets, `id % 0x409`, next link at `+0x10`) | `ObjectId_Lookup 0x939100` | [V] |
| `ObjectService_ReserveId 0x9399F0`: id 0 -> `ObjectService_NewUniqueId 0x939680`; a non-zero id is returned only when no live object holds it, else 0 (create fails) | decompile | [V] |
| `0x939680` draws clock-and-counter ids (not random, corrected 2026-12-24) from `0x7CFC00` and redraws (with a 1 ms sleep) until the hash misses | decompile | [V] |
| Script creates pass id 0 (random id); stream creates (world load, lot load, save load, our page-in) pass the stored id | docs/344 §2.2, `0xD7BAC8` | [V] |
| `ObjectService_DestroyById 0x939420`: event 5, owner vcall `+0x3C` (the lot drops it from its vector), update-list unlink, flag `0x400000` at `obj+0x28`, hash erase, event 6, refcount release. The id is free at once, so the same id can come back through a stream create in the same frame | decompile | [V] |
| Managed half: a `ScriptProxy` (id, target) in the host maps; `Simulator.GetProxy(id)` is the id -> object resolve; `ObjectGuid.ObjectFromId` (SimIFace `ObjectGuid.cs`) goes through it | docs/344 §2.1, §3.1 | [V] |
| `ScriptObject.ObjectId` = `Proxy.ObjectId`; `HasBeenDestroyed` = `GetProxy(ObjectId) == null` (Sims3GameplaySystems `ScriptObject.cs:26-28`). `ScriptProxy.Dispose` sets the proxy id to `kBadObjectGuid` and drops the target, but does not clear `target.Proxy` (ScriptCore `ScriptProxy.cs:138-151`), so a dead C# instance keeps reading destroyed even when its old id is live again | decompile | [V] |
| Native lot vector `lot+0x14..+0x18` (begin, end): the save writer `0xC6F520` walks it, one record per object (u64 id + `0x939220`); no dedupe by spot, class or key | docs/370 §107 | [V] |
| Stream-create veto, event `0x27`, only handler `0x945200`: an object with the effect component whose resource type is `0x2DA18F83`, group 0 or 1, and bit 1 (`& 2`) of the component's `+0x18` byte clear is not created | decompile | [V]; meaning of the bit [I] |

Consequences:
- **Ids are stable across page-out / page-in and save / reload for every object that comes back through a stream** (world-file
  layer, page file, save) [V, §65.1 + above]. A twin can never share an id: the second stream create of a live id fails closed
  (`ReserveId` 0) [V].
- **Every twin is a pair of different ids**: one from a stream (world-file or saved id) and one made by a create path that ran while
  the lot was out (random id) [V for the id rule; per case below].
- **A managed reference is to a C# instance, not to an id.** After a page-out the instance is dead for good; the page-in makes a new
  instance under the same id. Ref-by-id resolves again by itself; ref-by-instance never does [V].

## 2. Identity and reference table

"Clouded" = lot out (born or re-clouded); "re-created" = paged back in (same id, new instance); "twinned" = a second object of the
same role with another id.

| # | Reference kind | Stored as / resolved by | Clouded | Re-created | Twinned | Marker |
|---|---|---|---|---|---|---|
| R1 | Native id (slot parent `VisualEffect.mParentId`, world-builder data `HouseboatLotId` / `PortGangwayId`, `Career.mCareerLocOwnerGuid`, `SimDescription.mPreferredVehicleGuid`) | u64 id -> `ObjectId_Lookup` / `GetProxy` | resolves null; EA code that treats null as "gone" cleans up (deletes the ref) | resolves again, exact | binds to whichever copy holds the stream id; the random-id copy is not found by it | [V] fields §65.3, resolve path |
| R2 | Managed field holding a `GameObject` (interaction `Target`, `Career.mCareerLoc`, `JunkPile.mFullVFX`, most object-to-object fields) | C# instance | instance dead (`HasBeenDestroyed` true) | stays on the dead instance; needs a rebind (§65.3 `kRelease`, re-cloud tokens §75) | n/a | [V] `ScriptObject.cs:26-28` |
| R3 | Script save graph (`PersistWriter` object table, `ObjectRef` index) | index into the one save table, reread by `PersistReader.LoadObject` | a held lot's objects are not in the live graph at save (S4: paged in before the save, §53) | n/a (save is from live memory) | both copies are saved if both are live | [V] `PersistWriter.cs:140-180`, docs/344 §4 |
| R4 | `[PersistableStatic]` statics (WeatherStone `sInstance`, other singletons) | `PersistStatic.Read` -> `PersistReader.ReadReference` (SimIFace `PersistStatic.cs:23-25`) | see below: a shell, not null | rebinding is EA's own only at load | the static points to one copy, live mode spawns another when it reads destroyed | [V] read path; EA effect docs/924 |
| R5 | Alarms (`AlarmManager.Timer.ObjectRef`, callback target) | C# instance | fire path drops a timer whose callback target has `Proxy == null` (`AlarmManager.cs` ~565); a disposed proxy's target keeps a non-null `Proxy`, so the drop rests on EA's own `RemoveAlarm` in `Dispose` | needs re-arm by the object's startup (EA's `OnStartup` / `OnLoad`) | each copy arms its own | [V] check line; whether every object clears its timers [I] |
| R6 | Host per-class maps (world queries, `Lot.GetObjects`) | proxy presence | object invisible to every query | visible again | both counted | [V] docs/344 §3 |
| R7 | Native lot vector `lot+0x14/+0x18` | object pointer | out of the vector (save writes nothing for it, S4) | back with the stream id | both in the vector, both saved | [V] §107 |
| R8 | Native-only entries (effect objects type `0x2DA18F83`, script-less OBJKs) | id + native slot parent, no proxy | go with the lot | recreated by the stream unless vetoed by `0x945200`; a `[Persistable]` `VisualEffect` also makes a NEW native effect in `PersistPostLoad` and parents it to the saved `mParentId` (ScriptCore `VisualEffect.cs:333-339`) | an owner's startup (`SetupEffects`, `UpdateVisualState`) makes a third one | [V] code; counts [I] |
| R9 | Sim object vs `SimDescription` | Sim object id is per instantiation; description keyed by `SimDescriptionId` | Sim de-instantiated (stub / far-Sim, docs/385); description stays | new Sim object, new id [I]; description refs exact | n/a | [I] new id on instantiate |
| R10 | Manager records (pool, platform / stairs, pond managers on the lot, `Lot_FinishLoad 0xACF170` slots `+0x298..+0x2E4`) | record -> object lookup, create-if-missing | record kept, object gone | the layer brings its copy; the manager made one at lot load already | yes: §31 | [V] call order, [I] stairs creator |

R4 detail [V, ScriptCore `PersistReader.cs:254-260`, `:278-306`, `:388-420`]: `ReadObjects` precreates every save-table entry
(constructor or uninitialised instance) before any field is read; `ReadReference` returns the table entry, precreating it when
empty. So for an object whose lot group is not loaded (born skip, held script half), `ReadReference` returns a **non-null shell
with no proxy**: `ObjectId` invalid, `HasBeenDestroyed` true. This answers docs/924 §6's open question on the managed side: the
static is not null but a dead-reading stand-in, and EA's `sInstance == null || sInstance.HasBeenDestroyed` test (docs/924) treats
both the same. Whether our held-half bind (§189 `ClLayerPost`) later fills the same table entry so the shell becomes the live
stone is [I] (the bind reuses the save indexes, which name these entries).

## 3. Past symptoms mapped to causes

| § | Symptom | Cause (identity terms) | Marker |
|---|---|---|---|
| §17, §202, docs/924 | second WeatherStone each load; marked stone gone, kept stone alive (45/44) | R4: the saved stone's lot is born, `sInstance` reads as the dead shell, live mode spawns a new stone (random id) on a community lot; the marked id then stands in for nothing | [V] mechanism (docs/924 + §2 R4), shell [V], China case [V] by §202 |
| §30.4, §31 | `Stairs` / `Pool` twins (`kept ... Stairs`, `twins=1`) | R10: lot load managers create-if-missing while the layer is skipped (random ids); the page-in brings the layer copy (stream id) | [V] call order and counts, [I] which manager makes stairs |
| §33, §188, §193 | hidden native-only count 2 -> 1; reload snap / page-in compare lose the page-in's hidden count | R8 counted by number, not id; the number was not carried over a world load | [V] arithmetic and source; identity of the native-only objects [I] |
| §98, §102 | owner-less effects grow by one per reload | R8: `[Persistable]` `VisualEffect` and saved effect records come back owner-less while `SetupEffects` makes new ones | [V] code, EA vanilla behaviour [I] |
| §107, §120 | tree twin lost across save / reload | EA's save-time SpeedTree merge (`0x95EC10` via imposter builder `0xACB8A0`) destroys same-model trees; vanilla too | [V] path, vanilla [I strong] |
| §142, §152 | JunkPile twinkle alive with field null after re-cloud page-in | R2 + R8: field on the old instance, new effect from `PersistPostLoad` or `OnStartup` | [V] writes, which of three candidates [I] |
| §189 | Mailbox / TrashcanOutside twins after save-load defer | our bind read 0 rows (vector moved by `push_back` growth), saved objects loaded NoScript, `EnsureLotObjects` made random-id copies | [V] |
| §192 | tomb treasure kept spawn read as twin | class-count rule, no id read | [V] |
| §199 | ownerless `CareerLocation` stand-in skipped EA's per-worker step | R2: `Career.mCareerLoc` instance not found; R1 owner id resolves null while the building is out | [V] |
| §200 | M18: type change ran on an empty lot | page-in is native first, script attach later; EA's helper ran between | [V] |
| §209 | keep-row originals read as kept spawns / hidden | the kept list is "script objects before the page-in", not "ids not in the mark" | [V] |
| §30.1, §46, §48, §60, §63, §95, §132 | holders (houseboat hull, spawners, tombs, urns, time statue, horse jumps...) | R1 / R6: world-start passes and id links read across lots; out lots answer "none" | [V] per row in those sections |

Every count rule in the stack exists because the check compared numbers or classes where ids were available.

## 4. One design: an id ledger per lot with roles and aliases

Replaces the count and class rules with one table, kept by `CloudedIdentity` (already the owner of `kCloudedStableIds`, §65).

**Ledger row** (per born / re-clouded lot, in memory; the per-save sidecar only, never the `.sims3`): `id`, `role`, `alias`.
- `W` content: an id read from the lot's stream (world file at the mark, page file, save). Taken from the native reader at the
  page-in (`0x939B60` id argument), never from a count.
- `S` spawn: a random-id object made while the lot was out or before the page-in, tagged with its maker (EnsureLotObjects,
  `TrySpawnWeatherStone`, tomb replay, harness `CbForceSpawn`, lot manager).
- `N` native-only: an id with no proxy; kept with its slot parent id (`parent` live -> part of the parent; no parent -> EA effect
  state, out of the lot count, as §98 does today).
- `alias W -> live id`: set only by the twin rule below.

**Twin rule (one rule for all):** at the page-in, a `W` id from the stream and an `S` object pair when they have the same
resource key, the same level and the same spot (0.05 m, each once; the §31 spot rule). The survivor is the one EA's own record
points to: a manager-made object (R10) or an object R4/R1 resolves to survives and the other is destroyed (lot without a
household, object not in use, as today); a stream copy survives otherwise and the `S` copy is destroyed. The ledger then records
`alias W -> survivor`. No pair = no alias; the check fails closed. The SpeedTree merge (§120) writes `alias removed -> kept` from
the native merge record. The stone fits the same rule with the static as the record, but docs/924 §4 pins the stone's lot (the stone
never leaves); that pin stays the stone fix and the twin rule covers old saves that already hold two stones.

**Check (page-in, round trip, ids op):** mark `W` set == live `W` ids + aliases; `S` and `N` rows are listed, never counted.

**References:** R1 resolves by id, nothing to do. R2 goes through the §65 catalogue (`CiRelease` / `CiReattach`), plus: a
reattach by an id that has an alias reattaches to the alias target instead of logging `dangling`. R4 statics: at the page-in,
every `[PersistableStatic]` slot that reads a dead shell whose saved id is now live is rebound to the live instance (one generic
walk over the global object group, in place of per-class fixes). R5 alarms are EA's own startup (unchanged). R9 Sims stay with
far-Sim / the stub (docs/385); Sim refs are not object identity.

**Goes away:** `CbDropArchTwins` / `ArchTwins` pairing as a count rule (becomes the twin rule), `HiddenNow`, `CarriedHidden`,
`sCbSaveHidden`, the `Hidden` carry in `CbLotState` (§33, §188, §193), `SpawnTwins` / `ReplayTwins` (§192), `StonePair` /
`CbPageInStonePaired` / `sCbHarnessStones` count-back (§202), `KeepRowOriginal` / `sCbMarkKeepNat` (§209: originals are `W`
by definition), `CbPageInTreeMerged` count-back (§120, becomes an alias from the merge record), the `twins=` class rule in
`CbSettleKept`, and the "mark ids lost at a world load" shortcut (§209; the ledger rides in the sidecar).

**Stays (not identity):** §189 `ClRowsIn` (native bind bug), §199 orphan-leave cleanup (behaviour on a missing building; the
ledger only removes the "owner not found" case when the building is live), §200 M18 late cleanup (ordering), §30 houseboat
pins and the holder levers (§46-§95: world-start passes, not references), §142 diag until its cause is known.

**Household exemption:** born and re-clouded lots never hold a household (mark and `RecloudDecide` refuse). The twin rule
destroys only on lots with `Household == null` and objects not in use; a household, selected or unknown-scope holder of an R2
reference refuses the page-out (unchanged §65.3). The ledger never changes what a household Sim sees: it changes what the check
counts and which of two copies stays. `[Experimental] HouseholdToo` does not apply (destroys and aliases are not
realistic-only answers).

**Risks:** (1) a wrong pair destroys a real object: same key + same spot + same level is required, unpaired copies stay and
fail the check; (2) a stream copy with state the `S` copy lacks (inventory, saved fields) is lost when the `S` copy survives:
only R10 manager objects and R4 statics keep the `S` copy, both stateless architecture or a singleton [I]; (3) the static walk
rebinds a field EA meant to stay null: restrict to shells whose saved id is live now; (4) the sidecar ledger and the save
disagree after a crash between save and sidecar write: the ledger is rebuilt from the stream ids at the next page-in and the
check fails closed; (5) random id colliding with a not-yet-created `W` id (64-bit draw, I-660-58a): the stream create fails,
the check reports a missing `W`.

## 5. Open questions

1. Which lot manager creates `Stairs` (pool `0xB6E4F0`, platform `0xB587D0`, or `+0x2E4`) and whether it reads the record's
   object id (then the alias could go the other way: keep the stream copy and point the record at it).
2. Whether the §189 held-half bind fills the same `PersistReader` table entry that `ReadReference` precreated (then R4 statics
   bind without a walk).
3. Meaning of bit 1 of the effect component `+0x18` byte in the `0x945200` veto (persist flag vs slotted flag), and whether
   §33's transient native-only object is a vetoed effect.
4. Whether the native-only objects next to a stone (§33, §188) are the stone's own effects (R8, `N` rows with the stone as
   parent) or a second script-less record.
5. A cheap native read of a lot's stream ids without creating objects (the `0x939870` / `0x939B60` pair) to rebuild `W` sets
   after a reload with no sidecar.
