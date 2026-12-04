# 922. RX-5 and RX-9: non-determinism sources, allowed inputs, and the lazy-stage verdict (DRAFT, not signed off) (2026-12-04)

> **DRAFT, not signed off.** §4-§7 are a proposed RX-9 verdict for Rodney to sign. Nothing in this doc changes a plan
> row, a switch or a stage until it is signed.

Static only, nothing built or run. Steam 1.67: `TS3W.exe` read with Capstone (installed `Game\Bin` copy); managed side
through the call-graph index of `tools/managed-callgraph.ts`; our far code read with `git show` on
`feature/fs8-hold-1204` (FS-5 .. FS-8) and `feature/fo7-promote-1204` (FO-5 .. FO-7). EA 1.69 not checked. No EA code
is quoted. Ledger: docs/51 §953. Data: `docs/data/rx5-nondeterminism.csv` (32 rows: source, where, used-by,
deterministic-if, our-rule). Markers: [verified] = read in the disassembly, the call graph or our source (place
given); [inferred] = follows from verified rows, not read end to end.

Packages: RX-5 and RX-9 of docs/340 §4 / §6.1. Inputs: docs/341 §5 (hazards H1-H11, first allowed-inputs list),
docs/345 §3.2, §8, §13 (SD-1), docs/350 §3.2, §8, §13 (SD-2), docs/344, docs/346, docs/349 (ST-6), docs/355 (SD-3),
docs/356 (RX-2a), docs/901 (RX-3, RX-4, RX-6).

## 0. Short answer

- **RX-5, EA side.** docs/341 §5 already lists the EA hazards (one shared script RNG, real-time deadlines, alarm heap
  order, object-keyed dictionaries). New here: **object ids of objects created in a session are wall-clock values**
  [verified]: `ObjectService_NewUniqueId 0x939680` calls `0x7CFC00`, a time-based id from `GetSystemTimeAsFileTime`
  and a high-resolution timer (`QueryPerformanceCounter` or `RDTSC`). So an object id is deterministic only for objects
  that come from the save stream or a park snapshot. New `SimDescriptionId`s come from `DownloadContent.GenerateGUID`
  [verified call; source inferred].
- **RX-5, our far code.** No `RandomUtil`, `System.Random`, `DateTime`, `Stopwatch`, `GetHashCode` or `Hashtable` in
  either branch [verified grep]. FS sorts everything it iterates and hashes sorted lines. **Six findings (N1-N6)
  break replayability** (§2): the FS world seed reads `Environment.TickCount` and is not the sidecar seed; `FarObjModel.Sweep`
  and `FarObjModel.DropAll` (fo7) walk a `Dictionary` unsorted into the running trace hash (DropAll also runs EA
  callbacks in that order); the FO trace hash is a running mix, not the sorted hash docs/350 §13.1 specifies; and the
  FO boundary pass is cut by a 2 ms real-time budget while no trace writer records its results yet.
- **Allowed inputs (§3):** the I1-I10 / J1-J11 lists of docs/345 and docs/350 stand, with two corrections. The
  object id (J3) is a recorded input per park episode, not a constant. There is one world seed for both machines,
  read back from the sidecar.
- **RX-9 draft verdict (§4):** L1 **no-go**. L2 objects **no-go** in this RC. L2 Sims (T4) **go**, opt-in, NPC
  residents only, under a wider rule than the hint. L3 **no-go in this RC**: the refill mechanism exists, but the 12-04
  census found 0 eligible lots on TB-Pro and on Isla Paradiso. Where this differs from the docs/901 §4 hints: §4.2.
- **§9 kill rule (§7):** the L2 row fires for objects, so the RC ships L0 objects plus T3 / T4 Sims. The "not
  replayable" row blocks any live switch until the §2 fixes land and DT-1 / DT-2 pass. The mods row cannot be judged
  until RX-2b runs.

## 1. RX-5: EA sources

The CSV has every row. The rows below are new or corrected against docs/341 §5.

### 1.1 Object ids are wall-clock values [verified]

