# 12329: small finds, part 2: the Store climbing wall, two mailbox cheats, a gift at the exact price, a picnic at a table

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds2.cs`, checks `SmallFinds2Checks.cs`
(`SmallFinds2Check run`, `SmallFinds2Check result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallFinds2Handlers.cs`. No tuning value changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `climbskill` | on | 117181-117183 | a climb on the Store climbing wall pays by EA's table for climbing where that gives more |
| `cheatfriends` | on | 117184-117186 | "Make Friends For Me" also takes acquaintances when there are not enough strangers |
| `cheathappybot` | on | 117187-117189 | "Make Happy" also fills a Plumbot's battery and maintenance |
| `exactprice2` | on | 117190-117192 | an online gift that costs exactly the family's money can be chosen |
| `picnictable` | on | 117193-117195 | a picnic at a picnic table sends EA's picnic event, as on the blanket |

## climbskill
- **Player sees:** a beginner learns as slowly on the climbing wall as if the wall were nothing new.
- **Cause:** `RockClimbingWall` ships two tables, one for training and one for climbing (1, 2, 2.5, 3, 5, by how hard the wall is for the Sim). The climb reads the one for training, by the wall alone; nothing reads the other.
- **Fix:** after EA has set the gain, the hook on `StartFitness` puts in the value of the climbing table (same index as EA's chance to fall) when it is higher.

| Athletic | easy, before > after | middle | hard |
|---|---|---|---|
| 0-3 | 1 > 2.5 | 2 > 3 | 3 > 5 |
| 4-7 | 1 > 2 | 2 > 2.5 | 3 |
| 8-10 | 1 | 2 | 3 |

- **Our choice:** EA's climbing table alone would give an expert on the hard wall 2.5, less than today's 3. We keep the larger value.
- **Aliens:** every start of a skill gain adds one more drain of brain power to the running order (`Skill.StartSkillGain`). EA's own climb starts the gain twice. Our first version started it a third time; now the running gain is raised in place, so an alien loses no more than before.
- Races climb by the same rule.

## cheatfriends
- **Player sees:** a Sim who has met the town gets no friends, or fewer than five, from the cheat.
- **Cause:** the cheat only looks at strangers.
- **Fix:** EA's part runs first; what is missing to EA's number comes from acquaintances, by EA's own step.
- **No history lost:** EA's step wipes every sign of a shared past but "met" and "kissed". Only acquaintances without any other sign are taken: former friends or partners, disliked Sims, enemies and distant friends stay as they are, also when that means fewer than five. The liking value of the new friend is rolled again, as for EA's strangers.

## cheathappybot
- **Player sees:** the cheat leaves a Plumbot with an empty battery.
- **Cause:** EA's list of needs lacks `BatteryPower` and `Maintenence`.
- **Fix:** both are filled for every member of the family who has them, before EA's part (needs first, then bad moodlets, as for everybody).

## exactprice2
- **Player sees:** the family has exactly the price, and the gift is grey.
- **Cause:** `CanHouseholdAfford` asks for more than the price. **Fix:** exactly the price is enough. The window needs EA's online service; whether that still answers was not checked.

## picnictable
- **Player sees:** no "Had a Picnic" memory from a picnic at a table.
- **Cause:** only the meal on the blanket sends `kHadAPicnic`.
- **Fix:** the plate is noted when EA puts it on the table, and the event is sent right before the first bite (`Food.PreEat`, our hook of docs/589), for the Sim who took it. On the blanket EA sends it at the first bite too. No event when the Sim finds no seat, when the order is cancelled on the way, or when somebody eats up a plate that was put down.
- **A second plate** sends it again, as the blanket does. EA's memory system decides about a second memory: the "Had a Picnic" row we could read has no waiting time, and the code then takes 0 days, so each plate can give a new one, on the blanket and at the table alike. We read that row in a copy of the table, not in the game's own package.
- **Guests:** EA's event on the blanket goes out for whoever eats; so does ours. The memory system keeps memories for every Sim and shows them for the player's.
- **Limit:** the note is not saved. A game saved between the plate and the first bite gives no event after the load.

## Dropped
- A tip for a violinist of exactly the family's money: the amount is rolled in secret, so no player can see the difference, and it would need a copy of EA's code.
- The price of a climb for visitors (two places): no price is shown and there is no check of the money. The fix would only take a visitor's last 100. A different fault is there, not built: a visitor with 100 or less climbs free and the owner of the wall is paid 100 all the same.

## Test
One queue, `smallfinds2-1223`, five jobs in one game session: `climbskill-force`, `cheatfriends-force`, `cheathappybot-force`, `exactprice2-force`, `picnictable-force`. Off `verdict: BROKEN`, on `verdict: FIXED`, controls inside each run. An error that begins with "setup:" says nothing about the fix.
- `climbskill` is SIMULATED: an order of the test runs EA's lines that set the gain, EA's `StartFitness` and EA's end, on the Sim's own task. Nobody walks or climbs and EA's menu test is not asked. Without a Store wall in the world EA's wall class sits on another object. So this proves the choice of the table, not a climb. In the first run (2026-12-24) the queue refused EA's order; the reason was not printed. EA refuses it for a tired Sim, in a closed room and for a guest who is not greeted.
- `picnictable` is SIMULATED: a table made by its key (base game, 0xEF1) and a basket stand in the open at a resident's home. EA's own order puts the plate down and queues the meal; the test takes the meal out of the queue and calls EA's `Food.PreEat`, the first bite, itself. Controls: no event while the plate only stands on the table, and none for a plate from no picnic. One plate serves for all of it: in job r38-big01 (switch off: BROKEN) the order for a second plate did not run within an hour in the run with the switch on, cause open. The meal on the blanket is no longer run: EA sends that event itself and the fix does not touch it. The first run found no table in the world.
- `exactprice2` asks the window's model, not the window. `cheathappybot` gives a Sim the two needs when the family has no Plumbot.
- Not covered: aliens (from code only), races, guests, a second plate, save and load.
