# 910. Smoothness leads left in the logs: taxi driver builds (taxiwarm) and the shoreline search (shorememo)

Written 2026-12-04. Sources: the hitch reports in the run folder (`s*-report.md`), the ts3native stall stacks, the
lead queue (`tools/harness/lead-queue.ts --family hitch`, branch `post/leadq-1203`), docs/692, docs/695, docs/890
(branch `post/carpool-1202`) and decompiled C#. Tags: [measured], [verified] (decompiled or our source), [inferred].

Proof status: all three default off. `taxiwarm` measured in game once (§5: in-play driver builds 4 -> 2-3);
`shorememo` ran without errors, no hit yet; `servicewarm` failed at load in its first run, fix built, not yet rerun. Offline self-check of their rules: `tools/selftest/smooth2` (SmoothCore.cs). The spool jobs
s1520 (off) / s1521 (on) / s1522 (on + verify) are queued (§5); the numbers below are from older runs.

## 1. The three leads of the brief

| lead | status before this doc | here |
|---|---|---|
| SU game start: `Occupation.RemoveRabbitHolesThatCantHaveJobs` ~1.1 s | fixed: `rhimportcache` (docs/692 §7), default ON since 2026-12-03, import calls 987 ms -> 11 ms, verify arm 0 mismatches [measured] | nothing left: the rest of the import frame has no single hot spot (docs/692 §7) |
| SU game start: lifetime-wish pick ~1 s | partly fixed: `dnpsubjzero` (docs/695), default ON; the rest (~430 ms) is EA's tree activation for ~1070 nodes x 7 Sims | not spread: one manager per frame changes when wishes appear and the order of random draws, so it is not result-identical (docs/695 §4) |
| NPC car spawns: `Sim.GetVehicle` ~10 ms/s | measured and split in docs/890: ~75 % taxi rides, EA keeps generated NPC cars (no spawn per trip); a taxi pool was built and dropped (no total gain, NRaas cleanups) | the one single-frame part left: the taxi driver **build** when EA's driver pool is empty, ~0.55 s per ride: §2 `taxiwarm` |
| other frames > 300 ms no doc covers | - | lead queue: `World_FindPlacesOnShoreline` is the largest script-side one: §3 `shorememo`; rest in §4 |

## 2. taxiwarm: build the taxi drivers under the loading screen

**Cost [measured, docs/890 §3].** `NpcDriversManager.CreateNpcDriver` reuses the top description of the driver kind's
pool when its Sim is gone (~13 ms with the instantiation). Otherwise it builds a new driver: random name and gender,
`Service.CreateSimDescription`, the uniform through `OutfitUtils.ApplyUniformToOutfit` [verified decompiled]: 558-570 ms
in one sim frame, 5-6 times per 21-minute Sunset Valley storm of a new game. A new game starts with an empty taxi pool,
which EA grows one build at a time inside a get-in until it holds as many drivers as taxis on the road at once; the pool
is saved with `CarNpcManager`, so a loaded save that had taxi rides starts with it filled.

**Fix (`TaxiWarm.cs`, switch `taxiwarm`, tuning `kTaxiWarmCount` = 3, 0-8).** At `World.OnWorldLoadFinished` the taxi
pool is topped up to that many free descriptions on top with EA's own calls only: `CreateNpcDriver(Taxi)` as often as
needed (free pooled ones are reused, the rest built), then for each driver `ReleaseNpcDriver` + `Destroy`, the order
EA's `DriveOffscreenAndRelease` and `Car.OnRemoveSimFromVehicle` use after a ride. The pool then holds what EA leaves
after that many rides; later rides pop those descriptions as EA does. Same driver kind, uniform and random YA; no car,
nothing enters the world, household Sims untouched. A load whose pool already has enough free descriptions does nothing.
Cost: up to 3 x ~0.55 s more under the loading screen of a new game [inferred from §2 cost], 0 on most save loads.