| Step | Address | What it does |
|---|---|---|
| id draw | `0x939680` | calls `0x7CFC00(0)` for a 64-bit value, looks it up in the id hash (`this+0x10`, `0x939100`), redraws while a live object has it |
| generator | `0x7CFC00` | first call runs init `0x7CFAC0`; then `0x7CF930`, redrawn while equal to the last value (`0x11D8900`) |
| init | `0x7CFAC0` | `SystemTimeToFileTime` of 2006-01-01, `GetSystemTimeAsFileTime`, difference scaled (`0xF7EB40`, `0xF7ED70` by 100000); timer object at `0x11D8910` started with `RDTSC` or `QueryPerformanceCounter` (flag `0x11D8920`) |
| draw | `0x7CF930` | time now = start + elapsed from timer `0x4F32C0` (`RDTSC` or `QueryPerformanceCounter`); clock-sequence counter `0x11D88F0` when time did not move; 16-bit node `0x7CEC60` (cached at `0x11D88E4`); packed into the id |

What follows:

- An object loaded from a `.sims3` keeps its stored id (`0x939B60`, docs/901 §2.3). An object created after the load gets
  a new wall-clock id, different in every run [verified mechanism].
- docs/84 and docs/45 call the id "random"; it is time-based, not drawn from an RNG. The practical property is the
  same: unique, unpredictable, and different each run.
- The native host maps bucket by id (docs/45: `id_lo % 0x409`). Query results and EA task order follow those ids, so
  they also change from run to run (docs/341 H11, now with a cause) [inferred].
- **FO consequence:** `SeedObj(world, lot, objectId, mv)` (docs/350 §8.2), the `FarObjApply.Replay` sort key and the
  object trace lines are stable for objects that were in the save or in the park snapshot. They differ between two runs
  for objects that EA created after the snapshot (spawner output, dropped food, new trash) [inferred from the rows].

### 1.2 New descriptions and alarm handles

- `SimDescription.MakeUniqueId` is the only writer of `mSimDescriptionId` besides the setter, and it calls
  `DownloadContent.GenerateGUID` [verified, call graph]. The GUID source was not read [inferred: time or OS random].
  A Sim born or generated during the run gets an id that differs between runs.
- `AlarmHandle` is (lot id, `uint` id). The id comes from the per-manager counter `AlarmManager.mAlarmCounter`, which
  `AddAlarm`, `AddAlarmRepeating`, `AddAlarmDay` and `Read` write [verified writers; the +1 per add is inferred]. A
  handle repeats only if the same alarms were added in the same order since load. Between two live runs that never
  holds, because EA's own order is timing dependent (docs/341 H1-H4).

### 1.3 Unchanged from docs/341 §5

H1 (script MT, `RDTSC` seed), H2 (51 `new Random`), H3 (QPC deadline `0xD7F8B0`), H4 (1 ms stopwatch yields), H5 (tick
clock, float holders), H6 (alarm heap, equal-tick order), H7 (object-keyed dictionaries), H8 (camera LOD), H9 (native
RNGs), H10 (`DateTime.Now`, `Stopwatch`), H11 (task order). Not re-read here [earlier].

## 2. RX-5: our far code

Scope: `FarSim*.cs` and `FarHold*.cs` on `feature/fs8-hold-1204` (25dac45c); `FarObj*.cs`, `FarSidecar*.cs` and
`FarHubCore.cs` on `feature/fo7-promote-1204` (ff45b4bc). Method: grep for RNG, time, hash and float patterns, then a
read of every `foreach` over a `Dictionary` or `HashSet` and of every EA-list walk.

### 2.1 Breaks determinism

