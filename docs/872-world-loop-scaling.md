# 872. World-loop scaling table (AP-1) (2026-11-29)

Status: static only. Nothing built for the game, nothing run in the game. Steam 1.67 script assemblies read in a
local decompile (not committed). Issue: #800. Package AP-1 of the atlas-prep build plan.
Data: `docs/data/world-loop-scaling.csv` (118 rows). Tool: `tools/world-loop-scaling.ts`.
Input: `docs/data/world-query-census.csv` (docs/356), `docs/data/ep-pack-types.csv`.

How to read the markers: [verified] means the method body was read in the local decompile. [inferred] means the
value follows from the census columns, a class name or a nominal number. The CSV carries the same split in its
`claim` column.

## 0. Short answer

- All 72 `tick-loop` and `alarm-repeating` rows are read and `verified`. Of the 46 `interaction-test` rows, 2 are
  read and 44 are `inferred` from the census columns.
- 46 of the 118 rows are `SimDescription.Find` or a call of it. They belong to `simdescindex` (docs/359) and are
  out of this plan. One more row (`TrafficManager.UpdateTrafficTask.Simulate`) is out by the far-object model.
  71 rows are left.
- **AP-2 holds, with one correction.** All 9 venue rows have a stable predicate (the lot's venue type), so all 9
  can be answered from an index. But the alarms are per venue **type**, not per venue lot. Cost per sim-day is
  venue types x lots, linear in the world, not venues x lots [verified].
- **AP-3 changes for two of three sites.** The laundry clear and the Sim loop of `Autonomy.OnceADayCallback` both
  have an exact cut that needs no delay (§5). Only the headlight alarms are a spread site as planned.
- **AP-4 first five:** `Camera.GetClosestVisibleLot`, `FoodTruckManager.Update` (lot walk),
  `StrayPets.StrayPetHelper`, `UnchartedIslandMarker.GetDiscoveredAndUnchartedLots`,
  `RoleManagerTask.FillRoleGiverObjects` (§6). `WildHorses.FindGoodLot` drops out: nothing in its predicate is
  stable.
- Four pack names in the plan are wrong and one in `ep-pack-types.csv` looks wrong (§8).

## 1. Method and limits

- The tool keeps the census rows with `freq` `tick-loop`, `alarm-repeating` or `interaction-test` and joins them
  with the hand-filled CSV by the key `class.method|family|type|line`.
- Each `verified` row was read at the census line: the loop, what it does per item, random draws, and the alarm or
  task that schedules it (`AddAlarmRepeating`, `AddAlarmDay`, or the sleep of the task loop).
- `period` is sim-minutes between runs. A day alarm is 1440, a weekly one 10080. A random sleep is its mean
  (traffic task: 30-60, written as 45). `tick` is used for task and interaction loops that run every pass. `event`
  is used when no timer drives the row (interaction tests, one run per spawned car, one run per coupon roll).
- `scale` is what one run walks. A `SimDescription.Find` call is written as `sims`: it walks every household and
  every description in it [verified].
- `per_item` is the common case for one walked item. Lots that pass the filter can cost far more; the note says so.
- `writes_household` is `yes` when the loop body can write to a household Sim, lot or object.
- Limits: no run-time counts. Rows that only run while one interaction or situation is active (`TV`,
  `BotMakingStation`, `TimeMachine`, `ScienceActivationGatheringSituation`) are ranked as if always active. The
  `interaction-test` rows are not read; treat their `exact_cut` as a guess.

## 2. Counts

Output of `node tools/world-loop-scaling.ts` [verified by the tool]:

| freq / claim | Rows |
|---|---:|
| `alarm-repeating verified` | 58 |
| `interaction-test inferred` | 44 |
| `tick-loop verified` | 14 |
| `interaction-test verified` | 2 |

| exact_cut | Rows |
|---|---:|
| `index` | 89 |
| `memo` | 16 |
| `none` | 10 |
| `spread` | 2 |
| `early-exit` | 1 |

| scale | Rows |
|---|---:|
| `sims` | 49 |
| `objects:<Type>` | 35 |
| `lots` | 31 |
| `households` | 3 |

No row needed a product scale. The plan expected `lots*venues` for the venue alarms; see §4.

## 3. Top 15 by scale x frequency

Score = runs per sim-day x items per run. Items per run use a nominal town: 150 lots, 150 Sims or descriptions,
60 households, 30 objects of one type [inferred, for ranking only]. `tick` counts as one run per sim-minute
[inferred]. `event` rows have no static rate and are not ranked. Output of
`node tools/world-loop-scaling.ts --rank 15`, plus the last two columns by hand.

| # | Row | Pack | Period | Scale | Items per sim-day | Runs only while | Taken by |
|---:|---|---|---|---|---:|---|---|
| 1 | `BotMakingStation.CustomizeServobotB.LoopDel` (1219) | EP11 | tick | sims | 216000 | the interaction runs | out: docs/359 |
| 2 | `Camera.GetClosestVisibleLot` (1112) | BG | tick | lots | 216000 | camera or active Sim changed, else every 60 ticks | AP-4 |
| 3 | `SimDescription.Find` (6279) | BG | tick | sims | 216000 | a caller runs | out: docs/359 |
| 4 | `TV.PlayVideoGameSystemOnTV.LoopDel` (1858) | BG | tick | sims | 216000 | online game, timer elapsed | out: docs/359 |
| 5 | `TV.PlayVideoGameSystemOnTV.LoopDel` (1872) | BG | tick | sims | 216000 | online game | out: docs/359 |
| 6 | `Bartending.BartendingVenueHelper.RemindVenueGuestsToLeave` (974) | EP3 | 5 | lots | 43200 | guests remain after close | AP-2 |
| 7 | `SimDescription.Find` (6293) | BG | tick | objects:Urnstone | 43200 | the household walk missed | out: docs/359 |
| 8 | `VenueFlowUtility.RemindVenueGuestsToLeave` (257) | EP6 | 5 | lots | 43200 | guests remain after close | AP-2 |
| 9 | `Bartending.BartendingVenueHelper.RemindVenueNpcGuestsToLeave` (955) | EP3 | 15 | lots | 14400 | 2 hours before close | AP-2 |
| 10 | `TimeMachine.TryForBabyAlarm.AlarmCallback` (755) | EP2 | 15 | sims | 14400 | a time-machine baby is pending | out: docs/359 |
| 11 | `TimeMachine.TryForBabyAlarm.AlarmCallback` (756) | EP2 | 15 | sims | 14400 | same | out: docs/359 |
| 12 | `VenueFlowUtility.RemindVenueNpcGuestsToLeave` (284) | EP6 | 15 | lots | 14400 | 2 hours before close | AP-2 |
| 13 | `ScienceActivationGatheringSituation.UpdateSimsPresent` (119) | EP9 | 20 | sims | 10800 | the situation runs | out: docs/359 |
| 14 | `FoodTruckManager.Update` (22) | EP3 | 45 | lots | 4800 | always | AP-4 |
| 15 | `TrafficManager.UpdateTrafficTask.Simulate` (28) | EP3 | 45 | lots | 4800 | traffic enabled | out: far-object model |

- The venue reminder rows score per venue type. With several venue types open the real figure is that many times
  higher [verified: one helper and one alarm set per type].
- Ranks 6, 8, 9 and 12 are bounded in time: the guest reminder stops when no guest is left, the NPC reminder runs
  for the 2 hours before close [verified].
- Next in rank, not out of plan: `StrayPets.StrayPetHelper` (3600), `DaylightLight.OnUpdateLighting` (2880),
  `WildHorses.FindGoodLot` (1800), `KrakenManager.KrakenAttackEndAlarmCallback` and
  `UnchartedIslandMarker.GetDiscoveredAndUnchartedLots` (1440 each), `RoleManagerTask.FillRoleGiverObjects` (360).
- Every day alarm over lots scores 150, every weekly one 21. They matter as bursts (one long step), not as load.

## 4. Rows AP-2 takes (9)

All 9 are `verified`. Packs: `VenueFlowUtility` EP6 [verified: `ep-pack-types.csv`], `Bartending` EP3 [verified:
`ep-pack-types.csv`].

| Row | Period | Stable part | Volatile part | Random draw | Writes household |
|---|---|---|---|---|---|
| `VenueFlowUtility.OnOpen` (187) | 1440 | venue type equals the helper's | none | no | yes (lights of the lot) |
| `VenueFlowUtility.OnClose` (159) | 1440, re-arms every 30 while extended | venue type | extended closing (bachelor party) | no | yes (cancels queues of Sims inside) |
| `VenueFlowUtility.RemindVenueGuestsToLeave` (257) | 5 | venue type | extended closing | per Sim asked to leave [inferred for this class] | yes |
| `VenueFlowUtility.RemindVenueNpcGuestsToLeave` (284) | 15 | venue type | extended closing | one per idle NPC | no (NPCs only) |
| `Bartending.BartendingVenueHelper.OnOpen` (1107) | 1440 | lot type equals the helper's | none | no | yes |
| `Bartending.BartendingVenueHelper.OnClose` (1079) | 1440, re-arms every 30 while extended | lot type | extended closing | no | yes |
| `Bartending.BartendingVenueHelper.RemindVenueGuestsToLeave` (974) | 5 | lot type | extended closing | one per non-selectable Sim asked to leave | yes |
| `Bartending.BartendingVenueHelper.RemindVenueNpcGuestsToLeave` (955) | 15 | lot type | extended closing | one per idle NPC | no (NPCs only) |
| `Bartending.BartendingVenueHelper.ShowTnsMessage` (1135) | 720 (happy hour start and end) | lot type | active household Sims on the lot | no | no (notification) |

Disagreement with the plan:

- The plan says cost grows with venues x lots. `VenueFlowUtility.Startup` builds one helper per venue type that has
  hours, and `Bartending.Startup` one per bar lot type in its data table. Each helper owns its alarms. So one run
  walks all lots once and the number of runs is fixed by tuning, not by the world [verified]. The index still
  pays: every run drops from all lots to the lots of one type.
- All 9 sites have a stable part, so none stays on EA's scan.
- Open for AP-2 step 1: the lot's venue type and meta-autonomy type are read through a method and a property.
  Whether they are plain fields or computed from the lot's objects was not read [inferred stable]. The index
  needs the writer list for both.
- The reminder rows draw random numbers per Sim. The index must keep lot order, and the per-lot Sim order is EA's
  own call, so the draws stay the same.

## 5. Rows AP-3 takes (4)

All 4 are `verified`.

| PR | Row | Pack | What the body does | Finding |
|---|---|---|---|---|
| a | `LaundryManager.ClearAllGeneratedClothingPileCounts` (121) | EP2 | clears the per-Sim pile count table of every lot's laundry manager, daily at 0:00 | per item cheap; exact cut exists |
| b | `Car.TurnAllCarHeadlightsOff` (184), `Car.TurnAllCarHeadlightsOn` (194) | BG | `UpdateHeadlights` on every `Vehicle`, at sunrise and sunset plus a delta; both alarms have the same body | spread site as planned |
| c | `Autonomy.OnceADayCallback` (682) | BG | every Sim object: adds a buff if the Sim has the SupernaturalSkeptic trait and it is full moon | exact early exit exists |

Disagreements with the plan:

- **a (laundry).** Only lots where `AddGeneratedClothingPile` ran since the last clear hold any row. A set of
  those lots, cleared at the alarm, gives the same end state at the same time with no delay and no household
  branch [verified: the table has two writers, add and clear; inferred: clearing an empty table has no other
  effect]. This is an exact package, not a spread package. The per-lot work is one table clear, so the burst is
  small on today's worlds either way.
- **b (headlights).** Per vehicle the body reads the driver and the time and turns the lights on or off
  [verified for `Vehicle`]. Six subclasses override the test (`Car`, `Bicycle`, `Boat`, `CarNpcWithNoDriver`,
  `FoodTruckBase`, `MagicBroom`); their bodies were not read [inferred independent]. AP-3 step 1 must read them.
- **c (autonomy).** The full-moon test does not depend on the Sim. On every other night the loop does nothing, so
  skipping it whole is exact [verified: loop body; inferred: the trait test has no side effect]. On a full-moon
  night the loop still runs once. No spread is needed for this row.
- The second `OnceADayCallback` row (694, all households) calls `EnsureMinimumFunds`, which skips the active
  household and is a field test for the others [verified]. It is not worth a package.
- The same callback also runs world-total steps (`SimDescription.PurgeDistantGenealogyRelations`,
  `MetaAutonomyManager.DecidePlayersLotPreferences`, `LifeEventManager.PurgeLifeEvents`). They are not census rows
  and were not read. If the daily hitch is there, AP-3 step 1 says not to spread it.

## 6. Rows AP-4 takes

All plan candidates are `verified`. Ranked by the §3 score; `event` rows last.

| Rank | Row | Pack | Period | Scale | Cut | Note |
|---:|---|---|---|---|---|---|
| 1 | `Camera.GetClosestVisibleLot` (1112) | BG | tick | lots | index | stable: community, virtual-residential or owned class of the lot; volatile: venue hours, the household Sims' lots; ends in a nearest pick, so list order decides ties |
| 2 | `FoodTruckManager.Update` (22) | EP3 | 45 | lots | index | stable: not the world lot, has a `WideParkingSpace`; volatile: bar hours, no truck on the lot; random draws from the list |
| 3 | `StrayPets.StrayPetHelper` (158) | EP5 | 60 | lots | index | only in the random-lot branch; list is all lots minus tutorial lots minus the active home lot; one draw |
| 4 | `UnchartedIslandMarker.GetDiscoveredAndUnchartedLots` (287) | EP10 | 30 | objects:UnchartedIslandMarker | index | called by the kraken alarm; few markers per world |
| 5 | `RoleManagerTask.FillRoleGiverObjects` (298) | BG | 120 | objects:IRoleGiver | index | role task loop; objects of the type in query order |
| 6 | `NPCShowManager.GetRandomNPC` (264) | EP6 | 1440 | lots | index | copies every lot, one draw; only when the performer has no Sim object |
| 6 | `AlienUtils.AlienVisitationCallBack` (1233) | EP8 | 1440 | lots | index | random-lot branch only; all lots minus tutorial minus the home lot |
| 6 | `ResortManager.DailyUpdate` (2439) | EP10 | 1440 | lots | index | also sets the `ResortManager` field of every non-resort lot to null; the index must carry lots where that field is set |
| 9 | `Proprietor.GetListOfAllPossibleSimFestsOnAGivenDayOfWeek` (967) | EP6 | 1440 | objects:IShowController | index | via the daily SimFest scheduler |
| 9 | `AgingManager.DayPassedCallback` (1686) | BG | 1440 | objects:ISchoolRabbitHole | memo | one count per day |
| 11 | `OpportunityManager.GetLotTarget` (4392, 4402, 4417) | BG | 10080 | lots | index | Sunday alarm, 2 picks per week; one of the three loops per call |
| - | `CarNpcWithNoDriver.LiteDriver.Simulate` (27) | EP3 | event | lots | index | once per spawned traffic car, at task start; not per tick |
| - | `Coupon.Create` (244, 248, 252) | BG | event | objects:`IBookstore`, `IGrocery`, `IDaySpa` | memo | one count each per coupon roll |

Disagreements with the plan:

- **`WildHorses.FindGoodLot` (290) is not an AP-4 site.** Per lot it asks for the wildlife gnome objects and the
  lot's Sims and weighs the lot by them. Only the port-subtype test is stable, so an index removes nothing
  [verified]. It is the one `heavy` row of the table (score 1800). A fix would be a memo of volatile state, which
  needs its own design.
- **`FoodTruckManager.Update` (34), the `FoodTruck` object walk, needs no fix.** `kMaxFoodTrucksToSpawn` caps
  the count at 2 [verified: tuning default].
- **`CarNpcWithNoDriver.LiteDriver.Simulate` is not a per-tick loop.** The lot walk runs once when the car's task
  starts; the loop after it draws from the list [verified]. Its rate is cars spawned per traffic check, which
  grows with lots, so it may outrank rows 3-5 with traffic on [inferred]. No static rate, so not in the first
  five.
- **`Camera.GetClosestVisibleLot` is the top row but the hardest.** Lot ownership changes when a household moves,
  so the stable part has a writer outside build mode. Most of the predicate is volatile. Step 1 of its PR should
  check whether the index still removes most lots.
- **Day and week alarms (ranks 6-11) save one walk per day or week.** They pass the merge policy only by the
  static scaling argument.
- Rows the plan does not list that fit the AP-4 shapes: `DaylightLight.OnUpdateLighting` (62, every 15
  sim-minutes, objects index, score 2880), `AttractionNPCBehaviorController.AttractionDateAlarm` (158, commercial
  lots, index), `ImprovedProtestSituation.ScheduleTodaysprotest` (2724, first `ICityHall`, memo).

## 7. Rows excluded by §2.3 of the plan (47)

| Rows | Count | Reason |
|---|---:|---|
| `description-by-id` rows on `tick-loop` (`TV.PlayVideoGameSystemOnTV.LoopDel` x 2, `BotMakingStation.CustomizeServobotB.LoopDel`) | 3 | `SimDescription.Find` callers: maintainers' `simdescindex` (docs/359) |
| `SimDescription.Find` itself (6279 households, 6293 `Urnstone`) | 2 | same |
| `description-by-id` rows on `alarm-repeating` | 24 | same |
| `description-by-id` rows on `interaction-test` | 17 | same |
| `TrafficManager.UpdateTrafficTask.Simulate` (28) | 1 | not an AP-4 site: the far-object model covers it (phase F) |

- The 24 alarm rows are: time machine (2), school bell (1), three consignment registers and the store produce
  stand (4), professors (1), daycare (7), wedding gift (2), boarding school (1), resort check-ins (2), unicorn
  pool (2), science gathering (1), reputation (1). All `verified`: each is one `Find` call per stored Sim id.
- No steady row belongs to the Seasons world loop, EA story progression or meta-autonomy [verified by reading
  the 72 rows].
- `FoodTruckManager.Update` is called from the traffic task but is its own AP-4 candidate in the plan; it is kept.
- Rows with `exact_cut` `none` that no package takes (not excluded, just no exact cut): `Sim.EnforceTeenCurfew`
  (every Sim must be tested), `KrakenManager.KrakenAttackEndAlarmCallback` (all tests volatile, draws per boat),
  `AcademicCareer.RefreshProfessors` household walks (only when a professor is missing),
  `Daycare.UpdateDaycareChildren` (shuffles the household list), `RealEstateManager.AlarmCallback` (weekly, field
  tests), `Autonomy.OnceADayCallback` households.

## 8. Pack names

| Site | Plan said | Found | Basis |
|---|---|---|---|
| `FoodTruckManager.Update` | University Life | EP3 Late Night | [verified] the truck object is created with product version EP3; its caller `TrafficManager` is EP3 in `ep-pack-types.csv` |
| `Coupon.Create` | University Life | BG | [inferred] no pack gate in the class, not in `ep-pack-types.csv`; callers are the computer and newspaper coupon interactions |
| `CarNpcWithNoDriver.LiteDriver.Simulate` | base game | EP3 Late Night | [verified] the only creator makes the car with product version EP3 |
| `AgingManager.DayPassedCallback` | Generations | BG | [inferred] no pack gate in the class, not in `ep-pack-types.csv` |
| `LaundryManager` | (none given) | EP2 Ambitions | [inferred] laundry objects are created with product version EP2; `ep-pack-types.csv` lists the class as EP4 by name |

Confirmed as the plan has them [verified: `ep-pack-types.csv`]: `ResortManager`, `UnchartedIslandMarker` EP10;
`StrayPets`, `WildHorses` EP5; `Proprietor` EP6; `AlienUtils` EP8. `RoleManagerTask`, `Camera`,
`OpportunityManager` have no pack gate on the read paths: BG [inferred]. `NPCShowManager` is EP6 by its use of
the performance career [inferred; not in `ep-pack-types.csv`].

Code of a pack lives in the shared assemblies, so every alarm above is armed whether or not the pack's content is
in the world, unless its startup is gated. Startup gates were not read.

## 9. How this behaves on a 4x or streamed world

- Every kept row walks one whole-world list per run, so one run costs 4 times as much on a world with 4 times the
  lots, Sims or objects. No row is quadratic by itself [verified: no product scale].
- Rows whose number of alarms or callers grows with the world are quadratic in total: `SimDescription.Find`
  callers (out of plan), `CarNpcWithNoDriver.LiteDriver.Simulate` (cars spawned grow with lots),
  `AttractionDateAlarm` (one alarm per relationship). The venue alarms are not in this group: their count is fixed
  by tuning.
- With an index (AP-2, AP-4) a run costs the matching lots or objects only. The indexes are keyed by world and
  rebuilt on lot load and unload, so a streamed world pays for what is loaded.
- Rows that pick a random lot from the full list (`StrayPets`, `AlienUtils`, `NPCShowManager`, `AttractionDateAlarm`,
  `CarNpcWithNoDriver`) can pick a far or unloaded lot on a streamed world. An index keeps EA's answer; whether
  that answer is still wanted there is a question for the far model, not for these packages.
- The spread site (headlights) keeps its longest step near the per-tick slice size whatever the world's size.
- The tool has no world-size constant: the nominal sizes in `--rank` only order the rows.

## 10. Checks

- `node tools/world-loop-scaling.ts --self-check`: joins all 118 rows, fails on a missing or doubled annotation,
  a value outside its list, counts per `freq` other than 14 / 58 / 46, a cut without a note, an annotation with no
  census row; 12 mutants must be caught.
- `world-query-census.csv` is not edited. Nothing in `mods/` or `native/` changed.

## 11. Not done

- The 44 unread `interaction-test` rows.
- Run-time rates for `event` rows and for rows that run only while an interaction or situation is active.
- Startup gates per pack (§8), the six headlight overrides (§5), the writers of the lot type fields (§4).
