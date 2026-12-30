# 380. Spawner sweep: every EA path that makes objects after world load, one clouding decision each (2026-12-06)

Static only (decompiled script DLLs of Steam 1.67, local `game-copy/decompiled`; no game run, no build). Goal (Rodney
12-06): list every EA code path that creates objects randomly or on a timer after world load, so each spawner gets its own
clouding decision. **Rodney decides per row; the "proposal" column is only a proposal.** Ledger §683.

Markers: **[V]** verified in the decompiled code (type.method and `File.cs:line` of the local decompiled tree), **[I]**
inferred, **[C]** community-reported. File:line refer to the decompiled C# under `game-copy/decompiled` (not in git).

## 1. Method

1. Scanner (scratch, not committed): every `CreateObject*`, `CreateObjectOutOfWorld`, `CreateObjectOnLot`, `SpawnObject*`
   call in ScriptCore, SimIFace, Sims3GameplayObjects, Sims3GameplaySystems, Sims3StoreObjects, UI: **1161 calls in 852
   methods**. Most are Sim interactions (a Sim cooks, buys, crafts): the Sim is on a loaded lot, so they are not spawners.
2. Roots: per file, methods registered as alarm callbacks (`AddAlarm*`), event listeners, one-shot tasks, or named
   `OnStartup` / `OnWorldLoadFinished` / `Simulate` / `Spawn*` / `*Callback`, and the create calls reachable from them within
   the file (depth 4): **127 root -> creator pairs in 97 files**. Each candidate below was then read (trigger, lot choice,
   household filter).
3. All `ObjectSpawner` subclasses (seeds, insects, rock / gem / metal, shells, message in a bottle, sea life, marine life,
   minor pets, dig sites, crystal plants, junkyard, wildflower, cause-effect; plus `UniqueObjectSpawner`, `FishingSpot`,
   `TreasureSpawnPoint`) share one path, `ObjectSpawner.TriggerSpawn` (row S1).