| # | Where | What | Effect | Fix |
|---|---|---|---|---|
| N1 | `FarSimShadow.FsStart` (both branches, line 111) | `WorldSeed` mixes `System.Environment.TickCount` with the sim tick and the world | every FS draw (`FM.Seed`, `RelDriftDay`) changes per session; the comment marks it as the shadow-build seed (docs/345 §14) | read the one sidecar seed (N2); never `TickCount` |
| N2 | `FarSidecar.FsSeed` (fo7) | seed = FNV(world name) xor `SimClock.CurrentTicks` at first use; not read back at load ("per session until ts3native keeps it") | FS and FO use **two different seeds**, against docs/345 §8.2 and docs/350 §8.2 (one `W.seed`); the first-use tick depends on the frame | write `W.seed` once per world, read it back at load, both machines use it; until then DT-2 logs it from run 1 and injects it into run 2 |
| N3 | `FarObjModel.Sweep` (fo7) | `foreach` over `sRecs` (`Dictionary<ulong, Rec>`) -> `Drop(WhyGone)` -> `Unpark` -> `Log` -> running `TraceHash` | trace hash depends on dictionary order when two or more records go in one pass | `sTmp.Sort()` before the drop loop, as `FlushParked` already does. The fs8 `Sweep` writes no trace and is order-free |
| N4 | `FarObjModel.DropAll` (fo7) | `sTmp.AddRange(sRecs.Keys)` unsorted -> `Drop(WhyAll)` -> `Unpark` -> `Log` and `FarObjApply.Run` | trace hash **and the order of EA callbacks across lots** depend on dictionary order at switch off, stand-down, travel, Edit Town and quit | `sTmp.Sort()` after `AddRange` |
| N5 | `FarObjModel.Log`, `FarObjClasses.Edge`, `FarObjApply.Replay` (fo7) | `TraceHash = TraceMix(TraceHash, ...)` in event order | docs/350 §13.1 asks for a hash over lines sorted by (tick, lot, object). FS does this (`FarSimModel.TraceHash` sorts by `CmpTrace`); FO does not, so any order difference changes the FO hash | sort before hashing as FS does, or make every producer sorted (N3, N4) and state event order as part of the trace |
| N6 | `FarHubCore.More` + `FarObj` `sFoStep` (fo7; also fs8) | the FO boundary pass stops on a real-time budget (`kBudgetUs` 2000, forced 500; clock in µs), checked every 8 lots | the tick at which a lot is judged, parked or promoted (`Log(..., now, ...)`) depends on frame time | the pass result is a J7 input: record it before acting (docs/350 §3.2 class R), or slice by count. **No `FarTrace` input writer exists on either branch** [verified grep], so DT-2 cannot pass yet |

### 2.2 Order-dependent but harmless (test or diagnostic only)

| Where | What | Why harmless |
|---|---|---|
| `FarObj.FmBlockClass` (fo7) | earliest-due timer over EA `AlarmManager.mTimers`, ties by dictionary order | names the class in a block counter; no machine state |
| `FarSimPark.FpPickNpc`, `FarHoldSims.FhsPick` (fs8) | first or nearest NPC over `LotManager.Actors` by float distance | harness pickers; a repro that needs the same Sim twice should pass the id |
| `FarHold` check `parkfar` (fo7) | farthest lot over `AllLots`, float ties | harness command |
| `FarObjModel` float fields (fo7: `ParkEdgeM`, `NearEdgeM`, `MinPulseM`, `Rec.X/Y/Z/R`, `Rec.ZombieOwed`) | float in model source | boundary judge only, so they produce J7. docs/350 D9 still forbids float fields in model source: move them out or exempt the judge. `ZombieOwed` reaches EA at go-near and is better kept as integer minutes |

### 2.3 Checked and clean [verified]

- `FarSimModel`: due heap ordered by (Due, Id) (`Less`), trace hash over sorted lines, no float or object key.
- `FarSimShadow`: Sim pass sorted (`sFsPass.Sort(FsCmpSim)`), venue list sorted, `Need` names sorted before output.
- `FarSimParkCore.TimedOut`: sorted. `FarObj` lot pass: `sFoIds.Sort()`. `FarObjModel.FlushParked`: sorted.
- Count-only or collect-then-remove walks (`FarSimOwnCore` `mOwned.Values`, `FarHoldSims` `mTimers` count,
  `FarObj` `sFoOwed.Keys`): order-free.
- `FarObjClasses` models: counter PRNG only. EA's own `RandomUtil` reshuffle (Tree of Prosperity) runs only inside the
  EA callback at go-near.
- `FarObjApply.Replay`: total order (nominal tick, object id, handle). Deterministic inside a run and for snapshot
  objects; for objects created after the snapshot, see §1.1.

