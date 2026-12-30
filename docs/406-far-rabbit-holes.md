# 406. Far rabbit holes: unloading rabbit holes the household does not use (design only, 2026-12-10)

Status: design, static only (Steam 1.67 decompile, NRaas source read-only). Nothing built or run. Base: `bugfix/clouded-careers-settle-1210` @2907eb1e1 (docs/370 §200, a rabbit hole is never out). Ledger docs/51 §783.

Rodney 12-10: on large worlds (about 200 rabbit holes on an 8192 world) the kept rabbit holes cost about 1000 objects and an inferred 10-60 MB, plus per-tick work, for places the household never visits. Why can this not be designed for Modernization now?

Short answer: in Modernization every `SimDescription` and every `Career` is in-process, and EA reads **every** `CareerLocation` of a career (not only the ones with workers) on global paths: the hire pick, the closest-school pick, job lists, field trips, opportunities. Those reads go through `CareerLocation.Owner` to the live rabbit-hole object (its proxy position). So a rabbit hole that carries a career location cannot leave the process and stay vanilla by construction, whatever its worker count. What can leave in Modernization: (1) rabbit holes that carry **no** career location and no household tie (a small, pack-dependent share: 0 on SV and BP), and (2) the **visual** part of every far rabbit hole (model, LODs, textures) while the script object stays. The full version (every rabbit hole whose workers are all far) needs Atlas' off-process Sim store.

## 1. What a rabbit hole is read through [verified unless marked]

- Locations are made by the rabbit hole: each career-bearing class adds `new CareerLocation(this, career)` to its `CareerLocations` dictionary in its startup (20 classes: Bookstore, BusinessAndJournalismRabbitHole, CityHall, DaySpa, Grocery, GypsyCaravan, Hideout, Hospital, Mausoleum, MilitaryBase, MovieSet, PoliceStation, Restaurant (Diner, Bistro), SchoolRabbitHole, ScienceLab, ServoBotArena, Stadium, StellarObservatory, Theatre, WorkPlaceBox). The `CareerLocation` constructor adds itself to the global `Career.Locations` (`Sims3.Gameplay.Careers/CareerLocation.cs:23-33`); `Dispose` removes it and repairs every worker (`CareerLocation.cs:47-86`). The dictionary is a saved field of the rabbit hole (`Sims3.Gameplay.Abstracts/RabbitHole.cs:4415`); `RabbitHole.OnLoad` runs each location's `OnLoadFixup` (`RabbitHole.cs:4699-4706`).
- Global readers that touch locations with no workers: `Career.FindClosestCareerLocation` picks a random location or measures the distance to `location.Owner.RabbitHoleProxy` of **every** location (`Career.cs:3534-3570`, read at 3560 and 3569; called by school assignment, Political, InfluenceSkill, cheats); `Career.ShowRandomJobs` and `ValidRabbitHoleCareers` (`Career.cs:3401-3470`) filter on `Locations.Count`; `Occupation` jobs with `JobDestinaitonType.RabbitHoleLot` choose among all rabbit holes by type (`Sims3.Gameplay.Careers/Occupation.cs:1225-1235`); `OpportunityManager` `WorldHasRabbitHoleType` (`Sims3.Gameplay.Opportunities/OpportunityManager.cs:4535`); `FakeMetaAutonomy` scans every community lot's rabbit holes for meta interactions (`Sims3.Gameplay.Services/FakeMetaAutonomy.cs:305`); field trips pick `IFieldTrippable` rabbit holes (Bistro, ScienceLab, ComboStadiumTheatre, Theatre, PoliceStation, Mausoleum). 16 `GetObjects<RabbitHole>()` sites and 9 `GetRabbitHolesOfType` types (CityHall 4, Theatre, Hospital, Grocery, Clothing, Bookstore 2 each, Stadium, School, Annex 1) in the 1.67 decompile.
- Household ties outside careers: a rabbit hole the household invested in is a `PropertyData.RabbitHole` keyed by object id and resolved with `ObjectFromId` (`Sims3.Gameplay.RealEstate/RealEstateManager.cs:244-264`); deeds are found by `GetObjects<IRabbitHolePartnershipDeed>` (`RealEstateManager.cs:178`).
- Career-free rabbit-hole classes (no `CareerLocation` made by the class): AdminstrationCenter, Annex, CollegeOfArts / Business / Science (University; `AcademicCareer` holds a direct rabbit-hole reference, docs/370 §200.2 rows 69-70), HoverTrainStation and Subway (transport; 4 and 11 type reads, route actions such as `GetInHoverTrainRouteAction`), ResortTower (BeachTower, ModernTower, SmallTower, SpanishTower), Arboretum, VaultOfAntiquity, Skydiving, EquestrianCenter (show venue for household competitions). Combos register locations through their children (§200.2 rows 1-3).

## 2. The 78-path matrix per candidate

Rows and needs as docs/370 §200.2. Verdicts: **safe** (the path never reads the unloaded rabbit hole), **trigger** (it reads it, and a page-in before the read at a safe tick keeps it vanilla), **unsafe** (it reads it at a time or in a way no trigger can precede, or the read set is every location). All verdicts [verified] from the matrix rows and §1 unless marked (i).

| # | Path | (a) no workers, no household tie | (b) light record + triggers | (c) workers all far (Modernization) | (0) career-free, no tie |
|---|---|---|---|---|---|
| 1-3 | `OnStartup` / `OnLoad` / location ctor / combo pieces | unsafe: the location is born by the object; out at load = no location (the 1208s fault) | unsafe: a record registered by us is option (a) of §200.3, rejected | unsafe | safe: no location to make |
| 4-6 | `Dispose` -> `CareerLocation.Dispose` -> `RepairLocation`; combo dispose; zombie nuke | unsafe: removes the location from `Career.Locations` | unsafe | unsafe: repairs (moves) every far worker | safe (re-cloud of a career-free lot is the ordinary re-cloud) |
| 7-8 | `CareerLoc` setter, export / import owner id | safe | safe | safe | safe |
| 9-12 | `Career` / `CareerManager.OnLoadFixup`, `SimDescription.Fixup`, `Sim.OnCreation` | trigger: save/load order (the object must be in before the first fixup) | unsafe: fixups compare against `Owner.ObjectId` | unsafe: every far worker's description is fixed in-process at load | safe |
| 13-15 | `Household.ImportContent`, `FixUpCareersAndCareerLocations`, `RepairLocation` | trigger (Edit Town already pages every born lot in, §200 row 61-62) | unsafe | unsafe: build/buy exit repairs far workers | safe |
| 16-18 | `SetSimCareer`, `FixUpActiveCareers`, `CheckForValidSchool` | trigger: load order | unsafe | unsafe | safe |
| 19-21 | `AcquireOccupation`, `SetAttributesForNewJob`, `TransferBetweenCareerLocations` | unsafe: the pick runs over every location (any NPC hire, any time) | unsafe | unsafe | safe |
| 22-23 | `AssignJob` / `AssignSchool` -> `FindClosestCareerLocation` | unsafe: distance to every `Owner.RabbitHoleProxy` | unsafe: needs the engine object's position | unsafe | safe |
| 24-27 | `GetJobInRabbitHole`, job lists, story-progression `GetJob`, roommates | unsafe for NPC `GetJob` (random location); trigger for household UI | unsafe for NPC; trigger for household | unsafe | safe |
| 28-32 | age-up, `DoTransfer`, beg job back, opportunity Sims, PrivateEye | unsafe for 28 (school pick over all locations); safe 29-32 | unsafe for 28 | unsafe: 29-31 run for far workers on their alarms | safe |
| 33-35 | `LeaveJob` / `LeaveJobNow` / `LeaveAllJobs` | safe | safe (`Workers` only) | trigger: a far worker's death or world-builder death runs in-process; can defer to a safe tick (i) | safe |
| 36-39 | `FireSim` / `DemoteSim`, story `LeaveJob`, `Retire`, `InvalidateAllJobsOnLot` | safe | unsafe for 36 (needs RH) | unsafe: story progression fires far workers at its own tick | safe |
| 40-43 | `PromoteIfShould`, `PromoteSim`, `LevelUp`, `CheckForHolidayBonus` (unguarded `Owner`) | safe | unsafe for 43 | unsafe: 43 runs on the far worker's day alarm, NRE if out | safe |
| 44-46 | coworkers, boss, partners | safe | unsafe | unsafe: promotion / hire of another worker at the same location | safe |
| 47, 50-51 | work-day alarms, day bookkeeping, PTO | safe | safe except the fake-sick text (needs RH) | trigger: the alarm time is known; page in before it, but that is every work day of every far worker (no gain) | safe |
| 48-49, 52-53 | go-to-work handle, `StartWorking` / `FinishWorking`, work interaction | safe | unsafe | safe while the worker stays far; trigger at go-live (i) | safe |
| 54-55 | `WorkInRabbitHole`, route to entrance | safe | unsafe | trigger: go-live of a worker bound for the lot (destination rule) | safe; a visit pages in by the §56 destination rule |
| 56-57 | carpool | safe | unsafe | safe while far | safe |
| 58-59 | `ShouldPushOnSim`, exit routing, beepers | safe | unsafe | safe while far | safe |
| 60, 63 | `ActiveCareerLotID`, skill / XP careers | safe | safe | safe | safe |
| 61-62 | Firefighter / Stylist availability | safe | safe | safe | safe |
| 64-65 | ProSports game day, `Stadium.StartNewGame` | unsafe for Stadium (alarm owned by the object) | unsafe | unsafe | n/a (Stadium makes locations) |
| 66 | stadium search lights | cosmetic | cosmetic | cosmetic | n/a |
| 67-71 | school hours text, field trips, graduation, `AcademicCareer`, enrol | unsafe: field trips pick among all `IFieldTrippable` | unsafe | unsafe | safe once University and `IFieldTrippable` classes are excluded (all field-trip classes make locations) |
| 72-74 | career events, Criminal / Political events, opportunity targets | unsafe: opportunity target pick by type | unsafe | unsafe | trigger: household opportunity by rabbit-hole type (`OpportunityManager.cs:4535`); NPC side as any clouded object (docs/376 D2) |
| 75 | `Opportunity.CheckRequirement` object counts | as any clouded community lot | same | same | same |
| 76 | `WorkMapTag`, `Sim.CareerLocation` | safe | unsafe | safe (far Sims have no map tags) | safe |
| 77-78 | phone, teleporter, car, restaurant cost, rewards, Business, maintenance, debug | trigger: Business / invest (household tie) | unsafe | unsafe | trigger: invest / real estate UI (§3) |

