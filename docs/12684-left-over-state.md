# 12684. State left over from the last world, and one affair counted several times (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2397a). Source `mods/ts3fixes/src/LeftOvers22.cs` (checks: `LeftOvers22Checks.cs`). No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `stereorank` | on | 122370-122372: dead ranking alarms found when a world is left or loaded, or loads with a lot where no stereo leads (off) / repaired (on) / errors. One case can count at both moments |
| `allergytrip` | on | 122380-122382: loads with a listener that hears nothing (off) / registered again (on) / errors |
| `gardencount` | on | 122390-122392: worlds left with a count kept (off) / count cleared (on) / errors |
| `onescandal` | on | 122400-122402: repeated draws (off) / reports left out (on) / errors |

## What happens

- **Stereos** (`Stereo.InternalOnSetLotCurrent`). A stereo that changes lots puts the lot on `mLotsToRank` and sets one alarm, if `mLotChangeAlarm` is not set. Only the alarm's own `RankStereosInLot` clears that static. The alarm is due at once, but no alarm rings while the clock is paused. Leaving the world from Buy mode or Edit Town drops all alarms, and the static keeps the number of one that is gone. From then on no stereo is ranked until the game is restarted: a new one keeps the rank `int.MaxValue`, does not drive the wall speakers (`WallMountedSpeaker` looks for rank 0), and does not take over from a worse one.
- **Allergies and colds** (`HealthManager.Startup`). One listener for "a Sim went in or out" is registered when the static for it is empty. A trip makes a new event tracker without any listener, and the static is only cleared on the way through the main menu. So after a trip nothing calls `UpdateInsideOutside`: nobody gets the spring allergy from being outdoors, and a cold or an allergy haze is no longer shorter indoors and longer outdoors.
- **Gardening townspeople** (`Sim.NumSimsDoingGardening`). The count is taken anew when the last one is more than 30 minutes old by the clock. The time of the last count stays when a world is left. In a save with an earlier clock it lies ahead, and the old number is used until the clock has passed it. Autonomy scores gardening 0 when enough Sims garden already.
- **The cheating scandal** (`CelebrityManager.OnSimCommittedDisgracefulAction`). `SocialComponent.SendCheatingEvents` tells of both Sims. A WooHoo in a bed calls it from both Sims' actions and a third time in `RunPostWhoohooInternal`; shower, hot tub, leaf pile, outhouse and elevator do the same. A kiss, making out and the vibrating bed call it from both actions. A cuddle on a bed is reported three times: once by `StartBedCuddleA` and once by each of the two `CuddleRelaxing` actions it makes. After an accepted kiss, making out, the vibrating bed, or a WooHoo that finds no privacy, `DoResume` puts the same two cuddle actions back, and both report once more. Each report is a new draw unless an earlier one was won. With the shipped chance of 40 % (draws and chance of a scandal): a WooHoo out of a cuddle or not 3, 78 %; starting a cuddle on a bed 3, 78 %; one kiss in it with the resumed cuddle 4, 87 %; the cuddle with one kiss 7, 97 %.

## The fix

- `stereorank`: when a world is left, the list and the alarm number go back to their first values, so the game sets its alarm again. Objects that go while the world closes may set the number once more, so after a load a number without an alarm is cleared too, and the lots with an unranked stereo are ranked by the game's own alarm. The same step ranks a lot that has stereos but none with rank 0: a lot saved while paused right after its best stereo was sold, where the game itself queues nothing on load.
- `allergytrip`: after a load, when the tracker does not know the listener, the same listener is registered again. It is static code and holds nothing of the old world. `HealthManager.Startup` is not hooked, so `simalarmstale` (docs/2410) is not touched.
- `gardencount`: when a world is left, the time and the count go back to 0. A step of its own beside `cooldownquit` (docs/2132).
- `onescandal`: the first report of an act draws as before, won or lost. A further report is left out when it is about the same two Sims in the very same actions as at the first report. The last 32 acts are remembered (in memory only), also while their actions are interrupted, so a cuddle that goes on after a kiss is known again. The cuddle that follows an accepted `StartBedCuddleA` of the same two Sims belongs to that start. The next kiss, WooHoo or cuddle is a new action and draws again: a cuddle on a bed with one kiss has two draws (64 %). Inside a rabbit hole nothing is changed: one visit can hold several acts there, and each is reported once. It works with `cuddlecheatorder` (docs/11301), which decides earlier whether there is a report at all.

## Not covered

- Scandals other than cheating.
- An elevator, a shower or any other place where one of the two Sims has left the action before the last report: that report draws again, as in the unchanged game.
- A cuddle that was running when the game was saved: after the load its next report draws once more, because the acts are not saved.
- The same kind of listener is kept for mosquitoes (`InsectSpawnerMosquito.sFireLitListener`) and for gnomes at a wedding (`MagicGnome.sSimsGotMarriedListener`). Not touched here.

## Test

`stereorank-force`, `allergytrip-force`, `gardencount-force` and `onescandal-force`. No world is left. What the game drops when it leaves one (the alarm, the listener) is dropped by hand, then the quit or load step is called, then the game's own next step: a stereo is placed, `HealthManager.Startup` runs and a Sim's "went in or out" is sent, the count is asked for. For the scandal the three reports are sent in the game's order with two test actions. The first draw is made a sure loss and the later ones sure wins, so the result does not depend on luck. A second step does the same for a cuddle on a bed: the start, the cuddle, a kiss, the same cuddle again, then a new kiss and a new cuddle. The `stereorank` check also gives the stereos of the lot the ranks a sale leaves (no 0) and runs the load step. How many reports one real act sends is read from the code, not measured.

## Result (2027-01-01, run solo-2397a)

Sunset Valley, simler90's core installed.

| Switch | Case | Off | On |
|---|---|---|---|
| `stereorank` | The step of leaving the world, the step of a load, and a stereo that is sold | No stereo has a rank again in any of the three | A stereo has a rank in all three |
| `allergytrip` | The game notices a Sim going in or out, after the step of a trip and the next load step | No | Yes, registered once |
| `gardencount` | Gardeners counted too many in the next save | 50 | 0 |
| `onescandal` | One act whose first draw is lost | Drawn again, a scandal for both | Not drawn again, none; the next act draws again |

Forced: the steps of leaving and loading were called, no real trip was made. Not seen in a natural run.
