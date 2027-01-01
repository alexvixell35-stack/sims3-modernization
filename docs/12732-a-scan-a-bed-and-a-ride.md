# 12732. A scan, a bed and a ride that end wrongly (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a). Source `mods/ts3fixes/src/RestSpots.cs`, checks in `RestSpotsChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `scandone` | on | 124160-124162: Sims left waiting after a scan (off) / set free (on) / errors |
| `petnewbed` | on | 124170-124172: lie-downs and naps with a far spot still stored, of which the game uses it in 40 % (off) / spots forgotten (on) / errors |
| `freerein` | on | 124180-124182: free rein ended by a failed idea (off) / kept (on) / errors |

## What happens

- **Scan** (Into the Future, `Sim.RobotScan`): a Plumbot scans somebody of its own free will. The other Sim gets the order "Be Scanned", which waits in a loop until somebody ends it. The two orders are not linked. Both ways in which the scan can fail cancel that order by hand, the good end does not. So he stands there until the player gives an order or something more urgent comes, because free will does not start while an order is running. Out of view it ends after some hours.
- **Bed** (Pets, `PetManager.FavoriteSleepingSpotPosition`): a cat, dog or horse keeps the place on the ground where it likes to sleep. `PetSurfacePosture.LayDownHere` and `Sim.HorseNap` use it with a chance of 40 % when the animal is at home. Nothing asks whether the place is at home too, and neither a move nor a change of family clears it. So the animal sets out for the old house.
- **Free rein** (Pets, `Sim.GiveFreeRein`): while the rider gives free rein, each idea of the horse is linked to that order. When the idea succeeds, the cleanup tells the order `Finished`, and free rein goes on. When the idea fails (no way, object in use, nothing there), the same cleanup tells it `CanceledByScript`, and the player's order is gone. Found in eight orders: `HorseInvestigate`, `HorseDig`, `HorseGraze`, `HorseNicker`, `SaltLick.Lick`, `HayPile.EatHay`, and `DrinkWater` and `SplashAround` at the trough.

## The fix

- `scandone`: when the scan is cleaned up, which happens after every end and after a reset of the Plumbot, the order with the jig of this scan is ended as the game's failure ways do. Orders of other scans and everything else in the queue stay.
- `petnewbed`: right before the two readers, a place that is not on the home lot is forgotten. The animal then chooses as one without a favourite place. This also covers a home houseboat that has sailed away from the place, as far as the game's own question "which lot is here" knows the boat: when it does not even find the animal at home, nothing is changed.
- `freerein`: in `InteractionQueue.CleanupInteraction`, a failed idea of the horse is cut off from free rein, and the rider's loop hears `Finished`, as after a good idea. Only when neither horse nor rider was cancelled and the rider still sits on that horse. After each idea the rider's sync level is set to completed. The game leaves it at started, and at the next failed idea the fix would take that for a rider who has already joined, tell him `Finished` too early, and so end free rein itself. The next idea does not wait for the rider; it does not in the game's own code either.

Free rein still ends by the player, by dismounting, by the time limit of a rider who gave it by himself, by anything more urgent, when the player cancels the horse's idea, and when the rider himself cannot join the horse. When the horse gives up before the rider has joined, free rein goes on.

Not covered: pets with a favourite bed or basket (an object), which is not used from afar. When a stored place on a houseboat is still on the boat's lot but the furniture has changed, it stays.

## Test

`scandone-force`, `petnewbed-force` and `freerein-force`. Each makes its own Sims and animals in the family, without free will, and takes them away again.

## Result (2027-01-01, run multi-05a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `scandone` | 10 minutes after the scan the other Sim still waits to be scanned | The Sim is free. The order of another scan stays |
| `petnewbed` | The dog lies down and the horse naps at the old house | Both do it at home |
| `freerein` | The horse cannot reach what it wants to look at, and free rein is gone | Free rein goes on, and the rider stays on the horse |

Forced: the scan, the two lie-downs and the ride were really played in the game. The far sleeping spot was written in by the test instead of a real move.
