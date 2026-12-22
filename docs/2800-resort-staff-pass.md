# 2800. Resort staffing pass: one household map instead of one Find per staffed object (`resortstaffpass`)

2026-12-22. Built from decompiled code, offline checks only, NOT RUN in game. Switch `resortstaffpass`
(tuning `kResortStaffPass`), **default ON** (exact performance fix: same results as EA). Counters 30100-30103.

## Cause [verified, decompiled Sims3.Gameplay.Services.ResortWorker]
- `ResortWorker.FindAssignment` (ResortWorker and its subclass ResortWorkerBar, run from `Services.Simulate`, one
  service per 30 ticks) ends every pass, hire or not, in `ValidateWorkersInternal(removeOld: false)`.
- That loop runs `SimDescription.Find(info.DesiredSimDescriptionID)` and `mPool.Contains` for every entry of
  `mWorkerInfo`: every staffed resort object in the world (desk, bars, food stands), visited or not.
- `SimDescription.Find` walks `Household.sHouseholdList` and each household's members until the id matches; a miss
  also runs a world `Queries.GetObjects<Urnstone>()`, then the tutorial and early-departure lists.
- The desired ids differ per object (`CanSimBeAssignedToLot` refuses a Sim already desired elsewhere), so a pass costs
  one household walk per staffed object. One of the three live-mode stall samples with a resort frame in our Isla
  Paradiso logs sits here (`ValidateWorkersInternal > SimDescription.Find`). Not a measured hot spot: a small exact saving.

## Fix
`ResortStaffPass.cs` swaps `ResortWorker.ValidateWorkersInternal` (inherited by ResortWorkerBar, one swap covers both):
- `removeOld: true` (the daily pool clean-up), edit-in-game, `GameStates.IsStartingVacation` and passes over fewer than
  3 objects run EA's body unchanged.
- Otherwise EA's loop runs with the lookups served by one map built from a single walk that mirrors Find:
  households in `sHouseholdList` order, the previous-traveler household skipped (Find skips it for every id outside a
  vacation start), the first description per id kept (Find returns the first match).
- An id the map does not hold goes to EA's own `SimDescription.Find` (urnstones, tutorial, early departures stay EA's).
- After `GetHireableSimDescriptions(4)` runs (the only call in the loop that can add descriptions, through
  `CreateNewNPCForPool`) the map is dropped and the rest of the pass uses EA's Find.

### Why it is exact
- Between the map build and each lookup only EA's loop runs: dictionary iteration, `mPool.Contains`, the field write
  of a new desired id. None of these adds, removes or reorders a household member, and none can yield.
- The one call that can (`GetHireableSimDescriptions`, possibly a yield inside `Genetics.MakeSim`) ends the map.
- A hit is the object Find would return (same order, first match); a miss is Find itself.
- `mPool.Contains`, the reassignment and its `GetHireableSimDescriptions(4)[0]` are EA's own calls, in EA's order.
- Live check: `ResortStaffPassCheck run` compares the map's answer with EA's Find for every id in every household
  (and id 0, and the previous-traveler household's ids): mismatches must be 0.

Household rule: read-only lookups, nothing about any Sim changes; applies to all Sims.

## Not done, and why (narrowed from the lead)
- The lead also asked to answer "lot has a selectable Sim" once per lot and to share the ids with
  `FindAssignmentForObject`. Both sit inside `FindAssignmentForObject`, the method B1 (`resortstaffall`), B5
  (`resortsparewait`) and A1 (`resortstaffimmediate`) change on their own branches; a fourth swap there would stack on
  theirs. The `GetSims` it would save is a scan of one lot's own Sim list (not a world walk), and its Finds run only for
  objects on owned or visited resorts. Left as a lead for whoever merges those three.

## Siblings (leads, not fixed)
- `ResortWorker.GetWorker` / `GetAssignedWorker` do one Find per call (UI and component paths, not a loop).
- The general cost of `SimDescription.Find` is `simdescindex` (default off); with it on this switch saves less.

## Counters and repro
- 30100 Find calls saved (map hits, on), 30101 would save (lookups in passes run with the runtime switch off),
  30102 errors (map build threw: EA's body ran), 30103 passes served by the map.
- Repro `resortstaffpass-force` (queue `tools/harness/queues/force-resortstaffpass-1222.json`, save Baseline-IP-Spring):
  exactness check first, then per arm the agent step `resortstaffpass_force` calls EA's `ValidateWorkersInternal(false)`
  3 times on each resort worker service and records each object's desired worker before and after.
  Off: `verdict: BROKEN` (would up). On: `verdict: FIXED` (saved up). Errors 0.

## Unbounded worlds
The map is per pass and sized by the world's households; nothing is cached between passes or tied to world size.
