# 9602. Chores that go on to their end (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ChoreFollow.cs`, checks in `ChoreFollowChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Common rules, checked at the end of each action of a household Sim on the home lot:

- the action ended well, was not cancelled, and nothing else is in the queue;
- Free Will is on for this Sim; Slobs never do it;
- none of EA's moodlets for a need is there (hungry, has to pee, sleepy, grungy, lonely, stressed, a crying baby), so needs always come first;
- the next step is added at the lowest priority, can be cancelled, and has to pass EA's own test as an autonomous action. Those tests cover locks, broken things, age and things in use;
- a target that EA has marked as blocked after a failed walk is left out, so nobody tries the same thing again and again.

Nothing is stored in a save.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cleanround` | on | 83100 / 83101 / 83102 | after an order to clean, mop or pick up rubbish the Sim does the rest of that room |
| `laundryfollow` | on | 83103 / 83104 / 83105 | a Sim sees the wash he started through: washer, dryer or line, and taking it out |
| `leftoversaway` | on | 83106 / 83107 / 83108 | after his own plate is washed a Sim puts the platter with good food into the fridge |
| `emptypotty` | on | 83109 / 83110 / 83111 | after an order for potty training the same Sim empties the full chair |
| `emptybin` | on | 83112 / 83113 / 83114 | who walked past a full indoor bin with rubbish empties it next |

83115-83149 are spare.

## cleanround

- Cause: EA lets a Sim go on by himself with dishes, dry clothes, pet toys and rubbish, but not with toilets, showers, tubs, sinks, stoves and puddles.
- When: A dirty bathroom takes one click per thing: toilet, sink, tub, puddle.
- Fix: after an order to clean, mop or pick up rubbish that ended well, EA's own search for the next dirty thing runs, limited to that room, and puddles and burnt tiles of the room are looked at in the same way. Each thing is tried once per round. The round ends with the room, with any order or cancel, with a need, or when somebody else uses a toilet, shower or tub in there. "Clean House" (whole house) and dishes (EA goes on by itself) do not start a round. Couch Potatoes do only what they were told; Neat Sims still clean to "pristine". Outside is not a room. Works with or without docs/9601 (`cleannext`): what cannot be cleaned now is passed over here too.

## laundryfollow

- Cause: washing, drying and taking out are three separate actions, and in a clean house only Neat, Perfectionist and Family-Oriented Sims do them unasked.
- When: Three orders per load, hours apart. A finished load that stays in the dryer also blocks the next one.
- Fix: only for a load that this Sim started: EA writes his name on the washer and the dryer. When he is at home, awake and free, he takes a finished load out first, then moves the wash on, to the dryer, or to the line when he is Eco-Friendly or no dryer is free, as EA advertises them. A clothesline carries no name, so who hung the clothes up is remembered until the game is left; after a load of the save somebody has to take that one load in by hand.

## leftoversaway

- Cause: only Neat and Frugal Sims put food away unasked while the room is clean.
- When: After nearly every family meal the player orders "Put Away Leftovers", or the rest spoils.
- Fix: when a Sim's clean-up of a plate has ended, platters in the room of that plate are looked at. With good food left, and when no household member or guest at home is hungry, nobody has an action for food on a platter or calls to the meal, and there is no party, he uses EA's "Put Away Leftovers". EA's test keeps picnics, bake sales and cakes that were not cut out of it; buffets are left out too.

## emptypotty

- Cause: the training ends at the full chair, and emptying it is an order of its own.
- When: Two clicks per lesson; a chair that is filled again leaves a puddle.
- Fix: when the lesson has ended, the same Sim does EA's "Empty" on the full chair in that room.

## emptybin

- Cause: a full bin is left out of the search for the nearest bin, and nobody is told that it is full.
- When: Each Sim carries every plate scrap past the full kitchen bin to the can outside.
- Fix: when the search for a bin passes a full indoor bin, the bin is noted. At the end of that action the same Sim does EA's "Empty Trash" on it.

## Overlap

- `nextplan` picks the Sim's next own action as soon as the queue is empty; the chore is in the queue before that. `autonomyinuseblock` hooks the same end of an action (InteractionQueue.DeQueue); the hooks stack.
- `cleandefer` (no toilet cleaning while others wait for it) and `mopclaim` work on these actions as on every own choice.
- simler90's core mod replaces the score of "Put Away Leftovers". That score is not used here, only the action.
- `lotscanorder` (docs/3405) and `mealcallbusy` (#1437) change other methods. Merge in any order.

## Looked at and left alone

- Other household members do not take over a load somebody else started.
- Potty training itself is never started unasked: EA's data forbids it.
- Making beds alone starts a round too, because EA counts it as cleaning.

## Needs of occults and robots (corrected 2026-12-22)

The first version did not see thirst at all, so a vampire never stopped his chores for it. A meal of plasma food also stays out while a vampire here is thirsty. All fixes that let a Sim carry on now ask one shared helper, `UrgentNeeds.cs`: hunger, sleep and bladder, and what stands in their place, a vampire's thirst, a mermaid's hydration, an alien's
brain power, a Plumbot's battery and upkeep, a PlantSim's water, and a SimBot's short circuit. It uses EA's own moodlets and thresholds (shipped motive tuning: Hungry and Thirsty both begin at -36, the
stress limit for hunger is -62). The file is the same on every branch that has it (#1768, #1779, #1782, #1795), so they merge in any order. No switch and no counter of its own.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
