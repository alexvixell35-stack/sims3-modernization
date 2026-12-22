# 2043: three EA spawn and population defects

2026-12-14. Static: decompiled game code (simler90's core, the code the game runs; the scan found the same code in
vanilla) and the shipped tuning. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, all default on: `npcanimalbigpark`, `occultpopdenom`, `mausoleumghostguard`. All three act on NPCs only (wild
deer and raccoons, story progression's occult shares, NPC urn ghosts), so there is no `hh` switch (each section says
why). Code: `mods/ts3fixes/src/SpawnPop.cs`, rules in `SpawnPopCore.cs`, self-check `tools/selftest/spawnpop`
(20 rows), repro `spawnpop-check`, status op `SpawnPopCheck`. No counters, nothing saved, no save format change.
(`SpawnFix.cs` is the older spawner fan-out fix, switch `spawnfix`; this one is named SpawnPop to keep them apart.)

## 1. `npcanimalbigpark`: deer and raccoons never weight the first preferred lot type [verified]

- `NPCAnimal.ScoreLot`: `int i = Array.IndexOf(PreferredCommercialLots, lot.CommercialLotSubType); if (i > 0) num *=
  PreferredCommercialLotWeights[i];`. Index 0 is a preferred type too (the tuning comment: "relative weights each of
  the preferred lots have"), but it keeps weight 1.
- Shipped tuning: deer (`CDC6216E732965BF`) `kBigPark, kSmallPark, kFishingSpot` = 14 / 30 / 20, commercial x2,
  residential x1; raccoon (`512F872DFCC44626`) 3 / 1 / 1, commercial x1, residential x1.5. A deer scores a big park 2
  (meant 28) against 60 for a small park; a raccoon scores it 1 (meant 3). `Deer.ScoreLot` and `Raccoon.ScoreLot`
  call `base.ScoreLot` and multiply their own factors after it (harvestables x4, same lot, food sources x5).
- The sibling `WildHorses.FindGoodLot` has the same `> 0`; `wildhorselot` (EpBatch4bLogic.cs) fixes that one.
- Fix: a hook after EA's `NPCAnimal.ScoreLot`. For a commercial lot of the first preferred type with a score above
  0 (a shooed lot and a stray-wildlife gnome stay 0) the score is multiplied by `PreferredCommercialLotWeights[0]`.
  The rest of EA's formula runs as it is.
- `wildlotskip` (WildLotSkip.cs, docs/646) hooks `GetRandomLotToVisit`, not `ScoreLot`; its redraw calls `ScoreLot`
  by reflection and so gets the fixed weights too.
- NPC only: the score picks the lot an NPC animal walks to. Seen from the household: deer go to big parks more and to
  every other lot, the household's included, less **[inferred]**.

## 2. `occultpopdenom`: occult shares divide by humans the count never looked at [verified; size measured]

- The six occult demographics (`VampirePopulationDemographic`, `MermaidPopulationDemographic`,
  `ServoBotPopulationDemographic`, `WerewolfPopulationDemographic`, `FairyPopulationDemographic`,
  `WitchPopulationDemographic`) return `(float)mXInWorld / (float)Household.EveryHumanSimDescription().Count`.
- The numerator comes from `Demographics.Collect`: it skips special households (`IsSpecialHousehold`: service NPC,
  previous traveller, tourist, pet, alien, mermaid, future-descendant, servobot) and ghosts that are not playable.
- The denominator, `EveryHumanSimDescription`, keeps every household's humans but the previous travellers': the
  service pool, tourists, aliens, the mermaid and servobot pools, and the urn ghosts (`Urnstone.GhostSpawn` adds the
  dead Sim to `Household.NpcHousehold`).
- Story progression reads these values: `StoryProgressionService.TryOneAction` -> `Demographics.Collect` ->
  `GenerateActions` / `ScoreAction` -> `CalculateNewError` -> `SingleValuedDemographic.Error =
  mTuning.Evaluate(Value)`. simler90's core has this path, and its `Collect` and `Value` getters read as EA's (the
  scan compared them with vanilla); of these methods docs/588 found it changes only `TryOneAction` (one notification).
- Shipped tuning (`0484C95A7C67D8D7`): vampires and werewolves peak (utility 5) at a 5% share, fairies at 3%.
  Witches, mermaids and servobots are tuned in other files (not read).
- Effect: every share reads low by the factor fixed / EA denominator, so story progression keeps adding occults past
  the tuned peak. How big depends on the size of the service and special pools: **[inferred]**, measured by the
  status line (below).
- Fix: a hook after each EA getter. The count is read back from EA's share (`round(share x EA denominator)`, exact;
  the self-check covers every count up to 300 and 3000 humans) and divided by the humans that pass Collect's own
  filter (no special household, no non-playable ghost). EA's 0 for no human stays. One walk over the households per
  read, no list built (EA builds one per read). Off: EA's value, no walk.
