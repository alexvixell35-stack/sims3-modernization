# 404. Catch-up for seasonal object states and time-gated events (static audit + design, 2026-12-10)

Status: ranks 1-5 of sec. 4 built 2026-12-10 (sec. 5, docs/370 sec. 54.9), NOT RUN, queue not chained. Original status: design only, nothing built or run. Branch `design/catchup-seasonal-timed-1210` (from `design/catchup-plausible-1210`
@6d79a8434). Ledger: docs/51 §777.

Question (Rodney 12-10): seasonal fruit trees and greenhouses, other seasonal object states, and catch-up during a full moon or
other time-gated events: are they in the plans?

Rules applied (memory catchup-plausible-not-exact): catch-up aims at a plausible end state, cheaply; negative states are damped
(a fire is put out at page-in, docs/370 §54.7); burning or eventful lots may be clouded; household lots never cloud.

Not redone here:
- ordinary outdoor plants, fruit dormancy, greenhouse / indoor plants and seasonal fruit for a summer -> winter jump: lane
  `bugfix/catchup-season-jump-1210`;
- season transition mutations M1-M18: `docs/clouded-mutations-seasons.md`;
- generic catch-up classes (window, damped, once-fire GC-9, alarm carry, fire damp): docs/370 §54.7;
- event spawners S1-S39 and their switches: docs/380 (spawner sweep);
- lunar cycle = global alarms only, zombies are Sims: docs/370 table rows at the Supernatural and Moonlight Falls entries.

Method: every class in `Sims3GameplayObjects`, `Sims3GameplaySystems/Sims3.Gameplay.Objects*` and `Sims3StoreObjects` that reads
`SeasonsManager.CurrentSeason` / `CurrentWeather` / `IsShelteredFromPrecipitation`, listens to `kSeasonTransition`, or reads
`PondManager.ArePondsFrozen` (31 files), plus every reader of the lunar phase (`World.GetLunarPhase`, `IsFullMoon`, `kMoonRise`,
27 files), plus the holiday, meteor, weather and party managers. Line numbers refer to the local decompile in the main
checkout's `game-copy/decompiled` (not committed).

Cost classes as docs/370 §54.7: **self** = self-heals (state read live or set in `OnStartup`); **b** = set the current state
(cyclic); **c** = window replay; **d** = damped accumulator; **f** = once-fire (GC-9); **skip**; **n/a** = no lot state.

## 1. Seasonal object states

