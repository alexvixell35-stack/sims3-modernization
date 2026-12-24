# 12276: games for several players: nobody drops off the list, holds up the others or ends their game

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/HomeGames.cs`, checks `HomeGamesChecks.cs`,
repros `ForceHomeGamesHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `consoletogether` | on | 115913 / 115914 / 115915 | two Sims who start the console almost together both stay on the list of players |
| `dartsaccuse` | on | 115916 / 115917 / 115918 | only a Sim who plays is accused over a rigged dartboard |
| `dartswalk` | on | 115919 / 115920 / 115921 | a thrower who is cancelled or blocked on his walk leaves alone, and at once when cancelled |
| `dartstie` | on | 115922 / 115923 / 115924 | a tie at darts counts as a game for every player |
| `horseshoewalk` | on | 115925 / 115926 / 115927 | the same walk at the horseshoe court |

115928-115942 are spare.

## consoletogether

- Cause: every Sim who finds the TV off (or on another channel) presses the remote. `SwitchToVideoGameChannel` empties
  `mSimsPlayingVideoGameSystem` and adds only the one who pressed. With two starting almost together the second press throws the first off.
- Then: the second one stops, the list is empty, he turns the TV off, and turning off cancels everybody who uses it.
- Fix: when others on the list are playing on this TV and the game channel runs, the second press does nothing. EA's own Run adds the
  Sim right afterwards, with its limit of four and the credit for playing together (which the second press skipped too).
- If the channel was changed in between, EA's press runs and the others are put back on the list.
- Nothing is repaired in a running game: a Sim who is off the list already comes back when he starts anew.

## dartsaccuse

- Cause: `CheatingSim` stays set for good after the upgrade. `CheatingHasOccurred` is set when the rigger throws and cleared by a new
  game, but nothing reads it. `DoFinishGame` asks only for `CheatingSim`.
- Fix: the rigger is hidden from that one call unless he is in the game now and has thrown in it. The board stays rigged.
- Both conditions are needed: `CheatingHasOccurred` is not cleared when a single player who is left over is joined by a new one.
- A rigger who throws and leaves before the end is not accused.

## dartswalk

- Cause: `RouteAndCleanBoard` plans once and follows the same failed plan three times; `RouteToThrow` plans anew. Both pause three Sim
  minutes after each failure and never look for a cancel. Then `DoFinishGame(false)` ends the game for everybody.
- During the throws EA does it right: the one who breaks off quits and the next one gets his turn.
- Fix, cancelled: the walk ends with the Sim's own exit reason, and he leaves as he would during the throws, by the same two calls of EA.
- Fix, blocked: EA's three tries with three minutes each stay as they are, but each try plans anew. If none works he leaves alone.
- A failed first try leaves the exit reason "route failed" behind. EA's throwing loop asks for any exit reason, so after a good second
  try the Sim would not throw and would be out. The reason is taken away once he has arrived.
- A Sim who plays alone: EA's own end.

## dartstie

- Cause: on a tie `DisplayScore` sends `kPlayDarts` inside the loop that shows the message, and the loop ends with the first household Sim.
- Fix: the event goes to the players after him as well. Win and loss send it to everybody already.

## horseshoewalk

- Same loop as in `RouteToThrow`: up to nine Sim minutes for a cancelled Sim, and no throw after a failed first try. Same fix.
- The game itself goes on without him in EA's code already.

## Decided and left as EA has it

- **Potty training that is broken off still fills the toddler's need.** `PottyTrain.Run` throws the result of its wait away and sets the
  need to the maximum, so order and cancel work as a shortcut. Decided 2026-12-23: it stays, no switch.

## The other games for several players

| Game | List lost when two start together | One missing player ends it for all |
|---|---|---|
| Shuffleboard | no, the list belongs to EA's use list | no: he quits, the next one is chosen; one try, no pause |
| Foosball | no, each place is taken after the walk | no; five tries without a pause, and it looks for a cancel |
| Bowling | no, list of Sims by id, the same Sim is added once | no, one try |
| Horseshoes | no, the Sim is on the list before he walks | no, but the pauses: `horseshoewalk` |
| Pool table | emptied only by its own reset | already read in an earlier pass, nothing found |
| Ping pong | two players, no list | - |
| Chess | already read in the pass that gave these leads | - |

Seen on the way, not built:

- `VideoGameSystemBase.PlayVideoGameSystem.Run` writes the chosen game into the shared `Singleton` definition: a second order from the
  console changes the first one's game while it waits.
- A Sim who stops at the console while another one has just found the TV on, but is not on the list yet, turns it off under him.
- `Dartboard.PushNextInteractionAfterPlay` takes the wrong Sim out when the next player cannot take his turn. Not followed to a real case.

## Overlap

- docs/data/mod-method-diff.csv lists neither `Dartboard` nor `HorseshoeCourt` nor `PlayVideoGameSystemOnTV`, so simler90's core mod
  does not replace the methods as far as that list shows.
- docs/516 (`deadrefsweep`) clears `CheatingSim` and players who are gone. `dartsaccuse` is about a living one.
- `horseshoesolo` (docs/960) works on the waiting players, not on the walk.

## Repros

`<switch>-force`, queues `force-<switch>-1223`.

- `consoletogether-force` (simulated, one command): an NPC is put on the list of players of a TV of the test, with his order counted as running; the
  second press is EA's own `SwitchToVideoGameChannel`, called for another NPC. No console, no order in the queue, nobody walks.
- `dartsaccuse-force`: two teams end a game at a rigged board out of the world. Control: with the rigger in the game they still feel cheated.
- `dartswalk-force`, `horseshoewalk-force` (simulated): EA's `RouteToThrow` / `RouteToStart` is called for an NPC who is cancelled, from a task
  of ours. There EA's `DoRoute` gives up at once, so nobody walks and only the tries and pauses are left. The time until the call comes back is
  taken; the line between the arms is six Sim minutes (a number of the test only; EA waits nine). For darts `DoFinishGame(false)` follows, as in
  EA's `Run`, with the order to throw counted as running: is the other player still in the game, and is it his turn?
- `dartstie-force`: a household Sim and an NPC end a game with equal points; the events are counted.
- The blocked half of `dartswalk` has no forced repro.
- Run of 2026-12-23: `dartsaccuse`, `dartstie` proven. `dartswalk` off BROKEN, on: the cancelled Sim was gone after 0.3 minutes, but the other one's game was read 45 s
  later and had ended by then. That was the test: the second Sim got his turn, and once he is alone a failed walk of his own ends the game
  rightly (likely, not logged). Reading the code gave no fault in the switch. Run r40-big01: neither order was taken (horseshoes: EA refuses
  in deep snow). Since 2026-12-24 both repros need no order; not run since.
- `consoletogether` had no order in its earlier runs. Since 2026-12-24 it needs none; not run since.
- Room for big objects and test Sims: agent file `FreeSpot.cs` (up to 40 places per lot, our number); moved Sims go back with op undo.
