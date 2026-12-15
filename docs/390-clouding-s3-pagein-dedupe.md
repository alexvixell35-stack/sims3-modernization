# 390. Clouding S3: page-in / page-out dedupe (2026-12-08, built, static counts, NOT RUN)

Lane S3 of docs/389 §4 (rules R1-R3: clouding-only code paths, light cost lines, ship on static counts). Two commits, one lane:
- r1 on `perf/s3-pagein-dedupe-r1-1208` (base `bugfix/census-objdiff-identity-1208` 75d84c4e0, r1f): CloudedCensus, CloudedIdentity
  (+ CloudedIdentityCore), CloudedReplay, CloudedBornUrn.
- r2 on `perf/s3-pagein-dedupe-r2-1208` (base `bugfix/preload-ring-gate-1208` db3804196, r2j): CloudedRecloud, RecloudCore and
  CloudedBorn (`CbState`, `CbSpawns`; docs/389 rows 18/19 name them under S3 though the file list names only CloudedRecloud).

Every change returns the same answer as before (same objects, same order where order is read); no new switch (each runs only where
the clouded code already runs, R1). Ledger: docs/51 §719.

## 1. What changed (before -> after, docs/389 §2 rows)

| row | path | before | after | proof of equality |
|---|---|---|---|---|
| 20, 23 | `CldPinOf` (r1), `RcObjectsRefusal` (r2): assembly verdict | 1 `AssemblyName` alloc per object (N_world at the mark, N_lot per page-out) | 1 per type (~100-700 types) | same `Array.IndexOf(kCldGameplay / kRcGameplay, name)` per type [verified, code] |
| 8 | `CldServiceRefers` / `CldExplicitRequest` (r1) | `GetField("mLotsRequested")` + type-chain list per (lot, service) | field once, chain per service type | same FieldInfo, same names [verified, code] |
| 22 | `CiMarkDestroy` (r1) | `List<ulong>.Contains`, <= 2943 compares per destroy | 1 dictionary lookup (`sCiMarkSet`, built in `CiMark`, cleared in `CiMarkClear`) | same ids; the list stays for the ordered readers |
| 14 | `CiWalkHits` (r1) | per node: `Namespace.StartsWith`, per field: `Type.field` concat + `GetValue` | per type once: BCL verdict, keys, walked fields; leaf-only fields (delegate, Type / MemberInfo declared type) not read | a leaf-only field's value is always a leaf (`CiStep` returned at once); order and keys kept [selftest] |
| 13, 16 | `RecloudCore.Children` (r2, used by `RcReach` for `RcFacts` and by `RcDangling`) | `GetValue` on every `Fields(t)` field | `WalkFields(t)`: per-type cache of `Fields(t)` minus leaf-only fields | same children, same order, same budget answer [selftest] |
| 16 | `RcNulled` (r2) | per ref: scan of `RcRefFields` with a `Type.field` concat per field (~1M concats on a 2943-object lot) | per type name map, first match kept | same field as the first-match scan [selftest wiring] |
| 16 | `RcFinish` + `RcRestoreFx` (r2) | 2 `RcCensus` per re-cloud page-in | 1 when no effect was lost (`RcRestoreFx` changed nothing); 2 otherwise | the early return has no side effect; `LostFx` does not change the list [verified, code] |
| 16 | `RcRestoreFx` on-lot test (r2) | `List.Contains` per effect | set | same ids |
| 17 | `RcFxOnList` (r2) | N_lot `LotObject` icalls per page-in | 0 when no object type on the lot has an effect field (`RcFxFields`); else as before | no effect field = `RcFxOf` empty = nothing moved [verified, code] |
| 18 | `CbState` kept spawns (r2) | `keep.Contains` per lot object; one lot query per kept spawn for `keptOff` | set; one lot query for all kept spawns | the `keptOff` loop only reads, so each query returned the same objects [inferred, §719-1] |
| 19 | `CbSpawns` (r2) | 3 lot queries + 2 `List.Contains` per object | 1 query, the ensure / pond hook rules per object | `CbEnsureObjects` / `CbPonds` only read [verified, code]; same objects per query [inferred, §719-1] |
| - | `BuWorldLoaded` (r1) | U x S `WorldBuilderDeath` reads, P x U parked scan | 1 claimed-grave set (S), parked set | `WorldBuilderDeathComponent.mUrnstoneID` is set only in its constructor; parking creates no Sim [verified, decompiled]; a throw while building = per-urn read as before |

Cost lines (R2, `DiagLine`, at most 200 per session each): `clouded: cost ciwalk` (nodes, field reads, us) and `clouded: cost replay`
(us per page-in replay) in r1; `clouded: cost rcwalk-house` (nodes of the household reach walk, us) in r2.

## 2. Stayed a full scan (not provably equal)

- **Replay world queries** (row 15, `CbWorldStartReplay` steps, `CbOwnablesReplay`, WBD steps, `SwCeCatchUp`): each step filters
  `Queries.GetObjects<T>()` by `LotCurrent == lot`. `LotCurrent` is the root parent's (or first Sim ancestor's) managed `mLotCurrent`
  [verified, GameObject.cs]; `lot.GetObjects<T>()` is the native per-lot list (`Query_GetObjectsOnLot`). The two differ (parented
  objects, a native list change with no managed event, docs/274 [verified]), so a lot query can miss or add an object. Kept; the
  replay cost line gives the real time per page-in. To lift: prove per step in the native query (lot list = LotCurrent set for that
  class) or use the N2 lot journal (docs/389 §4).
- **`RcFacts` / `CiWalkHits` one walk per save batch** (rows 13, 14): the batch runs across frames with the game running (`ScStep`,
  one lot per job). The household reach and the NPC description refs can change between lots through any field, not only a queue
  insert, so a household-generation bump does not prove the cached walk equal. Kept per lot; the per-type field work above applies.
  The bucket itself is also not lot-independent: `CiStep` does not walk into a `CareerLocation` on the lot it is asked about, but does
  for other lots, so one walk would reach different nodes.
- **`CbStateMk` detail on mismatch only** (row 18): the detail lists (`Lv`, `Inv`, `NatKeys`, `NoScript`) feed the round-trip and
  object-diff lines; moving them behind a mismatch changes what those readers get. Kept; only the set / one-query parts above.
- **`CbSpawns` result kept per page-in** (row 19): the four calls are separated by page-in work that creates and moves objects. Kept
  per call (one pass each).
- Not done, too small to matter: `RcFxDispose` delegate binding (one cached MethodInfo already, a few effects per lot); replay
  `GetField` / `GetMethod` lookups (~30 per page-in next to the world queries).

## 3. Checks

Selftests: `tools/selftest/cloudedidentity` (r1: leaf-only rule, same children / order on a mixed type, glue shapes for every r1
change, 3 new mutants) and `tools/selftest/recloud` (r2: same, plus 10 wiring checks each with its own mutation). Correctness in game
comes from the queues docs/389 S3 names (integ, rc1k, bornurn, l1, holders); census and id-check regexCases unchanged. No queue and
no chain here: a merger joins the lanes.