Totals: (a) unsafe in 9 row groups (1-6, 19-28, 64-74): a rabbit hole with zero workers is still a candidate for every hire, school pick and field trip in the world. (b) is §200.3 option (a): `Owner` reads need the engine object (position, id, slots, §68.1 [inferred there]). (c) inherits all of (a) and adds the far workers' own alarms (29-31, 36, 40-46). **(0) is safe on all 78 rows**: no path in the matrix reads a rabbit hole without a location; it falls under the ordinary clouded community-lot contract (docs/376 D2, §56 destination rule) plus two household triggers.

### 2.1 The Modernization-safe subset

**Set M** = rabbit holes for which all of these hold at the mark (control game, same save and mods; the list is valid only for its exact save):
1. `CareerLocations.Count == 0` read at runtime on the object and on every combo child (not by class name: NRaas Careers' `OmniCareer` / `CareersBooter` can add locations to any rabbit hole, `game-copy/nraas-src/NRaasCareer/CareerSpace/Booters/CareersBooter.cs`).
2. Not transport (Subway, HoverTrainStation), not University (AdminstrationCenter, Annex, CollegeOf*), not a show venue (`ShowVenue` and subclasses, incl. EquestrianCenter), not `IFieldTrippable`.
3. No household tie: not in any household's `RealEstateManager` (`PropertyData.RabbitHole`, combo children included), no deed object pointing at it, not the target of an active household opportunity.
4. Not on the household's lot or the selected Sim's current or destination lot (existing clouded rules).

Kinds left: ResortTower family, Arboretum, VaultOfAntiquity, Skydiving, career-free CC rabbit holes. Share [inferred from the 1208 static coverage kinds, `docs/data/clouded-static-coverage-1208.csv`]: **SV 0**, **BP 0** (BP's only career-free kind is Subway, excluded as transport; Baseline-BP has 29 rabbit holes, docs/505). The gain is on Island Paradise, World Adventures and CC-heavy large worlds only.

### 2.2 Set V: visual drop for every far rabbit hole (Modernization, no career risk) [inferred, needs RE]

The script object, its `CareerLocations`, proxy, slots and doors stay (all 78 rows vanilla, as the keep tier). What leaves: the rabbit hole's model, LOD and texture resources, the way the clouded lot imposter (memory: clouded visual = lot imposters, veto at 0xAE6080) already stands in for the lot. Open RE: whether a hidden-model rabbit hole (docs/384 hidden flags Model+Footprint) releases its model resources or only stops drawing; whether `RabbitHoleProxy` routing slots need the model's bone data. If the model is the bulk of the bytes (§4 decides), Set V is the larger Modernization win and needs no career analysis.

## 3. Page-in triggers

All triggers queue a page-in and return; the page-in runs at the next safe sim tick, never inside a native event or a lot-update callback (12-10 nested-flush crash; pattern `kCloudedArrivalDefer`, docs/370 §203, and `kCloudedNativeEventDefer`, docs/405, ledger §782, branch `bugfix/clouded-native-event-defer-1210`). A household read that must equal vanilla waits for the page-in (the interaction or UI opens one tick later); an NPC read takes the clouded answer (docs/376 D2).

| Trigger | Set M (Modernization) | Hook (managed, ts3fixes) | Atlas (career rabbit holes) |
|---|---|---|---|
| Household job search: newspaper, computer, phone | none needed: Set M holds no locations | — | `Career.ShowRandomJobs` (`Career.cs:3401/3406`), `ValidRabbitHoleCareers` (3465): page in every out rabbit hole whose career passes the filter, then run; household-scoped only |
| Household visit, go to work / class | visit: §56 destination rule (existing `VnDest` path, deferred) | existing | go-to-work handle (row 48) and the commute window: page in at the handle, before `RouteNearEntranceAndEnterRabbitHole` |
| Click / interaction on the rabbit hole (invest, buyout, get job) | interaction flush (docs/370 §114) | existing | same |
| Real estate UI | page in Set M before `RealEstateModel` enumerates (`Sims3.Gameplay.UI/RealEstateModel.cs:163`); the dialog opens a tick later | new, household UI | same |
| Household opportunity by rabbit-hole type | page in Set M before `OpportunityManager` checks `WorldHasRabbitHoleType` for a household Sim | new | same |
| New hire, story-progression hiring, promotion / work-day alarms | none: no location | — | the far model hires off-process by location id; a far worker going live at or bound for the rabbit hole pages it in before go-live (exact go-live path) |
| Far worker goes live | n/a | — | go-live checks the career's location: out -> page in first, go-live waits (non-household, seen-NPC 2 s ceiling) |
| Save / load order | Set M rows are ordinary born rows (no fixup reads them) | ts3native `ClStaysIn` narrowed (§5) | the rabbit hole of any in-process career must be in before EA's first career fixup: native load (reason 13 kept for rows with an in-process worker), far careers are off-process and are not fixed in-process |

## 4. Atlas full version: what changes

With far `SimDescription`s off-process (memory: ts3wrap store = Atlas work), a rabbit hole may unload when it has no in-process worker, student or member and no household tie. Versus Modernization:
1. Rows 9-18, 29-53, 56-59, 76 for far workers do not run in-process (their careers live in the far model); the in-process rows see only live Sims.
2. Unload uses EA's own `RabbitHole.Dispose` -> `CareerLocation.Dispose` (no in-process workers, so `RepairLocation` touches nobody) and page-in uses EA's own startup / `OnLoad`: `Career.Locations` holds exactly the in-process locations. The far model keeps its own location table (career, rabbit-hole id, lot, position) for hires and plausibility.
3. Global in-process readers (rows 19-28, 67-74) then see fewer locations. Household-scoped calls get the §3 Atlas triggers (job search, school pick at a household age-up, household opportunities); live NPC calls take the smaller set (plausible, not accurate: memory far-sim-plausible-not-accurate).
4. Overwatch `CleanupCareers` (load-up, reads `Locations` / `Workers`, `game-copy/nraas-src/NRaasOverwatch/OverwatchSpace/Loadup/CleanupCareers.cs`) and StoryProgression hiring must run against the in-process set without leaving jobs: needs a compat check (§6).
5. Reason 13 narrows to "a row with an in-process worker or a household tie".

## 5. Build sketch for Set M (Modernization) and effort

- Mark (`CbProxyRecord` / `CloudedCareersSettleCore.ProxyAllowed`): split the `"rabbit hole"` pin into career-bearing (unchanged: keep row or pinned) and Set M (ordinary community-lot row), by the four rules of §2.1. Pure predicate next to `ProxyAllowed`, with selftest cases per rule and mutants.
- ts3native `ClStaysIn`: a row flag `kPxRhCareerFree` set by the mark; reason 13 does not apply to it. Old lists (no flag) keep reason 13.
- Live scan: if a Set M rabbit hole shows a `CareerLocation` after page-in (a mod added one), pin it for the session and log `rhfar: gained-location`.
- Triggers: real estate UI and household opportunity (two hooks, deferred), the rest exist.
- Effort: about 1-2 hours of agent build (predicate, flag, two hooks, selftests), plus one correctness game run per pack world that has Set M kinds (Isla Paradiso, a WA world); SV / BP runs would show 0 rows. Set V: 1-2 hours of static RE first (model resource lifetime), build only if §4 measurement shows the model is most of the bytes.

## 6. Cost model and measurement (Bridgeport)

Per kept rabbit hole: the keep tier keeps the rabbit hole and its linked objects: SV 15 objects for 14 lots, BP 59 for 12 lots (docs/370 §200.3) [verified there], so 1-5 objects per rabbit hole; Rodney's 1000 objects for 200 = 5 each.

Measurement (one job, no timing queue; tools exist):
1. Bytes: on Baseline-BP, born game with `KeepObjects=1`, at the steady point: `tools/memory/mono-census.py --state A` (managed objects by class), `ea-heap-prof.py --out A` (EA heap by vtable), `mem-census.py --state A` (owners incl. texture/model allocations). Then the harness op that pages in one rabbit-hole lot's keep remainder, and a diagnostic op (new, test-only) that hides the rabbit hole's model (Set V probe); repeat the three tools with `--diff`. Run each tool twice (README: concurrent reads shift small counts).
2. Per-tick: alarms owned by rabbit holes (day / night light states and the daily random chance per rabbit hole, `RabbitHole.cs:4731-4750`; ProSports, school and career alarms are per career, not per building) counted with `docs/data/alarm-callback-census.csv` owners; meta autonomy per rabbit hole (`AddPublicMetaObject`, `MetaAutonomyManager.UpdateForMetaObject`, `FakeMetaAutonomy` scan) timed with the loop-cost counters (LC lane); counter slots reserved through `tools/registry.ts` at build time.
3. Projection [inferred, to be replaced by step 1]: 0.05-0.3 MB per rabbit hole (object plus non-shared model data; textures mostly shared by kind), so 50 / 200 / 500 rabbit holes = 2.5-15 / 10-60 / 25-150 MB; per tick about 3 alarms per day and one meta-autonomy object each, under 0.1 ms/s for 200 (i). Set M gets that only for its share (0 on SV / BP); Set V gets the model share of it for every far rabbit hole; Atlas gets all of it for every rabbit hole with no in-process worker.

## 7. Risks

- **NRaas StoryProgression**: hiring and school (`NRaasStoryProgression/.../Scenarios/Careers/FindJobScenario.cs`, `CareerHiredBaseScenario.cs`, `NRaasStoryProgressionCareer/.../AssignSchoolScenario.cs`, `CoworkerBaseScenario.cs`, `NewBossScenario.cs`) read locations and workers: not affected by Set M (no locations), affected in Atlas. Money (`NRaasStoryProgressionMoney/.../PurchaseDeedsScenario.cs`, `CollectDeedsScenario.cs`, `PurchaseVenueEx.cs`) enumerates rabbit holes for NPC investments: a clouded Set M rabbit hole is missing for an NPC purchase (non-household, docs/376 D2); an NPC-owned one is a household tie (rule 3) and never clouds.
- **NRaas Overwatch**: `CleanupCareers` (load-up) reads `Locations` / `Workers`; not affected by Set M; Atlas must keep the in-process set consistent before it runs. `DropInvalidVactionHomes` reads rabbit holes (resort / vacation homes): check against the ResortTower kinds before Set M includes them (i).
- **NRaas Careers** `OmniCareer`: locations on any rabbit hole; rule 1 reads the live dictionary, and the live scan pins a rabbit hole that gains one.
- **EP careers in rabbit-hole-like objects**: Into the Future `WorkPlaceBox` (a `RabbitHole`, makes locations: career-bearing, kept), Showtime venues (`ShowVenue`: excluded), University (`AcademicCareer` direct references: excluded), Ambitions / Late Night active careers on their own lots (rows 60-63: not rabbit holes, the active-career pin stays), Island Paradise resorts are household lots, not `ResortTower` rabbit holes (i).
- **Native event re-entry**: every new trigger is deferred (§3); no page-in inside `Lot.Add/RemoveObjectFromLot` or a UI callback stack that holds a native lock.
- **Household rule**: Set M excludes every household tie; triggers are household-scoped and make household reads equal vanilla; NPC reads follow the clouded contract. `[Experimental] HouseholdToo` does not apply (page-outs are not realistic-only sites).

## 8. Detach / reattach: far Sims' careers run by the far-Sim state machine (design only, 2026-12-10, `design/far-rh-detach-1210`)

Rodney 12-10: a far Sim's job is run by the far-Sim state machine (hours, performance, pay, promotion and demotion closed-form, plausible not accurate). While far, the Sim is detached from its rabbit hole; at page-in or go-live it is attached back through EA's own paths. A far Sim never loses its job. Static only (Steam 1.67 decompile, `game-copy/decompiled/Sims3GameplaySystems`), nothing built or run. Ledger docs/51 §798.

Short answer: detach and reattach work with EA's own fields and methods, and the save stays vanilla. Two levels are needed: L1 (logic: alarms and carpool off, the far model runs the job) for every far Sim, and L2 (location: out of `Workers`, a stand-in `CareerLocation` with no owner) only when the rabbit hole itself unloads. Detach alone does not remove the blocker of §2: the global readers still need the in-process locations, and option (i) below answers them for the household and lets NPC reads see the smaller in-process set. The gain on SV and BP is small (§8.6): the keep tier already keeps only the rabbit hole and its linked objects (1-5 objects each, §6). The design fits Modernization (all in-process), but it pays off on 200-rabbit-hole large worlds, that is Atlas.

### 8.1 What EA holds per job [verified unless marked]

| Holder | Where | Saved | Notes |
|---|---|---|---|
| `Career.mCareerLoc` (the bound `CareerLocation`) | `Sims3.Gameplay.Careers/Career.cs:1342-1343` | no (`Persistable(false)`) | the `CareerLoc` setter writes the owner id as well (`Career.cs:1690-1708`); a null or ownerless value **clears** the id |
| `Career.mCareerLocOwnerGuid` (rabbit-hole object id) | `Career.cs:1345` | yes | the only saved link; `Career.OnLoadFixup` binds by it (`Career.cs:2675-2699`) |
| `CareerLocation.Workers` | `CareerLocation.cs` (class), saved inside the rabbit hole's `CareerLocations` (`RabbitHole.cs:4415`) | with the rabbit hole | `Career.OnLoadFixup` re-adds the Sim if missing (`Career.cs:2686-2689`), so a stale or empty saved list heals at load |
| `Boss`, `FormerBoss`, `Coworkers` (descriptions) | `Occupation.cs:109-113` | yes | `CheckBoss` keeps any valid boss and only picks a new one when the boss is gone or invalid (`Career.cs:4498-4519`); `SetCoworkersAndBoss` = `CheckWorkers` + `CheckCoworkers` + `CheckBoss` (`Career.cs:4697-4702`) |
| work-day alarms (go-to-work, two hours before, start, end; hour after, fast walk, run) | `Occupation.cs:147-156`, `Career.cs:1396-1402` | no (`NeverPersisted`, `Occupation.cs:3364`) | made by `OnSetupWorkDayAlarms` (`Career.cs:4283`, protected), called from `Career.OnLoadFixup` (`Career.cs:2716-2719`); removed by public `Cleanup` (`Career.cs:2731-2740` -> `Occupation.CleanUpAlarmHandles`, `Occupation.cs:3333-3344`) |
| other per-career alarms: hunger solver, demotion, skipping-work check | `Career.cs:1406-1430` | no | (i) who arms and clears them not traced; L1 must clear them too or prove them harmless for a description with no Sim |
| carpool | `Occupation.cs:158`, `ScheduleCarpool` / `RemoveCarpool` (`Occupation.cs:3971`, `4028`, public) | no | `Career.OnStartup` schedules it, `OnDispose` removes it (`Career.cs:2221-2234`) |
| task event listener, work anniversary alarm | `Occupation.OnLoadFixup` (`Occupation.cs:2159-2193`) | no | event-driven by the owner Sim (none while far); keep |
| `CareerManager.Occupation` / `OccupationAsCareer` / `School` | `CareerManager` | yes | the `Career` object stays in the description all the time: it **is** the far state (level, branch, performance, days off, hire date) |

Rule: the far model writes level and performance into the EA `Career` fields directly (level changes through EA's own promote / demote methods, rows 40-42, which need no rabbit hole), so the saved description is always a normal employed Sim. No parallel record of the job exists, only of the location (§8.2 L2).

### 8.2 Detach

**L1, logic (every far Sim with a job or school)**, at the far transition, at a safe tick:
1. `Career.Cleanup()` (public): removes the seven work-day alarms; plus the hunger-solver / demotion / skipping-work alarms (i, §8.7).
2. `RemoveCarpool()` (public).
3. Keep: `CareerLoc`, the owner id, `Workers` membership, `Boss`, `Coworkers`, task listener, work anniversary.
Effect: no EA alarm path (rows 29-31, 40-43, 47-53, 56-59) runs for the far Sim; EA readers that look at the location (coworkers and boss of live Sims, the household's boss, job lists, StoryProgression) still see the far Sim as a worker exactly as vanilla. A far Sim whose rabbit hole stays in (household workplace, any live worker) only ever gets L1.

**L2, location (only when the rabbit hole is about to unload, §8.4 preconditions)**, in the same safe tick, before the lot's page-out:
1. Per out location, one **stand-in `CareerLocation`** (EA's parameterless constructor; not in `Career.Locations`; `Owner` null; `Career` = the career; `Workers` = the far workers moved over) kept in an in-process registry with: career guid, old rabbit-hole object id, lot id, rabbit-hole class, proxy position, combo parent id.
2. For each far worker: remove it from the live location's `Workers`, add it to the stand-in's `Workers`, and point `mCareerLoc` at the stand-in by a **field write** (the setter would clear the saved id; same technique as the existing `CloudedIdentity` release, `mods/ts3fixes/src/CloudedIdentity.cs:300-325`).
3. Then the page-out runs EA's `RabbitHole.Dispose` -> `CareerLocation.Dispose`, which removes the location from `Career.Locations` and repairs only Sims still in its `Workers` (`CareerLocation.cs:47-90`): nobody.

Why a stand-in and not null: `CareerManager.FixUpCareersAndCareerLocations` runs at **every** build/buy exit (`Sims3.Gameplay.Core/LotManager.cs:1514`) and Edit Town exit (`EditTownModel.cs:1343`) over **every** household (`CareerManager.cs:620-650`): a career with a null `CareerLoc` gets `RepairLocation` (moved, or `LeaveJob(kDebug)` when its career has no location: job lost), a child or teen with a null school location gets `LeaveJob` + `AssignSchool`. A non-null stand-in skips both (`Career.cs:2754-2758`, `CareerManager.cs:644`). `LeaveJob` on a stand-in is safe: it null-checks `Owner` and walks the stand-in's `Workers` for coworker and boss clean-up (`Career.cs:3665-3700`). This also corrects ledger I-660-58b (null is not safe while a build/buy exit can run).

Readers that still see a detached far Sim (stand-in, `Owner` null): any path that walks every description's career and reads `CareerLoc.Owner`. 55 `CareerLoc.Owner` reads in 26 EA files and 33 location / owner reads in the NRaas sources; most need an instantiated Sim (no far Sim has one) or an alarm (off by L1). The rest must be listed before a build (§8.7, open).

### 8.3 Reattach at page-in or go-live

Order (the deferred pattern of §3, `kCloudedArrivalDefer` / `kCloudedNativeEventDefer`): the trigger queues the rabbit-hole lot's page-in and returns; the page-in runs at the next safe tick and EA's own startup / `OnLoad` makes the locations again (`CareerLocation` ctor adds to `Career.Locations`, `CareerLocation.cs:23-28`); reattach runs in the tick after the page-in finished; the go-live or the household action runs after that (non-household go-live waits under the seen-NPC 2 s ceiling).

Per stand-in, all workers together:
1. Find the live location: the rabbit hole whose object id equals the saved owner id, location by career guid (the binding `Career.OnLoadFixup` makes; the existing `CiAttach` does exactly this, `CloudedIdentity.cs:596-614`); if the id changed at page-in (i, docs/370 §65.2), the rabbit hole of the recorded class on the recorded lot.
2. Phase A, every worker: off the stand-in, into the live `Workers`, `CareerLoc` through the **setter** (writes the current owner id).
3. Phase B, every worker: `SetCoworkersAndBoss` (protected, by reflection), so `CheckBoss` sees all coworkers already back and keeps every still-valid boss; a boss or coworker who died or moved is replaced by EA's own pick (`ChooseBoss`, `CheckCoworkers`).
4. L1 off, per worker that goes live or whose lot is back: `OnSetupWorkDayAlarms(false)` (reflection; the step `Career.OnLoadFixup` runs, `Career.cs:2716-2719`; it computes the next alarms from the clock, so the schedule is as of now), then `ScheduleCarpool(false)` under the `Career.OnStartup` condition (`Career.cs:2221-2228`). A far worker whose shift is running at go-live stays far until the far model ends the shift (EA shows an at-work Sim as nobody too); a forced go-live mid-shift ends the shift in the far model first (pay pro rata), so EA sees a Sim not at work.
5. Level and performance need no step: the far model already wrote them into the EA fields.

**Rabbit hole gone** (CC removed, world edited): EA's own rule. Set `mCareerLoc` null (field write) and call the public `Career.RepairLocation` (`Career.cs:2754-2787`): the boss's location, else the location with the fewest workers, through `AcquireOccupation`, which for the same career is a location transfer that keeps the level (`CareerManager.cs:575-583` -> `TransferBetweenCareerLocations`, `Career.cs:2789`). Its one job-loss branch (no location of the career anywhere) is closed by the guard: if `Career.Locations` has no location of the career, page one in first (closest by the registry's position); if none can come in, the stand-in stays (detached, employed) and `rhfar: no-location` is logged. School: same with `School.RepairLocation`.

### 8.4 The remaining blocker: EA reads all locations

A rabbit hole may unload (L2) only when: all its workers and students are far (non-household, not selected, scope known), no live Sim is inside or bound for it, no household tie (§2.1 rule 3), not on the household's or selected Sim's lot or destination, not transport, not University, not a show venue, and no pending page-in trigger. Then `Career.Locations` lacks its locations.

| | (i) registry for household reads, NPC reads see the in-process set | (ii) one location per career stays in, the rest unload |
|---|---|---|
| What answers the global reads | EA readers see only in-process locations. The registry (§8.2) answers the household-scoped readers, which page the needed rabbit holes in first (deferred) and then run EA's own code: job search UI (`ShowRandomJobs`, `ValidRabbitHoleCareers`, `Career.cs:3401-3470`), household hire / transfer at an out rabbit hole (page in + reattach its far workers before `AcquireOccupation`, so the household Sim's coworkers and boss equal vanilla), household school pick (`FindClosestCareerLocation`, `Career.cs:3534-3570`, at age-up / move-in / import: school rabbit holes never unload while the household has a toddler, child or teen), field trips (`IFieldTrippable` never unload under the same condition), household opportunities by type (`OpportunityManager.cs:4535`), real estate (`RealEstateModel.cs:163`) | the same EA readers see at least one location of every career, so no career has an empty location list (no hidden career, no `Locations[0]` fallback, no repair `LeaveJob`); household readers get the same page-in triggers as (i), because the closest / random pick over a subset is not vanilla |
| Live NPCs | a career whose locations are all out is not offered to live NPCs (EA hire, `GetJob`, NRaas StoryProgression), and closest / random picks run over the subset: plausible, not accurate (memory far-sim-plausible-not-accurate); far NPCs are hired by the far model | picks over the subset, every career offered |
| Household rule (results equal vanilla) | equal for every EA household reader in the trigger list; a mod path that reads `Career.Locations` for a household Sim (NRaas Careers job UI, NRaas StoryProgression acting on a household member) sees the subset: **not equal** unless each is found and triggered | same as (i): the triggers are the same; smaller exposure only because fewer rabbit holes are out |
| Share that unloads (§8.6) | most career rabbit holes not used by the household | only the extra locations of careers with two or more (SV: Culinary at Diner and Bistro) |
| Verdict | the version that delivers the goal; household-equal for EA paths, open for mod paths | safe but almost no gain on SV / BP; keep its floor as an option switch for worlds where NPC hiring matters |

Both rate the same against the household rule for EA paths, both need the same trigger hooks; (i) unloads far more. Recommended: (i), with the mod-path census (§8.7) as the gate.

### 8.5 Save and load

- No mod data in the save: the `Career` object is the far state, its saved owner id is never touched by the field writes, the stand-in and the alarms are not saved (`Persistable(false)`, `NeverPersisted`). A detached far Sim saves as a normal employed Sim with no step of ours. Nothing is reattached before save, except the `AlwaysPersisted` alarms of �9.6 for the write itself (12-22, �8.8 Save row).
- The out rabbit hole's lot is written by the clouded save path like any out lot (born state); its `Workers` list may be empty or stale in the file, which EA heals at load (`Career.cs:2686-2689`). Open (i): that the clouded save path writes an out rabbit-hole lot at all (every rabbit hole is in under §200 today).
- Load: the careers-settle lesson stands: every rabbit hole loads whole at EA's lot load (ts3native reason 13) before the first career fixup, so `Career.OnLoadFixup` binds every job by id and re-arms its alarms as vanilla. NRaas Overwatch `CleanupCareers` (load-up) sees a vanilla set. Only after load, at a safe tick after the load-up mods ran, L1 then L2 run and the eligible rabbit holes page out. Cost: the rabbit holes load at every load, as now; the saving is after load only.
- Clean up our damage on load: a save made by an older build with a stand-in has nothing to clean (the stand-in is never saved).

### 8.6 What fraction unloads on SV and BP

SV has 14 rabbit-hole lots, BP 14 (plus Subway stations, career-free, transport, excluded) (`docs/data/clouded-holders-matrix-1206.csv`, lot kind "rabbit hole") [verified count of lots]. Combo children and objects per lot are not in that census.

- (ii): only careers with two or more locations: SV Culinary (Diner and Bistro both make the Culinary location through `Restaurant.cs:283`), so about 1 of 14; BP about 1-2 of 14 (Diner plus the combo restaurant) (i).
- (i): all career rabbit holes minus the household's workplaces and school, the field-trip and school rabbit holes when the household has school-age members, the rabbit holes with a live worker, the invested ones and the household's lot / destination: SV about 10-12 of 14 for a household without children, 5-8 with (i); BP similar of 14 (i).
- Bytes: the keep tier already keeps only the rabbit hole and its linked objects: SV 15 objects for 14 lots, BP 59 for 12 (docs/370 §200.3), so (i) saves about 10-15 objects on SV and about 40-50 on BP, plus one meta-autonomy object and about 3 alarms per day per rabbit hole (§6, (i)). On a 200-rabbit-hole world that is about 1000 objects (Rodney's figure). The far-Sim side (L1) saves the far workers' work-day alarms (7 per far worker, plus carpool) whether or not any rabbit hole unloads.

### 8.7 Modernization or Atlas, build list, effort, risks

Scope: everything is in-process (the `Career` objects, the stand-ins, the registry, the triggers), so it can ship in Modernization; memory ts3wrap-store-atlas-work covers only an off-process store, which this does not need. It needs the far-Sim state machine's career step (Dalexlol's far-Sim, FX lane) to own work hours, pay and level for far Sims. In Atlas the far careers live off-process and L2 needs no stand-in (§4); the same triggers and registry apply. Recommended order: L1 with the far-Sim career step in Modernization (it removes per-far-worker alarms, value on every world); L2 + (i) built behind a default-off switch and judged on a large world (Atlas ladder), because SV / BP gain is 10-50 objects.

Modernization build list:
1. `FarCareer` core (pure, selftest + mutants): detach eligibility (L1 / L2 preconditions of §8.4, household / selected / unknown scope never), reattach order (phase A / B), gone-rabbit-hole rule, registry record.
2. ts3fixes: L1 detach / re-arm (`Cleanup`, `RemoveCarpool`, reflection for `OnSetupWorkDayAlarms`, `SetCoworkersAndBoss`); L2 stand-in, field write, registry; reattach after page-in; extend `CloudedIdentity` (`CiRelease` / `CiAttach`) instead of a second release path.
3. Triggers (deferred): household job search, household hire / transfer at an out rabbit hole, school / field-trip keep rule, household opportunity, real estate (§3 rows; two exist).
4. Far-Sim hook: go-live of a far worker bound for an out rabbit hole waits for page-in + reattach; mid-shift go-live ends the shift in the far model.
5. Post-load pass: L1 then L2 at a safe tick after load-up mods; no load-path change (reason 13 stays).
6. Census (static, before the build; done, §9): every `CareerLoc.Owner` / `Career.Locations` read (55 EA sites in 26 files, 33 NRaas hits) classified: needs a Sim / needs an alarm / walks all descriptions / household-scoped. The last two classes become guards or triggers; an unclassifiable NRaas path keeps its rabbit holes in.
7. Harness op `rhfar` (detach / unload / reattach counts, `no-location`, gained-location) and a save-reload job.

Effort: census 1-2 hours; build 1-7 about 4-6 hours of agent build with selftests; game runs: SV and BP correctness (detach, build/buy exit with stand-ins, household job search, save-reload), then one large world on the Atlas ladder.

Risks:
- Mod paths (NRaas StoryProgression `FindJobScenario` / `CareerHiredBaseScenario` / coworker and boss scenarios, Overwatch, NRaas Careers `OmniCareer`) reading `Owner` of a stand-in (null): NRE inside the mod, or a fire / transfer of a far Sim. Census gate (item 6); until classified, a far Sim that NRaas StoryProgression acts on is reattached first (or its rabbit hole stays in).
- Story-progression firing / retiring a detached far Sim (rows 36-39) bypasses the far model: route it to the far model or reattach first.
- Object id after page-in (i): the reattach falls back to lot + class + career; a CC rabbit hole that changes class or lot falls to EA's repair rule.
- Uncleared per-career alarms (hunger solver, demotion, skipping work) on a far Sim (i): list before build.
- Household rule for mod readers in (i): not equal unless each is triggered (§8.4).

### 8.8 Career step built: L1 detach, closed-form far career, reattach at go-live (2026-12-10, `feature/far-career-step-1210`, built, NOT RUN)

Rodney 12-10: Dalexlol has no career work, we build the far-Sim career step. PR #977 (far stack, imported into the 1208v base as e4e77ddca) has no career model: its docs/355 §8.2 lists `FarWork` / `FarSchool` as **not built** and instead guards every EA level-change entry (FS-8 `FhsLevel` on `PromoteIfShould` / `DemoteSim` / `XpBasedCareer.LevelUp`, wake first) and wakes a held Sim at every due alarm owned by its description (Hook A), which includes the work-day alarms: without this step an FS-16 far Sim with a job is rebuilt every work day. The step plugs into that stack without editing its files (adapter: `FcFarSet` / `FcHeld` read the FS-16 table `sFt4Desc`, `FcPlayer` uses the FX-1 `FxDescScope`).

| Part | As built | Basis |
|---|---|---|
| Who | FS-16 T4 record (description held, no Sim), scope `Other` (`FxDescScope`; household, selected, unknown never; `IsPlayerDesc` too; HouseholdToo not read), `Career` with a level and a `CareerLoc`, `mIsAtWork` false. Medical / LawEnforcement, elders, teens and younger never reach T4 (FS-16 rules). School: not handled (no child is T4) | `FarCareer.cs`; `FarSimT4.cs:61` [verified] |
| L1 detach | the seven work-day alarms are removed as `Career.Cleanup` does (`Occupation.CleanUpAlarmHandles` + the three `Career` handles), **not** through the virtual `Cleanup`: Business, Education, Journalism and ProSports overrides also remove alarms the reattach could not re-arm. Carpool: none to remove (EA schedules one only for a selectable Sim, `Occupation.cs:3975`). Kept: `CareerLoc`, owner id, `Workers`, boss, coworkers, demotion alarm (description-owned, armed only when a demotion is imminent; Hook A wakes as before), ProSports game-day alarms (same) | decompiled `Career.cs:2731-2740`, overrides read [verified] |
| Far model | once a sim hour, on a change of the far set and on a go-live: every scheduled shift (`DaysOfWeekToWork`, `StartTime`, `DayLength` of the current level) that starts after the detach and has ended is worked. Pay = `PayPerHourOrStipend x SalaryMultiplier x DayLength` (EA's `FinishWorking` formula, `Career.cs:3146-3156`) through EA's `PayOwnerSim` (household funds, no Sim needed: the retirement-pay precedent, docs/349 §2.2). Performance: seeded draw per shift in [-6, +12] (mean +3, `FarCareerCore.U(id, day)`), written into `Career.mPerformance`; >= 100 queues a promotion (performance 0, as EA's `SetLevel`), <= -100 a demotion, never below level 1 (EA's `DemoteSim` fires at level 1). No holidays, sick days, vacations: plausible, not exact | `FarCareerCore.cs` |
| Level | queued as `Pending` while far: EA's level setters must not run on a description with no Sim (docs/349 C-b, `Music.SetLevel`), and FS-8 wakes a held owner at each level-change entry. Applied at reattach through EA's `PromoteSim` / `DemoteSim` once the Sim exists (EA's own branch pick, promotion bonus, outfit, alarms) | docs/349 §2.3 [verified there] |
| Reattach | go-live: the post-hook of EA's `SimDescription.Instantiate(Vector3, ...)` (UnloadDesim.cs `PosHook`, every overload ends there) asks for a pass in the next frame, after FS-16 forgot the record (a level change inside FS-16's rebuild would re-enter its wake). The pass: settle to now (a running shift ends pro rata, no performance step), apply `Pending`, write the model's performance back, then EA's `OnSetupWorkDayAlarms(false)` as `Career.OnLoadFixup` does (`Career.cs:2716-2719`), only with a `CareerLoc`. Also on: player scope (no pay, alarms back), FS-16 released the record without a Sim (alarms back on the description: vanilla FS-16 state), kill switch. A changed job or a gone description drops the record | §8.3 step 4 |
| Save | nothing of ours: the `Career` object is the far state, the removed work-day alarms are `NeverPersisted` (not the go-to-work one-shot, nor what `farrhl1` strips: the ProSports game-day and demotion alarms are `AlwaysPersisted` and EA's load does not re-arm them [verified: `Career.OnLoadFixup` only calls `OnSetupWorkDayAlarms`, `ProSports` has no override]; since 12-22 they are put back for the write and stripped again after it, and a save made without them is repaired at load, `FcL1SaveWrite` / `FcL1LoadRepair`), records are runtime only (world change: `UdReset` -> `FcReset`; EA re-arms at load). A pending level change is lost if the game quits while the Sim is far (counted at reattach only) | §8.5 |
| Switch | `farcareer` (`kFarCareer`, default **ON** with the clouding fold, Rodney 12-10); inert unless `farsimt4` (FS-16, default off) and `cloudedborn` (its tick runs in `CbStep`) are on; `farcareer 0` = kill switch: the next pass reattaches every record | `Instantiator.cs`, `Fixes.cs` |
| Counters | 6207-6218 (docs/registry.md): detached, settles, shifts, pay, promotes / demotes applied, reattached, re-armed, refused player, pending lost, must-be-0, errors. Log: `ts3fixes: farcareer: detach / reattach / drop`, first 60 lines | |
| Tests | `tools/selftest/farcareer/run.ts`: 45 rule checks (thresholds, headroom, pay over one / four weeks, open and closed shifts, overnight shifts, hourly settles = one settle, reattach record = sum of settles), 17 source-shape pins (pause gate included); `--mutate` 18/18 killed; `--cov` 21/21 decisions both ways | |
| Queue | `tools/harness/queues/far-career-step-1210.json` (one BP job, repro `farcareer-bp`: the far take of `clouded-desimfar-bp`, then detach, 4 sim days through the closed form by back-dating the record, go-live by camera, reattach checked, household untouched). Correctness only, dry-run, NOT STARTED. Hollow when the far NPC has no job | |

Hollow guard (12-10): the harness `pick` skips household, selectable and unknown-scope Sims and fails with `farcareer: no employed far NPC` when no detached far NPC has a job; queue dry-run clean, not started.

Not built here: L2 (stand-in `CareerLocation`, rabbit-hole unload), the §8.4 triggers, the mod-path census (§8.7 items 2-6). Open:
- Plausibility tuning (drift [-6, +12] per shift, about one promotion in 33 shifts) is [inferred] (ledger §788); vanilla NPC performance never moves (`Career.UpdatePerformance` returns for an NPC, `Career.cs:4907`), vanilla NPC promotions come from story progression.
- EA or NRaas story progression promoting / firing a far Sim still goes through FS-8's wake first (the Sim is rebuilt, then the reattach runs in the next frame): the model's `Pending` is applied on top. Rare; a merge rule can come with the census.
- A forced go-live during a shift: EA's re-armed alarms start from the next work day; the running shift is paid pro rata by the model.

## 9. Read census 12-10: every read that a detached far Sim can reach (static, `docs/far-rh-census-1210`)

The census §8.7 item 6 asks for before any build. Static only: Steam 1.67 decompile (`game-copy/decompiled`: Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects, UI) and the NRaas sources (`game-copy/nraas-src`, read and cited, nothing copied). Nothing built or run. Ledger docs/51 §799.

### 9.1 Counts [verified by grep]

| Set | Pattern | Lines | Files |
|---|---|---|---|
| EA direct | `CareerLoc.Owner` / `CareerLoc?.Owner` | 56 | 26 |
| EA direct | `mCurrentCareerLocation.Owner` (`CareerSelectionModel.cs:317`, `361`) | 2 | 1 |
| EA indirect | `.Owner` on a local `CareerLocation` (`location`, `careerLoc`) | 18 | 8 |
| EA list reads | `Career.Locations` / `SharedData.Locations` walks and counts | 25 | 9 |
| NRaas | `CareerLoc.Owner`, `.Locations`, `CareerLocations` | 60 | 31 |
| NRaas indirect | `.Owner` on a local location not in the line above | 5 | 4 |

So the §8.2 estimates were close: 56 `CareerLoc.Owner` reads in 26 EA files (not 55), 60 NRaas lines (26 of them `CareerLoc.Owner`, not 33). The 2 + 18 extra EA reads and the 25 list reads are new.

Only **L2** changes what these reads see. L1 keeps the bound `CareerLocation` and its live `Owner`, so every read below sees vanilla data under L1 [verified: L1 touches alarms and carpool only, §8.2]. Under L2 the far worker's `CareerLoc` is a stand-in whose `Owner` is null (`CareerLocation.Owner` is a `readonly` field set only by the two-argument constructor, `CareerLocation.cs:13`, `26`), and the out rabbit hole's locations are missing from `Career.Locations` and from `GetObjects<RabbitHole>`.

Run classes (when the read runs, who it runs for):
- **S** needs an instantiated Sim (an `Actor`, `CreatedSim`, an interaction or a live target). A far Sim has none, so S reads reach a stand-in only if some path instantiates a detached description before reattach.
- **A** runs from a work-day alarm, a game-day alarm or a carpool, all removed at L1.
- **H** runs for the active household or a selectable Sim only; household Sims are never detached.
- **G** walks descriptions or careers that can include a far Sim (story progression, graduation, repair).
- **V** reads live locations only (`Career.Locations`, a rabbit hole object, the location just bound); it never sees a stand-in, but it sees the smaller in-process set (§8.4).
- **L** runs at world load, before the post-load L1/L2 pass (§8.5).

Null tolerance: **T** = null-checked or `is` / `==` test (safe), **N** = dereferences `Owner` (NRE on a stand-in). Risk if reached under L2: crash (NRE; in a mod, a caught script error that aborts the scenario), wrong (different but valid behaviour), harmless.

### 9.2 EA reads (76 owner lines plus the list reads, 37 groups) [verified unless marked]

| # | Type.method (file:line) | Reads | Class | Null | Risk if reached under L2 | Needs |
|---|---|---|---|---|---|---|
| E1 | `Phone` call-in-sick `OnCallFinished` (`Phone.cs:5287`) | actor's job rabbit-hole id | S | N | crash | G1 |
| E2 | `Restaurant.GetCostForSim` (`Restaurant.cs:391`) | `== this` (work discount) | S | T | harmless | none |
| E3 | `Stadium.PlayerWinPercentage` (`Stadium.cs:1267`) | `== this` | S | T | harmless | none |
| E4 | `Teleporter.DoTeleport` (`Teleporter.cs:145`), `RoutineMachine.DoTeleport` (`RoutineMachine.cs:919`, `923`) | school owner / `OfficeLocation` as destination | S | N (null target) | crash or failed teleport [inferred] | G1 |
| E5 | `RabbitHole` interactions: fake-sick exit (`RabbitHole.cs:548`), `ShouldPushOnSim` (`2456`), `InRabbitHole` (`3290`); `RecipeShoppingRabbitHole` (`:94`), `ShoppingRabbitHole` (`:289`) `InRabbitHole` | `== Target` | S | T | wrong (no workplace branch) | G1 |
| E6 | `Sim.CareerLocation` meta object (`Sim.cs:46667`) | owner as `IMetaObject` | S | T (returns null) | wrong [inferred: callers not traced] | G1 |
| E7 | `Sim.SetDefaultGraduatedStateIfNeccessary` (`Sim.cs:52249-52251`), `Sim.IsScenarioForSetObjectWorklotBonus` (`Sim.cs:54035`) | owner name / lot | S | T | harmless | none |
| E8 | `AgeUp.RunNonPersistable` (`AgeUp.cs:427-430`), `AgeUpNpcSituation` ctor (`AgeUpNpcSituation.cs:172-175`) | Film job's owner matched against Film locations | S | T (no match, no transfer) | wrong | G1 |
| E9 | `TraitFunctions.AddToInventory` kleptomaniac steal (`TraitFunctions.cs:2373`) | owner as steal source | S | N [inferred] | crash | G1 |
| E10 | `Astronomer.StartWorking` / `FinishWorking` (`Astronomer.cs:194`, `203`) | `is IStellarObservatory` | S | T | harmless | none |
| E11 | `Career.CarpoolLotEndLocation` (`Career.cs:2122`) | owner proxy lot | A (carpool) | N | crash (NRaas notes this script error, `OmniCareer.cs:1938`) | L1 `RemoveCarpool` |
| E12 | `Career.CreateWorkInteractionInstance` (`Career.cs:2238`), `Career.StartWorking` (`3068`) | work interaction target, went-to-work event | S / A | N (2238) / T (3068) | crash | L1 + G1 |
| E13 | `Career.GetNewOccupationTnsText` (`Career.cs:3229`) | owner name; called by `CareerManager` right after binding a live location (`CareerManager.cs:488`) | V | N | harmless (never a stand-in) | none |
| E14 | `Career.LeaveJobNow` (`Career.cs:3669`) | owner for clean-up | G (fire, retire, repair) | T (`Career.cs:3667`) | harmless | none |
| E15 | `Career.CheckForHolidayBonus` (`Career.cs:3878`) from `HolidayManager.OnGiveHolidayBuff` over `Household.ActiveHousehold.Sims` (`HolidayManager.cs:361-367`) | owner id | H | N | crash only if a household Sim were detached (never) | household rule |
| E16 | `Career.OnLoadFixup` (`Career.cs:2681-2695`), `RepairLocation` (`2768`), `FindClosestCareerLocation` (`3558-3569`) | every live location of the career | V / L | n/a | wrong (subset pick, §8.4) | §8.4 triggers |
| E17 | `Career.TransferBetweenCareerLocations` (`Career.cs:2796-2833`) | old location's owner for map tag and opportunity retarget | G (repair, NRaas transfers) | T (map tag only with `CreatedSim`; `2816` null check) | harmless | none |
| E18 | `Career` boss / coworker fallback over the other locations (`Career.cs:4555`, `4654`) | workers of every other live location | V, **household path** | n/a | wrong: far workers moved to stand-ins are not candidates; a household Sim whose own location has no candidate boss or coworker picks from a smaller pool than vanilla | R2 |
| E19 | `CareerEventManager.IsValidToTriggerCareerEvent` (`CareerEventManager.cs:214`) | owner proxy vs Sim's current rabbit hole | S (`CreatedSim`, at work) | N | crash | G1 |
| E20 | `CareerSelectionModel` (`CareerSelectionModel.cs:89`, `317`, `361`) | job UI over live locations | H / V | n/a | wrong (subset; household job UI) | §8.4 trigger (exists) |
| E21 | `Criminal.GetArrested.RunEvent` (`Criminal.cs:182`) | owner | S (career event at work) | N [inferred] | crash | G1 |
| E22 | `LawEnforcement` / `Medical` beeper handlers (`LawEnforcement.cs:960`, `Medical.cs:1071`) | work interaction target | S (`CreatedSim`) | N | crash | G1 |
| E23 | `Occupation.OfficeLocation` (`Occupation.cs:390`), read by `PickUpFoodAtRabbitholeJob` (`:69`), E4 | `CareerLoc?.Owner` | S | T (returns null) | wrong (no target) | G1 |
| E24 | `Occupation.RegularWorkDayEndAlarmHandler` (`Occupation.cs:3227`, `3250`) | owner id for the fake-sick TNS | A | N | crash | L1 `Cleanup` |
| E25 | `Occupation.CheckForReward` anniversary sculpture (`Occupation.cs:3296`) | owner name | S | N | crash | G1 |
| E26 | `Occupation.ScheduleCarpoolDebug` (`Occupation.cs:4017`, `4021`) | owner proxy lot; selectable only (`4003`) | H | N | crash only for a household Sim (never) | household rule |
| E27 | `ProSports.GamesTillSeasonEnds` (`ProSports.cs:483`) | `is IStadium` | G / UI | T | harmless | none |
| E28 | `ProSports.GameDayEndAlarmHandler` (`ProSports.cs:678-683`), `ScheduleGameDayCarpool` (`746`, `750`) | stadium scores, carpool lot | A (game-day alarms removed by `ProSports.Cleanup`, `ProSports.cs:1000-1008`; carpool by the `RemoveCarpool` override, `754-760`) | N | crash | L1 (covered by `Cleanup` + `RemoveCarpool`) |
| E29 | `ProSports.StartGame` (`ProSports.cs:850`) | event target | S | T | harmless | none |
| E30 | `School.ApplyGraduation` (`School.cs:2213-2215`), run over every graduating Sim (`School.cs:2080`) | school owner name for alma mater | G | T | wrong (generic alma mater name instead of the school's) | R3 |
| E31 | `WorkMapTag.Target` (`WorkMapTag.cs:75`) | owner proxy | H | N | household never detached | household rule |
| E32 | `CarOwnable.AddInteractions` (`CarOwnable.cs:571-580`) | drive-to-work/school target | S | N (null target pair) | wrong / crash [inferred] | G1 |
| E33 | `Opportunity.MapTagTarget` (`Opportunity.cs:904`), `CheckRequirement` (`3124-3126`); `OpportunityManager` event / completion / setup targets (`OpportunityManager.cs:3087`, `3092`, `3611`, `3616`, `4618-4628`) | actor's job / school owner; rabbit holes of a type | H (opportunity owner) | N | household never detached; type lists are the subset | §8.4 trigger (exists) |
| E34 | `Tablet.ShowShoppingDialog` (`Tablet.cs:2210`) | `== bookstore` | S | T | harmless | none |
| E35 | `Business` meeting interactions (`Business.cs:636-653`, `729-731`) | live locations, null-checked | V / S | T | harmless | none |
| E36 | `FieldTripSituation` ctor (`FieldTripSituation.cs:330-332`) | school owner of the trip's (household) school | H | N | crash only if the household's school were out | §8.4 school keep rule |
| E37 | `CharacterImportCommands` (`CharacterImportCommands.cs:502-504`), `CharacterImportOnGameLoad` (`:1211-1253`), dreams / challenge `Locations.Count` (6 lines), `GetJob` (`GetJob.cs:177`, `197`) | live locations or counts | L / V / G | n/a | wrong (a career with every location out looks absent, §8.4) | §8.4 (i) |

By class (the 58 direct lines): S 30, A 6, H 14, V 3, G/T 5. If a stand-in reached them: 27 are null-tolerant, 31 dereference `Owner` or hand it on as a target. After the design's guards (L1, household rule, school keep rule) only S lines and the 5 G/T lines can still reach a stand-in, and every G/T line is null-tolerant.

### 9.3 NRaas reads (65 lines in 24 groups) [verified unless marked; read and cited only]

| # | Type.method (file:line) | Reads | Class | Null | Risk if reached under L2 | Needs |
|---|---|---|---|---|---|---|
| N1 | `Corrections.FixCareer` (`NRaas/Helpers/Corrections.cs:60-137`) | null owner, proxy or slots: "Missing Rabbithole", then closest location transfer or `LeaveJobNow(kJobBecameInvalid)` | L (Overwatch `CleanupCareers`, `allowDrop` true, `NRaasOverwatch/.../Loadup/CleanupCareers.cs:41`, `45`); `SafeStore.cs:133` passes `allowDrop` false (no replace branch) | T | wrong (job moved or dropped) if it ever ran with a stand-in; it runs at load only (`DelayedLoadupOption`, `OnDelayedWorldLoadFinished`) | L2 after the load-up mods (§8.5, as designed) |
| N2 | Overwatch `CleanupCareers` worker loop (`CleanupCareers.cs:57-66`) | live rabbit holes' workers | L | n/a | harmless | none |
| N3 | `CareerRabbitholeMatchScoring` (`NRaas/Scoring/CareerRabbitholeMatchScoring.cs:27`) | owner returned | G | T | harmless | none |
| N4 | `CareerRabbitholeScoring.IsHit` (`NRaas/Scoring/CareerRabbitholeScoring.cs:51`, `59`) | `CareerLoc.Owner.Guid`, no null check | G (story-progression scoring over descriptions) | N | crash (mod) | R4 |
| N5 | NRaas Career `CareersBooter` (`CareersBooter.cs:202-214`), StoryProgression `Retired.OnWorldLoadFinished` (`Retired.cs:298-303`) | add NRaas career locations to live rabbit holes at world load | L | n/a | wrong: a rabbit hole re-made by EA startup at page-in lacks these locations, so their workers cannot reattach and fall to the gone-rabbit-hole rule [inferred: depends on whether page-in restores the saved `CareerLocations` dictionary] | R5 |
| N6 | NRaas Career `GetJobInRabbitHoleEx` (`:102-104`), `PlayGame` (`:146`), `WorkInRabbitHoleEx` (`:177`) | target rabbit hole's locations | S | T | harmless | none |
| N7 | `HomeSchooling` (`NRaasCareer/.../HomeSchooling.cs:215`) | owner proxy lot | dead code (inside the comment block 206-248) | | none | none |
| N8 | `OmniCareer` (`OmniCareer.cs:374`, `808-810`, `855`, `1940`) | shared locations, live rabbit holes, null-checked carpool lot | V / A | T | harmless | none |
| N9 | MasterController `ChooseCareerOption` (`ChooseCareerOption.cs:89`, `193`) | live locations, user menu; transfer from the stand-in | V / G (any Sim the user picks), **household path** | T (E17) | wrong (subset menu for a household Sim) | R2 + trigger |
| N10 | MasterController Cheats `ChangeAlmaMater` (`:85`), `GotoSchool` (`:66`), `GotoWork` (`:63`) | live rabbit holes; owner as interaction target via `CreatedSim` | V / S | N (66, 63) | crash | G1 |
| N11 | Shooless Routine Machine `TeleportToWorkOrSchoolEx` (`:56`) | school owner proxy | S | N | crash | G1 |
| N12 | StoryProgression `ManagerCareer` (`ManagerCareer.cs:316`, `496-498`) | deed owner (`ManagerMoney.GetDeedOwner` null-safe, `ManagerMoney.cs:139`); `ValidCareer` returns false for a null owner | G | T | wrong: 13 career scenarios skip the far Sim (`ValidCareer` callers, e.g. `ManageCareerScenario.cs:87`, `CareerPushScenario.cs:85`); plausible, the far model owns the job | none |
| N13 | `ManagerCareer` rabbit-hole walk (`:1133-1135`) | live rabbit holes | V | n/a | wrong (subset) | §8.4 (i) |
| N14 | `CareerHiredBaseScenario` (`:105-112`) | owner, null-checked | G | T | harmless | none |
| N15 | `FindJobScenario` (`:248-251`, `406-411`, `597`, `615`) | owner of a closest live location; push to the job's rabbit hole | G / V / S | T (248), live (411), S (597) | wrong (subset pick, household path when it manages household members) | §8.7 risk (exists), G1 |
| N16 | StoryProgression Career `GoToSchoolInRabbitHoleEx` (`:456`) | owner as target via `CreatedSim` | S | N | crash | G1 |
| N17 | `AssignSchoolScenario` (`:131-145`, `236-238`) | school `Locations`, live rabbit holes | V | n/a | wrong (subset) | R3 |
| N18 | `CoworkerBaseScenario` (`:169`), `NewBossScenario` (`:151`, `165`) | other locations' workers; deed owner (null-safe) | V / G | T | wrong (smaller candidate pool) | R2 |
| N19 | `PrivateAssignSchoolScenario.Allow` (`:74`), `PublicAssignSchoolScenario.Allow` (`:71`) | `school.CareerLoc.Owner.LotCurrent`, no null check | G (every child description) | N | crash (mod) | R3 |
| N20 | `PrivateAssignSchoolScenario` (`:103-107`, `254`), `PublicAssignSchoolScenario` (`:118`), `HomeAssignSchoolScenario` (`:80`) | live locations, null-checked | V | T | harmless | none |
| N21 | `SchoolFeesScenario` (`:95-104`) | null-checked | G | T | harmless | none |
| N22 | `MeetTheWorkerScenario` (`:77-96`) | null-checked | G | T | harmless | none |
| N23 | StoryProgression Money `BossyScenario`, `HonchoScenario` (`:45`) | null-checked | G | T | harmless | none |
| N24 | Woohooer `VisitRabbitholeEx` (`:184`, `254`), `TakeElevatorToTopEx` (`:143`) | `== Target` | S | T | harmless | none |

NRaas lines that crash on a stand-in from a non-Sim path: 4 (N4 two, N19 two). S-class NRaas lines that crash: 4 (N10 two, N11, N16).

### 9.4 Findings

1. **G1, instantiation gate (new, blocks L2).** 30 of the 58 direct EA reads are S-class (12 NRaas lines too): they need a Sim object, and 12 S groups dereference `Owner` (E1, E4, E9, E12, E19, E21, E22, E25, E32; N10, N11, N16). They are safe only if no path instantiates a detached far worker before reattach. §8.3 covers our own go-live, but EA instantiates descriptions on many paths (visitors, services, situations, story progression, NRaas): every one funnels into the `SimDescription.Instantiate` overloads (`SimDescription.cs:4709-4807`). A reattach there needs the rabbit hole in, and a page-in is deferred (§3), so the gate must either refuse or defer the instantiation, or keep L2 only for workers that EA cannot instantiate. Not designed yet [inferred: no existing instantiation hook in ts3fixes reattaches careers].
2. **R2, household career locations (household rule).** E18 (`Career.cs:4555`, `4654`) and N9 / N18 read the workers of every other location of a career. A household Sim's boss or coworker pick falls back to those, so a stand-in worker missing from them makes the household result differ from vanilla. Rule: L2 never unloads any location of a career that a household member holds, nor of the school career while the household has a school-age member. This is a new §8.4 precondition.
3. **R3, schools stay in.** N19 (NRaas `Private` / `PublicAssignSchoolScenario.Allow`) throws for a far child whose school is a stand-in, and E30 / N17 give a different result. Schools are 1 rabbit hole per world: keep every school rabbit hole in (drops 1 from the §8.6 counts).
4. **R4, NRaas StoryProgression present.** N4 throws inside NRaas scoring for any scored far worker on a stand-in. A NRaas fix is not ours to ship. Until NRaas reads are handled (upstream PR per memory other-mod-bugs-upstream-pr), L2 stays off when NRaas StoryProgression is loaded. N12 (13 scenarios skip a far Sim with a null owner) is wrong but plausible.
5. **R5, NRaas-added locations.** NRaas Career and StoryProgression `Retired` add locations to rabbit holes at world load (N5). Reattach must snapshot the rabbit hole's `CareerLocations` keys at L2 and re-add a missing key after page-in the way EA's two-argument constructor does, or those workers fall to the gone-rabbit-hole rule [inferred: depends on whether page-in restores the saved dictionary, I-784-9 family].
6. **L1 is clean.** Every read sees the live `Owner` under L1. L1's own A-class reads (E11, E12, E24, E28) are covered by `Cleanup` + `RemoveCarpool`, including the ProSports game-day alarms and carpools (`ProSports.cs:754-760`, `1000-1008`).
7. **Correction to §8.1 / V-784-2.** Not every work-day alarm is `NeverPersisted`. The one-shot go-to-work alarm is `AlwaysPersisted` (`Occupation.cs:3413`, removed by `CleanUpAlarmHandles`), and the demotion alarm (`Career.cs:4206`, removed only by `RemoveDemotionAlarm`, `4210`) and the ProSports game-day alarms (`ProSports.cs:897-900`, armed only from `SetLevel` with a `CreatedSim`, `888`) are also `AlwaysPersisted`. A save taken while a far worker is under L1 lacks the go-to-work one-shot and the ProSports game-day alarms, so it is not byte-equal to vanilla. Reattach must re-arm the game-day alarms (`OnSetupWorkDayAlarms` does not), and §8.5 "save stays vanilla" holds only in the sense of no mod data.

### 9.5 Go / no-go for the 4-6 h build

- **L1 (logic detach) with the far-Sim career step: GO**, with finding 7 added to its build item (ProSports game-day re-arm at reattach; the missing persisted alarms accepted for far Sims, plausible).
- **L2 + option (i): NO-GO** until G1 is designed (finding 1). Then add R2-R5 as preconditions. With G1 designed and R2-R5 in, every remaining read is null-tolerant or reads the live subset that §8.4 already accepts. Gain on SV / BP stays 10-50 objects (§8.6), so L2 waits for the Atlas ladder anyway.
- Build list change (§8.7): item 1 gets R2-R5; item 4 becomes G1 at the `SimDescription.Instantiate` funnel; item 6 is done (this section).

### 9.6 L1 completion built: ProSports game days, demotion, carpools, go-to-work (2026-12-10, `feature/far-rh-l1-1210`, built, NOT RUN)

Finding 7 of §9.4 as code, on top of the far career step (§8.8): `FarCareerL1.cs` (game side) + `FarCareerL1Core.cs` (rules), switch `farrhl1` (`kFarRhL1`), **default ON with the clouding fold** (Rodney 12-10, same rule as `farcareer`; kill switch `farrhl1=0` kept), inert without the career step. Counters [6490-6497]. Build `ts3fixes.far-rh-l1-1210`.
- **Strip** (at the step's detach, same gates: scope Other only, `FcPlayer` + active household = must-be-0, unknown scope = household): the five ProSports game-day alarms, the demotion alarm (the imminent flag stays), carpools through EA's `RemoveCarpool`. At the demotion strip the hours left are saved with the absolute hour.
- **Re-arm** (at the step's reattach, only what was stripped, each kind removes a live handle first = no double): game days as `ProSports.SetLevel` arms them (none armed + a Sim + win-loss metric); demotion through EA's `AddDemotionAlarm` while still imminent, **then cut to the time left**: left at detach minus far time since, at least 1 h (never a fresh 48 h; `DemotionLeftH`); carpool under EA's `Career.OnStartup` condition; the go-to-work one-shot through EA's two-hours-before handler when the reattach falls 0 < h < 2 before a work-day start.
- **ProSports reattach after the hour-before alarm** (`GameDayPushDue`): the re-armed alarm only covers the next game day. On a game day with hour-of-day in [start-1, start+length) (game not over) EA's own `GameDayHourBeforeStartAlarmHandler` runs once, so a non-selectable Sim goes to the game (counted in the go-to-work counter, log `did=...gamepush`); game over = skip (plausible, not exact). Window kept inside one day (EA start 18, length 3).
- Not restored: the ProSports boo broadcaster (not saved either); the 12:00 early-warning TNS (only a notification, selectable-only).
- Repro `farrhl1-sv` (Sunset Valley, copy of `farcareer-bp`, age step skipped): `FarRhL1Check pick` fails fast with "no ProSports far NPC" instead of a hollow pass (never a household, selectable or unknown-scope Sim; the repro does not give a job, it picks one that has ProSports), then `strip`, go-live, `back`, `rearm`, end counters. Queue `tools/harness/queues/far-rh-l1-1210.json` (job `sv-farrhl1`, correctness, dry-run clean, NOT STARTED; run after `far-career-step-1210` is green). Every regex has a regexCases entry.
- Selftest `tools/selftest/farrhl1`: 66 rules, shape 16/16, mutants 39/39 killed (demotion time left, push window, push rule).
- **Pre-mortem.** (1) SV has no ProSports far NPC: the pick fails fast, no data; next step is a harness job-give or Bridgeport. (2) `GetTimeLeft` returns 0 for a handle already fired: floor 1 h still re-arms the warning. (3) The hour-before handler runs for a Sim with `mPlayInNextGame` false: EA's own guard does nothing. (4) The carpool re-arm at a level with a carpool but a reattach during work hours schedules a late carpool: EA's `ScheduleCarpool` handles the time. (5) Reflection names drift: lookup failure counts [6231] and the strip stays off.
- **Static review.** Strip reads only fields and removes alarms the step already removes by the same EA calls; the household rule is the step's `FcPlayer` + active-household test plus must-be-0; no save path, no L2 write (selftest shape pins both); re-arm is not switch-gated so a mid-run switch-off still restores what was stripped. [inferred] items: ledger §789.

### 9.8 Creation hand-back as built: far career at `Sim.OnCreation` (2026-12-10, `feature/far-rh-l1-1210`, built, NOT RUN)

Closes "same hole in L1 alone" of the G1 design (§9.7, on `docs/far-rh-l2-gate-1210`; caller classes C1-C12 there). Code: `FarCareer.cs` `FcOnCreation` / `FcSimReady` / `FcHandGone`, rules in `FarCareerCore.cs` (`CreationRule`, `HandCompute`, `HandRule`, `TakeDue`, `SetupNeeded`, `Runners`, `ReattachRule(..., handed)`), shared hook `RhGateSimHook.CreateHook` (`CloudedRhGate.cs`, installed by `ApplyFarCareerCreation` with `farcareer`). Counters [6242-6244]. Ledger §794.
- **Why.** Every creation runs `CareerManager.OnLoadFixup` inside `Sim.OnCreation` [verified, Sim.cs OnCreation body], which re-arms EA's work-day set (`Career.cs:2716-2719`). A detached far record would then be run twice: EA's alarms and the far model (the double job).
- **At the creation** (post-hook, after EA's body): a recorded far Sim (not player, not unknown scope) gets its amounts settled to the creation hour (a running shift pro rata) and kept as due; the record is marked handed, so the model stops at once and nothing else accrues. **Nothing is paid or written there** (decision 12-10): EA's `PayOwnerSim` sends `GotPaidEvent(CreatedSim)` (`Occupation.cs:3429-3436`) and EA's `Instantiate` still runs `AddInitialObjects`, occult setup, `kSimInstantiated` and `HealthManager.Startup` after `CreateObject` returns (`SimDescription.cs:4840-4875`) [verified]: listeners would read a half-created Sim.
- **Next frame** (`FcTick`, `sFcDue`): `HandRule` per frame. Sim fully set up (`FcSimReady`: not destroyed, in world, linked to the description, interaction queue and autonomy present) = apply: due paid once (`TakeDue` zeroes it), model performance written, Pending through EA's Promote / Demote, EA's work-day set kept when armed (`SetupNeeded`, counter 6244), L1 re-arm. Not set up: retried next frame, at most `HandWaitMax` = 30 frames, then applied anyway and logged (`handback late`). Sim gone by then: nothing paid or applied, log only (`handback gone ... unpaid=`); pending levels count as lost (6216).
- **Scope.** Household, selected and unknown-scope Sims are never detached, so they have no record: a counted no-op (6243). A record for one is must-be-0 (6217), no pay. A second creation before the apply (NRaas `SafeStore` / C12) finds the record handed: nothing again.
- **Selftest** `tools/selftest/farcareer`: 85 rules (one case per caller class C1-C12: a / d no record, b / c handed once, one runner, EA's set kept, paid once), shape 25/25 (no pay or performance write in `FcOnCreation`, apply pays `TakeDue` once, wait gate sets `sFcDue`, gone path pays nothing, ready gate, hook + install order, registry row), mutants 41/41 killed (31 core, 10 source mutants on `FarCareer.cs`), decision coverage 27/27.
- **Pre-mortem.** (1) A creation path that is not in world 30 frames later (a Sim made and parked off-world by a mod): applied late, logged; EA's `PayOwnerSim` needs only the household (funds) and sends the event with that Sim. (2) A creation inside a paused frame (CAS, build mode): `FcTick` skips paused frames, so the apply waits for play; the wait count only runs on played frames. (3) Pay lost when the Sim is destroyed in the same frame it was made (a mod spawn and delete): accepted by the decision; the far model starts again at the next detach. (4) `FcSimReady` too strict for a pet or a ghost with no autonomy: those hold no rabbit-hole career (class d), never recorded. (5) Two hand-backs of different Sims in one frame: per-record state, one `sFcDue`. (6) Save during the wait frame: nothing of ours is saved; the due is lost on a save-and-quit in that frame (one shift at most). (7) The level changes run in the frame after creation instead of at go-live: EA's Promote / Demote need a Sim, which exists. (8) **Pay event to a half-created Sim**: fixed by the deferred apply above (decision 12-10).
- **Static review.** Creation side calls only `HandCompute` (pure) and counters; the apply side is the existing reattach path with `FcPayOut` (one `PayOwnerSim` call site in the file, never for a player); `FcHandGone` holds no pay, level or alarm call (all pinned by shape regexes and killed source mutants). No save path, no new switch (rides `farcareer`, ON with the fold, kill switch kept). [inferred] items: ledger §794.

### 9.9 Seasons holiday in the far career model (2026-12-10, docs/409 rows 15 / 16; built, NOT RUN)
`FarCareerCore.Tune.Holiday` (a `HolidayProbe`, no `Func<>` in the .NET 2.0 profile) is asked per work day inside `Run`; true = paid day off at EA's `GetPayForPto` = `(int)(PayPerHourOrStipend x DayLength)` with NO `SalaryMultiplier` (`Job.PtoPay`; shifts keep the multiplier as `FinishWorking` does; [verified] `Career.cs:2172` vs `3153-3154`, `PayPto` and `PayOwnerSim` add nothing; fixed 12-10f, was multiplied), `Settle.Holidays++`, no shift, no performance step, paid at the shift start even when the shift still runs at the settle (not waiting, not paid twice). Wired in `FarCareer.cs` to EA's `HolidayManager.IsThisDayAHoliday`, read at every settle (a calendar edited between two settles is honoured). The L1 go-to-work push needs nothing: EA's handler checks the holiday first. Household, selected and unknown-scope Sims never have a record (`DetachRule`, asserted). Pre-mortem: (1) EA holds one holiday, a past one is lost: such a day pays as a shift, same as before this change; (2) noon of the day is used, EA tests start - 2.1 h: same day for any shift starting after 02:06 and a holiday lasting the whole day; (3) the probe throws: caught, work day. Static review: FarCareerCore diff read against `Occupation.TryGiveDayOffForHoliday` / `Career.GetPayForPto`. Tests: farcareer rules (holiday on a work day, none, moved mid-game, non-work day, running shift at close, open settle), 7 core mutants + 2 game mutants.
