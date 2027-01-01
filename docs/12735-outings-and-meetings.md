# 12735. Nobody at the horse show, a dog walk across town, and two meetings that fail (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-10c). Sources `mods/ts3fixes/src/Outings.cs` and `OutingsChecks.cs`; `horsereach` is fed and asked from `ObjFailMemo.cs`. No tuning file changes, nothing new in a save. Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `horseshowvisit` | on | 124280-124282: Equestrian Centers that start without the offer (off) / offers made (on) / errors |
| `dogwalkfar` | on | 124290-124292: far trips turned into a dog walk (off) / left as a trip (on) / errors / 124293: ways of such trips planned with a car again (on) |
| `wolfjig` | on | 124300-124302: meeting spots left where there is no room (off) / moved to the free place (on) / errors |
| `horsereach` | on | 124310-124312: choices of a person the horse has just failed to reach, let through (off) / left out (on) / errors |

## What happens

- **Nobody visits the Equestrian Center** (Pets). It holds a competition every evening, and on Saturday and Sunday afternoon. The game's venue table wants two visitors then, six when the player's Sim is there. A townsperson chooses a public place only from the offers in its list (`MetaAds`). The theatre makes that offer when it starts (`AutonomouslyAttendShow`); `EquestrianCenter.OnStartupRabbitHole` does not.
- **A dog walk across town** (Pets). `VisitCommunityLot.Run` turns one in four trips of a townsperson with a dog to a park, beach, pool or dog park into `GoForWalkWithDog`. That walk never uses a car, and nothing looks at the distance. In one log two people were on such a walk for more than five hours, hungry and tired. The normal trip is not always a drive either: the game draws whether the car is allowed (`ChanceOfGoingToCommunityLotByCar`, 50), and a lot without a front door, as most parks are, is then walked to.
- **Two werewolves who practise fighting** (Supernatural). `PracticeFight.Run` tests the place where the first one stands. When there is no room for two it searches a better one, finds it, and leaves the meeting spot where it was. The magic duel, which has the same lines, does move it.
- **A horse and a person on a porch** (Pets). Horses may use no stairs (`Stairs.IsAllowedThrough`). No test asks for that before a horse chooses a person for a talk, a nuzzle or to follow. It fails, and chooses the same person again. In a talk the person is asked to wait before the horse's way is planned.

## The fix

- `horseshowvisit`: the building gets the same offer as the theatre, once at every start, after a load as well. It is never there twice. The number of visitors and the time come from the game's own table. The offer's tuning exists for `ShowVenue`, and so for the Equestrian Center too. `EquestrianCenter.IsOpenAt`, which only `IsShowing` asks for that table, stays true until the end of the competition, two hours longer than the doors are open. It now answers like the game's own `IsShowHappening`, so nobody sets out when the doors are closed. (`IsShowing` itself is not hooked: the game calls it by reflection.)
- `dogwalkfar`: `GoForWalkWithDog.ActorCanWalkTarget` says no when the Sim is not played, the trip is the Sim's own idea and the lot is more than 300 m away in a straight line. The game then goes on with the trip, with the dog along. For every such trip (unplayed, own idea, more than 300 m, a dog along) the way may use a car again when the game's draw had switched it off (`Lot.PlanToLotEx`), if the Sim may use one at all. Whether a car is then the best way is the game's choice, as always.
- `wolfjig`: after the search the meeting spot is put on the place that was found, as `MagicWand` does.
- `horsereach`: when a horse's way to a person fails, that person is left out of its own choices for half an hour. It ends earlier when the person goes to another floor, room or lot or more than 10 m away, or when a way right to the person works. An order, a pushed action and every choice of a person stay as they are. At most 64 pairs are kept, as numbers, and none after a load.

## What a visit to the competition is

Read from the code to its end: the visitor talks outside for about 20 minutes, goes in at the door by the same steps as at the theatre, stays half an hour to two hours and comes out. It costs nothing (only `AttendShow`, the player's order, takes money). A family Sim goes on his own only with free will on the highest setting, as at the theatre. Who sets out just before the doors close may still arrive late and then goes in anyway; the theatre does the same.

## Not covered

- Equestrian Centers inside a combined building: the game asks only the combined building itself for offers.
- The dog walk is not shortened when the player orders it.
- Far trips without a dog keep the game's draw for the car.
- The failed practice fights found in logs were mostly the partner's way through a locked door. `wolfjig` does not change that.
- A horse still makes the first try.

## Test

`horseshowvisit-force`, `dogwalkfar-force`, `wolfjig-force` and `horsereach-force`. The Sims are made for the test in an unplayed family and taken away again. The Equestrian Center is made outside the world, its script on another model: its start, the offer and the wish of a townsperson to come are the game's own, but nobody walks there in the test. Whether she would come with the offer is asked in both arms, so that the missing offer is the cause. The dog test looks at the way being planned with a car allowed, not at the drive. The way in is read from the code, not seen.

## Result (2027-01-01, run multi-09a, multi-09b and multi-10c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `horseshowvisit` | A competition at the riding centre makes no offer. A townsperson never wants to come, although with an offer she would, even after the doors have closed | One offer after each start. She wants to come during the competition, not before it and not after the doors have closed |
| `dogwalkfar` | A townsperson with a dog sets out to a park 421 m away on foot | That trip stays a trip with the dog along and a car allowed. A park 168 m away is still walked to |
| `wolfjig` | Two werewolves are to practise fighting, and she stands in a narrow place: the meeting spot stays there, although the game has found a free one | The meeting spot is on the free place |
| `horsereach` | A horse that found no way to somebody chooses the same person again at once | It does not. It may still choose others, and her again once she has come back; orders and people are not affected |

Forced: the Sims were put into the situation by the test, and the game's own methods were called. Not shown: a whole fight to its end, and how often each case comes up in a normal game.