In-play cost counters ride `NpcDriverPoolHook.CreateHook` (both arms), so the A/B reads the frames it removes:
[5884] driver calls, [5885] calls that found no free description (EA builds), [5886] their µs, [5887] the largest,
[5888] µs of reusing calls; [5880-5883] loads topped up / descriptions built / load µs / errors. Note: the hook's
timer spans EA's call, which can yield inside `Instantiate`; a yield adds other tasks' time to that call.

Open check for the run: whether the description's first `Instantiate` after a load-time build is as cheap as a reused
one (docs/890 timed build + instantiate together). [5888] vs [5886] in s1521 answers it.

## 3. shorememo: the shoreline search at a fishing spot

**Cost [measured].** Lead queue over the run folder, family `hitch`: `frame: sim-cpu: script
ScriptCore.World.World_FindPlacesOnShoreline`, 40 frames in 25 runs, 16.2 s (about 405 ms each; report rows 337-527 ms,
e.g. s1000a three frames 361-527 ms, s691a 357 and 510 ms). Leaves: `AStarCellTable_Find`, `AStarBucket_InsertSorted`,
`QuadCell_SegmentCost` (native A* over the routing quadtree). The managed caller in the deep stall stacks is
`FishHere.RouteToFishingLocation` < `FishHere.Run`. No doc covered it (docs/189 and docs/670 list the IC only as a
route-gate site).