## 3. Allowed inputs for SD-1 and SD-2

### 3.1 SD-1 (far Sims, docs/345 §3.2): I1-I10 stand, with these notes

| # | Input | RX-5 note |
|---|---|---|
| I1 | sim tick | integer ticks only (H5) |
| I2 | world seed, model version | **one** `W.seed` shared with SD-2, written once per world and read back at load; not `TickCount` (N1, N2) |
| I3 | `SimDescriptionId` | constant only for descriptions that exist at go-far; a description created later enters through I8 (scope change) (§1.2) |
| I4 | go-far snapshot | recorded |
| I5 | tuning tables | constant per load, `tuneHash` |
| I6 | world-history ring | recorded |
| I7 | boundary event | recorded R; the tick a pass reaches a Sim is frame dependent, so it **must** be recorded |
| I8-I10 | forced, plan-changing, EA predicate answers | recorded R / P before use |

### 3.2 SD-2 (far objects, docs/350 §3.2): J1-J11 stand, with these changes

| # | Input | Change |
|---|---|---|
| J2 | world seed, model version | same `W.seed` as I2 (today a different seed, N2) |
| J3 | lot id, object id | **lot id constant; object id recorded** (part of J4, the park snapshot). An id is a wall-clock value for objects created in the session (§1.1). DT-2 compares objects present in the rewind snapshot; an object EA creates later is matched by (lot id, slot, nominal tick), not by id |
| J7 | boundary event per lot | recorded R; the FO pass is cut by real time (N6) |
| J8 | forced events | an EA alarm handle is a tiebreak inside one run, never a replay key (§1.2) |

### 3.3 Never an input (both machines)

`RandomUtil`, `RandomGen`, `System.Random`; `DateTime`, `Stopwatch`, `Environment.TickCount`,
`QueryPerformanceCounter`, any µs clock (allowed only for timing counters that feed no decision); iteration of any
`Dictionary`, `HashSet` or `Hashtable` that feeds a trace line, an EA call or a budget cut without a sort first;
`GetHashCode` or any address; EA task order, `LotManager.Actors` or `AllLots` order unsorted; EA alarm heap order;
float in model state; a new object's id or a new description's id as a seed before it is recorded. The D9 regex of
docs/345 / docs/350 should gain `Environment.TickCount` and a "foreach over a Dictionary without a following Sort"
review rule (a regex cannot see the sort).

## 4. RX-9: verdict per stage (DRAFT)

### 4.1 Table

| Stage | Draft verdict | Evidence | Condition to revisit |
|---|---|---|---|
| L1: script object kept, native parts released | **no-go** | one allocation per object with every component inside; nothing can be released alone; EA already drops scene nodes of inactive lots (docs/344 §2.1, docs/901 §1.4) [verified there] | none in this RC |
| L2 objects: destroy, record, re-create | **no-go in this RC** (parked since 2026-11-26) | re-create with the same id works natively only (`0x937F60` / `0x93A1E0`), never from script (docs/901 §1.2); re-create makes a new managed instance, and destroy fires side effects (docs/901 §1.3); 88 hot world-query types (docs/356 §3.3) need a facade and a class allow-list (O1 open); 12-04 census: 67% of TB-Pro objects are held because a Sim is on the lot, so few objects would qualify | a leaf-class pilot on the WS-0 world after LZ-1 measures memory at stake; RX-2b in |
| L2 Sims (T4: `SimDescription` only, `Sim.Placeholder` on the home lot) | **go, opt-in, NPC residents only**, under the rules of §4.3 | ST-6 (docs/349 §0: no blocker, eight rules); RX-6 (docs/901 §3: description-driven systems null-safe except careers C-a .. C-h, W-1, W-2, and elder death P6); EA already holds adult placeholders for its off-screen age-up | RX-2b rows for NRaas walks; FS-16 repros |
| L3: far lots never loaded | **no-go in this RC** | no per-lot load skip in EA (`0x11E90F4` is global `ResetScriptState`, docs/901 §2.5); a `.sims3` lot loses its saved script state if skipped; refill from the world file works only for lots the save wrote empty (docs/370 manifest). 12-04 census: TB-Pro 0 of 84 lots cloudable, Isla Paradiso 0 of 120 | belongs to clouded P2 (load time, born-paged lots), not to this RC's lazy ladder |

