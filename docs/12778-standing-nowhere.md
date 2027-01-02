# 12778. Standing nowhere (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Nowhere.cs`, check `NowhereChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `catjumpsafe` | on | 125660-125663: jumps whose speed cannot be worked out (off) / played the plain way (on) / errors / landings put right before the jump off |
| `lostrescue` | on | 125670-125673: Sims and animals at no place (off) / back at a real place (on) / errors / tried once more |
| `liftlanding` | on | 125680-125682: full landings (off) / set at the door (on) / errors |

(125664-125669, 125674-125679 and 125683-125689 are spare.)

## What was seen

In one long run a cat of another family stood at "NaN,NaN,NaN", a place that is no number. She was gone for about nine sim-hours. Every walk from there fails. **What brought her there is not known.** She was last seen at floor height, so most likely not on a chair. The first fix below closes one way to such a place that is in the code; nothing shows that it was hers.

## The cat's jump

`PetSurfaceComponent.PlayJumpAnimation` works out how fast a cat's jump onto or off a seat is played. The sum has the square root of a ratio: the height of the jump over the height in the animation. When the landing of a jump down is not lower than the seat, or the seat is not higher than the start, the ratio is zero or negative. The speed is then no number. The engine does the same sum again and adds the result to the cat's place.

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

`ElevatorPortalComponent.TeleportIfNecessary` looks for a free spot in the room of the landing and does not ask whether there is one. Without one the Sim is set to infinity. Now the Sim stands at the slot of the door, which the game hands in. This needs a landing with no free spot at all and was not seen in a run.

## Test

`catjumpsafe-force`, `lostrescue-force` and `liftlanding-force`, in Sunset Valley, with own cats, an own woman and own chairs, all taken away again.

- The cat jumps on and off an own seat three times with the game's orders: the landing left alone, made infinite, and set 5 cm above her. The last two are forced. The three jumps up and the first jump down must be left to the game: if the fix counts one of them, the check fails.
- A cat of the played family and a cat without a home are set to a place that is no number. Then only the clock runs. Nothing is called. Exactly two may be fetched, without an error or a second try. If the game takes a cat out of the town meanwhile, the answer is SETUP.
- The smallest free room of the home is filled with chairs until the game's own search finds nothing. Then the game's method for stepping out is called. There is no lift: the Sim is entered in the hidden extra place, for which the method asks nothing of the lift.

Not tested: the far-away places other than by the rule itself, the one look after a load, a horse, and a real lift.
