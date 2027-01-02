# 12784. Animals that make way (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetMakeWay.cs`, checks in `PetMakeWayChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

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

- `bigbodypush`: horses and deer whose body covers the place are asked as well, by the game's own push and with its own rules about who may be asked. Not asked: the animal that the Sim's own order is for, a ridden or led horse, one that is tied up or in a box stall. Big dogs are left out, they hardly reach farther than the game already looks. What the game answers its caller stays the same, so no walk fails that went through before. Only the two callers that do not wait for the pushed one are touched.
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

`bigbodypush-force`, `bigstep-force`, `smallways-force` and `petstairstart-force`, in Sunset Valley with Pets. Each makes its own animals and its own woman, members of the played family for the time of the test.

- `bigbodypush`: the game's own question for a place 0.9 m before a horse. Controls: a free place, and the same place while the woman's order is for this horse.
- `bigstep`: horse, large dog and woman are asked aside by the game's own request in the middle of a walk. The distances the step was planned with decide: 3.5 to 5 m for the horse and 1.5 to 3 m for the dog with the fix, 0.6 to 2.5 m without it and for the woman always. The walked distance is shown too, but a dog can go far enough by chance without the fix.
- `smallways`: a horse and a unicorn gallop, and the game's own two rules are asked at that moment. The dog follows, and three of its walks are cut off by the game's own call; what stood in the way is not built.
- `petstairstart`: SIMULATED. The mark that our stair fixes leave is set by hand at a door, and the getter is asked as the next walk asks it. No animal walks over steps.
