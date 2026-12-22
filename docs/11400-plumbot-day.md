# 11400. A Plumbot's day in the family (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FutureBots.cs`, checks in `FutureBotsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

A Plumbot's day in the family, from the charger over the chores to the station it is built at. Orders of the player are never refused,
changed or put behind; only what a bot does by itself, and how an order goes on, is different.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `botstationfirst` | on | 101000 / 101001 / 101002 | a Plumbot charges at a free charging station; it drains an appliance by itself only when there is none and its battery is really low |
| `botchefwho` | on | 101003 / 101004 / 101005 | a chef bot cooks for hungry Sims who are at home, awake and able to eat, and only when no good food is ready |
| `botstationcancel` | on | 101006 / 101007 / 101008 | a cancelled "Customize Self" at the bot station costs nothing, and a cancelled order switches the station off |
| `botbuildon` | on | 101009 / 101010 / 101011 | work at the bot station that the player ordered goes on by itself: designs until nothing is left to learn, a nanite or a chip until it is made |
| `botownchoice` | on | 101012 / 101013 / 101014 | a Plumbot that gardens or cooks by its own choice comes at once when it is called |
| `botrepairnext` | on | 101015 / 101016 / 101017 | a Plumbot told to repair goes on to the next broken object when it cannot get at one |
| `bottuneupown` | on | 101018 / 101019 / 101020 | tuning up a Plumbot of the own household is no income |
| `scoutrobotform` | on | 101021 / 101022 / 101023 | a human in robot form can be scouted for the bot arena |
| `nanitemany` | on | 101024 / 101025 / 101026 | the menu of the bot station has "Make Many..." for nanites, and the player says how many |

101027-101059 are spare.

## botstationfirst

- Cause: Both the charger and a drain fill the battery completely in the eyes of autonomy (shipped: 100 and 50 offered, felt from about -60), so the distance decides; the test of the charger does not see that it is in use, and the roll for breaking also comes after a drain that was cancelled at once.
- When: The TV stands nearer than the charger: the bot drains it for 20 minutes, loses upkeep and breaks one appliance in five (shipped kChanceOfBreaking 0.2, "Chance of the item breaking").
- Fix: the bot's own choice to drain is refused while a charging station on the lot is free: not in use, not owned by another bot and not marked by EA after a walk that failed. Without one it drains only when its battery is down to EA's limit for ending other work (shipped `kStressExitBatteryPower` -80, "Battery Power motive exit condition for stress exit interactions"). A station that is in use is no choice for a second bot. The roll for breaking comes only for a drain that gave power. Orders to drain stay as they are.

## botchefwho

- Cause: PrepareFavoriteMeal takes every hungry member of the household, also at work, asleep, a baby or a toddler, and does not look for food that is there.
- When: The family is at work and hungry: the bot cooks a group meal for an empty house. It spoils, and the bot does not cook again for about 12 hours (shipped: the need falls 8 an hour).
- Fix: only Sims count who are on the lot, awake, child or older, and who eat (no vampires, zombies or Plumbots). The bot does not cook while the group meals on the lot and in the fridge that have not spoiled hold a serving for each of them. The dish is the favourite of the last one of them, as EA takes the last one of its list.

## botstationcancel

- Cause: CustomizeSelf clears the changes, and with them the mark "cancelled", one line before it asks for that mark. CreateNanites, CreateTraitChip and CustomizeServobot leave the station lit when they end early.
- When: A Plumbot opens "Customize Self" and cancels: 100 Simoleons are gone (shipped kCostToCustomizeServoBot 100). "Customize Plumbot" asks first and also asks for a real change.
- Fix: the mark is read before EA clears it, with the rule of "Customize Plumbot" (cancelled, or nothing changed), and put back for EA's own question. The three other orders switch the station off when they end early.

## botbuildon

