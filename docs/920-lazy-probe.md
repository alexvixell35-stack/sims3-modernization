# 920. Lazy probe (LZ-1): what far lots hold and who asks for it (2026-12-04)

2026-12-04 (UTC). Package LZ-1 of docs/340 §6.5. Built, default off, **NOT RUN**: the queue is written and dry-run only.
Branch `feature/lz1-lazyprobe-1204` (on main `c72e8c62`). Depends on RX-2a (docs/356, done) and CP-0 (met).

Marks: [verified] = read in this session; [inferred] = concluded, not read; [estimated] = a number from a model, not a
measurement.

## 0. Short answer

- `lazyprobe` (ts3fixes switch, default off, read-only) measures, per world, what lazy instantiation (docs/344) and the
  clouded progressive load (docs/370) would have to keep out of memory on far lots, and how often EA's world-wide
  queries would ask for those objects.
- Output per world: one summary line every 60 sim-minutes, one line per lot the first time it is seen far, and a final
  table (`Fixes.LazyProbeDiag("table")`): MB at stake on far lots, far objects by class, and hits per RX-2 site per
  sim-minute.
- Bytes are **[estimated]**: 2.0-4.5 KB per object from docs/344 §5. No per-object size reader exists; the docs/362
  main-heap reader gives heap totals only.
- The probe changes nothing: it never moves, cancels, parks or skips anything, and the hooked queries return EA's answer.
- Gate (docs/340): 3 worlds PASS, with MB at stake and hit rate per site per world reported. Queue `lazyprobe-lz1-1204`.

## 1. What is measured and how

### 1.1 Far lot

The probe uses the far rule that exists today: the FarLight boundary rule of docs/350 §4 / docs/358 (`FarObj.cs`,
`FarObjModel.Judge`) [verified]. A lot is far when all of these hold:

- `FarLotExempt(lot)` is false (`FarHold.cs`): not the world lot, active lot or home lot, and no household, selected or
  unknown-scope Sim is on it. Unknown scope counts as exempt.
- It is not a houseboat lot, and no Sim is on it (`GetAllActorsCount() == 0`).
- The nearest viewer (`FarViewerDist`: camera position, camera target, household Sims) is farther than
  `FarObjModel.ParkEdgeM` (200 m, docs/331) from the lot's bounding circle (`UfLotShape`). A lot with no corners is never
  far, as in FarLight.

Not applied: the dwell time (30 sim-minutes) and the never-far rows X1-X12 of docs/350 §4.3. So the far set is an upper
bound of what FarLight would hold. The rows need FarLight's pass state, and reading them from the probe would change that
state.

### 1.2 Sampler (cost budget)

- A `NeverPersisted` repeating alarm on `AlarmManager.Global` runs once per sim-minute. It is added at every world load
  (`UfTpCleanupWorldLoad`, the same ride as dormantprobe). With the switch off, it only reads the switch.
- Each pass samples `LazyProbeCore.kLotsPerPass` = 4 lots in turn. A world of ~100 lots is fully sampled every ~25
  sim-minutes. The lot list is read again each time the cursor wraps.
- For a far lot: `lot.GetObjects<GameObject>()` (Sims left out), counted by runtime class. A near lot keeps only its
  "not far" mark. The probe's own lot walk is not counted as a query hit.
- The longest pass time is counter 5289 (microseconds, EA `StopWatch`). It has not been measured in game.

### 1.3 Query hits (RX-2 sites)

The RX-2 sites are the 1,270 rows of `docs/data/world-query-census.csv`. The object families go through the managed
`Sims3.SimIFace.Queries` forwarders (docs/356 §2.2) [verified, SimIFace.dll]. Count only; the answer is never read or
changed:

| Family (census `family`) | Choke point | Hook | Sites in the census |
|---|---|---|---|
| `objects-all` | `Queries.GetObjects(Type)` | new swap `LzQueryHook.AllHook` | 303 (also the 32 `GetObjects<Sim>` sites of `sims-all`) |
| `objects-count` | `Queries.CountObjects(Type)` | new swap `LzQueryHook.CountHook` | 22 |
| `lot-scoped` (not an RX-2 site) | `Queries.GetObjects(Type, ulong lotId)` | existing `SpatialCacheHook.GetObjectsHook`, one count line | docs/344 §3.3 rule 1 |

