# 12671. A drink nobody took, a win that breaks off, and a picnic without a plate (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/Treats.cs` and one call in `PicnicCamera.cs`, checks in `TreatsChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `juicepaid` | on | 121720-121724: served without a glass (off) / not charged (on) / errors / trays with one glass left / waits that left the queue before the tray came |
| `breathend` | on | 121730-121732: turns that break off (off) / ended well (on) / errors |
| `picnicplate` | on | 121740-121742: no plate (off) / plate taken (on) / errors |

## juicepaid

The proprietor of a show venue (Showtime) walks up to each customer with a tray (`ShowStage.JuiceDelivery`). The tray action ends as soon as nobody waits any more, and it ends with "yes" for every reason. Then the money is taken and the Juiced moodlet given; for a treat the buyer pays, gets Big Spender, and the friendship changes. Nothing looks whether a glass is gone.

- **Order called off.** You click the wait away while it is still in the queue: paid all the same.
- **The wait is pushed out** by something more urgent, or the customer cannot get up: paid all the same.
- **The last glass** (with Late Night installed). The tray holds four. The tray action also ends at once when one glass is left, a rule for a bartender who keeps one for himself. The proprietor then puts the tray away, so every fourth customer pays and gets nothing. Without Late Night the glasses are of another class, which this rule does not count.

The fix compares the glasses on the tray before and after. None gone: no money, no moodlets, no change of friendship. If the player called the order off, it is taken from the list. Otherwise the order stays open, and the game's own limit of three tries counts. When a wait leaves the queue before the tray comes, the game keeps no reason for it. So for a Sim of the played household this always counts as called off, also when a more urgent action pushed the wait out. Townspeople cannot be cancelled by a click, so they are asked again. The last glass is waited for like the others. A Sim with two orders (an own one and a treat) loses only the one that was being served.

`proprietorjuice` (docs/8605) works on the customer's side and is not touched.

## breathend

At the end of a breath-holding contest in the pool the asked Sim's turn takes the water effects from the arms of both Sims (`Pool.HoldBreath.LoopCallback`). A loser who is out of the pool has none, so the turn ends with a script error: no win, no friendship, no moodlet, and the winner is reset. This needs a big difference, for example a Coward against a Daredevil. The fix leaves out the four effects and goes on. The number of rounds is another matter (`breathown`, an open pull request).

## picnicplate

A hungry Sim who serves a basket takes a plate at once. The game always asks for the plate of the blanket (`GrabPlate`), and a basket on a picnic table has no blanket, so the action is refused without a word. Now the Sim takes the plate of the table, the one the game itself uses for townspeople there.

## Test

- `juicepaid-force`: a test proprietor with a tray of two glasses, three drinks paid by your Sim: one for itself, two for test Sims. Your Sim is kept busy, so its own wait stays in the queue, and there it is cancelled by the call that a click makes. The rest is the game's own round. A minute later: money, moodlet, glasses. Without Late Night the off line shows 2 glasses taken instead of 1.
- `breathend-force`: the game's own end of the turn, first for the Sim who asked (works), then for the one who was asked, with the loser on the ground. Not a whole contest in a pool.
- `picnicplate-force`: the game's own steps on a table. The placing with the mouse is left out, so the check calls the fix's step itself and not the whole Serve action. That the hook sits in Serve is asked separately.

Each check first looks whether the hooks of its switch are in place, and answers `verdict: SETUP` when one is missing.
