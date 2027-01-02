# 12796. Pets may eat, rest and keep company during a fire (2027-01-02)

Status: second game run on 2027-01-02 (multi-29m): BROKEN with the switch off, as wanted. With the switch on everything was allowed as wanted, but the dog's bladder did not move, verdict WRONG. The check could not see a success (proven in the code). Whether the two orders ran to the end is open. Repaired, not yet run again. So that a pet relieves itself to the end during a fire is not proven in game. Source `mods/ts3fixes/src/PetFireFree.cs`, check `PetFireFreeChecks.cs`. No tuning file changes, nothing new in a save. Builds on docs/12748 (`petfirecalm`), which goes first. Mutation run: skipped.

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
- Orders of the player on the ground ("relieve yourself here", "lie down here", graze here): the target is the ground, so they stay refused.
- Drinking from a pond or a puddle: the order says nothing about where it leads, so it stays refused.
- The way is planned to a point near the target. The order itself may plan to another side of it.
- Where a pet grazes, lies down or relieves itself is chosen by the game close to where it stands; that spot is not tested beforehand.
- GUESS: leaving the bed out of the plan is enough to find a way out of a pet house. The test covers a place on the ground, not a pet house.
- Without `petfirecalm` the fire still calls the pet every 3 minutes and breaks off its meal.

## Which orders a pet uses to relieve itself

Read from the code and the game's tuning files (`GameplayData.package`):

| Order | Who uses it | Chosen by free will? | Bladder |
|---|---|---|---|
| `Sim.DogPee.PeeOutdoorSingleton`, `Sim.CatPee.PeeOutdoorSingleton` | the pet by itself, and as the follow-up of the next row | yes | -40 or lower |
| `Sim.DogPeeStart`, `Sim.CatPeeStart` | the player, and a pet in distress (`Motive.MotiveDistress`, priority High) | no (`DisallowAutonomous`) | -40 or lower |
| `Sim.HorsePee` | the horse by itself, the player, distress | yes | -40 or lower |
| `PeeIndoorSingleton` | the pet by itself | yes; outdoors a dog only with the trait Piggy | -40 or lower |

The tuning is looked at before the fire. All of these then reach `CommonTests` and its answer `Common_OnFire`, which is the one this fix looks at, and the rules above allow all but the place indoors. Eating from the bowl (`PetBowl.EatFood`), the nap and the sleep (`LayDownHere`), the nap of a horse, grazing by choice and company (`SocializeWith`) are open to free will too and fill a need the rules know. So the fix reaches a pet in real play: proven in the code and the tuning. In game the tests allowed it (second run); a finished order is not yet shown.

## Test

`petfirefree-force`: two test dogs and a quiet test flame on a lot where nobody is. The flame is put out at the start and the end of each arm. With a full bladder the game's own test is asked at 5 m and at 16 m: relieve itself by choice, the same when told to, company with the other dog, a place indoors, and the priority of a follow-up order. Then the dog at 16 m really gets the order it would choose by itself, and after that the one the game gives a dog in distress. The dog counts as seen by the player in both arms (see the second game run), and each order is watched until it is over, 32 sim-minutes at most. The answer names minutes, exit reason and metres. An order counts as done to the end only if it was seen running, the queue is empty, at least 9 sim-minutes went by and the bladder is at 60 or more (see the second game run).

Then the dogs stand 12 m apart, both 16 m from the flame: may one go to the other, from standing and from lying? The second dog is put where the planned way leads past the flame (8 m or nearer, measured by the check itself). And the dog lies down while its favourite spot is beside the flame.

Before that, while the dog still stands at 16 m in both arms, its own search is asked what it would do about a full bladder. That is the game's real branch for free will; it gives no order. The answer is only reported. So FIXED proves the tests and the orders carried out, **not** that a dog picks the order by itself. The second run found `DogPeeOutdoorDefinition` with the switch on and nothing with it off. If the next run says the same, it can be made to count.

Off: refused everywhere, the bladder does not change, the dog does not lie down (BROKEN). On: refused at 5 m, for the place indoors and past the flame; allowed at 16 m from standing and from lying, with no bad way counted; the dog relieves itself to the end both ways and lies down where it stands (FIXED). Not tested by it: a bowl, a pet house, a horse and its nap, a favourite spot in a room, a way through a room, the worker.

