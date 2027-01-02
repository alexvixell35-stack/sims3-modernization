# 12767. Two lanes, two wings: doors (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DoorLanes.cs`, checks in `DoorLanesChecks.cs`. No tuning file changes, nothing new in a save. Three faults of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `bothwings` | on | 125340-125343: horses that went through with one wing shut (off) / other wing opened (on) / errors / other wing closed again |
| `horsepush` | on | 125350-125352: lane checks with an idle Sim at the horse's own end whom nobody asks (off) / asked (on) / errors |
| `freelane` | on | 125360-125364: plans through the other lane that failed (off) / walks moved to the free lane (on) / errors / the lane was the planned one, nothing to plan (on) / no plain way through or its end taken, other plans not made (on) |

## What happens

**A horse walks through a shut wing** (Pets). A lane of a two-wing door opens one wing (`Door.DoorPortalComponent.OnLaneLocked`). A horse's lane ends lie where the wings meet, so half of it passes through the wing that stays shut.

**A horse walks through an idle Sim** (Pets). `DoAdditionalLaneChecks` tests the ends of the lane where a horse stands, but looks for Sims to ask aside within 0.5 m of the ends where a person stands. An idle Sim on the horse's end is not found, and the horse walks through them. `NonAnimatedDoor` has the same code.

**The free lane is not used.** When the planned lane of a door or arch is taken, the game gives the Sim the other one. `PortalRouteThroughAction.DoPortal` then plans three pieces: to the lane, through it, and on. They are used only when all three succeed. Where there is a wall, the piece through the opening never can: the way leads through the door's portal, a portal splits a route in two, and the plan is asked for one piece only. So the Sim keeps the free lane and walks in the taken one, through whoever comes the other way. In one long test run this failed 134 times in about 21 minutes. Some of those were openings with one lane, where nothing is lost.

## The fix

- `bothwings`: the other wing opens with the horse's and closes with the same delay. Barn doors and double gates only, and only when the animal's lane end, as measured, lies between the wings; a led horse counts too. People, dogs and doors with one wing are left alone. The door's saved use count is put back at once, so nothing has to be balanced after a reset, a walk given up, a lost door, a save and load, or the switch turned off on the way. Who needs which wing is noted in memory only; without the note the wing is closed all the same. The side a wing was opened to is kept while it stands open: a person who comes the other way, or who opened it first, does not make it jump to the other side before it closes.
- `horsepush`: the Sims at the animal's own ends are asked first, by the game's own push with its own distances and waiting. It asks only Sims who have nothing to do or whose order may be interrupted for it. If something else blocks the lane, nobody is asked, as before.
- `freelane`: the piece through the opening is planned as a straight line: walls do not count for it and the door's own portal is not used. It is taken only if it is one piece and not a way round. It comes first and in place of the game's own plan for that piece; when it fails, the other two plans are not made and the Sim walks as before (one plan instead of three). When the lane given is the planned one, nothing is planned at all. The lane, the lock of the door and all tests after the plans are the game's.

Not known until the run in game: whether the straight plan holds in the engine. If it does not, `freelane` only saves two of the three useless plans; the counters 125361 and 125364 and the check tell which.

Not covered: people still open one wing each.

## Test

`bothwings-force`, `horsepush-force` and `freelane-force`, Sunset Valley. The first two put a barn door without a wall on free ground of a community lot and make the call every walker makes at a door. `freelane` uses a real opening with two lanes in a wall, on the home lot or a community lot: one test Sim holds the planned lane, the other really walks through. `bothwings` also lets a horse and a person use the door together, from opposite sides, and reads the side noted for the wing; the barn door always swings the same way, so how a double gate looks when it closes is not seen there.