### 4.2 Where this draft disagrees with the docs/901 §4 hints

1. **L2 Sims rule is too narrow as worded.** The hint is "never let EA change a career level on a description with no
   Sim". Two of the throw sites are not level changes. C-a (`LawEnforcement.RegularWorkDayEndAlarmHandler`) is the
   work-day end, and C-c (`Medical.RemoveLotAlarm`) runs on the work-day end and in the death cleanup (docs/901
   §3.2). docs/901 §4's own materialise list already says "level change or work-day end". The signed rule should be
   §4.3 rule 1.
2. **L3 "go by refill" is not a go for this RC.** The mechanism holds (docs/901 §2.5, §5). But the 12-04 census found
   no eligible lot on two lived-in worlds, and docs/340 §3.6 keeps L3 out of the RC. The draft calls it a no-go here
   and moves it to clouded P2. Refill helps only the load of lots that equal the world file.
3. **L2 objects: ids are a build cost, not a non-issue.** The hint says ids are not the blocker. That holds for the
   id value. A re-create with a chosen id still needs a native call, because no script path carries an id. And per
   §1.1 an object EA creates while the lot is recorded gets a wall-clock id. This does not change the no-go; it adds
   a line to any later pilot's cost.
4. **L1 no-go: agreed.**

### 4.3 Rules attached to "L2 Sims go" (for FS-16)

1. EA must never run a career level change (`PromoteDemote.Execute`, `PromoteSim`, `DemoteSim`, `SetLevel`,
   `OnPromoteDemote`, `GivePromotionRewardObjects`), a work-day end, or the career cleanup at death on a description
   with no Sim. The Sim is materialised first, or the call is skipped and the model credits the change at go-live.
2. An elder near the end of its lifespan is not T4 eligible. `AgingManager.AgeTransitionWithoutCake` is an on-demand
   guard site (docs/349 P6).
3. The eight docs/349 §1.5 rules (P1-P8), including the household-switch orphan (P4).
4. The 9 writing Sim-object enumerators of docs/356 §4.1 are accepted as "far Sim not in the list". The exception is
   `SocialComponent.FindSimsOfRelationshipType` (O3, household-facing): its 13 sites need a read before ON.
5. Opt-in and default off in this RC whatever the numbers (docs/340 §10).

## 5. Facade rows for LZ-4 (only if L2 objects is ever signed go)

From docs/356 §2 and §5 and docs/901 §4. The managed forwarders are the patch points; the native entries are the
fallback.

| # | Row | Entry | Answer for a recorded lot |
|---|---|---|---|
| F1 | world get | `Sims3.SimIFace.Queries.GetObjects(Type)` (native `0xD798F0`, slot `+0xC0`) | type on the 88 list or unknown: materialise every record assignable to it, pin, log the site; else live objects only |
| F2 | world count | `Queries.CountObjects(Type)` (native `0xD74C00`, slot `+0xC4`) | from the record table by class and base types |
| F3 | global get | `Queries.GetGlobalObjects` (`0x749DD0`) | as F1 |
| F4 | global count | `Queries.CountGlobalObjects` | as F2 |
| F5 | world lot | `WorldLot.GetObjects<T>` / `CountObjects<T>` overrides | as F1 / F2 (they ask for global objects) |
| F6 | lot and range forms | `GetObjectsOnLot`, `GetObjectsInRange`, `CountObjectsOnLot`, `CountObjectsInRange` | a named record lot: materialise that lot first |
| F7 | id lookup | `Simulator_GetTaskImpl 0x76CA60` miss on a recorded id | materialise the record's lot |
| F8 | description miss | `SimDescription.Find` miss -> world `Urnstone` query (docs/356 §4.3) | `Urnstone` stays live, or misses are answered from a table |
| F9 | all keys | `Simulator_GetAllSimulationObjectKeysImpl 0x76D3D0` | no EA caller; a mod call materialises everything and logs |
| F10 | unknown site | any world-wide query for a type on no list | materialise everything assignable, log once, pin (docs/356 §5 item 4) |

