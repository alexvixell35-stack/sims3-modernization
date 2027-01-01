# 12695. A boat left behind, a prank blamed on the victim, and free will off (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2410a, solo-2410b). Source `mods/ts3fixes/src/LeftBoat.cs` (checks: `LeftBoatChecks.cs`). No tuning file changes, nothing new in a save.
Two bugs of the game, and a repair of our own fix `bathroomwait`. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `moveboat` | on | 122810-122812: boats left behind (off) / taken along (on) / errors |
| `prankside` | on | 122820-122822: wrong Sim called rude (off) / put right (on) / errors |
| `bathroomwait` (repair) | on | 122840-122842: always 0 / times no Sim was sent because free will is off / passes of `bathroomwait` that failed (`showerpee` and `facilitychain` count their own errors) |

## What happens

- **Moving to another town** (`HouseholdContents.CreateInventories`). Before the export the game puts each Sim's reserved car into the Sim's pocket. It never asks for the reserved boat. `Boat.MakeSimExitAndParkBoatIfPossible` helps only a Sim who sits in the boat, and `PackFurniture` takes only what is on the home lot. So a boat moored at a port or a beach is gone, and no money comes for it.
- **A prank at work that goes wrong** (Business career, `PlayPrankOnCoworker.PerformPrank`). `UpdateSTCFromOutsideConversation` wants the Sim who did it first, then the one who thinks so. This call has them the other way round. For Insulting, Creepy, Awkward and Boring the relationship panel then shows the victim as the rude one, and only the victim can apologize. After an insult the game also sends its event for it with the victim as the one who insulted, and the townspeople's gossip (`Notifications.OnInsulting`) is made from that event. Steamed and Funny belong to both, so nothing wrong shows there.

## The fix

- `moveboat`: only while the played family moves to another town (`GameStates.IsMovingWorlds`), before the export. First the reserved boats, then the preferred ones. A boat comes along when the family's home owns it, it is out in the world, empty, and not on the home lot. It goes into its Sim's pocket with the game's own `Park`, and the reservation ends, as for the car. A trip and the library use the same method of the game and stay as they were. Taxi boats and boats made for townies are left alone.
  - Nothing is undone when the export fails. The game leaves the town in that case too, so there is no way back to put the boat to.
- `prankside`: while the game's prank runs, its own call (`Relationship.UpdateSTCFromOutsideConversation`) gets the two Sims in the right order, for these four results only. The relationship, the event and the gossip then all name the prankster, and the strength is the game's own (50). Steamed and Funny stay as they are. A prank that is refused because the same victim had one the day before makes no such call, so nothing changes.

Not covered: which boat a Sim prefers is not written in the export, so the choice has to be made again in the new town. A boat with somebody in it, and a boat that is neither reserved nor preferred by anyone, stay behind.

## Repair: `bathroomwait` and free will

`bathroomwait` sends a Sim of the played family to the toilet, or to a shower, when one frees. It never asked whether free will is on. With free will at the lowest setting, or off for the selected Sim, a Sim still walked off by himself. Now `AutonomyRestrictions.IsAutoSolveEnabled` is asked first, the game's own question. It also says no for a Sim who is at work on the home lot (a doctor's vaccinations, a singagram) and for one whose autonomy is held, for example by the Dazed moodlet. `bathroomwait` leaves those alone too, as the game does; if he was already waiting, the log says "at work or autonomy held", and 122841 does not count them. Orders of the player were never touched and are not now. (1 Jan 2027, not yet run in game)

Our other fixes in main that can start something for a played Sim:

| Fix | Free will off |
|---|---|
| `showerpee` (a shower in place of an accident) | did not ask, repaired: the game's accident stays |
| `facilitychain` (toilet, then shower in one visit; off by default) | did not ask, repaired |
| `facilityplan` (a better place in line) | only moves an action that runs already |
| `fridgelinefill` (washes hands while waiting at the fridge) | did not ask, left: part of the order to get food |
| `sinkfree` (the plate to another sink) | part of the same clean-up |
| `pregreveal`, pushing aside (`PushWait604.cs`) | the game does these without free will too |
| `nextplan`, `queuewake` | ask already; the action comes from the game's own free will |

`showerpee` and `facilitychain` ask only for the two settings. A Sim at work on a lot may still take the shower or go on to it.

## Looked at and left out: the imaginary friend on a birthday

`ImaginaryDoll.OnOwnerAgeUpDelegate` orders the living friend to grow up with the owner. The order is always refused: the data allows the action only to free will, and the order says it is not free will. But the friend is no played Sim, is greeted on the home lot, and the same action is the best one for the friend's free will at the next choice. So the friend grows up when the running activity ends. Read from code, the delay was not measured. No fix.

## Test

`moveboat-force` and `prankside-force`, each in one command. `moveboat` runs the game's export as far as the pockets three times: no move, a move with somebody in the boat, and a move. No world is left. `prankside` makes two test Sims and plays the game's prank until the result is an insult, and listens to the game's event of it. `bathroomwait-force`, new word `freewill`: all toilets and showers in use, then free, with free will lowest, off for the selected Sim, and on. Its line carries the counters, read inside the same call.

## Result (2027-01-01, runs solo-2410a and solo-2410b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `moveboat` | The family moves to another town, its empty boat is moored elsewhere | The boat stays behind | It is in the Sim's pocket, the mooring is free |
| `moveboat` | No move | The boat stays where it is | The same |
| `moveboat` | Somebody sits in the boat | It stays | The same |
| `prankside` | A prank at work ends as an insult | The victim seems rude, is told as the one who insulted and can apologize | The prankster, in all three |
| `bathroomwait` (repaired) | Free will lowest, or off for the selected Sim, a full bladder | Not run | Nobody is sent to the toilet |
| `showershare` (repaired) | Free will lowest, a full bladder | Not run | Nobody is sent to the shower |
| Both | Free will on | Not run | The Sim waits, and is sent when one is free |

Forced: the game's own export and prank were called by the test. Not seen in a natural run.