| # | object | EA method that sets it | covered today | proposed handling | plausibility assert | class |
|---|---|---|---|---|---|---|
| O1 | seasonal fruit trees, plant dormancy, greenhouse / indoor exemption | `Plant.UpdateSeasonalState` (daily alarm + `OnStartup`) [V, M15] | Y (M15 self-heals) + lane `bugfix/catchup-season-jump-1210` for growth / fruit across a season jump | none here | lane's asserts | self / c |
| O2 | ponds frozen | `SeasonsManager` pond freeze -> `PondManager.OnPondStateChanged` [V, M11] | Y (M11: `LotPond` reads the state live) | none | - | self |
| O3 | ice skating on a frozen pond | `SkatingRink.cs:1611` reads `PondManager.ArePondsFrozen()` at use [V] | Y | none | - | self |
| O4 | skating rinks (ice / roller objects) | no season state: the only seasonal read in `SkatingRink.cs` is :1611 [V] | n/a | none | - | n/a |
| O5 | pools, hot tubs, outdoor showers | no season or weather read in `Pool.cs` or any other pool / shower class (not in the 31-file set) [V] | n/a | none | - | n/a |
| O6 | umbrella | Sim-carried; rain FX checked by an actor alarm every 15 min (`Umbrella.cs:468`, :530) [V] | n/a | none | - | n/a |
| O7 | holiday house lights on NPC homes | `HolidayHouseLights.SeasonChanged` (winter on / off), `ApplyLightsToWorld` picks 30-90 % of residential lots with a household (not the active one, `GetValidLots`), `TrickleOnHouseLights` lights them one by one; engine lot state `World.LotSetHolidayHouseLights` via `Lot.SetHolidayHouseLightsColor` (`Lot.cs:6250`) [V]; the static lit list is not persisted [V, relations R11] | partly: R11 says "Lot not paged, not broken" [inferred]; never checked across a page-out / page-in of the lot's building | log-only check first: `AreHolidayHouseLightsEnabled` at `RcOut` and after page-in; if lost, keep (enable, multi, type, rgb) per lot in memory at the `SetHolidayHouseLightsColor` call and re-apply after page-in; outside winter apply off | lit before page-out and still winter => lit after page-in; not winter => off | b |
| O8 | carved pumpkin rot / light out | `CarvedPumpkin` rot and extinguish alarms (`CarvedPumpkin.cs:502-564`, 650, 821) [V] | Y (docs/370 §54.2 list, class f) | none | - | f |
| O9 | leaf piles (rot), dropped leaves | LeafPile listener :1390 [V, M8]; `SeasonsManager.DropLeaves` [M9] | Y (M8 switch, M9 self) | none | - | f / self |
| O10 | snow on terrain and objects, frost on cars | `WeatherControl.SetTerrainCoverAmounts`, `World.LotSnowUpdate` [M10]; `Vehicle.OnStartupFogSnow` [M14] | Y | none | - | b / self |
| O11 | snowmen, igloos (melt) | hourly freeze / melt event [M12] | Y | none | - | c |
| O12 | wildflowers | `Wildflower.OnSeasonChanged` / `OnGrowWildflowersOnLot` [M6, M7, S9] | Y | none | - | f / skip |
| O13 | seasonal gnome | `SeasonalGnome` via `MagicGnome*` (household or actor lot) [V, docs/380 S11] | n/a (never a clouded lot) | none | - | n/a |
| O14 | weather stone | `WeatherStone.TrySpawnWeatherStone` (random community lot), midnight reset object alarm (`WeatherStone.cs:796`, :874) [V] | Y (S3, docs/370 §63 / §82 / §90); EA duplicate-stone bug after a load (`sInstance` never set on load) open | optional: bind `sInstance` to a loaded stone in `OnStartup` (EA bug fix) | <= 1 stone per world after any number of loads | b |
| O15 | moon dial | FX set from `World.GetLunarPhase()` in `OnStartup` and `DoReset`, `kMoonRise` listener (`MoonDial.cs:125-130`, :162, :207) [V] | Y | none | dial FX = current phase after page-in | self |
| O16 | concessions / food stand seasonal menu | season read at serve time (`ConcessionsStand.cs:384-392`, `BaseFoodStand.cs:370`) [V] | Y | none | - | self |
| O17 | face painting booth seasonal list | `UpdateParts` on transition [M13] | Y (switch, random-equal) | none | - | b |
| O18 | spring dance floor | daily 8:00 object alarm, season and venue read live (`SpringDanceFloor.cs:53`, :64) [V]; festival lot | Y (festival lots never re-cloud, M4; born lot: GC-9 once-fire, no dancers = no-op [inferred]) | none | - | f |
| O19 | graffiti ground mural blocked by snow | live read (`GraffitiSurface.cs:908`) [V] | Y | none | - | self |
| O20 | grocery "fireworks on sale" | notification on the summer transition (`Grocery.cs:455`) [V] | skip (notification only) | none | - | skip |
| O21 | ice cream truck hours | season read in `IceCreamTruckManager` (:177-178) [V]; off-lot truck (S27) | Y | none | - | self |
| O22 | weather machine charge | object alarm `AlwaysPersisted` (`WeatherMachine.cs:273`) [V] | Y (alarm carry / GC-9) | none | - | f |
| O23 | festival marker, venue swap, egg hunt eggs | M1-M5, M17, M18 | Y | none | - | b |

Completeness: the remaining files of the 31-file set (`ChallengeDelegateFunctions`, `DreamsAndPromisesDelegateFunctions`,
`Hospital`, `TV`, `CarUFO`, `DebugWeatherMachine`) only read the season for Sim moodlets, wishes, UI or debug [V by grep].

## 2. Time-gated events

(a) = the event ran entirely while the lot was clouded; (b) = the event is active at page-in.

