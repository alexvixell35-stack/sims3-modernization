# 12782. Steps an animal may not use (2027-01-02)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/PetStepsKnow.cs`, `PetDoorReact.cs` and `PetStepsChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game and one rule of our own `autonomyfailcooldown`. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petstepsknow` | on | 125800-125805: choices beyond steps (off) / refused (on) / errors / lots worked out / places joined by a walk that worked / walks that failed at steps and now count as failed |
| `petdoorreact` | on | 125810-125813: wrong doors and walks away from a door never reached (off) / put right (on) / errors / doors left out |

## petstepsknow

Puppies, kittens, horses, foals, deer and raccoons may not use steps. Before a Sim chooses something by itself the game asks whether it may get into that room. That question goes by the number of the room, and yard, porch and deck all have the number 0. Once a kitten in the house reaches the porch through the front door, the whole yard counts as reached; for a foal in the yard it is the other way round. So these animals choose things they cannot walk to, all day long. In five long runs 265 of 336 walks of family animals that ended at a "locked" way had their goal on another floor.

The fix cuts a lot into places: a room, or for the outdoors one floor of it. Which places are joined is worked out once from the doors, steps and lifts of the lot, for one kind of animal, and kept until they change (at most an hour). A thing in a part the animal cannot reach is not offered.

- Only for free will. A player's order is not asked.
- Locks are not looked at: every door counts as open. What the game says about locks and rooms stays as it is.
- The place of the animal is read at each question, so one that is carried up is right at once. A birthday changes the kind of animal, and the answer with it.
- A floor outdoors less than 0.35 m above the ground is the ground. The height of the floor counts, not that of the table or cat tree a thing stands on.
- A raised floor that runs level into the ground somewhere, such as a deck on a slope or one with a ramp of earth up to its edge, is one place with the ground: one floor tile with one corner at the ground and another above it is enough, measured at the corners themselves, so that no such end is missed between two tiles. This goes by heights only. A fence in between is not seen, so there the game's old answer stays. Floors changed without touching a door or steps are noticed after an hour at the latest.
- A walk that works to a place called out of reach joins the two until the doors, steps or lifts of the lot change.
- Startled animals still shy and flee (`Sim.PetStartle`), whatever stands between them and the thing that startled them: they do not walk to it. Only the curious cat or dog does, and is asked like any other choice. The reactions `ReactNeutralPet`, `ReactPositivePet` and `ReactNegativePet` begin with a walk to the thing, so beyond steps they are refused too when the game pushes them as free will.
- Litter box and hay may be chosen by the game's tuning even in a room that is not allowed. Steps never open, so these are left out too. A kitten with its box in the yard still needs a place to go indoors (docs/12780).

The question is asked in `InteractionDefinitionUtilities.CommonTests`, after the game said yes. `Autonomy.CheckAvailabilityOnLot` would be the wrong place: it is skipped on the animal's own home lot. Working out a lot takes one pass over its doors and steps, and one over its floor tiles when it has a raised floor outdoors that no way joins to the ground; the check prints the time of each. Nothing runs per frame.

`autonomyfailcooldown` (docs/1024) does not count a walk that failed at a shut door, because a door opens again. Steps do not: such a failure now counts. That pause is for animals outside the played family only.

Not covered: orders whose target is the animal itself, such as playing in a puddle, a nap of a horse or the favourite spot. They look for their place only when they run.

## petdoorreact

When an animal's walk fails at a shut way, the game takes the nearest door that refused it anywhere in the plan. Steps are never in that list. So a kitten stopped by steps goes to the bathroom door, and a foal that wants to reach somebody in the house goes to the barn. On the way to that door the rooms of the first goal are still set (and for a horse the old goal), so this walk fails too, and the animal is then sent away from a door it never stood at: a silent walk of 30 m in one log.

- A door counts only when it lies on a way from the animal to its goal, with every other door taken as open. A gate in a fence has the same place on both sides: it counts when there is a way to the goal and that way starts, ends or must pass there, so not when steps are what stops the animal. With none left the animal shows the ordinary failure on the spot.
- Goal and rooms are cleared before the walk to the door.
- It is sent away from the door only when it stood there (3.5 m).

No lock is passed. All of it runs only after a walk has failed.

## Test

`petstepsknow-force` and `petdoorreact-force`. Both look for steps outdoors that a grown cat may walk and a kitten may not, the home lot first. `petstepsknow-force` also asks whether a horse may shy at the woman on the porch, whether a way once learned is kept when the lot is worked out again. The game's own planner judges the list: while the check looks for its steps and then at up to ten more porches near by, the kitten plans the walk up from the ground. If the plan reaches a place that the list calls out of reach, the verdict is WRONG, in either arm; `petdoorreact-force` does the same while it looks for its steps. If one of the 40 nearest lots has a raised floor that runs level into the ground, the kitten is asked there too; that line cannot show an end the measuring missed, only the planner can. Not tested in game: deer and raccoons, a gate in a fence, the barn door with a horse, a birthday, the joining by a walk that works, and the pause of `autonomyfailcooldown`.