4. Out of scope: Sim interactions (the actor's lot is loaded), build / buy, CAS, UI. Sim spawns (not objects) are listed
   in §4 as pointers only.

Current-handling terms (our code, `mods/ts3fixes/src`):
- **kept spawn**: docs/370 §17 (c) / §41.3: any object script makes on a born (clouded) lot stays beside the layer, is
  left out of the count, and `CbSettleKept` (`CloudedBorn.cs` ~648) moves it off the layer if they overlap after page-in.
  It is the generic default for every row below that places on a clouded lot.
- **catch-up**: docs/370 §54, `CloudedCatchUp.cs` (`kCxAllow`, `kCxAllowSpawner`): the lot's alarms that fell due while out
  run once at page-in.
- **WF static**: `CloudedCore.cs` ~136 (H3 rule WF): the class's world-start static is global-only; the object loads later
  without it.
- **household-only**: acts on the active household / its home lot, which never clouds (docs/376 §7); nothing to do.

## 2. Spawner table

Lot kinds: R residential, C community, RH rabbit hole, W world / off-lot, H household home (never clouded), F festival.

| # | EA type.method (where) | Trigger | Creates | Where | Household-facing | Current handling | Clouding risk | Proposal | Reason / exemption |
|---|---|---|---|---|---|---|---|---|---|
| S1 | `ObjectSpawner.TriggerSpawn` -> `TrySpawnObject`, `DeleteOldestUntakenObject` (`ObjectSpawner.cs:530`) [V] | spawner alarm, random 1-N h, NeverPersisted [V] | seeds, insects, rocks / gems / metals, shells, bottles, sea life, minor pets, dig sites, crystal soil, junk (all subclasses, §1.3) [V] | any lot with a spawner, W | no (spawner lots never H) [I] | catch-up `kCxAllowSpawner` (§54) + vacation pre-spawn round 2b (§63) | low: counts at page-in random | **leave as is** (catch up once, random-equal) | already built; spawn content is §16 random |
| S2 | `SpiritMaker.MakeSpiritFromSpawner` (`SpiritMaker.cs:29`) via `SeedSpawnerRarity` [V] | spawner spawn, 10 % day / 25 % night (CloudedBorn.cs ~1554) | `Spirit` | spawner lots | no | live churn (out of census, `CloudedBorn.cs` ~1555) | low | **leave as is** | spirits wander off and despawn; churn is right |
| S3 | `WeatherStone.TrySpawnWeatherStone` (`WeatherStone.cs:796`) via `LiveModeState` / `Responder` [V] | live-mode entry, no live stone (Seasons) [V] | `WeatherStone` | random C (not port) [V] | no (C) | kept spawn + `CloudedWeatherStone.cs`, §90 placed-after-page-in | handled (§63/§82/§90) | **leave as is** | done |
| S4 | `TimePortal.TrySpawnTimePortal` (`TimePortal.cs:2276`, queued at `:2258`) [V] | one-shot at ITF intro (`CanRunIntroSpawn`, no portal yet) [V] | `TimePortal` | active Sim's home lot near the mailbox; resort home or failed placement -> random C [V] | yes (TNS, camera, inventory fallback) [V] | pin lifted to RP `CbTimePortalReplay` (§77) for the existing portal; spawn: kept spawn | medium: on the C fallback a clouded lot answers with terrain, the portal may overlap the layer, and it is the travel-return spot | **skip while clouded**: drop clouded lots from the fallback list (EA's own list re-pick, then inventory fallback) | home lot never clouds; exempt nothing needed since H is first |
| S5 | `CauseEffectService.PostFutureWorldLoadProcess` (`CauseEffectService.cs:633`) [V] | future world load after a world-state change (`WorldStateDirty`) [V] | every `ICauseEffectSpawner`: `ClearSpawnedObjects` + `PopulateSpawnerWithObjects`; `Lot.CleanUpForMoving` on **all** lots (`:670`); sky VFX helper; dystopia meteor timer [V] | all lots of Oasis Landing | `Sim.GrantFutureObjects` for descendants (household inventory side, `:641`) [V] | none (not in kCxAllow; `CauseEffectSpawner` objects on a born lot are absent) | **high**: a clouded lot misses the clear / repopulate and the moving cleanup; at page-in it shows the old world state's objects | **catch up once on page-in**: if the world state changed while out, run that lot's `CleanUpForMoving` and its spawners' clear + populate, census random-equal | world-state content must match the current timeline; household lots are loaded anyway |
| S6 | `MeteorShower.RandomMeteorShowerCallback` -> `SpawnMeteorShowerOnRandomLot` (`MeteorShower.cs:654`, `:669`) [V] | global alarm, dystopia only (`InitRandomMeteorShowerTimer`) + chance [V] | impact jig, `MeteorShower` shadow, then meteorite, fires, destroyed objects (`MeteorShowerCollisionCallback:410`) [V] | `LotManager.SelectRandomLot(null)` any lot; or on a household Sim [V] | yes (household Sim branch) | `MeteorShower` class WF + `CloudedWorldTypes.cs` ~145 dispose rocks | **high**: on a clouded lot the blast destroys nothing (objects absent), the meteorite and fires are kept spawns on a lot with no objects; at page-in the destroyed set differs and fires sit on the layer | **skip while clouded**: re-pick a loaded lot (EA's random pick again), else drop this shower | random lot is EA's choice anyway; household branch untouched |
| S7 | `Meteor.RandomMeteorCallback` (`Meteor.cs:738`) [V] | global alarm + chance (telescope raises it) [V] | meteor jig, `Meteor`, fires, debris | at the selected Sim's position [V] | yes | `Meteor` WF | none (selected Sim's lot is loaded) | **leave as is** | always on a loaded lot |
| S8 | Seasons lightning: `SeasonsManager` `DoLightning` (`SeasonsManager.cs` ~888) [V] | storm, random interval [V] | burnt tile (`FireManager.BurnTile`); object / Sim strike only on `LotManager.FocusLot` [V] | random world point; strikes on focus lot [V] | yes (focus lot) | none needed | low: burnt tiles are on the native lot record (§54 table) | **leave as is** | focus lot is loaded |
| S9 | `Wildflower.OnGrowWildflowersOnLot` (`Wildflower.cs:447`, list built `:399-412`) [V] | spring season start; random community lots, up to `kMaxLotsToGetFlowers` [V] | `Wildflower` (random type, random outside spot) [V] | C only [V] | no | kept spawn; lifespan alarms caught up (`CloudedCatchUp.cs` 38) | **medium-high**: every spring, several C lots; random placement on a terrain-only lot can land on layer objects | **skip while clouded + catch up once on page-in**: leave clouded lots in the list, place their flowers at page-in if still spring (random-equal) | random placement is random-equal |
| S10 | `EggHuntController.RefreshEggs` (`EggHuntController.cs:52`, made by `Lot.cs:7910`) [V] | daily alarm `kHourForRespawn` during the spring festival [V] | eggs (random count) [V] | F (festival lot) [V] | no | festival lots: docs/370 §70 | medium: eggs on a clouded festival lot = kept spawns | **skip while clouded** (alarm fires daily, next refresh after page-in refills) | daily refresh is EA's own fallback |
| S11 | `SeasonalGnome.CreateSeasonalGnome` via `MagicGnomeFall` / `MagicGnomeSpring` (`MagicGnomeFall.cs:87/100/107`) [V] | seasonal / holiday; near the actor, or the mailbox on the active lot [V] | seasonal magic gnome | H / actor's lot [V] | yes | `SeasonalGnome` WF | none | **leave as is** | household-only |
| S12 | `GiftGivingParty.TryCreateAndPlaceGiftPile` (`GiftGivingParty.cs:119`) [V] | holiday party situation [V] | gift pile | host lot [I] | yes if the household hosts [I] | kept spawn | low-medium (NPC-hosted party on a clouded NPC home) [I] | **page in on demand** at party start (destination lot) | NPC party with household guests is a destination |
| S13 | `CarvedPumpkin.OnPumpkinRotted` -> `SetPumpkinState` (`CarvedPumpkin.cs:770`), `HayPile.TryDeplete` (`HayPile.cs:280`), `SculptureComponent.AdvanceMeltStage` (`:420`, melted heap) [V] | the object's own alarms [V] | pumpkin lid / depleted hay / `MeltedHeap` [V] | where the object is | sculpture melt can go to the lot household's inventory (`:476-505`) [V] | catch-up (`CloudedCatchUp.cs` 37) for pumpkin and `MeltedHeap`; hay / sculpture not listed | low: object on a born lot is absent, so alarm does not run | **catch up once on page-in** (add `HayPile.TryDeplete`, `SculptureComponent.AdvanceMeltStage` to kCxAllow) | deterministic state steps |
| S14 | `Fire.StateChangeObjects` (`Fire.cs:870`), `FireManager.AddFire` [V] | fire spread alarm; fires start from Sim use, meteors, bonfire, lightning [V] | fire, ash, burnt objects | fire's lot | yes when on H | none | low: a fire needs a Sim or meteor (S6) on the lot [I] | **leave as is** (fixed by S6) | no fire starts on a clouded lot otherwise |
| S15 | `ResortManager.ResortDegradationCallback` (`ResortManager.cs:3620`) [V] | global repeating alarm over all resort lots [V] | garbage piles, dirt, breakage | resort C, **only `IsControllable` (owned)** [V] | yes (owned resort) | none needed | none (owned resorts: household property) [I] | **leave as is** | household-facing; exempt |
| S16 | `KrakenManager.KrakenAttackOneShot` (`KrakenManager.cs:372`) [V] | boat trip chance (traits) [V] | kraken jig, effects | water / boat [V] | yes (sailing Sim) | none | none | **leave as is** | Sim-driven, on water |
| S17 | `MarineLifeSurfaceSpawner.Run` (`MarineLifeSurfaceSpawner.cs:132`) [V] | Sim interaction (shark attack jig, catch) [V] | jig, catch to inventory | spawner spot | yes | S1 | none | **leave as is** | Sim-driven |
| S18 | `MermadicKelp.MakeMermadicKelp` (`MermadicKelp.cs:291`) via `SocialCallback` [V] | social interaction [V] | kelp to inventory | Sim's lot | yes | none | none | **leave as is** | Sim-driven |
| S19 | `TreasureChestEP10Data.TryAddTreasureToSim`, `TreasureSpawnPoint` [V] | diving / chest open (Sim) | treasure to inventory | dive / tomb lots | yes | `CloudedSpecial.cs`, `CloudedTomb.cs`, chest counter (§48 B1, §70) | handled | **leave as is** | done |
| S20 | `UniqueObjectSpawner.CheckSpawnedObject` (`UniqueObjectSpawner.cs:104`) [V] | events: Sim selected, households split / merge [V] | unique WA object (Eye of Horus L/R, Pangu Axe) if the active household has not got it [V] | the spawner's tomb / world spot | yes (per active household flag) | none named (spawner absent on a born lot) | low-medium: after page-in the spawner's `OnStartup`-time check may re-create; duplicate if the kept one exists [I] | **tag origin, census random-equal**; on page-in run `CheckSpawnedObject` once | flag is the household's; the object itself is lot content |
| S21 | `PotionShopConsignmentRegister.OnMagicHourAlarm` (`PotionShopConsignmentRegister.cs:1130`), `ObjectPedestal.UpdateDisplayedObject` (`ObjectPedestal.cs:515`, `kChanceToChangeObject`), `BotShopRegister.CreateObject` (`:116`), `RelicStoreRegister.CreateObjectByMedatorNameCallback`, `NectarRegister.CreateBottleObjectCallBack` [V] | register / pedestal alarms (daily, magic hour, random chance) [V] | display stock objects [V] | C shops | payouts only for household consignment (§54 table) | WF (`PotionShopConsignmentRegister`, `ConsignmentRegister`) ; stock alarms "NOT replayed; open" (§54) | medium: page-in brings the world-file stock, not the rotated stock; census differs per object | **tag origin, census random-equal**; no catch-up | stock rotation is random; a household consignment item stays (exempt: never drop a household-owned item) |
| S22 | `TreasurePedestal.SpawnObjectCallback` -> `SpawnRandomObject` (`TreasurePedestal.cs:290`) [V] | object alarm [V] | random treasure (incl. `Sims4VideoWallProgram`) [V] | where placed (store object) | if on H | none | low (store object, mostly H) [I] | **catch up once on page-in** (random-equal) | per-object alarm |
| S23 | `PvZSunFlower.SpawnSun` (`PvZSunFlower.cs:573`), `SpellBook.SpawnRandomObject` (`SpellBook.cs:307`), `ChickenCoopClassic.RestartCoopMachine` (`:1074`, eggs / chicks) [V] | object alarms (store) [V] | sun, random object, eggs | where placed | mostly H [I] | coop: §54 "NOT replayed; open" | low | **catch up once on page-in** (add to kCxAllow after reading each callback) | per-object timers |
| S24 | `NpcBonfireParty.OnHappening` / `NpcJuiceKeggerParty.OnHappening` (`:50`, University) [V] | NPC party situation; host is pulled home (`NpcParty.EnsureHostAtHome`, `NpcParty.cs:82`) [V] | bonfire / juice keg near the host [V] | the NPC host's home (R) [V] | yes: invites the household [I] | none; NPC homes cloud with the de-sim stub (memory "NPC homes cloud") | **high**: host is teleported onto a clouded lot, objects placed by terrain, household guests arrive at a lot with no objects | **page in on demand** at `OnHappening` (destination) | household guests: must see vanilla |
| S25 | `ImprovedProtestSituation.PlaceObjects` (`ImprovedProtestSituation.cs:104`) [V] | protest situation (University) [V] | podium, signs, flaming garbage can [V] | C (protest lot) [I] | maybe (household protester) | kept spawn | medium | **skip while clouded** for NPC-only protests; page in when a household Sim joins | EA ends situations whose lot fails [I] |
| S26 | `FireDamage.PopulateLot` (`:75`), `InsectSwarms.PopulateLot` (`:73`), `GhostHunter.CreateFogEmittersOnLot` (`:316`) (Ambitions) [V] | active-career job for the household Sim [V] | ash piles, insect jigs, weeds, fog emitters [V] | the job's target lot (R/C) [V] | yes (household job) | none | medium: populated before the Sim arrives; if the lot is still clouded they are kept spawns on terrain | **page in on demand** when the job picks the lot | household destination |
| S27 | `IceCreamTruckManager.Simulate` -> `AddTruckIntoWorld` (`:48`, `:181`), `FoodTruckManager.AddTruckIntoWorld` (`:84`) [V] | manager tick, random lot from open lots with parking [V] | truck vehicle | W / C parking [V] | no | `CbTruckHook` (`CloudedBorn.cs` 177, 1601) for route-to-lot | handled for route | **leave as is** | done |
| S28 | `TrafficManager.Simulate` [V] | tick | traffic cars | W | no | none | none (off-lot, transient) | **leave as is** | churn |
| S29 | `Sim.GrantFutureObjects` (`Sim.cs:52499`, from Sim start `:52371`, `CauseEffectService.cs:641`) [V] | NPC Sim start (not selectable, future trait) [V] | holo disc / holo computer / laser harp / hoverboard / jetpack to the Sim's inventory (chances) [V] | NPC Sim inventory | no (skips selectable) [V] | none; de-sim stub re-instantiates Sims | medium: re-instantiation may roll again (only if the item is absent) | **tag origin, census random-equal** for Sim inventories | `AmountIn` check prevents doubles [V]; Sim content is out of the census (§84) |
| S30 | `Sim.SpawnOilPuddle` (`Sim.cs:21652`) [V] | plumbot behaviour (ITF) [I] | oil puddle | bot's lot | if household bot | kept spawn | low (Sim on a loaded lot) [I] | **leave as is** | Sim-driven |
| S31 | `TimeKeeperRecordData.MakeSimBreakTheRecord` (`:89`) via `OnFutureChangedListener` [V] | future-changed event [V] | cause-and-effect remote to a Sim's inventory [V] | Sim inventory | maybe | none | low | **leave as is** | inventory, not lot |
| S32 | `MagicGnome.SpawnToddlerGnome` (`MagicGnome.cs:606`), `MagicGnomeCat.TryForCatGnomeOnActiveLot` (`:39`), `MagicGnomeDog`, `MagicGnomeVampire.TryCreateVampireGnome` (`:82`), `MagicGnomeElvis` (daily alarm `:265`), `MagicGnomeHoudini.SpawnHoudini` (`:67`), `MagicGnomeHorse.TryForHorseGnome`, freezer bunny [V] | global / active-lot alarms + chance [V] | magic gnomes | active household home / active lot [V] | yes | WF (`CloudedCore.cs` 139) | none | **leave as is** | household-only |
| S33 | `EvilMagicGnomeUtil.TryToMailEvilGnome` (`:73`), `Mailbox.AddJunkMail` (`:2656`), `Mailbox.CreateRegularBillForHousehold` (`:2570`), `BuffJustMarried` gift (`:133`), `AttractionNPCBehaviorController.AttractionGiftAlarm` (`:179`), `CelebrityManager.GiveFreeStuff` (`:2076`, only `IsSelectable` owner) [V] | alarms [V] | mail, bills, gifts, free stuff to the household mailbox / inventory [V] | H [V] | yes | household-only (§54 table) | none | **leave as is** | household lots never cloud |
| S34 | `AcademicCareer.RefreshProfessors`, `BoardingSchool` graduation, `Daycare.OnDaycareSituationExit`, `RewardsManager.ProcessEvent`, `LaundryManager.SpawnClothingPile` (`:245`, actor at home) [V] | alarms / events of household Sims [V] | enrollment items, diplomas, rewards, clothing piles | H / household inventory [V] | yes | household-only | none | **leave as is** | household |
| S35 | `TrashPile.CreateFairyTrapTrashPiles` (`TrashPile.cs:1529`), `SocialCallback.PlaceTrashpile`, `LeafPile.SpawnPests` (`:632`, roaches / rodents) [V] | Sim interaction / leaf pile use [V] | trash piles, insect jigs, minor pets | actor's lot | if on H | `TrashPile` ageing caught up (`CloudedCatchUp.cs` 36) | low | **leave as is** | Sim-driven, lot loaded |
| S36 | `Lot.UpdateNumZombiesOnLot` -> `AddZombieDanceStereo` (`Lot.cs:8414`) [V] | lot simulate when enough zombies on the lot [V] | zombie dance stereo | any lot with zombies | if on H | none | low: a clouded lot has no Sims [I] | **leave as is** | needs Sims on the lot |
| S37 | Pet / toy containers `OnStartup`: `ToyBox`, `PetToyCrate`, `CatJungleGym.CreateRandomToy`, `GnubbField.CreateKnights`, `DrillHole`, `FirefighterPole`, `PondManager.OnStartup` [V] | object creation (OnStartup) [V] | toys, knights, jigs, helpers | with their parent | as the parent | layer brings the parent; children follow | low: the same as at world-file load | **leave as is** | same path as vanilla load |
| S38 | `ScatteredFeathers.SpawnScatteredFeathers` (`:69`) via `BirdCage` [V] | bird cage loop (Sim / bird) [V] | feathers | cage lot | if on H | none | low | **leave as is** | needs the cage live |
| S39 | `MeteoriteObject.SpawnMeteoriteOnLot` via `GroupScienceStation` (`GroupScienceStation.cs:415`) [V] | Sim at the station [V] | meteorite | station lot | yes | none | none | **leave as is** | Sim-driven |

