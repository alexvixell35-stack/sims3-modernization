# 12734. Home spots, and two children who cannot get out (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-09a). Sources `mods/ts3fixes/src/HomeSpots.cs` and `HomeSpotsChecks.cs`. No tuning file changes, nothing new in a save.
The first two are faults of our own fixes, the last two are the game's. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `gohomeindoor` | on | 124240-124248: trips that ended in the garden (off) / indoors (on) / errors / a kept spot used again / searches / ms in them / no room behind the front door / no spot there / seen while it waited |
| `spotwait` | on | 124250-124255: trips refused for want of a check (off) / spots found after a wait (on) / errors / ticks waited / given up / seen while it waited |
| `burntchairout` | on | 124260-124264: burnt chairs and cribs in the way (off) / set right (on) / errors / children that may be taken out / burnt ones not offered |
| `storybedfree` | on | 124270-124274: children who would be let go (off) / let go (on) / errors / by an exit reason / by a reset |

## What happens

- **Home, but in the garden** (`gohome`, `GoHomeHook`). A townie whose trip home nobody can see is put down at home. The spot was searched from a random point outdoors. In three town runs of a week each, about 8 of 10 looks at a Sim we had brought home found them in the garden, often for hours. `StayHome` needs a room, so they cannot choose it there. The game's own trip (`Lot.PlanRouteIntoLot`) ends in the room behind the front door.
- **No check left is not a bad spot** (`SafeSpotLoop`). The check whether a spot can be left again is a full route plan, so the town may run one per tick. The second Sim of the same tick got no answer, and no answer was read as "bad spot". The next try finds the same spot and ends the search. Herds of wild horses were torn apart this way: one is placed, the next walks up to a kilometre.
- **A burnt high chair or crib.** `FeedToddlerInHighChair` and `PutChildInCrib` only look whether it is empty, so a child is put into a burnt one. Taking it out again (`Hold`) is refused while the search for an action runs: `InteractionDefinitionUtilities.CommonTests` turns down every burnt object. The same search looks for the way out when the player orders a diaper change.
- **A story without an end** (`Bed.Bed_BeReadToSleep`). Once in about 700 runs a child stayed in it for two days after the reader had gone. Every wait in it ends by itself but one: the last animation request (`StateMachineClient.RequestState`) looks at its time limit only when an event comes. Why none came is not known.

## The fix

- `gohomeindoor`: the search starts at the floor spot behind the front door and takes only a spot in that room, on that floor, at most 8 m away. It gets the same check as every other spot. Up to 8 good spots per house are kept for a day and used again when nobody stands there. No front door, no room, no free spot or no way out: the garden as before. Houseboats and apartments are left alone.
- Cost: the house is looked at once a day. A trip with a kept spot needs no search of the engine at all, the old way needed at least one. After a search without success no new one is made for that house for an hour; the kept spots stay in use. Counter 124245 has the time of all searches.
- `spotwait`: in the Sim's own task, and where it may sleep, the Sim waits a tick, the camera and household tests are asked again, then the search runs again. At most 10 ticks. The limit of one check per tick stays. The second search also sees who has been placed meanwhile.
- Who may be brought home unseen: the rules are the same. More trips succeed, though: a Sim who was refused only because the check of the tick was used up, or because the garden had no spot, is now brought home too and no longer walks. Who comes into view while he waits walks: `GoHomeHook` asks for a second spot after every "no" (`gohomespot2`), and that search now looks first whether he is still out of view.
- `burntchairout`: a burnt one no longer counts as empty. When `Hold` is refused only because of the burn, its test is asked once more with the burnt mark off; the mark is back before anything else can run. `CommonTests` is not touched, it is far too busy.
- `storybedfree`: every 10 sim-minutes. In the action for more than 60 minutes and for the last 30 without a reader (so at the earliest after a good hour, later when the reader left late): one line with the script stack goes to the log and the child gets an exit reason. Still there at the next look: a reset, as the game does with stuck Sims. At most three. A reset clears the child's waiting orders.

The released body of `SafeSpot` is kept as `SafeSpot_v037` (docs/1021).

Not covered: the cause of the endless story. Whether the high chair in the run that led to `burntchairout` was burnt is not proven. A bowl or bottle left on a high chair keeps others away in the same way (docs/4103 has the bowl).

## Test

`gohomeindoor-force` and `spotwait-force`: a test family gets an empty house out of view and is sent home with the game's own order. The first also asks for a second spot for a Sim in view, which must be refused. `burntchairout-force` asks the game's own tests for a whole and a burnt high chair and crib; it does not walk a Sim through the action. The chair and the crib it buys are taken away at the end. `storybedfree-force` holds a test child in the child's half of the story and moves the fix's clock back by 61 minutes, as the real hang cannot be made on purpose.

## Result (2027-01-01, run multi-09a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `gohomeindoor` | Two Sims sent home unseen from a far lot both stand in the garden | Both stand in the room behind the front door. 3 searches for a spot, 3 ms in all; one trip used the kept spot |
| `spotwait` | Five Sims sent home in the same moment: 3 of 5 are brought home, the others are refused because the check of the tick is used up | All 5 are brought home, with one tick of waiting |
| `burntchairout` | Burnt high chair and crib: a child can be put in, but not taken out | Taken out yes, put in no. Whole ones work both ways in both |
| `storybedfree` | The reader has gone, the child stays in the bedtime story | The child is asked to stop, then reset, and is free. With a reader, and right after she left, nothing happens |

Forced: the Sims were sent home with the game's own order. The child was held in the story on purpose and the 61 minutes were given by the fix's own clock. What causes the endless story in a real game is still not shown.
