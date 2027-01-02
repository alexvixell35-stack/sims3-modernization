# 12767. Two lanes: doors (2027-01-02)

Status: both PROVEN in game on 2 January 2027, Sunset Valley: `freelane` in runs multi-27b and multi-28a, `horsepush` in run multi-29c. Source `mods/ts3fixes/src/DoorLanes.cs`, checks in `DoorLanesChecks.cs`. No tuning file changes, nothing new in a save. Two faults of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `horsepush` | on | 125350-125352: lane checks with an idle Sim at the horse's own end whom nobody asks (off) / asked (on) / errors |
| `freelane` | on | 125360-125364: plans through the other lane that failed (off) / walks moved to the free lane (on) / errors / the lane was the planned one, nothing to plan (on) / no line could be laid or the lane's end is taken, other plans not made (on) |

Counters 125340-125349 are spare (a switch that was taken out).

## What happens

**An idle Sim on a horse's way is not asked aside** (Pets). `DoAdditionalLaneChecks` tests the ends of the lane where a horse stands, but looks for Sims to ask aside within 0.5 m of the ends where a person stands. At the barn doors a horse's ends are slots of their own (`RoutingSlot_Door%i_Horse_*`), 0.9 m (entry) and 1.2 m (0.4 m at one end of the 4x1 door) (exit) further out than a person's. An idle Sim there is not found and not asked. The horse gets the other lane when that one is free; only when the other lane is taken too can it walk through the Sim. `NonAnimatedDoor` has the same code.

**The free lane is not used.** When the planned lane of a door or arch is taken, the game gives the Sim the other one. `PortalRouteThroughAction.DoPortal` then plans three pieces: to the lane, through it, and on. They are used only when all three succeed. Where there is a wall, the piece through the opening never can: the way leads through the door's portal, a portal splits a route in two, and the plan is asked for one piece only. So the Sim keeps the free lane and walks in the taken one, through whoever comes the other way. In one long test run this failed 134 times in about 21 minutes. Some of those were openings with one lane, where nothing is lost.

## The fix

- `horsepush`: the Sims at the animal's own ends are asked first, by the game's own push with its own distances and waiting. It asks only Sims who have nothing to do or whose order may be interrupted for it. If something else blocks the lane, nobody is asked, as before.
- `freelane`: the piece through the opening is not planned but laid, as a straight line between the two ends of the lane the game has given (`InsertCustomPathAtIndex`, which the game uses itself at a gangway). The other two pieces are the game's plans. If one of them fails, the Sim walks as before. When the lane given is the planned one, nothing is planned at all. The lane, the lock of the door and all tests after the plans are the game's. A lane whose end is taken is left alone.

## Runs (2 Jan 2027)

First run:

- `freelane`: the engine refused the planned straight piece as well (walls not counted, the door's portal forbidden). In that form the switch only saved plans. The piece is laid now.
- `bothwings` is taken out. It opened the second wing of a barn door for a horse, on the belief that a horse walks where the wings meet. The door model says otherwise: the horse's slots of the 4x1 door lie in the middle of each wing (0.5 and 2.5 m), on the same line as a person's. The one wing the game opens is the right one. No other two-wing door or gate of the game has slots for a horse.
- `horsepush`: the door of the check had no lane ends of a horse, so the horse was sent to the person's end. The check now takes a new door for each place it tries and, where the game has laid no such ends for a door without a wall, lays them from the door's slots.

Runs multi-27b and multi-28a (Sunset Valley, a two-lane patio door on the home lot):

- `freelane` is proven. Off: the Sim holds the free lane and passes in the taken one. On: she holds the free lane and passes in it. She arrives in both.
- `horsepush` has no result. In multi-27b the check stopped with an error: the horse was made to wait from a task that is not her own. In multi-28a, switch off, the person was not asked aside and the horse got the other lane, but the control failed too: she did not step aside for the game's own push. So the run says nothing about the fix. The reason is not known; the best guess is that the game's plan for stepping aside found no goal at that place. In multi-29a the check found no place among 20: the last one had a step aside of 0.6 m, and the check asked for more than 0.7. The game goes 0.6 m at least, and the check counted a step only above 0.6, so in multi-28a she may have stepped aside unseen. The limit is 0.5 m now, measured from where she really stood; not yet run in game.
- Since then the check takes a place only when that plan, asked in the person's own task, finds a goal from both ends she is put on. The control prints whether she may be asked, what she is doing, her lot and room, the answer of the push, whether `BePushed` came into her queue, how and when its run ended, her exit reasons and how far she got. If she stays, the plan is asked once more and printed. The rules for the verdict are unchanged.

- `horsepush` is proven in run multi-29c. Off: the person on the horse's end stays. On: she steps 0.6 m aside. In both arms the game's own push moves her by 0.6 m, so the control works; that distance was the reason the earlier check saw nothing. The horse got a free lane in both arms, so a walk through her was not shown.

## Test

`horsepush-force` and `freelane-force`, Sunset Valley. The first puts a barn door without a wall on free ground of a community lot and makes the call every walker makes at a door. With the switch off it shows that she is not asked aside, not that the horse walks through her. `freelane` uses a real opening with two lanes in a wall, on the home lot or a community lot: one test Sim holds the planned lane, the other really walks through by an order of her own. The answer names the lane she holds, the lane she passes in and every part of her walk. When a walk does not get to the opening, the next opening is tried (up to three), but only after the Sim has left the old order.