- A site is keyed by family plus the queried type. It joins the census by `family` plus `type` (the type's short name).
  The call-site line is not known at the choke point, because a stack walk per call would cost too much.
- **Hit** for a world query: the answer holds at least one far object. This is the queried type's far instances, taken
  from the sampled class table: the type is a far class, a base class of one, or an interface of one [inferred].
- **Hit** for a lot-scoped query: its lot is far by the last sample of that lot.
- Not hooked: `GetGlobalObjects` (lot-less objects, 4 census rows, load time), the range and room forms (they name their
  centre or lot and are not in the census), `LotManager.Actors`, lots, households and descriptions. Those stay in every
  stage (docs/356 §0).
- Off: each hook reads one static bool (`sLzOn`) and calls EA's method. On: one dictionary update per call, on the sim
  thread only (`OnWorker()` calls pass through uncounted, docs/128 G-M3).

## 2. Switch, counters, output

- Switch `lazyprobe`. It is a managed ts3fixes switch (no native part, so it has no `[Diag]` ini key), default off
  through the `default: return false` rule. The agent knows the name (`PatchHandlers.cs`).
- Counters 5272-5289 (`docs/registry.md`, agent names `lazyprobe_*`): passes, lots sampled, far lots, far objects, MB
  at stake low and high (x10, [estimated]), calls per family, lot-scoped calls on far lots, world calls that hit far
  objects, sites, far classes, summary lines, lot lines, errors, world hooks in (0-2), longest pass in us.
- Log lines (`ts3native.log`, prefix `ts3fixes: `). They hold lot ids and class names only, never Sim, lot or player
  names. They are capped per world load: 400 lot lines, 200 summaries.
  - `lazyprobe: lot=0x<16 hex> objects N classes K, lo-hi KB [estimated], edge D m`: written the first time a lot is seen far.
  - `lazyprobe: summary world <W>, sim-min M, lots L sampled S far F, far objects O (C classes), at stake lo-hi MB [est],
    world queries .. (../sim-min) far hits .., lot queries .. far ..; top classes ..; top sites ..`: written every 60 sim-minutes.
  - `LazyProbeDiag("table")` writes the same head as `table world`, a bytes note, then 10 rows each: classes (far objects,
    far lots, MB), sites (calls, calls per sim-minute, far hits per sim-minute, far instances) and far lots by object count
    (`top lot=0x...`).
  - `LazyProbeDiag("counts")` writes the read-back: `counts; sampler on|off, switch on|off, hooks n/2, ...`.

## 3. Join with the clouded census

The clouded census (docs/370 P1, `CloudedCensus.cs` on `wip/feature/clouded-load-1204`, not on main yet) writes
`cloudedcensus lot=0x<16 hex> ... -> <must-load reason>` per lot at world load. It uses `CloudedCore.Decide` for the
reason. The probe writes the same key, `lot=0x` plus the 16-digit upper-case hex `LotId`, so one log joins line by
line. Each far lot's MB at stake then gets the census reason: cloudable, or the first must-load rule. The probe does
not call `CloudedCore` and has no lot classification of its own, because `CloudedCore` is not on main. Once both
switches are in one build, run `cloudedcensus` and `lazyprobe` together. The sum of far-lot KB over the cloudable lots
is what clouded load would keep out of memory, and the remainder is held back by a must-load rule.

## 4. Queue and gate

`tools/harness/queues/lazyprobe-lz1-1204.json`, about 60 min of game time. It is dry-run only:
`node tools/harness/queue.ts tools/harness/queues/lazyprobe-lz1-1204.json --dry-run` gives
`preflight: ok`, 4 of 4 jobs.

| Job | Save | Window | Repro |
|---|---|---|---|
| `bp-lz1-smoke` (stops the queue on fail) | Baseline-BP | 3 min | `lazyprobe-readback` (table 150 s in) |
| `sv-lz1-probe` | Baseline-SV-Spring | 10 min | `lazyprobe-table` (table 8 min in) |
| `bp-lz1-probe` | Baseline-BP-Spring | 10 min | `lazyprobe-table` |
| `ip-lz1-probe` | Baseline-IP-Spring | 10 min | `lazyprobe-table` |

A job passes with all of these:

- the switch read-back `sampler on, switch on, hooks 2/2`;
- at least one summary line and one lot line;
- a table line with far lots and far objects above 0;
- `lazyprobe_errors` 0, no `errors [1-9]` line and 0 script errors.

The numbers for the gate come from each world's `table world` line and its site rows. Build set `game-copy/lz1-1204/`
is the far1129 native (0.36.308-m395, asi sha256 `127a3a63`, as fs5-1204) plus the ts3fixes and ts3agent packages
built from this branch.

## 5. Limits

- Bytes per object are one range for every class [estimated]. Freed managed objects return no address space on EA's
  Boehm heap (docs/344 §5). So "MB at stake" is an upper bound of the native side plus delayed heap growth, not a
  largest-free-block gain.
- The far set is an upper bound (§1.1). A lot's sample is as old as the sampler cycle, about 25 sim-minutes on a
  100-lot world. The camera can move in that time.
- Far instances of a queried type come from the class table, not from the answer itself. The call-site line is not
  known at the choke point.
- Mods that call `Sims3.SimIFace.Queries` are counted with EA's sites, because the key is the type, not the caller.

## 6. What LZ-2 needs next

LZ-2 (lot record round-trip) is parked with LZ-3 .. LZ-7 (docs/340 §6.5, 2026-11-26). Before it is unparked:

- Run this queue. The MB at stake per world tells whether a lot record is worth building at all. docs/344 §5 expects
  under 20 MB native on today's worlds.
- The top far classes from the tables are the first class list the record must hold (docs/344 §6.3).
- The site rows with far hits are the materialise list LZ-4 starts from (docs/356 §3.3).
- SD-4 (the sidecar format, docs/343) and FO-5 (the FarParked model) are still open dependencies of LZ-2.

## 7. 4x and streamed worlds

The probe has no world-size constant. The sampler cycle grows with the lot count (4 lots per sim-minute). On a
400-lot world that is about 100 sim-minutes per cycle. Raise `kLotsPerPass` there if a fresher sample is needed. The
log caps (400 lot lines) cut the per-lot lines on such a world. The table's top-10 rows and the summaries still cover
every lot.
