# 12674. Four orders that go nowhere (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2385a and solo-2385c). Sources `mods/ts3fixes/src/Chores17.cs` and `Chores17Checks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `roommatefix` | on | 121820-121822: rounds that may be lost (off) / rounds done here (on) / errors |
| `gravepick` | on | 121830-121832: graves with a waiting order (off) / orders taken back first (on) / errors |
| `casequestion` | on | 121840-121842: menu entries on the wrong Sim (off) / taken out (on) / errors |
| `spinwith` | on | 121850-121852: offered without a partner (off) / greyed out (on) / errors |

## What happens

- **A roommate asked to fix the broken things** (`RoommateManager.FixObjectsOnLot.Loop`). Each round draws one broken object of the lot and runs the repair whose definition carries the mark `IRepairingInteractionDefinition`. Thirteen repairs do not carry it: dishwasher (there it sits on the action class), all-in-one bathroom, hot tub, wall speaker, fortune cookie maker, nectar maker, teleporter, dance sphere, time machine, vending machine, both tattoo chairs and the helm of a houseboat. Such a round does nothing, and the job does not end. When only these are broken, the roommate stands there for four hours.
- **Pick up a grave** (`Urnstone.PickUpGrave.Run`). The game walks the grave's list of Sims with an order for it and takes these orders back. An order that has not begun, first in the Sim's queue or further back, leaves that same list, so the walk ends in an error and the grave stays. The second click works. The reaper's `AddGraveToRandomMausoleum` has the same walk: there the grave has faded out already and stays on the lot, unseen.
- **Beat Up / Bribe for information** (`BeatUpSimForInformation`, `BribeSimForInformation`, `AddInteractions`). While the Sim of a case is out of the world, the case has no target object, only the Sim's description. Both take "no object" for "anyone will do". The money is paid or the fight fought, and the case does not move. The third action of this kind, `DeliverOpportunity`, looks at both.
- **Spin With** (`SkatingRink.SpinWith`). The test counts the skaters. The list to choose from leaves out occult Sims, ghosts and those still putting their skates on, so it can be empty.

## The fix

- `roommatefix`: when a broken object without the mark is there, the draw is made among those the Sim can repair, with the game's own test for the ones added here. When none is left, the job ends. If all broken things carry the mark, the game's own round runs. After a shock the roommate leaves the added electrical objects alone until the moodlet is gone, as a second shock kills.
- `gravepick`: the waiting orders are taken back over a copy of the list first, then the game's code runs. Without a mausoleum in town the reaper's step does nothing, as before.
- `casequestion`: entries for a case whose Sim is away are taken out again. Cases that are open to any Sim stay as they are.
- `spinwith`: with nobody to choose the entry is grey and shows the game's text that another Sim is needed.

Not covered: as in the game, the roommate's job ends when the way to an object is blocked or the object is in use. A mourner who has begun is stopped by the game itself, that worked before. Graves already left behind unseen in a save are not brought to the mausoleum.

## Test

`roommatefix-force`, `gravepick-force`, `casequestion-force` and `spinwith-force`, with test Sims that are taken away again. The first gives the real job and waits for its end. The other three run the game's own code in one step. In `casequestion` the case and the private eye trait, in `spinwith` the two skaters are set up for that step only.

## Result (2027-01-01, runs solo-2385a and solo-2385c)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `roommatefix` | Only the dishwasher is broken | She stands there for half an hour | She repairs it. The test Sim has no home, so the game sends her away after the job |
| `gravepick` | A mourner's order is first or second in the queue | InvalidOperationException, the grave stays | The grave is in the pocket |
| `gravepick` | The reaper sends a grave to the mausoleum | InvalidOperationException, not there | There |
| `casequestion` | The Sim of the case has left the world | Beat Up and Bribe are offered on another Sim | Not offered. On the right Sim in town they are offered in both arms |
| `spinwith` | The only other skater still puts her skates on | Offered, nobody to choose | Greyed out with the game's text. Offered in both arms once she skates |

Forced. The roommate's job is given to a test Sim, not to a real roommate, and only the dishwasher was tried. The hot tub and the others go the same way in the code. Not seen in a natural run.