## 6. Sites that force "materialise"

**Objects:** F1, F3, F5 and F10 for the 88 types of docs/356 §3.3; F6 on a record lot; F7; `Lot_SetActive 0xAC20E0`;
save (flush, docs/353), travel, Edit Town; lots that EA services or story progression are using; a lot with a fire;
compat rows (docs/340 §3.6).

**Sims (T4):** M1 prom, M2 household switch, M3 moving (docs/349 §2.3); §4.3 rule 1 (career level change, work-day
end, career cleanup at death); §4.3 rule 2 (elder near the end of life); a household Sim's interaction, phone call or
invite that targets the Sim (docs/341 §6.2); the save flush (docs/345, docs/353); `FindSimsOfRelationshipType` from a
household Sim if O3 shows a far friend can be asked for.

## 7. The §9 kill rule applied

| §9 row | Sign today | Draft action |
|---|---|---|
| World-wide queries make L2 unsafe | 88 hot types with iterate-write sites unhooked (docs/356); ids not choosable from script (docs/901) | **fires for objects:** L2 no-go for all object classes. L1 has nothing to strip (§4.1), so the RC ships **L0** for objects (parked, kept) |
| The machine is not replayable | N1-N6: seed from `TickCount`, two seeds, unsorted dictionary walks into the FO hash, real-time slicing with no input record | **fires before any live switch:** fix N1-N5, add the J7 / I7 input writer (N6), then DT-1 and DT-2 must give equal hashes |
| Mods query or tick far objects | RX-2b not run | cannot be judged; T4 and any later L2 pilot stay opt-in until RX-2b rows exist |
| Lazy gives no memory | LZ-1 not run. Census: TB-Pro 0 of 84 lots cloudable, 67% of objects held by "a Sim is on the lot"; Isla Paradiso 0 of 120, 36% held by roles, situations and services, 31% by Sims on the lot | points toward "stop phase L after LZ-1"; confirm with LZ-1 |
| A household Sim, lot or object is touched | O3 (`FindSimsOfRelationshipType`) open | read the 13 sites before T4 ON |
| Save differs from vanilla | flush design in docs/353 | unchanged: no ON without a clean save matrix |

Census figures are the 12-04 clouded census runs (TB-Pro, Isla Paradiso; `fix/cloudedcensus-log-1204`), as reported
for those runs. They were not re-run or re-derived here.

## 8. Open points

1. `0x7CEC60` (16-bit node) and the bit layout of `0x7CF930` were not decoded; only "time-based" matters here.
2. `DownloadContent.GenerateGUID` source not read (§1.2).
3. Mono `Dictionary<ulong, ...>` enumeration order (slot order vs. bucket order) was not re-read; docs/341 H7 says
   bucket order. Either way it depends on more than the key set, so the rule is the same.
4. Whether N6's real-time slice can move a park decision across a sim-minute edge was not measured; the rule
   (record J7) makes it irrelevant.
5. RX-2b (mods) is the missing input of RX-9.
6. EA 1.69 addresses.

## 9. How to re-check

- Native: Capstone over `TS3W.exe` at `0x939680`, `0x7CFC00`, `0x7CFAC0`, `0x7CF930`, `0x4F32C0`; import slots
  `0xF9519C` (`SystemTimeToFileTime`), `0xF95254` (`GetSystemTimeAsFileTime`), `0xF953B8` (`QueryPerformanceCounter`).
- Managed: call graph `game-copy/analysis/callgraph/index.json`, field writers of `SimDescription::mSimDescriptionId`
  and `AlarmManager::mAlarmCounter`, callees of `SimDescription::MakeUniqueId`.
- Our code: `git show feature/fo7-promote-1204:mods/ts3fixes/src/FarObjModel.cs` (`Sweep`, `DropAll`, `Log`,
  `FlushParked`), `FarSidecar.cs` (`FsSeed`), `FarHubCore.cs` (`More`, `kBudgetUs`), `FarSimShadow.cs` (`FsStart`);
  grep pattern list in §3.3.