**Count: 39 rows covering 70+ EA methods** (S1 alone covers every `ObjectSpawner` subclass, about 250 classes).

## 3. Top 5 by clouding risk (for Rodney)

1. **S5 `CauseEffectService.PostFutureWorldLoadProcess`** (ITF): a world-state change runs `Lot.CleanUpForMoving` on every
   lot and refills every cause-effect spawner. Proposal: catch up once on page-in when the state changed while out.
2. **S24 NPC parties** (University bonfire / kegger): the host is pulled home onto a clouded NPC home. Proposal: page in on
   demand at `OnHappening`.
3. **S6 `MeteorShower` random lot** (ITF dystopia): blast on a clouded lot destroys nothing and leaves meteorite + fires on
   terrain. Proposal: skip while clouded, re-pick a loaded lot.
4. **S9 `Wildflower` spring spawn**: random community lots each spring, terrain-only placement. Proposal: skip while clouded,
   place once at page-in (random-equal).
5. **S21 shop stock rotation** (potion / bot / relic / nectar registers, object pedestals): page-in brings world-file stock.
   Proposal: tag origin, census random-equal, no catch-up.

Next: S26 active-career populate (page in on demand), S4 time-portal fallback (drop clouded lots from the list), S20 unique
WA objects (run the check once at page-in).

