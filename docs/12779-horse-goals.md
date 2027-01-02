# 12779. Horses get goals they can reach (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29b, Sunset Valley). `horsenapspot-force` and `ridetothedoor-force` passed, the tie-up at a hitching post was not proven. `horsesniff-force` did not pass (NOBUG); the fix and its check were repaired after it and PASSED the same day, both arms (run multi-29e). Source `mods/ts3fixes/src/HorseGoals.cs`, checks `HorseGoalsChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game (Pets). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ridetothedoor` | on | 125690-125693: trips to a place inside left to the game (off) / outdoor goals given (on) / errors / no way outside either (on) |
| `horsenapspot` | on | 125700-125702: naps at a place without a way (off) / naps on the spot instead (on) / errors |
| `horsesniff` | on | 125710-125712: ideas that failed at a thing without a way (off) / ideas where something was left out (on) / errors |

## What happens

- **A ride that ends at the start.** A Sim nobody plays gets on the horse to go to a venue that is open, or home. `VisitCommunityLot` and `GoHome` plan her way to a place inside the building. The horse gets the same point, and `GoHereWithHoldingInteraction` allows only the room of that point. A horse may not use the door, so its three tries fail, `RemoveFollower` takes the horse out and the rider with it, and the trip is over. The game often saves the outing with its second try, which ends at the edge of the lot. `VisitLot` has no such fault: it sends riders to the mailbox.
- **A nap that does not happen.** `HorseNap` goes to the favourite spot, or to where the horse's mother, mate or best friend sleeps. Nothing asks whether a way leads there. When the friend sleeps in the house, the horse gives the nap up.
- **A sniff at the pickup.** `HorseInvestigate` draws one thing within 20 m and walks to 2 m from its middle. No way leads there when the thing is hemmed in. The idea fails, and later the same thing may be drawn again. See "When the sniff fails".

## When the sniff fails

- Proven by log: on the ranch of the Fox family in Appaloosa Plains the idea failed again and again at one and the same parked pickup (`CarPickup2door`), about 40 times in the kept logs, for the foal and once for a grown horse, from several sides and from three other parts of the yard that the game counts as rooms of their own. The planner answered "no path to destination".
- Proven in the run of 2 January: at a pickup in an open yard it does not fail. The way was there and four ideas of four ended well. So "a parked car leaves no room" was wrong, and a car as such is no reason to leave it out.
- Proven by code: `RouteToObjectRadius` with 2 m tries only places on that one circle, in the room of the thing. Nothing wider is tried after that.
- Likely, not proven: why the ranch's pickup has no free place. Two such parts, probably fenced, begin some 2 to 4 m from its middle. The fixes log now describes the first five such things of a game ("horsesniff: no way for a horse"): how much of the circle lies in the room of the thing, and what stands within 4 m. That decides it.
- Not shown: a stall as the thing to sniff at. The log lines that name a box stall come from walks out through a stall's gate.

All three bugs were seen in logs of long test runs. The core mod used in the test game has the game's own code in all of them.

## The fix

- `ridetothedoor`, in `SimRoutingComponent.DoRouteWithFollowers`: an unplayed rider with an own horse in the trip, whose goal is in a room the horse has no way into, gets an outdoor goal before the trip begins: the mailbox with the game's distances for horses, else the lot's entry points. At the end she gets what the game orders riders who follow somebody: she ties the horse to the nearest hitching post of the lot with a free side the horse can get to, or dismounts when there is none. She goes in on foot when she wants something inside, as after a visit to a house. When no way leads to either place, the game's order stays as it is. A horse that can go in, through an open arch or into a barn, still does.
- `horsenapspot`, in `Sim.CreateJigAndRoute` for the nap only: a place without a way is dropped, and the game then takes the nearest free ground to where the horse stands, as it does when no place is offered. A friend who sleeps outside is still joined.
- `horsesniff`, in `HorseInvestigate.Run`: when the game has not named a thing, things in use are left out, and a way must lead to a place beside the thing drawn. Otherwise another is drawn, four draws at most. When nothing is left, the idea ends quietly. Until the run of 2 January all cars and stalls were left out. Now a car with room beside it may be drawn again, as in the unchanged game.

No player order is changed except one: a horse told to nap now naps, where it gave up before. Nobody is moved, no door or lock is passed.

## Together with other fixes

- `horsesleepspot` and `horsesleepspothh` (docs/2038, off by default) keep a bed from becoming a horse's favourite spot and clear such a spot. They do nothing about a friend who sleeps in the house. `horsenapspot` acts later, when the nap begins, and covers both. All can be on together, then it has less to do.
- `petnewbed` forgets a favourite spot on another lot before the nap begins. `horsenapspot` sees only what is left.
- `followveh` and `outwithouthorse` sit in the same method as `ridetothedoor`, in any order. `outwithouthorse` tries again without the horse when the horse cannot be mounted. Its second try has no horse in the list, so `ridetothedoor` leaves it alone.
- `freerein` keeps a ride going after a failed idea. With `horsesniff` fewer ideas fail.

Not covered: a rider who is already on the horse when she decides to go home alone (the game then uses another order), and naps for which the free ground itself is missing.

## Measured on the way: `petlonghome`

`petlonghome` refuses horses at some homes ("no safe spot"). The word `homes` of the check asks, for a dozen homes and those with horses first, whether the search finds a place for a horse from the front door and from the mailbox. Each question starts without the places the fix already knows of that lot, and those are put back afterwards. It is asked once a game, before the ride, while the horse stands free. It changes nothing. The line for each home is in the fixes log ("petlonghome start:").

## Test

`ridetothedoor-force`, `horsenapspot-force` and `horsesniff-force`, in Sunset Valley. Each makes its own Sims, gives the game's own order, reads its end and takes all away again. The `look` of `ridetothedoor-force` waits until a tie-up has ended and then says what became of it. The verdict is about the ride only: the tie-up at a hitching post is proven only when the log says "tie-up proven", and a venue without a post cannot show it.

`horsesniff-force` puts three pickups side by side, so that the middle one has no free place on the circle of 2 m. This stands for any hemmed-in car. It is not a copy of the ranch. The set-up asks for the way before and after the neighbours come, makes the gap smaller from 2.8 m to 2.2 m when needed, and says SETUP when a way is left. Off: an idea must fail at the middle pickup. On: it must be drawn and left out, and others must end well. A clear answer ends the wait at once (before: 600 s). Three good ideas there with the switch off also end it, as NOBUG.

The horse gets 14 ideas at most, or three for each thing the game draws from when there are more than four. With the switch off the game also draws things in use, and `horsesniff` does not. The first version of the check counted only the free things. In multi-29b it counted 2, but the pickup was drawn only 4 times in 16 ideas. Chance alone gives so few about once in 26 tests. Whether things in use took the other draws is a guess: the `force` line now gives both numbers and names what is not free, which decides it. At the speed of that run, 16 ideas took some two and a half minutes, so the wait of 360 s is enough.

`GoHome`, a sleeping friend, a stall and a ridden horse that sniffs are not tested.

## Second run (2027-01-02, multi-29e)

`horsesniff-force`, Sunset Valley, one pickup hemmed in by two others: off, an idea fails at that pickup (BROKEN); on, it is drawn and left out, no idea fails for lack of a way, and others end well (FIXED). Three pickups side by side are made by the test; the ranch of the long runs was not played again.