**Why it repeats [verified decompiled].** `FishAutonomously.Run` sets the fishing hit to the target's position
(`CreateFakeGameObjectHit(Target.Position)`), so autonomous fishing asks for the same spot every time it is chosen.
Other callers: `PondManager.RouteToShoreline` (the Sim's own position), `RouteToSkatingLocation`,
`Terrain.RouteToDrinkLocation` (count 6). In `RouteToFishingLocation` the answer gates the fish trip (false = no trip)
and its points are goal candidates of `Route.CreateRouteToNaturalWaterBody`, planned right after.

**Fix (`ShoreMemo.cs`, switch `shorememo`, tuning `kShoreMemoMinutes` = 60).** A swap of `World.FindPlacesOnShoreline`
keeps the answer (flag, positions, orientations) per exact spot, request count, above-ground flag and the asking Sim's
species | age, for 60 sim-minutes; a hit returns copies. A point that got blocked meanwhile is refused by the route plan
as with EA's own answer (routing may differ, never teleports). Sim thread only (the autonomy worker gets EA's call);
cleared at world quit; 256 rows at most. Not invalidated by build mode (no hook for it on this path): a pond edited in
build mode keeps old shore points for at most 60 sim-minutes; the plan then fails those goals. `shorememoverify`
(diagnostic) runs EA's call on every hit and serves EA's answer on a difference: it also tells whether the Sim class key
is enough (the native call takes the Sim's object id) [inferred, to measure].
Counters [5890-5898]: calls / EA calls / hits / EA µs / largest EA call / EA calls >= 100 ms / verify mismatches /
rows expired / errors.

## 4. Other script frames > 300 ms in the lead queue

From the same `--family hitch` list (fixes-on runs only; most of the family are native route job / lock waits that
docs/670 and the ufplan docs cover). Second pass 2026-12-04 (report rows, gc column, deeper stall stacks):

| frame | what it is [measured] | here |
|---|---|---|
| `SortedList.get_Values` < `SimRoutingComponent.UpdateWalkStyle` (5 frames, 448-658 ms) | every row has `gc 1` and GC leaves (`GC_BuildFreeListSzN`, `GC_build_fl_generic_with_marks`): a Mono collection that started at the small allocation of `SortedList.Values` (`new ListValues(this)` per get, [verified ilspycmd System.dll]) | not built: the frame is the collection, and the trigger site only decides where it lands. Removing the allocation moves the next collection to another one. Mono GC is out of scope (agent rules) |
| `CASUtils_PartDataGetPresetImpl` (4 frames, 451-1459 ms) | `gc 1`-`2`, GC leaves; Isla Paradiso, Sun ~10 AM of a new game, next to ice cream truck / service lines | as above, the frame is GC; the allocation burst around it is a new NPC's outfit build. The build is moved to the loading screen by §7 `servicewarm` (and §2 for taxi drivers) [inferred: the frames have no managed caller] |
| `Simulator_DestroyObjectImpl` off-cpu, main in `GeneralAllocator_MallocCore` (5 frames) | `FadeDestroyHook.DestroyObjectOnFadeOutCallBack` > `Sim.Destroy`: NPCs faded out and destroyed in an alarm | already covered: `disposespread` (DisposeSpread.cs, docs/74 §12, default off) queues these Sims and destroys one per tick. All five frames were in runs with it off (earlyfix.txt of phase-20261120-0000, -20261125-1554, -20261126-0231, -20261126-1720, -20261127-0343). No new code; the lead is its A/B |
| `CAS.SimDescription.Find` (9 frames) | wish check functions and our leak census | docs/359 owns it |
| `WorldBuilderDataHelper.Get`, `RemapKey`, `Dictionary.DoAdd` (`EnumParser`, `TuningControl`) | world start-up and tuning parse | skipped (start-up) |

## 5. First spool A/B (2026-12-04) [measured, one run per arm]

Sunset Valley new game from the world file, route storm 40 / 30 s seed 156 for 12 min, `hitch_watch` 100 / 300 ms,
counters read at the end. s1520 off (run s1425), s1521 on: `taxiwarm` `shorememo` `servicewarm` (s1429), s1522 on +
`shorememoverify` (s2182). All three PASS (report rule), 0 errors from taxiwarm / shorememo.

| counter | s1520 off | s1521 on | s1522 on + verify |
|---|---:|---:|---:|
| taxi pool topped up at load: built / ms | - | 3 / 176 | 3 / 180 |
| in-play driver calls | 91 | 91 | 94 |
| of them new builds (EA's empty-pool path) | **4** | **2** | **3** |
| new-build ms total / largest | 2311 / 629 | 1108 / 577 | 1568 / 534 |
| shoreline calls / EA ms / largest ms / memo hits | 5 / 214 / 124 / - | 5 / 279 / 79 / 0 | 7 / 617 / 259 / 0 |
| service NPCs added in play / ms total / largest ms | 83 / 12427 / 673 | 83 / 12507 / 840 | 83 / 12944 / 767 |
| servicewarm at load: added / errors | - | 0 / 1 | 0 / 1 |
| hitch_watch frames >= 100 ms / longest ms | 66 / 266 | 61 / 461 | 70 / 491 |

Reading:
- **taxiwarm works as designed** and costs far less at load than in play: 3 drivers in 176-180 ms (~60 ms each) under
  the loading screen against 534-629 ms per build in a get-in. In-play builds 4 -> 2-3: this storm has more taxis on the
  road at once than the 3 kept, so `kTaxiWarmCount` 3 removes only part of them. A count of 6 would cover this storm
  (still ~0.4 s of load); left at 3 until a second run.
- **shorememo: no hit in either arm.** This storm asks the shoreline search only 5-7 times (little fishing), every time at
  another spot. The 40 frames of the lead queue come from longer soaks; the memo needs a fishing-heavy run to show anything.
- **servicewarm failed at load** (0 added, 1 error, no log line: the first build wrote to the 40-line recent log only).
  Fixed in the next commit: per-service error handling, the cause written to ts3native.log (`DiagLine`), counter [5909]
  pools found short. To rerun.
- **Service pool turnover is the larger cost:** 83 service NPCs built in play in 12 minutes, 12.4-12.9 s of sim thread,
  up to 840 ms in one frame, in every arm. EA removes pool NPCs (`CheckIfSimsShouldBeRemovedFromPool`) and builds new ones
  continuously in this storm, so a load-time fill alone cannot remove it. New lead: why the pools turn over this fast (the
  storm's NPC churn, or an EA removal rule) before any fix.
- hitch_watch longest frames vary 266-491 ms between arms with the same 12-min storm; one run per arm cannot separate
  that from noise; the hitch rows do not say which frame was a driver or service build, so the counters above are the
  measure.

Proof status after this run: `taxiwarm` measured in game once (in-play driver builds 4 -> 2-3, load cost 180 ms, 0
errors); `shorememo` ran without errors but has no hit yet; `servicewarm` did not work in game (fix built, not yet run).

## 6. Siblings (tools/static/smooth2-siblings.semgrep.yml)

Run over the decompiled gameplay assemblies and `mods/`:

- `native-shore-query-at-fixed-spot`: 9 sites (FishHere 3, PondManager 6; Terrain's drink call is a 10th the parser
  skipped). Every one calls `World.FindPlacesOnShoreline` or its result: the World-level swap covers all of them.
- `play-time-npc-description-build`: 20 sites. The one pool besides the drivers that grows during play is EA's service
  pool (`Service.cs`): built as §7 `servicewarm`. The rest (mermaids, genies, Bonehilda, roommates, ghost hunter,
  wishing well, time statue) are one-off builds tied to a player action. Not built.

## 7. servicewarm: service NPC pools filled under the loading screen

EA's service pools fill in play [verified decompiled]: the `Services` task wakes every `kSimulatorSleepCount` ticks and
runs one service's `Simulate`, whose `CheckIfSimShouldBeAddedToPool` builds one new NPC when the pool is below its
tuning `kMaxNumNPCsInPool` and `Services.AllowAddNPC` is set: `CreateSimDescription` (or a servobot), virtual home,
traits, the uniform overlay. Same kind of build as a taxi driver (~0.5 s, docs/890) [inferred, to measure]. A new game
from a world file starts with empty pools; saves keep them.

**Fix (`ServiceWarm.cs`, switch `servicewarm`, tuning `kServiceWarmMax` = 24).** At `World.OnWorldLoadFinished` every
service pool is topped up with EA's own `CheckIfSimShouldBeAddedToPool` (called by reflection, it is private) until the
pool stops growing or reaches its tuning, at most `kServiceWarmMax` builds per load. EA's gates stay: the method tests
`AllowAddNPC` itself, and nothing runs when autonomy is off for all Sims (the `Services` task's own gate).
`FakeMetaAutonomy` (venue townies, a lot-dependent pool) and the Grim Reaper keep EA's in-play path. Same NPCs as EA
would build minutes later (random, not in the world); household Sims untouched. Load cost: up to one build per service
on a new game (~0.5 s each [inferred]), 0 on a save whose pools are full. A swap of `CheckIfSimShouldBeAddedToPool`
(yields through the Reaper's override: stub remap, swap table row) times every in-play call that added an NPC, both arms.
The world-load handler runs inside the game's state-machine task (`StateMachine.Simulate` > `InWorldState.Startup` in
the stall stacks), so a yield in EA's call is allowed there [inferred from the stacks].
Counters [5900-5908]: loads acted / NPCs added at load / load us / errors / pools topped up / largest add at load (us) /
in-play adds / their us / largest (us).

## 8. Service pool turnover: what is known, and the diagnostic (servicechurnlog)

§5 measured 83 service NPCs built during play in 12 minutes in every arm (12.4-12.9 s, up to 840 ms a frame). EA builds
one when `Service.Simulate` > `CheckIfSimShouldBeAddedToPool` finds the pool below `kMaxNumNPCsInPool`, so pool NPCs are
leaving about as fast. The ways out of a pool [verified decompiled]:

- `CheckIfSimsShouldBeRemovedFromPool` (every `Simulate`) with `ShouldSimBeRemovedFromService`: days before the next
  birthday <= `kNumDaysBeforeBirthdayToRemoveSim` (1), age not in the service's appropriate ages, not in the service NPC
  household (`Household.NpcHousehold`), dead. Overrides: `FakeMetaAutonomy` (in another service's pool and assigned
  there; not in the NPC household), `GrimReaper`, `TimeTraveler`. A removed NPC is handed to `FakeMetaAutonomy`
  (`AssignOwnership`) when it is still a living NPC-household member.
- `Service.EndService(desc)` (removes from the pool whether or not a situation was running): `Services.MakeSimFinishAllServices`,
  `RemoveAllServices`, the maid's Bonehilda quit, the DJ booth; `FireSim`; `RemoveSimFromPool` (disposes the description);
  `ClearServicePool`.
- Everything outside EA that moves or disposes NPC-household members: story progression, NRaas, our own fixes.

None of these explains 83 rebuilds in 12 minutes by itself: the age rule needs days, deaths and fires are rare. The new
NPC's household is `Household.NpcHousehold` (`InitialServiceNpcSetup`), and `FindSuitableVirtualHome` only gives it a
virtual lot (`Lot.VirtualMoveIn(SimDescription)` adds to `mVirtualSlotSims`, no household change). So the root cause is
not clear from the code alone; no fix is built.

**Diagnostic `servicechurnlog` (default off, ServiceWarm.cs).** It rides the existing swap of
`CheckIfSimShouldBeAddedToPool`, which every `Simulate` of every service calls, right after EA's removal pass. It keeps
each service's pool as of its last check and, when the pool shrank and EA rebuilds, writes one `servicechurn:` line to
ts3native.log (at most 200): the service, build ms, and for each NPC gone: disposed / its household now / dead / the age
rule with its days to birthday and aging flag / none of EA's reasons (with its `Service`, Sim in the world, still in a
pool). Counters [5910-5916]. The next spool runs (s1523: churn log + taxiwarm + shorememo; s1524: + servicewarm) name
the reason; a fix follows only when it is an EA bug or one of ours.

### 8.1 Result (s1523 / s1524, runs s2191 / s2192, Sunset Valley new game): no turnover, a new-game first fill

- `servicechurn` counters in both runs: 7 NPCs left a pool, all tagged "age", nothing disposed, dead, rehoused or
  unexplained. No line showed an NPC gone before a rebuild: every one of the 77 rebuild lines says "nothing gone".
- The 7 "age" NPCs all left the **FakeMetaAutonomy** pool (its size drops 53 → 52 → 51). That service has its own rule:
  it hands an NPC back when the service whose pool it is in assigns it. EA's age rule does not apply there; the
  classifier tagged them "age" only because FakeMetaAutonomy has no appropriate ages. That is EA design, not a bug.
  The classifier now names that rule, and logs NPCs that leave without a rebuild.
- **Why §5 counted 83:** 57-58 of them are FakeMetaAutonomy borrowing an NPC that already exists (0 ms, no build). The
  rest (about 20-26) are the first fill of every pool after a new game: pools start empty and `Service.Simulate` adds one
  NPC per service per round (Firefighter 3, Dancer 4, the three ResortMaintenance pools 3 each, others 1), each
  250-730 ms. That is the 12.4 s, and it is what `servicewarm` moves to the loading screen. The in-play counter
  [5906-5908] now leaves FakeMetaAutonomy out, so it counts real builds only.
- **EA design, nothing changed:** the removal rules, the first-fill rate, and FakeMetaAutonomy's hand-back.

### 8.2 servicewarm error fixed

s1524: `servicewarm: Firefighter failed at load: TargetException: Unable to invoke an invalid target.` The load fill
called `CheckIfSimShouldBeAddedToPool` through `MethodInfo.Invoke`, and that method is swapped by servicewarm's own
in-play hook; invoking a swapped method by reflection throws this (docs/533). The fill now runs EA's body itself:
`Services.AllowAddNPC`, pool below `GetMaxNumNPCsInPool`, `CreateNewNPCForPool(null)` (protected virtual, not swapped),
`AddSimToPool`. Built from code, not yet run in game; spool job s1525 is queued.