- `sprelcount` / `spcollectnull` (Batch588Logic.cs) rebuild `Collect` with EA's filter; `spcollectnull` skips a null
  household, and so does the fixed count.
- An action's predicted error (`CalculateNewError` on clones) reads the live denominator, as EA does: a Sim an action
  would add does not move it in either.
- NPC only: the occult actions pick from households that are not special, not active, not the travel household and
  not protected (`StoryAction.SelectRandomSimDescription`); the share only decides how often they run.
- `SpawnPopCheck status` prints, per occult at its last evaluation: `name=n ea/<EA denominator>=<EA share>
  fix/<fixed denominator>=<fixed share>`. The values fill on story progression's next tick with the switch on.

## 3. `mausoleumghostguard`: the mausoleum field trip spawns a ghost that is already out [verified]

- `Mausoleum.OnFieldtripUpdate` (adults only): every `kGhostSpawnDelay`, with `kGhostSpawnChance`, it calls
  `GhostSpawn(false)` on a random urn of its lot, with no `MyGhost == null` test. Its siblings test it:
  `Urnstone.AlarmCallbackSpawnGhost`, `FireworksBigBooms.CanUrnSpawnGhost`, `Mausoleum.CanUrnstoneGoInMausoleum`.
- `Urnstone.GhostSpawn` has no test either. For an urn whose ghost is out it adds the Sim to the NPC household again,
  `SimDescription.Instantiate` returns the Sim that is out, `GhostSetup` runs again, `PlaceAtGoodLocation` moves the
  ghost back to its urn (when that fails, `GhostCleanup` and `Destroy` remove the ghost that was out) and the return
  alarm starts again.
- `MyGhost` is `DeadSimsDescription.CreatedSim`, so any urn whose Sim is instantiated counts as busy.
- Fix: two hooks. Around EA's `OnFieldtripUpdate` (adult update, switch on) the mausoleum is noted; a
  `GhostSpawn(bool)` on a busy urn of that lot during it spawns a random free urn of the lot instead, or nothing when
  none is free (EA's own answer for a lot without urns). EA's pick redrawn among the free urns gives each free urn
  1 / free, the same as a pick among the free urns only. EA's chance and delay stay.
- No method is swapped twice: `ghostspawnargs` (GhostSpawnArgs.cs) hooks the 4-argument overload, `instnullguard`
  (NpcPop2.cs) the 5-argument one; this hooks the 1-argument one, which calls them.
- Scope, no `hh` switch: the ghost spawned is an NPC (NPC household). The guard only stops a spawn on an urn whose Sim is out; for
  a playable ghost whose urn stands there it keeps EA from pulling the Sim into the NPC household **[inferred, rare]**.

## 4. Looked at, not built

- `RoleExplorer`: the night return is cancelled and queued again every 30 minutes while the Sim walks **[inferred]**.
- Tourist, Explorer, FutureHobo and TimeTraveler roles add `GameStates.PreReturnHome += KillSim` in `StartRole`
  only, not when the role is restored on load **[inferred]**.
- `ElderDensityDemographic` uses the same live list above and below the line: consistent, nothing to fix.
- A free urn whose dead Sim is a playable ghost that is not instantiated: EA and the fix can both spawn it
  **[inferred]**; not built.
- `UnicornPool.StartSpawnAlarm` is started from startup XML (`0EEBB2EC650BBCBE`), not from C#: no lead.

## 5. Checks

- `node tools/selftest/spawnpop/run.ts`: 20 rows (each rule, EA's formulas as mutants, the exact read-back).
- Repro `spawnpop-check`: switches off, `SpawnPopCheck status`, switches on, `status`. Expected: `hooks=9/9
  errors=0 not-found=none`, switches `000` then `111`.
- `SpawnPopCheck status`: per fix, how often it acted this session; the occult denominators and shares.
- Forced repros `npcanimalbigpark-force` and `occultpopdenom-force`, queue `tools/harness/queues/force-pr1118-1221.json`.
  Each arm makes one call into EA's code: a fresh Deer role scores a big-park lot; EA's vampire share getter runs with one
  vampire counted. Off must give `verdict: BROKEN` and a would count, on `verdict: FIXED` and a fixed count.
- Counters 23120-23130 (would, fixed, errors per switch). `SpawnPopCheck result` writes one line per switch to
  ts3native.log. `mausoleumghostguard` has no forced repro: EA picks the urn at random from every urn on the lot, and a
  ghost must be out. Its would (23127) and fixed (23128, 23129) counters show it in normal play.
  Run in game 2026-12-21: both forced repros off BROKEN, on FIXED, errors 0.

## 6. Still inferred

- The in-game effect of all three fixes: nothing was run in game.
- That each hook goes in (`hooks=9/9`): the targets resolve at build time, the swap itself runs in game.
- §2's size: read it from the status line after a story progression tick.
- §2 assumes EA's story progression runs; a mod that turns it off (NRaas StoryProgression does) makes the fix idle.
