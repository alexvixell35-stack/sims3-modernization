# 12784. Animals that make way (2027-01-02)

Status: three game runs on 2 January 2027 (multi-29c and multi-29e, Sunset Valley). `petstairstart`, `bigstep` and `smallways` passed. `bigbodypush` did what it should in the first run, but its counter did not count; in the second its check gave no verdict, most likely because the home lot burned. With both repaired it PASSED in the third run (multi-29f). Source `mods/ts3fixes/src/PetMakeWay.cs`, checks in `PetMakeWayChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `bigbodypush` | on | 125880-125882: places under a horse or deer whom nobody asks (off) / who was asked (on) / errors |
| `bigstep` | on | 125885-125888: short steps (off) / steps with the animal's own distance (on) / errors / no such place, the short step was planned |
| `smallways` | on | 125890-125894: a galloping unicorn stopped or pushed (off) / passes (on) / errors / third failure and the order goes on (off) / ends (on) |
| `petstairstart` | on | 125910-125912: animals without the start animation after steps (off) / with it (on) / errors |

## What happens

- **A place under a horse** (`RoutingComponent.PushSims`): a Sim who waits because the goal is taken looks for the one to ask aside within 0.6 m of the goal, and after the walk within 0.5 m. The distance is measured to the middle of the body. A horse reaches 1.1 m forward and 1.4 m back, and the test "is the goal taken" uses that whole body. So the Sim finds the goal taken and nobody to ask, and waits for up to 20 sim-minutes, or stops inside the horse.
- **A short step** (`SimRoutingComponent.PlanRouteForPush`): an idle horse that is asked aside goes 3.5 to 5 m, as the tuning sets it. The same horse asked while it walks goes 0.6 to 2.5 m, as people do, usually about a metre and a half. That is less than its own length, so it is often still in the way. The step that a Sim makes at the end of a walk to get out of somebody has the same gap.
- **Unicorns** (`SimSteeringAdaptor.HandleEventEncounteredObstacles`, `SimRoutingComponent.CanBePushedShared`): a horse that gallops passes people and cannot be pushed. The two rules name the horse's three gaits, and a unicorn has three of its own.
- **Following** (`Sim.PetFollow.LoopDelegate`): the order is meant to end after three failed walks in a row. A walk that ends in a wait for something in the way sets no exit reason, and the loop never sets one itself. So the animal goes on trying until its 60 minutes are over.

## The start animation after steps

`petstairstart` corrects two fixes of ours. `stairflow` and `stairchain` (docs/686, docs/877) leave out the start animation when a walk goes straight on after a flight of steps. They never asked whether an animal is walking. Without the start animation the engine puts back the walk state it saved before the steps; with it, that state is thrown away.

**This is a precaution. It is NOT the proven cause of the dog that stands at the steps for hours (docs/12775).** The engine also cleans the state it puts back. The dog could hang only if an old clip were still running and never ended, and nobody has seen that. `petstandend` stays the net for it. The price: animals walk off after steps a little less smoothly.

## The fix

- `bigbodypush`: horses and deer whose body covers the place are asked as well, by the game's own push and with its own rules about who may be asked. Not asked: the animal that the Sim's own order is for, a ridden or led horse, one that is tied up or in a box stall. Big dogs are left out, they hardly reach farther than the game already looks. What the game answers its caller stays the same, so no walk fails that went through before. Only the two callers that do not wait for the pushed one are touched. An animal that is being asked aside already is not asked a second time.
- `bigstep`: the least distances for horses, foals, deer and large dogs count for every push. When there is no such place in the room, the short step is planned as before.
- `smallways`: the three gaits of the unicorn count like the horse's. After the third failure in a row the order to follow ends.
- `petstairstart`: an animal gets the answer the game itself gives for that passage. People keep the smooth way.

Nobody is moved. Orders of the player are not touched.

Two other fixes of ours already swap two of these methods (`ShareLanes.cs`, `StairFlow.cs`). The new swaps lie over them and call them, so both work.

## Looked at and left alone: the plan at the gate of a box stall

`PortalRouteThroughAction.DoPortal` can ask `PortalComponent.GetPathToLane` for a new way to the start of the lane. When that plan or one of the two others fails, the horse keeps the way it has. When all three succeed, the new ways replace the old one.

Our logs hold 73 failed plans of this kind at a box stall. All 73 have the same goal, inside one stall on one lot, and name the same blocker: a second stall about 6 m away. Successful plans are not logged. So it is not known whether the plan also fails at a stall that stands alone, nor how often it succeeds.

A switch that leaves the plan out would keep the horse on its first way also where the game would have taken the new one, and nothing shows that this is right. The gain would be a short wait now and then that nobody sees. So there is no such switch. The counters 125900-125909 are free.

## Test

`bigbodypush-force`, `bigstep-force`, `smallways-force` and `petstairstart-force`, in Sunset Valley with Pets. Each makes its own animals and its own woman, members of the played family for the time of the test. A fire on the home lot is put out first, and the answer says so.

- `bigbodypush`: the game's own question for a place 0.9 m before a horse. Controls: a free place, and the same place while the woman's order is for this horse.
- `bigstep`: horse, large dog and woman are asked aside by the game's own request in the middle of a walk. The distances the step was planned with decide: 3.5 to 5 m for the horse and 1.5 to 3 m for the dog with the fix, 0.6 to 2.5 m without it and for the woman always. The walked distance is shown too, but a dog can go far enough by chance without the fix.
- `smallways`: a horse and a unicorn gallop, and the game's own two rules are asked at that moment. The dog follows, and three of its walks are cut off by the game's own call; what stood in the way is not built.
- `petstairstart`: SIMULATED. The mark that our stair fixes leave is set by hand at a door, and the getter is asked as the next walk asks it. No animal walks over steps.

## First game run (2 January 2027, run multi-29c)

| Test | Result |
|---|---|
| `petstairstart-force` | passed |
| `bigbodypush-force` | off BROKEN, on FIXED (the horse went 2.6 m and the place was free), but the counter of the fix stayed 0, so the test failed |
| `bigstep-force` | no verdict, the check broke off with the switch off |
| `smallways-force` | no verdict, the check broke off with the switch off |

**The counter of `bigbodypush`.** The fix did move the horse. The check looks at the horse right after the one call, in the same go, and nobody else can act in between. The game's own search leaves the horse out, as the arm with the switch off shows. `horsepush` (docs/12767) was in the same build, but it only acts when somebody takes a lane of a door, and there was no door in this test. The fix counted the answer of the game's push, and that answer is also "no" when the one who asks still has the exit reason of a cancelled order. The check had just cancelled the woman's order. Now the fix counts the horses that are really being asked. Both fixes stay: `horsepush` is for the ends of a door's lane, `bigbodypush` for the goal of a walk.

**The two checks that broke off.** They did run in a task of their own. But they waited for the animal to come to rest inside a `finally`, and the game refuses every wait there; the log names exactly this. The waits now come after the walk.

**Other mistakes found in these two checks, from the log:**

- In `smallways` the horse could not walk to the front of the lot. Proven by the log and the game's code: the front of this house is a porch, 0.8 m above the ground (height 49.8, the horse stood at 49.0). All four links between the ground and that level are stairs, and the game lets no horse use stairs (`Stairs.IsAllowedThrough`; also no foal, unicorn, puppy, kitten, deer or raccoon). So a horse on the ground can never get there. In `bigstep` the same would have happened as soon as the horse stood in the yard. Now both checks walk between two places on the ground. They look for two that are far enough apart and have a way there and back for the horse or unicorn, and print both with their height. The dog's woman stands at the second place. As an extra precaution only places in room 0 count.
- In `bigstep` the horse stood at the front door when its walk began, although it had been put 28 m away. Every walk was then 0 m long. Why it was back there is not known. The check now looks again after a moment, puts the animal back at most three times and prints how often. It also walks to the end that is farther away, and puts an animal back once when it has no way there.

**Found by reading:** a step planned before the question could be taken for the answer, a walk of the dog could count as cut off before it had begun, and the dog did not have to start in the yard. All three are repaired, and the waits have a limit on the game's clock.

## Second game run (2 January 2027, run multi-29e)

| Test | Result |
|---|---|
| `bigstep-force` | passed: horse planned with 0.6 to 2.5 m off, 3.5 to 5 m on; large dog 0.6 to 2.5 m off, 1.5 to 3 m on |
| `smallways-force` | passed: the unicorn can be pushed and stops off, neither on; the order to follow goes on off, ends on |
| `bigbodypush-force` | no verdict with the switch off: the woman's order for the horse, a control, did not run; the switch on was not reached |
| `petstairstart-force` | not in this run |

**The order that did not run.** Proven by the log: the home lot burned. Neighbours reacted to a fire there from before this check began until about two minutes into it, and the wait for the order took three and a half minutes. Proven by the game's code: a Sim within the reach of a fire is refused every order below the priority of a fire (`InteractionDefinitionUtilities.CommonTests`, `FireManager.IsSimNearSource`), and she is sent an order to react to it, which outranks this one. Her queue was empty when the order was given, and a running order would have been seen. NOT proven: that the fire reached her. The check did not print whether the order was taken, and the log names neither the place of the fire nor its reach. What lit the fire is not known.

**Repaired.** All four checks put out the fires on the home lot first and print how many and where. An order that was refused or thrown out is no longer waited for, and the wait ends after 30 minutes on the game's clock. When the order does not run, the check prints whether it was taken, what the game's own test says to it, her queue, posture and exit reasons, and whether a fire is near her. The verdicts are unchanged.

## Run of 2 January 2027, multi-29f

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `bigbodypush` | The horse is not asked and stays over the place | The horse is asked, goes 3.1 m aside, and the place is clear |
