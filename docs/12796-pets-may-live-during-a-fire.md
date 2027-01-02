# 12796. Pets may eat, rest and keep company during a fire (2027-01-02)

Status: built from code, not yet run in game. Source `mods/ts3fixes/src/PetFireFree.cs`, check `PetFireFreeChecks.cs`. No tuning file changes, nothing new in a save. Builds on docs/12748 (`petfirecalm`), which goes first. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petfirefree` | on | 126200 refusals of a safe pet (off), 126201 lifted (on), 126202 errors, 126203 ways refused, 126204 follow-up orders left at their priority, 126205 searches handed back by the autonomy worker, 126206 rest kept on the spot, 126207 no way found |

## What happens

While a fire burns on a lot, the game refuses nearly every order there to everybody within 65 m (`InteractionDefinitionUtilities.CommonTests`, answer `Common_OnFire`). That is right in the house. A dog in the yard, 20 m from the flames and beside a full bowl, is refused too. Proven in the code.

In a long run (2027-01-02) a fire burned through a night. Six pets stood without an order for hours while hunger, bladder, energy and company fell, with full bowls outside. That this rule is the cause follows from the code and the log together; no log line names the refusal.

`petfirecalm` stops the repeated alarm but leaves this rule alone.

## The fix

When the answer is `Common_OnFire`, the same test is asked once more as if there were no fire, if all of this holds:

- The pet is a dog, cat or horse (no unicorn), outdoors, not burning, not ridden or led.
- The target is outdoors too: a thing, the pet itself, or another pet that is safe in the same way.
- Pet, target and the straight line between them are at least 10 m from every flame and every burning Sim. 10 m is the game's own safe distance, as in docs/12748.
- The pet's own search may take only what fills a need: food, water, the toilet, rest or company. This limit holds for its own search only. Orders of the player and orders pushed by other code to any safe thing outdoors pass too, for example play or scratching.
- Of the orders a pet gives to itself only relieving itself, grazing, napping and lying down pass. Others lead away, for example to a pond. A place to relieve itself indoors stays refused.
- The way does not lead through a room or past a flame. The first time a pet is about to go to a target, its way is planned once and looked at every metre. A bad way is refused, and that target for 30 sim-minutes, so that the pet does not pick it again and again.

"No way found" is counted apart from "bad way". The pet's bed (pet house, its place on the ground) is left out of the plan, because it leaves the bed before it walks. If a pet in its bed finds no way, this is tried again after a minute or two, not after 30.

All other tests of the game still decide, locked doors included. The flames of a lot are collected once per sim-minute, and only after a refusal. Without a fire the cost is one extra call and one comparison per test (not measured).

**Rest stays on the spot.** A tired pet at home goes to its favourite sleeping spot (chance 75 percent) or beside its sleeping mother, mate or best friend (`Sim.HorseNap.Run`, `PetSurfacePosture.LayDownHere.CreateAndRouteToJig`). Both places may be in the burning house. Proven in the code. Outdoors on a burning lot the pet now lies down where it stands. A place the player clicked is kept, and the favourite spot is not forgotten: the game may only set a new one after the sleep, as always.

**Follow-up orders.** While a fire burns the game gives a follow-up order that must run the highest priority of all, or it would be refused. A meal allowed here could then no longer be broken off when the flames come near. Such an order keeps its own priority if the rules above allow it. The one that sends a pet into the house to relieve itself (a chance of 5 percent for dogs, and only with the trait Piggy) gets its own priority back too and is refused, or it would lead into the fire.

**The autonomy worker.** The search that runs beside the game (`AutShadow`) uses the same test. For a pet near a fire it hands the search back to the game's own thread.

**Orders of the player** to a pet follow the same rules, so more entries are open during a fire. None is closed.

## People are left out

A fire calls every person again every 3 minutes, and for people there is no memory "safe from this fire" as `petfirecalm` has for pets. The next call would break off the meal. People also have tasks in a fire (putting it out, getting a child out). That needs its own fix first.

## Not covered

- Pets indoors, also in a part of the house far from the fire, and anything a pet needs that stands indoors.
- Orders between a pet and a person.
- Drinking from a pond or a puddle: the order says nothing about where it leads, so it stays refused.
- The way is planned to a point near the target. The order itself may plan to another side of it.
- Where a pet grazes, lies down or relieves itself is chosen by the game close to where it stands; that spot is not tested beforehand.
- GUESS: leaving the bed out of the plan is enough to find a way out of a pet house. The test covers a place on the ground, not a pet house.
- Without `petfirecalm` the fire still calls the pet every 3 minutes and breaks off its meal.

## Test

`petfirefree-force`: two test dogs and a quiet test flame on a lot where nobody is. The flame is put out at the start and the end of each arm. The game's own test is asked at 5 m and at 16 m: relieve itself, company with the other dog, a place indoors, and the priority of a follow-up order. Then a dog with a full bladder at 16 m gets the order it would give itself.

Then the dogs stand 12 m apart, both 16 m from the flame: may one go to the other, from standing and from lying? The second dog is put on the far side of the flame, where the way leads past it. And the dog lies down while its favourite spot is beside the flame.

Off: refused everywhere, the bladder does not change, the dog does not lie down (BROKEN). On: refused at 5 m, for the place indoors and past the flame; allowed at 16 m from standing and from lying, with no bad way counted; the dog relieves itself and lies down where it stands (FIXED). Not tested by it: a bowl, a pet house, a horse and its nap, a favourite spot in a room, a way through a room, the worker.