## 4. Sim spawns (pointers, not objects)

Random Sim spawns that can pick a lot: `UnicornPool.SpawnNPCUnicorn` (`UnicornPool.cs:149`, `ChooseSpawnLocation`, or the
household lot when forced) [V], `WildHorses.SpawnWildHorse` (`WildHorses.cs:343`, `FindGoodLot`, from `WildHorsePool.cs:116`)
[V], stray pets, ghosts (`Pool.GhostDropInSwimLocation`), future descendants and plumbot NPCs [I: not read]. Whether their lot
choices skip clouded lots is the "route around clouded lots" / de-sim stub question (docs/376 §11.9), not a spawner row.

## 5. Not checked (open)

- Callbacks of S22 / S23 not read in full (what each alarm makes per tick).
- S12 / S25 lot choice not read (host lot / protest lot) [I].
- Store objects beyond the 80 decompiled files of Sims3StoreObjects (DCCache store assemblies: docs/376 §5) and script CC.
- Native-side spawns (engine-made objects, e.g. world-file decor fixups) are out of scope; the census line of docs/370 §88
  covers them.
- Community lore: none used ([C] count 0).

## 6. Decisions and build (Rodney 2026-12-06, branch feature/spawner-handling-1206)

Code: `mods/ts3fixes/src/CloudedSpawnerSweep.cs`. One sub-switch per spawner group, each default **off**, each inert without
`cloudedborn` (separate switches so each row can be A/B'd and reverted alone). Counters 6013-6018 (registry `fixes-6013`).

| Row | Switch | Handling as built |
|---|---|---|
| S5 | `kCloudedCeCatchUp` (+ `kCloudedWorldTypes`) | a ce-spawner row no longer pages in before a dirty arrival pass (`CwtCeKeepBorn` masks `kRowCeSpawner`); after the lot's page-in check, once per lot born at a dirty pass: every `ICauseEffectSpawner` on it gets EA's step (`ClearSpawnedObjects` + `PopulateSpawnerWithObjects` when Previous != Current at the pass, `DoUpdateSpawnAlarm` always) [verified: `CauseEffectService.cs:633-660`]. `CleanUpForMoving` + meteor dispose stay in `CwtReplay` (before the check). Line `cloudedborn: ce-catchup lot=... spawners=N changed=0|1`. |
| S6 | `kCloudedMeteorSkip` | `SpawnMeteorShowerOnRandomLot` hooked: `SelectRandomLot` with a "not born" predicate (uniform over loaded lots, the same law as EA's re-pick); `SpawnMeteorShowerOnHouseholdSim` not touched. Line `cloudedborn: meteor draw loaded-only lot=...`. |
| S9 | `kCloudedWildflowerSkip` | `OnGrowWildflowersOnLot`: a born head lot is popped (EA's tick consumed), recorded with the spring's list; after its page-in check one flower is placed with EA's placement only if that same list is live and the season is still Spring. Replaces the §43.6 G6 page-in for that pick when on. Lines `cloudedborn: wildflower skip lot=...`, `cloudedborn: wildflower placed lot=... ok=1`. |
| S21 | `kCloudedShopStock` | objects slotted on an `ObjectPedestal` (only `RequestNewProduct` parents there [verified `ObjectPedestal.cs:455`]) are random content to the census (`CbRandomObj`, as plant fruit §16): out of count, census and worth at mark, check and round trip. Census only: nothing is destroyed, so a household consignment item can never be dropped. Register stock needs nothing: potion rotation is data (`mObjectsForSale`), bot / relic / nectar stock is created out of world at purchase into the buyer's inventory [verified]. |
| S24 | `kCloudedNpcParty` | `NpcBonfireParty.OnHappening`, `NpcJuiceKeggerParty.OnHappening` and `NpcParty+DisplayInvitation.EnsureHostAtHome` (every `NpcParty` type since docs/404 rank 1: base `NpcParty.OnHappening` hook, gift pile `GiftGivingParty.TryCreateAndPlaceGiftPile`, protest lot `StartImprovedProtest.Run` under `kCloudedProtestPage`) page the host's born home in first; EA then places the host and the keg / bonfire. Line `cloudedborn: npc party home lot=... paged=1`. |

Test-only helper `Ts3Fixes.Fixes.CloudedSpawnerCheck(op)` (ops `meteor`, `wildflower`, `pagein-due`, `party`, `ce-dirty`).
Open: the S5 spawner step runs after `CleanUpForMoving` (EA runs it before) [inferred harmless, docs/51]; S9 due picks are
memory only (no mod data in saves): a save + reload between skip and page-in loses that flower (random-equal).