- Cause: Every try lasts 30 minutes, fails now and then (shipped: 15 % of the designs), and needs a new order; nothing at the station is open to autonomy.
- When: The 21 chip designs alone take about 25 orders, and "Chipping In" needs all of them.
- Fix: after a try the same order goes on with the next one: "Design Nanites" and "Design Chips" until nothing is left to learn at this skill level, "Create Nanites" and "Create Trait Chip" until the one piece that was ordered is made. EA's own test asks for the money before each try, and the parts of a chip have to be there. The chip is not asked for again. It stops when the player cancels, when another action waits in the queue, or when a need shows a moodlet (hunger, sleep, toilet, and what vampires, mermaids, aliens and robots have in their place; `UrgentNeeds.cs`, the same file as on #1768). It never makes a second nanite or chip on its own.

## botownchoice

- Cause: ServoTendGarden and PrepareFavoriteMeal, which only a bot's own choice can start, hand the real work on with the priority of an order (UserDirected).
- When: The player clicks something for the bot: it waits behind the garden work or the cooking. A self-chosen action otherwise makes way at once.
- Fix: the real work gets the rank of the bot's own action. "Instruct to Garden" and "Ask to Cook Meal" are orders and keep theirs.

## botrepairnext

- Cause: ServoBotRepair returns before it looks for the next broken object when the walk fails, and Lot.FindBrokenObject always gives the first one.
- When: A broken TV behind a sofa keeps the bot from the broken shower, and a new order meets the same TV.
- Fix: when the walk fails or the object is in use, the order goes on to the next broken object that it has not tried, and it does not come back to one it could not reach. It stops when none is left or when the player cancels.

## bottuneupown

- Cause: The tip is paid only for a bot of another household, but the full sum goes into the skill journal and the challenge "Domo Arigato" in any case.
- When: The 5,000 Simoleons of the challenge can be earned at home without a Simoleon coming in. The challenge takes longer with the fix.
- Fix: for a bot of the own household the journal and the challenge get nothing. Skill, upkeep and moodlet come as before.

## scoutrobotform

- Cause: The test of "Scout Tribute" lets a human with the Robot Form moodlet pass, the sum then reads the trait chips that only Plumbots have.
- When: A level 10 game warden scouts such a Sim: the social goes well, the money does not come, and the script stops with an error.
- Fix: somebody without trait chips gets EA's sum for a bot without chips: the value for quality level 0 plus the one for the mood.

## nanitemany

- Cause: One order makes one nanite, although the inventor's bench has "Make Many...".
- When: The challenge "Micro Master" needs 200 nanites (shipped): about 400 clicks.
- Fix: every nanite is also listed under "Make Many...", EA's text from the inventor's bench. When the Sim begins, EA's number dialog asks how many; cancelling it or 0 ends the order. The price is taken for each nanite as EA does it. The order ends early when the money runs out, the player cancels, another action waits, or a need shows a moodlet. A save made meanwhile holds only EA's own order: after a load it makes one.

## Overlap

- #1690 (`botstationinuse`) turns a second bot away at the station; here it no longer chooses the station. Both work in any order.
- #1809 (`botfavfood`) hooks `PrepareFavoriteMeal.Run` too. It takes the dish of a Sim who can eat now by the same rule, so the order of the hooks does not matter. `botownchoice` acts where the queue takes the action, so it covers that path as well.
- #1754 keeps the player's orders when a battery is empty and lets the bot charge first.
- #1781 (`mealforawake`) has the same idea of who can eat for the family meals of other Sims; it does not touch this action.
- simler90's core mod changes none of these methods.

## Looked at and left alone

- "Design" when nothing is left to learn still runs its 30 minutes: it gives skill, and the player may want that.
- The same rise in rank in `LemonadeStand.Tend`, `BakeSaleTable.TendTableAutonomously`, `BedSleep` and games with a partner: they set it for themselves or for a table of an NPC, and are not a bot's choice.
- `RepairmanSituation` and the first plant of "Instruct to Garden" also take the first of a list; the repairman has a fix of his own (`repairdone`), and "Tend Garden" keeps a list of plants to skip.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
