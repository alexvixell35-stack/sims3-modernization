# 12778. Standing nowhere (2027-01-02)

Status: three game runs on 2 January 2027 (multi-29b and multi-29e, Sunset Valley). `catjumpsafe-force` passed in the first and was not part of the second, `liftlanding-force` passed in the second. `lostrescue-force` gave SETUP and NOBUG there; with the repaired check it PASSED in the third run (multi-29f). Source `mods/ts3fixes/src/Nowhere.cs`, check `NowhereChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `catjumpsafe` | on | 125660-125663: jumps whose speed cannot be worked out (off) / played the plain way (on) / errors / landings put right before the jump off |
| `lostrescue` | on | 125670-125673: Sims and animals at no place (off) / back at a real place (on) / errors / tried once more |
| `liftlanding` | on | 125680-125682: full landings (off) / set at the door (on) / errors |

(125664-125669, 125674-125679 and 125683-125689 are spare.)

## What was seen

In one long run a cat of another family stood at "NaN,NaN,NaN", a place that is no number. She was gone for about nine sim-hours. Every walk from there fails. **What brought her there is not known.** She was last seen at floor height, so most likely not on a chair. The first fix below was built because a cat's jump can work with a speed that is no number. In the game run such a jump did not bring the cat to no place, so nothing shows that it was hers.

**What the engine lets through.** `Objects.SetPosition` tests the place of a thing that nobody holds (`0x959900`, test `0x957510`): infinity and "no number" are refused, and the thing stays where it is. A very large number is not refused. There is no such test in the function an animation writes the place with (`0x940430` calls `0x959670`; the sum before that call was not read in full), when the whole transform is set (`0x744B90`), or when the Sim is held by something (`0x959980`). So a plain `SetPosition` of a Sim held by nothing cannot have brought the cat there. One of the other ways can; which one is open. A Sim at no place can be set back with `SetPosition`: read from the same code, not yet seen in game.

## The cat's jump

`PetSurfaceComponent.PlayJumpAnimation` works out how fast a cat's jump onto or off a seat is played. The sum has the square root of a ratio: the height of the jump over the height in the animation. When the landing of a jump down is not lower than the seat, or the seat is not higher than the start, the ratio is zero or negative. The speed is then no number. The engine does the same sum again. In the run, with the fix off, such a jump never ended: both times the cat hung 0.46 m above the floor, half a metre from the seat, with the order still there after 15 sim-minutes. She did not land at no place.

The landing of a jump down (`PetSurfaceData.StartPosition`) is infinite until the cat's pose sets it, and after every jump off. In ordinary play it is the floor where the cat stood before the jump, so the sum is right. A way in play to the wrong values was not found. A low seat on a slope, with the cat jumping from above, would be one by the code; it was not tried.

Now, when start, end, height or the length of the animation is no usable number, the cat takes off, is set on the seat or on a good spot of the floor, and lands. An infinite landing is replaced by a spot next to the seat before the jump off, also for dogs, because the landing jig and the last step use it too. All other jumps are the game's own.

## Nobody fetches who is lost

- `LotManager.RunStuckCheck` compares the place with the one 20 to 60 minutes before. "No number" is never equal to itself, so the Sim counts as having moved, and the check ends for good.
- `petlonghome` (docs/656) reads the distance as "not far", and acts only when the trip is over two hours old. It leaves the played family out.
- Our stuck watchdog would reset an animal of another family after a day in the same order. The played family and horses are left out there.

Now 20 Sims and animals are looked at each sim-minute, and all of them once after a load. That is a short look each: the place is tested, and the time, the place, the order and the pose are noted. Who is at no place in two looks (no number, infinite, or more than 10,000 m out) is set on the entry of the home lot first, then reset by the game's own way, which ends the walk, the order and the pose. Who still has no safe spot there after that gets one. Without a home it is the lot of the played family. This holds for the played family too, and also ends an order of the player: from nowhere it cannot be carried out.

It moves the Sim at once. That is a rescue, not a walk.

Left alone: who is in a building, in a car, on a horse or in someone's arms, and the game's own parking place for things that are out of the world (-20,000).

Two lines go to the log once for each case, also with the switch off: who, where, in which order and pose now, and when, where, in which order and pose at the last look at a real place. They are there to name the real cause.

`petlonghome` is not changed. Both work together: who has been fetched is at a real place again.

## The lift

`ElevatorPortalComponent.TeleportIfNecessary` looks for a free spot in the room of the landing and does not ask whether there is one. Without one the Sim is set to infinity. The engine refuses that, so she stays standing in the car, while the game takes her off the list of riders. (Read from code; the earlier text said she ends at infinity, which is wrong.) Now the Sim stands at the slot of the door, which the game hands in. This needs a landing with no free spot at all and was not seen in ordinary play; the forced check passed.

## Test

`catjumpsafe-force`, `lostrescue-force` and `liftlanding-force`, in Sunset Valley, with own cats, an own woman and own chairs, all taken away again.

- The cat jumps on and off an own seat three times with the game's orders: the landing left alone, made infinite, and set 5 cm above her. The last two are forced. The three jumps up and the first jump down must be left to the game: if the fix counts one of them, the check fails.
- A cat of the played family and a cat without a home are set to a place that is no number, through the whole transform, and must still be there two frames later. Before that both must have nothing to do for two sim-minutes on end, 30 at most, else the answer is SETUP. Then only the clock runs. Nothing is called. Exactly two may be fetched, without an error or a second try. With the fix on, the check waits until both are counted as fetched, 10 sim-minutes at most, because the fix gives a real place first and counts a cat when she stands right. If the game takes a cat out of the town meanwhile, or a cat is back at a real place within the two frames, the answer is SETUP.
- The smallest inside room with nobody in it and a free spot is taken: of the home, else of a community lot, else of any lot. The search for it ends after 60 seconds of real time; then the answer is SETUP, with the reason for the home and the number of lots gone through. The room is filled with chairs until the game's own search finds nothing. Then the game's method for stepping out is called. There is no lift: the Sim is entered in the hidden extra place, for which the method asks nothing of the lift.

First run (2 January 2027, multi-29b):

- `catjumpsafe-force` passed. Off: BROKEN, the jump never ends, twice. On: three times on the floor by the seat, one landing put right, one plain jump, no error, no ordinary jump called bad.
- `lostrescue-force`: SETUP. The check used `SetPosition` with a place that is no number. The engine refuses it, so the cats never left. No fix of ours or of the game had fetched them. Now the check writes the whole transform, and says whether `SetPosition` was refused and, if a cat does not stay lost, her order, pose and walk.
- `liftlanding-force`: SETUP, "no free room in the home". **Why is not known**; the check did not say. It took random points and kept one point for each room. Now it goes through the list of inside rooms, smallest first, tries up to 12 points in each, and goes on to other lots. It prints the rooms, the hidden and the occupied ones, the points tried, and what the search finds without having to stay in the room. The line for the home goes to the log as soon as the home has no free room. In the off arm "the method says moved, but she stands where she stood" now counts as BROKEN, because that is what the engine makes of the infinite place. The on arm is not easier: she must be at the door.

Second run (2 January 2027, multi-29e): `liftlanding-force` passed. `catjumpsafe-force` was not run again. `lostrescue-force`: NOBUG. With the switch off both cats were lost for two frames and then back in front of the front door, so the on arm did not run.

**Who brought them back? Most likely a walk from before the throw. Not proven.** Times are minutes of the game clock; the throw came at about 2941.2 to 2941.8, and not before 2940.4.

- Log, the cat without a home (Mauzi): a walk was planned for her at 2938.2, so about three minutes before the throw. Which walk it was and when it ended is not in the log.
- Log, the cat of the played family (Minka): her `RouteAway`, of her own will and hidden, ended as done between 2941.5 and 2942.1, at about the moment of the throw. That was about one minute or more before the answer, because the check waits two more minutes. The line gives 4.2 minutes, but this order does not note its own start. The 4.2 minutes count from her last choice or the end of her last order, so the walk began at 2937.3 or later. That it began before the throw, and was still running then, is likely, not proven.
- Code: the check makes the cats in front of the door. Half a sim-minute after an animal has nothing to do, `Sim.RunIdleLogic` sends her 2 to 4 m away when she stands in the way. That is the game, not a fix of ours. It fits the 2938.2.
- **Against a walk that simply ran to its end:** the goal must be at least 2 m from where the walk is planned. The spot in front of the door is 1219.9,49.8,1193.2 (from another check of the same run; the cats' own places were not printed). Minka ended 1.2 m from it, Mauzi 1.1 m. So the throw cut the walk short, or it was planned from another place, or something else set them down.
- Open: whether it is the walk that writes the real place.

No fix of ours and no rescue of the game was found behind it, and the game's stuck check cannot do it (see above). So `lostrescue` is still needed for whoever is lost without a walk under way. The check now waits for rest, and prints for each cat the place right before the throw and the first frame back: place, order, pose, walking. If the walk is not the cause, the rest does not help: the cats come back with the switch off, and the check fails again. The two places then tell a return to the old spot from a walk or a reset to the door.

Not tested: the far-away places other than by the rule itself, the one look after a load, a horse, and a real lift.

## A horse on the porch (found in the same run, not built)

In `bigstep-force` (docs/12784) a horse set in the yard stood on the porch moments later, and every walk from there failed: no horse may use the steps.

- **Why, most likely:** the same walk as above. The check makes its animals at `Lot.EntryPoint`, the spot in front of the front door, here on the porch, and moves them to the yard later. In `smallways-force` the log has a horse in the yard whose `RouteAway` still has its middle on the porch. For the horse of `bigstep-force` itself no such line was written.
- **The game's own way is sound by the code:** a family that moves in is made at the same spot, but then reset, and the reset tests the place with a route of the Sim's own kind (`IsPointInLotSafelyRoutable`). A horse on a porch fails that test and is moved.
- **Gap for small animals:** the test plans for a grown animal (`CreateRouteAsAdult`). A kitten or puppy on a porch it cannot leave counts as safe.
- **Gap in `lostrescue`:** it starts from the same spot. When no good place is found from there, a horse stays on the porch and is still counted as back.

Proposal: `lostrescue` starts its search for horses from the edge of the yard, as `horsehomespot` does (docs/12785), and counts an animal as back only when the place passes the test; for a kitten or puppy a route of its own age is asked too. The checks that make animals should let them rest before they move them.

The kitten that was reset in the middle of `CatPee` is another case. She was a test kitten in a closed upper room of a far lot, with every planned walk ending at a locked door. The game's reset found no safe spot there and looked by the front door. Who asked for the reset is not in the log; the game's stuck check, which resets after three failed rounds, fits but is a guess.

## Run of 2 January 2027, multi-29f

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `lostrescue` | Two cats at no place are still there after 14 minutes | Both are back at the front door of their home after 3 to 4 minutes, can walk again, and nobody else was moved |

With two minutes of rest before they were lost, the cats did not come back without the fix. That fits the idea that a walk begun earlier had carried them back in the run before.
