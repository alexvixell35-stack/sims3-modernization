# 12779. Horses get goals they can reach (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HorseGoals.cs`, checks `HorseGoalsChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game (Pets). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ridetothedoor` | on | 125690-125693: trips to a place inside left to the game (off) / outdoor goals given (on) / errors / no way outside either (on) |
| `horsenapspot` | on | 125700-125702: naps at a place without a way (off) / naps on the spot instead (on) / errors |
| `horsesniff` | on | 125710-125712: ideas that failed at a car or stall (off) / ideas where something was left out (on) / errors |

## What happens

- **A ride that ends at the start.** A Sim nobody plays gets on the horse to go to a venue that is open, or home. `VisitCommunityLot` and `GoHome` plan her way to a place inside the building. The horse gets the same point, and `GoHereWithHoldingInteraction` allows only the room of that point. A horse may not use the door, so its three tries fail, `RemoveFollower` takes the horse out and the rider with it, and the trip is over. The game often saves the outing with its second try, which ends at the edge of the lot. `VisitLot` has no such fault: it sends riders to the mailbox.
- **A nap that does not happen.** `HorseNap` goes to the favourite spot, or to where the horse's mother, mate or best friend sleeps. Nothing asks whether a way leads there. When the friend sleeps in the house, the horse gives the nap up.
- **A sniff at the pickup.** `HorseInvestigate` draws one thing within 20 m and walks to 2 m from its middle. A parked car leaves no room there. The idea fails, and later the same car may be drawn again.

All three were seen in logs of long test runs. The core mod used in the test game has the game's own code in all of them.

## The fix

- `ridetothedoor`, in `SimRoutingComponent.DoRouteWithFollowers`: an unplayed rider with an own horse in the trip, whose goal is in a room the horse has no way into, gets an outdoor goal before the trip begins: the mailbox with the game's distances for horses, else the lot's entry points. At the end she gets what the game orders riders who follow somebody: she ties the horse to the nearest hitching post of the lot with a free side the horse can get to, or dismounts when there is none. She goes in on foot when she wants something inside, as after a visit to a house. When no way leads to either place, the game's order stays as it is. A horse that can go in, through an open arch or into a barn, still does.
- `horsenapspot`, in `Sim.CreateJigAndRoute` for the nap only: a place without a way is dropped, and the game then takes the nearest free ground to where the horse stands, as it does when no place is offered. A friend who sleeps outside is still joined.
- `horsesniff`, in `HorseInvestigate.Run`: when the game has not named a thing, cars, stalls and things in use are left out, and the thing drawn must have a free place beside it. Otherwise another is drawn, four draws at most. When nothing is left, the idea ends quietly.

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

`ridetothedoor-force`, `horsenapspot-force` and `horsesniff-force`, in Sunset Valley. Each makes its own Sims, gives the game's own order, reads its end and takes all away again. The `look` of `ridetothedoor-force` waits until a tie-up has ended and then says what became of it. The verdict is about the ride only: the tie-up at a hitching post is proven only when the log says "tie-up proven", and a venue without a post cannot show it. `GoHome`, a sleeping friend, a stall and a ridden horse that sniffs are not tested.
