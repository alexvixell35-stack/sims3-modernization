# 12609. Objects that stay taken after a broken-off action (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2279d). Source `mods/ts3fixes/src/MarkerLeft.cs`, check in `MarkerLeftChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `markerleft` | on | 120936-120938 |

Some objects have a mark of their own beside the use list. An action sets it in `Run` and takes it off at the end of `Run`. When the Sim is reset in between, `Run` never gets there; EA runs only `Cleanup`, and these actions do not take the mark off there. A search over all actions (347 places where a state is set and put back only in `Run`) left these eight:

| Object | Action | Mark | What stays |
|---|---|---|---|
| `Door` | `ChangeDoorbellSound` | `IsUpgrading` | `DoorPortalComponent.IsFullyBlocked` is true for every Sim |
| `PhotoBooth` | `TakePhoto` | `LockDoor` | nobody gets an action there |
| `SkeeBall` | `PlaySkeeBall` | `SimPlayingSkeeBall` | nobody can play |
| `PicnicBasket` | `CleanUp` | `BeingCleaned` | no eating, no cleaning up |
| `FirePit` | `PutAway` | `BeingCleaned` | its actions are gone |
| `SnackBowl` | `CleanUp` | `mIsRemoving` | cannot be cleaned up |
| `Sprinkler` | `UpgradeMakeAutoWater`, `Tinker` | `IsBeingUpgraded` | cannot be turned on, played in or upgraded |
| `Whiteboard` | `GivePresentation` | `PresentationInProgress` | the audience does not leave by itself, others are offered to watch |

Six of the eight clear the mark in their own `DoReset`. That helps only when the object is reset as well. `Sim.DoReset` does that for the object of the current action when the Sim is on its use list, and most of these actions set the mark before `StandardEntry`, on the way there. `Door` and `Whiteboard` do not clear it at all. `SkeeBall.PlaySkeeBall` also leaves without a reset: when the wait in line fails, it returns with the mark on. None of the fields is marked as not saved, so the mark goes into the save [inferred, no save was looked at].

Fix: `InteractionQueue.CleanupInteraction` is what EA calls when an action ends, is cancelled or is reset. After it, for the actions of the table, a mark that is still on is taken off, unless another Sim is at such an action on the same object. At every world load the same is done once for the objects of the town, for saves that have a leftover. A whiteboard is not in that round, because a lecture sets the same mark without an action of a Sim.

Looked at and left alone: `Gameflow.DisableSave` (EA drops a lock whose action is gone by itself), `TrainSet`, `SwingSet`, `JuiceKeg`, `Miner`, `MoodLamp`, `AcademicBusinessPlanner` (set while in use, and their reset clears it), `InventionWorkbench.mIsMakingFrankensim` (means an unfinished work, on purpose), `Sink.mSimUsingSink` (overwritten by the next user).

## Result (2026-12-29, run solo-2279d)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error.

| | Off | On |
|---|---|---|
| mark still on after the broken-off action | 8 of 8 objects | 0 of 8 |
| mark still on while another Sim is at the object | 8 of 8 | 8 of 8 |
| old marks left after the pass at world load | 6 of 6 | 0 of 6 |

Real: EA's `CleanupInteraction` and EA's own actions, a placed door, photo booth, skee ball machine, picnic basket, fire pit and sprinkler. The snack bowl and perhaps the whiteboard were new objects outside the world. Set by hand: the mark, and the end of the action; no Sim walked. The pass at world load was called directly on the six placed objects; no save with an old mark was loaded.
