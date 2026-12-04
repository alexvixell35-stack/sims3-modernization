# 910. Smoothness leads left in the logs: taxi driver builds (taxiwarm) and the shoreline search (shorememo)

Written 2026-12-04. Sources: the hitch reports in the run folder (`s*-report.md`), the ts3native stall stacks, the
lead queue (`tools/harness/lead-queue.ts --family hitch`, branch `post/leadq-1203`), docs/692, docs/695, docs/890
(branch `post/carpool-1202`) and decompiled C#. Tags: [measured], [verified] (decompiled or our source), [inferred].

Proof status: **both fixes built from code + log evidence, default off, not yet run in game.** The spool jobs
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

## 4. Other script frames > 300 ms in the lead queue, not built here

From the same `--family hitch` list (fixes-on runs only; most of the family are native route job / lock waits that
docs/670 and the ufplan docs cover):

- `CAS.SimDescription.Find` (9 frames, 2.9 s): wish check functions and our leak census (`LcDreamSubject`, harness);
  `simdescindex` (docs/359) does not patch on this build. Lead.
- `SortedList.get_Values` < `SimRoutingComponent.UpdateWalkStyle` (5 frames, 2.9 s, avg 573 ms): stack too short to name
  the cost; lead.
- `CASUtils_PartDataGetPresetImpl` (4 frames, 2.9 s): NPC outfit builds; likely the §6 service-pool sibling. Lead.
- `Simulator_DestroyObjectImpl` (5 frames, malloc on main): fade-out destroy of Sims, docs/88 area.
- `WorldBuilderDataHelper.Get`, `RemapKey`, `Dictionary.DoAdd` (tuning parse, `EnumParser`): world start-up frames.

## 5. Runs queued (not yet run)

Spool jobs (one Sunset Valley new-game load each, route storm 40 / 30 s, seed 156, 12 min, `hitch_watch` 100/300 ms,
`patches` counters at the end): `s1520-smooth2-off` (both switches off), `s1521-smooth2-on` (earlyfix `taxiwarm`,
`shorememo`), `s1522-smooth2-ver` (+ `shorememoverify`). Pass rule: s1521 [5885] 0-1 in play against s1520's 4-6 and no
in-play frame >= 300 ms from a driver build; [5892] > 0 with s1522 [5896] 0; hitch_watch frames >= 300 ms on vs off.

## 6. Siblings (tools/static/smooth2-siblings.semgrep.yml)

Run over the decompiled gameplay assemblies and `mods/`:

- `native-shore-query-at-fixed-spot`: 9 sites (FishHere 3, PondManager 6; Terrain's drink call is a 10th the parser
  skipped). Every one calls `World.FindPlacesOnShoreline` or its result: the World-level swap covers all of them.
- `play-time-npc-description-build`: 20 sites. The one pool besides the drivers that grows during play is EA's service
  pool: `Service.Simulate` > `CheckIfSimShouldBeAddedToPool` builds one NPC per call when the pool is short
  (`Service.cs`); a new game fills every service pool in its first minutes. Lead: a load-time fill with EA's own call,
  as taxiwarm, once its frames are measured (`CASUtils_PartDataGetPresetImpl` frames above). The rest (mermaids,
  genies, Bonehilda, roommates, ghost hunter, wishing well, time statue) are one-off builds tied to a player action. Not
  built here.
