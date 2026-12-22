# 9601. Cleaning rounds, party food and family meals (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HouseChoices.cs`, checks in `HouseChoicesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cleannext` | on | 83060 / 83061 / 83062 | "Clean House" skips what cannot be cleaned now and goes on with the next thing |
| `partyplates` | on | 83063 / 83064 / 83065 | empty and spoiled dishes no longer keep the host of a party from serving food |
| `mealforawake` | on | 83066 / 83067 / 83068 | a Sim alone in a sleeping house cooks for one: only Sims who can eat now count |
| `mealforall` | on | 83069 / 83070 / 83071 | a meal for the family that a Sim picks himself is one the vegetarians can eat, if he knows one |

83072-83099 are spare.

## cleannext

- Cause: the search picks the one nearest dirty object and only then looks for a way to clean it; when there is none it answers "nothing to clean".
- When: A broken dirty shower or toilet, an inventor's scrap or wet clothes without a free dryer stop the round for a Neat Sim and for roommates as soon as they are the nearest. The menu still offers "Clean House", and each click does nothing.
- Fix: when EA's search finds nothing, the same search runs again without the nearest thing, then without the next one, until one of them can be cleaned. EA's own counter for "leave this out" is used, in a copy for this one search, so a toilet that is repaired later is cleaned in the same round. Both users of the search ("Clean House" and the roommates' round) get it. Which action is used and whether it is allowed stays EA's test.

## partyplates

- Cause: on his own the host prepares food only when there is none on the lot, and every empty, dirty or spoiled plate counts as food.
- When: After the first plate the host never serves again, and a dirty plate from lunch blocks the whole party.
- Fix: when EA's answer was no and every dish on the lot is empty or spoiled, the rest of EA's test decides (nobody else cooks, no butler, the fridge can be used). A platter or plate with good food still counts. The same line in the food synthesizer is corrected too; there is no third one.

## mealforawake

- Cause: a meal becomes a family meal when more than one Sim of the household is at home, and babies, toddlers, pets, Plumbots and sleeping Sims count.
- When: At three in the morning a hungry Sim cooks a platter while everybody sleeps, pays for a family meal, and the rest spoils on the counter.
- Fix: for a Sim's own choice only Sims from child age up count who are awake and eat normal food. Vampires and zombies are left out, because EA gives them their own meal. Player orders, butlers and other service Sims keep EA's count. Fridge and food synthesizer.

## mealforall

- Cause: the pick leaves out meat only when the cook himself is a vegetarian.
- When: A vegetarian child does not touch the platter and makes a second meal.
- Fix: when the pick has meat and an awake vegetarian of the household (or a greeted guest) is there, a dish is taken from EA's own list of what this cook can make here, now and for a group, without meat. The cook's favourite food stays if there is a dish of that kind. When he knows no such dish, EA's pick stands. Dishes that have a variant without meat count only when the cook is a vegetarian, because only then the variant is made.

## Overlap

- simler90's core mod replaces none of the methods swapped here.
- `fridgeff` (Fridge_Have.Run) and `mealcallbusy` (docs/ of #1437, who is called to the meal) work on later steps of the same meal. Merge in any order.
- `mopclaim`, `cleandefer` and the facility planner decide about single objects; the round only gets further.

## Looked at and left alone

- A plate that a guest is still eating from counts as food. That is EA's rule and right: the host serves again when the plates are empty.
- The random pick of the food synthesizer does not look at vegetarians at all, also for the cook. It makes a dish in seconds and each Sim orders his own, so it is left alone.
- Half of all plates are left on the table: tuned by EA.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