## First game run, 2027-01-02 (multi-29i, Sunset Valley)

Off arm, verdict WRONG. What the run did show: at 16 m company was refused because of the fire each time it was asked (the dog stood each time, it never got to lie down); a follow-up order got the highest priority; the dog did not lie down. Three things in the check were wrong:

1. It asked for `DogPeeStart` as free will. The tuning forbids that always, so the answer was `Tuning_DisallowAutonomous` with or without a fire. With the switch on the dog would not have relieved itself either.
2. It asked for the place indoors before the bladder was full, so the answer was `Tuning_MotiveTooHigh`.
3. The way that should lead past the flame was called safe (way 0). The check took a straight line for granted. GUESS: the planned way went around the house on that lot and stayed 10 m from the flame. Now the way is planned and measured first, and a lot without such a way is passed over; the answer shows its length and its distance from the flame.

Each of the three alone gives WRONG. What counts as passed was not loosened. Nothing in the fix was changed.

A review of the repair led to four more changes in the check: the answer shows the counters the verdict looks at, the dog's own search is asked before the dog lies down, the measured way leaves out the dog and its bed as the fix does, and the search for a lot gives up after 300 seconds and says why.

## Second game run, 2027-01-02 (multi-29m, Sunset Valley)

| Switch | Off | On |
|---|---|---|
| `petfirefree` | BROKEN, as wanted | WRONG |

Shown with the switch on: 16 m from the flame relieving itself (by choice and told to) and company (standing and lying) were allowed, a follow-up order kept its own priority, the dog lay down where it stood, and its own search found `DogPeeOutdoorDefinition` (nothing with the switch off). At 5 m, for the place indoors and past the flame everything stayed refused. 14 tests lifted, 0 errors.

What failed: "order given: bladder -60 to -60, in distress -60 to -60".

Proven in the code:

- A dog's order raises the bladder bit by bit over about 10 sim-minutes (`Motives.LerpToFill`). The step itself is done by `Autonomy.Update`. `SimUpdate.Simulate` calls that only for a Sim the game counts as seen: of the active family, on the active lot, on the selected Sim's lot, or outdoors and on the screen; also guests of a party of the player's family, daycare children and resort workers. For all others it is called only when the Sim chooses by itself.
- The test dog belonged to its own family on an empty lot, and its free will is switched off for the test. If the game did not count it as seen, no order could move its bladder, with or without a fire. That it was not seen is not in the log; it follows from the bladder, which stood at exactly -60 and did not fall by a single point either.
- The check waited long enough: up to 1200 ticks, 32 sim-minutes, for each order.
- A pet of the player's family always counts as seen. Its bladder does rise. The fix was not changed.

Not seen in the run: how the two orders ended. The check did not note an exit reason, minutes or metres. That the dog did relieve itself and only the number stood still is LIKELY, not proven.

Repaired in the check: the test dog counts as seen in both arms, as a family pet does. Each order is watched until it is over, and the answer names minutes, exit reason and metres. If the game does not count the dog as seen, the verdict is SETUP.

Also made stricter: FIXED asked only for a bladder of 0 or more. The order fills it from -60 to 100 in 10 sim-minutes, so 0 is reached after about 4, and an order broken off at minute 5 would have passed. Now both orders must be done to the end: seen running, over, at least 9 sim-minutes, bladder at 60 or more. Why 60 and not 100 or 80: the needs of a Sim that is not the selected one move in steps of at least one sim-minute, longer when many Sims are in view (`Autonomy.Update`, `SimUpdate.Simulate`), and the last piece is lost when the order ends. One step of 1.3 minutes is 21 points, so a whole order can end at 79. An order broken off at minute 5 ends at about 41 at most. The exit reason is shown but does not count, because it is read every 10 ticks only and can be gone by then. BROKEN was not changed.

"120 m apart" after the set-up of the on arm: the check measured the first dog's place once and not again after moving the second one, so the first one had left its place in between. Why it left is not known. It did not touch the result, because the next step places both dogs again (16 and 16 m, company at 13 m). Now both dogs must stand at 16 m at the end of the set-up, or the next place is tried. What counts as passed was not loosened.
