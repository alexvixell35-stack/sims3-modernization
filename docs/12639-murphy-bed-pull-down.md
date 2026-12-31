# 12639. Pulling down a Murphy bed (2026-12-31)

Status: `murphybedopen` proven in game 2026-12-31 (forced run solo-2343c); `murphybedclear` built from code, NOT PROVEN (three runs, the test never reached the case). Source `mods/ts3fixes/src/MurphyBedOpen.cs`, checks in `MurphyBedOpenChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `murphybedopen` | on | 121148-121150 |
| `murphybedclear` | on | 121151-121153 (121154-121155 spare) |

## murphybedopen

`MurphyBed.PullDown.Run` rolls whether the bed falls (`BedWillFall`) and then whether the Sim dies (`SimWillDie`). A Sim who pulls the bed down on his own is spared: the death branch asks `flag3 && !Autonomous`, and he gets the fall he survives (`OpenFail`).

The lines after it look at the death roll alone. The `Exit` animation is skipped, and `IsOpen = !flag3` marks the bed as closed although it lies on the floor. So:

- nobody can sleep in it (`CanBeUsedAsBed` is `IsOpen`),
- its footprint is switched off in `Cleanup`, so routes lead through the open bed,
- the menu offers Pull Down for a bed that is already down.

The state lasts until somebody pulls it down again or the bed is reset.

How often, with the shipped tuning: fall 20 % (5 points more or less per trait), death 6 %. That is 1.2 % of the pull-downs a Sim does on his own, about 1 in 83. Unlucky or Clumsy Sims: 25 % x 16 % = 4 %. Pregnant Sims never. These are calculated, not measured.

Fix: `SimWillDie` answers "no" for a Sim who pulls the bed down on his own. The roll is still made. The game's own path for a survived fall then runs to its end, the same one as for an ordered pull-down that ends well. Ordered pull-downs are untouched and can still kill.

## murphybedclear

Before the bed comes down, `PullDown.WaitUntilClearToOpen` shoos the Sims under it, up to three rounds of 3 sim-minutes. `Run` then asks its list whether somebody is still there; if so the Sim turns to him, shows a route failure with his picture, and the bed stays up.

That can never happen. The method empties the caller's list and collects the Sims who are left in a new list of its own, which the caller does not see. The bed comes down through whoever did not leave.

Fix: after the wait the caller's list gets the Sims who are still under the bed. The rest is the game's own code. There is no new wait and no new loop. `Run` calls the method twice; after the first call the list is made anew before anybody reads it, so only the second one matters.

What follows from it: an order by the player ends as failed, for everybody to see, when somebody stays under the bed for all three rounds. The same picture can show when the order is cancelled during the wait. How often a Sim stays that long is not known.

## Together with other changes

#910 (`HandoffWake.cs`) ends the shoo wait early once the place is clear. It hooks another method. The two have not been tried together.

docs/559 counts the Murphy bed among the flags that are "cleared on each exit". That is right for the flag being set at all, but not for its value after a fall.

## Forced tests

`murphybedopen-force` and `murphybedclear-force` use a bed from the catalogue and the game's own Pull Down from start to end. Forced: the chances of fall and death roll, the "on his own" mark of the order, one round of shooing instead of three, and a second Sim who does not leave. When there is no room, no second Sim or no roll, the answer is `SETUP`, never a verdict.

Not checked: how the bed looks after `OpenFail` (the animation script was not read).

## Result (2026-12-31, run solo-2343c)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| The bed falls on a Sim who pulled it down on his own | Off | On |
|---|---|---|
| Death rolled, Sim lives | yes | yes |
| The bed counts as open | no | yes |

The chances of the fall and of the death roll were set to 100 %, the rest is the game's own Pull Down.

`murphybedclear` is **not proven**. In three runs the test did not get as far as the bed coming down on the second Sim. In the last one the Sim reached the pulling spot, a second Sim stood under the bed, and the bed stayed up even with the switch off. The cause was not found, so whether the bug shows in play is open too.