| # | event | EA method | (a) lasting lot effect and handling | (b) active at page-in | covered today | proposed handling / assert | class |
|---|---|---|---|---|---|---|---|
| E1 | full moon: zombies | `LunarCycleManager.TriggerLunarEvents` (:115) sunset alarm; `PossiblySpawnZombie` (:164) instantiates on `PlumbBob.SelectedActor.LotCurrent` only [V] | none on a clouded lot (zombies rise only on the selected Sim's lot); zombie plant kill (`Plant.cs:2352`) needs a zombie Sim on the lot; zombie stereo S36 [V] | nothing to join: no per-lot state | Y | none | n/a |
| E2 | full moon: Lunacy / zombie buffs, werewolf and fairy moonrise | `TriggerLunarEvents` buffs on created Sims; `OccultWerewolf` / `OccultFairy` `kMoonRise` listeners [V] | Sims only | a Sim instantiated after moonrise misses Lunacy, as in EA for late arrivals [V] | n/a | none | n/a |
| E3 | full moon: grave ghosts | `Urnstone` daily object alarm "Ghost - Spawner" (`AlwaysPersisted`, ~:2261), `AlarmCallbackSpawnGhost` (:2277) adds +50 % at night on a full moon (:2280); spawn hour 23 +- 4 (:1596-1600), ghost stays 5 h (:1612) [V] | none lasting (a ghost is a Sim that returns to its grave) | the parked alarm is once-fired at page-in (GC-9 `ApOnce`, if `ApReach` lets it) [inferred]: a page-in at 14:00 can raise a ghost in daylight | partly | **stale daily-alarm window**: once-fire a missed time-of-day alarm only when the missed time is <= its active span old (ghost: 5 h), else wait for the next daily fire. Assert: no catch-up ghost outside 19:00-09:00 | f + window |
| E4 | moon-phase and night-only forage / gem spawns | `PlantHelper.cs:149-153` (night-only, full-moon-only), `RockGemMetalSpawner.cs:163` (lunar phase) evaluated when the spawner fires [V] | spawner window replay (§54.7 c) runs EA's filters at the page-in moment [V] | joins the current phase by construction | Y | assert: a full-moon-only spawnable appears only when `GetLunarPhase()==0` at page-in | c |
| E5 | holidays (Leisure Day, Spooky Day, Snowflake Day, Love Day) | `HolidayManager.OnHolidayStarted` (:341), `OnGiveHolidayBuff` (:352), `OnHolidayDone` (:374): buffs, TNS, trick-or-treat alarm; `Holiday` subclasses carry only names, buffs and events [V] | none on lot objects | buff is given to Sims, not lots | n/a | none | n/a |
| E6 | NPC holiday parties (costume, house, pool, feast) | `NpcSeasonalPartyManager.OnHolidayDayStarted` (:23) -> `ScheduleNpcParty` (:38) -> `Npc*Party.StartNpc*Party` with `host.LotHome` (`NpcCostumeParty.cs:49`, `NpcFeastParty.cs:48`, `NpcPoolParty.cs:49`) [V] | none if nobody goes | the party lot is an NPC home that may be clouded when the host is sent home and the household arrives | partly: S24 `kCloudedNpcParty` pages the host home in only for bonfire / kegger (`CloudedSpawnerSweep.cs:167-179`) [V] | widen S24 to every `NpcParty` subclass (the `EnsureHostAtHome` hook and an `OnHappening` hook on the base). Assert: party host home is paged in before the host is placed | b |
| E7 | gift-giving party gift pile (Snowflake Day) | `GiftGivingParty.TryCreateAndPlaceGiftPile` (docs/380 S12) [V] | kept spawn on terrain if the host home is clouded [I] | as E6 | partly (S12 kept spawn) | page the host home in first (same hook as E6) | b |
| E8 | trick-or-treaters | `TrickOrTreatSituation` (NPC visitors, egg vandalism :194-330) [V] | Sims only; the destination is a lot the visitors walk to [I] | a clouded destination pages in through the existing route / arrival rules [I] | n/a | none | n/a |
| E9 | holiday house lights | see O7 | | | partly | O7 | b |
| E10 | random meteor shower | `MeteorShower.RandomMeteorShowerCallback` -> `SpawnMeteorShowerOnRandomLot` (`LotManager.SelectRandomLot`, :654-677) [V] | S6 `kCloudedMeteorSkip` redraws among loaded lots (random-equal); a re-cloud mid-event: rocks tagged (docs/370 §196), fires damped (§54.7) | the shower object restores its shadow with the time left in `OnStartup` (:261-271) [V] | Y | none | self / skip |
| E11 | single meteor | `Meteor.RandomMeteorCallback` at the selected Sim (S7) [V] | none on a clouded lot | - | Y | none | n/a |
| E12 | eclipse, comet | no such class or handler in the script [V by class grep]; none in the engine is known [inferred] | - | - | n/a | none | n/a |
| E13 | festivals | `SeasonalLotMarker` (M1-M4, M17) | M-series | born festival lot: missed 3:00 kick replayed, marker present; festival lots never re-cloud (M4) | Y | none | b |
| E14 | storm lightning | `SeasonsManager` `DoLightning` (:888): object and Sim strikes only on `LotManager.FocusLot`; other strikes burn a terrain tile at a random world point (`FireManager.BurnTile`) [V] | a burnt tile on a clouded lot (engine tile state); M16 daily cleanup clears burnt tiles | focus lot is loaded; nothing to join | Y (S8) | none | self |
| E15 | hail | `HailEvent` only sets precipitation; hail is read only by Sim, autonomy, umbrella, takeout and venue scoring (`Lot.cs:3055`) [V] | none | - | n/a | none | n/a |
| E16 | heavy snow / rain | M10 terrain and object snow; rain puddles cleaned by M16 | M-series | M10 at page-in | Y | none | b |
| E17 | weather stone summon | S3 (see O14) | - | - | Y | - | b |
| E18 | University protest; City Hall fireworks show | `CityHall` daily protest alarm (:1959), `ImprovedProtestSituation.PlaceObjects` (S25); fireworks alarms `AddAlarmDayNonRepeating` (:1280-1303, player-scheduled) [V] | protest signs are kept spawns (S25, medium); fireworks: none lasting | a missed fireworks alarm once-fired at page-in starts a show late [inferred] | partly | stale daily-alarm window (E3 rule) drops a missed show older than its duration; S25: page the protest lot in first (as E6) | f + window |
| E19 | Island Paradise resort degradation, kraken | S15, S16 | per docs/380 | - | Y | - | - |
| E20 | Into the Future cause-effect, time portal | S4, S5 | per docs/380 | - | Y | - | - |
| E21 | World Adventures (Egypt, China, France), Showtime, Late Night (Bridgeport paparazzi) | no calendar-driven world event on lots found; paparazzi are Sims [inferred by class grep] | - | - | n/a | none | n/a |
| E22 | Supernatural: potion shop magic hour, magic gnomes | S21 (`kCloudedShopStock`); gnomes household lots only (docs/370) | - | - | Y | - | - |
| E23 | Pets: wild unicorn at night | `OccultUnicorn` Sim interactions (fire, bless / curse plant) [V] | Sims only, on a loaded lot | - | n/a | none | n/a |
| E24 | garbage day, bills, newspaper, junk mail | `Mailbox` / S33: household lot only [V, docs/380] | - | - | n/a | none | n/a |
| E25 | rabbit-hole opening hours | hours read live; clouded rabbit-hole lots keep a proxy with its role window (docs/370 §52, §56) | - | - | Y | none | self |
| E26 | market days | no market-day mechanism in EA script (only `BuyStockMarket` / `SellStockMarket`) [V by class grep] | - | - | n/a | none | n/a |
| E27 | daily 3:00 magic cleanup | M16 | - | - | Y | - | b |

### Double-spawn and miss-spawn risks at page-in

- E3 / E18: a once-fired time-of-day alarm at the wrong hour (daylight ghost, late fireworks). The window rule fixes both.
- E6 / E7: a holiday party at a clouded NPC home: host placed on a terrain-only lot or gift pile kept on terrain. Widen S24.
- E10: none: S6 redraws before the spawn; the shower object carries its own time left.
- E4: none: spawners are capped by their capacity and the §54.7 window (<= capacity spawns).
- No event found spawns per lot at its start in a way a page-in during the event would miss: festival objects come from the marker
  (M17 ensures it), holiday effects are on Sims.

### Spawn gate (`kCloudedSpawnGate`, docs/370 §106)

Event spawners that could target a clouded lot and how they are kept off it: meteor shower (S6 redraw), wildflowers (S9 skip and
due pick), weather stone (S3 placed after page-in), NPC parties (S24 page-in first; E6 widens it), gift pile (S12 kept spawn,
E7), protest (S25 kept spawn, E18), lightning (terrain tile only, M16), insects / gems / forage (`kCloudedSpawnGate` set
membership blocks while clouded, then §54.7 window at page-in). Lunar, holiday and paparazzi events spawn Sims, not lot objects
(Sims: docs/370 §42).

## 3. Counts

Objects O1-O23: Y 17, partly 1 (O7), N 0, skip 1 (O20), n/a 4 (O4, O5, O6, O13).
Events E1-E27: Y 13, partly 5 (E3, E6, E7, E9 = O7, E18), N 0, n/a 9.
Uncovered with a lasting player-visible effect: none; the partly rows are page-in timing and placement.

## 4. Ranked build list (player-visible impact x likelihood)

| rank | item | why | effort |
|---|---|---|---|
| 1 | E6 + E7: widen S24 to every `NpcParty` subclass and page the gift-giving host home in first | every Seasons holiday schedules an NPC party at an NPC home; the household is invited, so the clouded lot is seen | ~30 min build + 1 repro (holiday day, accept invite) |
| 2 | O7 / E9: holiday lights across page-out / page-in: log-only check, then carry + re-apply if lost | winter streets: up to 90 % of NPC homes lit; a lost light on a paged-in house is visible from the street | ~20 min log build; ~45 min carry if needed; 1 winter repro |
| 3 | E3 + E18: stale daily-alarm window for GC-9 once-fire (missed time-of-day alarms fire only inside their active span) | daytime ghosts on graveyard lots (several worlds, Moonlight Falls), late fireworks; also tightens every other daily alarm | ~1 h build + selftest + 1 repro (full moon, graveyard paged in at noon) |
| 4 | E18: page the protest lot in before `ImprovedProtestSituation.PlaceObjects` | protest signs on terrain only (University) | ~20 min, fold into rank 1 hook file |
| 5 | O14: EA duplicate weather stone after a load (`sInstance` set in `OnStartup`) | a second stone per load is visible; EA bug, not clouding | ~20 min + 1 load-twice repro |

Not proposed: zombies, Lunacy, werewolves, hail, eclipses, market days, paparazzi, garbage and bills (Sims only, household only,
or no such mechanism).

## 5. Built (2026-12-10, ranks 1-5, docs/370 sec. 54.9, NOT RUN)

| rank | built | switch (ON) | unit cases + mutants |
|---|---|---|---|
| 1 | S24 widened to every `NpcParty` type (`EnsureHostAtHome` filter dropped, base `OnHappening` hook) and the Snowflake gift pile | `kCloudedNpcParty` | farsimshells TIMED page cases, shape checks |
| 2 | holiday lights: in-memory record per lot, log at page-out / page-in, re-apply only if lost | `kCloudedHolidayLights` | lights cases, 5 mutants |
| 3 | stale once-fire window (ghost 5 h, fireworks 1 h) in `CatchUpRun`; I-777-2 and I-777-3 refuted (ghost callback is out for `ApReach`, fireworks are Global alarms), so the rule is a guard | `kCloudedCatchUpStaleOnce` | cloudedcensus stale cases, 4 mutants |
| 4 | protest lot pages in before the signs | `kCloudedProtestPage` | shape check + mutant |
| 5 | weather stone bound after a load, a second idle stone destroyed | `kWeatherStoneBind` | stone cases, 5 mutants |

Queue `tools/harness/queues/clouded-catchup-timed-1210.json` (written, dry-run, NOT chained): see the file's `note` for the worlds and steps.
Ledger: docs/51 sec. 777 (I-777-6 .. I-777-8).
