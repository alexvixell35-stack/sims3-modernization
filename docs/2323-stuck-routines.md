# 2323. Three routines that go wrong and stay wrong

Code: `mods/ts3fixes/src/StuckRoutines.cs`. Each part has its own switch, on by default. The faults are in the game's own code; simler90's core does
not repair them.

## `busowner`: the school bus takes nobody any more

**What the player sees:** children stay at home on school days. The bus is announced, but nobody gets on.

**Cause:** pupils of one household at schools with the same times share one ride. The ride asks the school object of the pupil who came first who
rides along. That object answers "nobody" on a snow day, and the mark is cleared only by its own alarm on the next school morning. If this pupil leaves
the school on the snow day (boarding school, birthday, move), the ride goes on asking the old object, whose alarm is gone. The game looks for a new one
only among jobs, not among schools.

**Fix:** the snow day of a school object that nobody goes to any more does not count. Instead each pupil's own snow day is checked. A save that has the
fault already is helped at the next ride.

## `graveghoststay`: night ghosts leave their graves

**What the player sees:** ghosts from graves go to bars and parks or "go home", and the cemetery is empty.

**Cause:** the game turns trips off for the ghosts of a burial ground, but not for the ghosts that come out of a single grave at night. They plan trips like
any townie.

**Fix:** trips are off for them too. What they do on their lot is unchanged, and so is the end of their night. A ghost that becomes playable may plan trips again.

## `boardwaitfree`: a pupil waits for a car that is gone

**What the player sees:** the boarding school car fails after the child got in. The child is back at home and waits; the player cannot cancel it.

**Cause:** the game takes the child out of the car and the boarding school, but leaves the wait in the car in the queue.

**Fix:** the child is reset then, as the game does when a pupil is taken out of school on the way.

## Test

`stuckroutines-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | switch off | switch on |
|---|---|---|
| pupils on the bus after the first one left on a snow day | 0 | 2 |
| pupil 40 s after the boarding school car failed | waits | free |
| ghosts that left the lot of their grave in 4.5 hours | 3 of 5 | 0 of 5 |

The test makes the cases by hand: two teens are added, the snow day is set by a flag, the ride is asked for its riders and no bus drives, the driver is
reset, and the ghosts are called out of five graves. With the switch on, the bus case starts from the broken ride that the first half left. Not tested:
a real snow day, a ghost that becomes playable, and a save made while the child sits in the car.
