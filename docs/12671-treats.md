# 12671. A win that breaks off, and a picnic without a plate (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2382f). Sources `mods/ts3fixes/src/Treats.cs` and one call in `PicnicCamera.cs`, checks in `TreatsChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `breathend` | on | 121730-121732: turns that break off (off) / ended well (on) / errors |
| `picnicplate` | on | 121740-121742: no plate (off) / plate taken (on) / errors |

## breathend

At the end of a breath-holding contest in the pool the asked Sim's turn takes the water effects from the arms of both Sims (`Pool.HoldBreath.LoopCallback`). A loser who is out of the pool has none, so the turn ends with a script error: no win, no friendship, no moodlet, and the winner is reset. This needs a big difference, for example a Coward against a Daredevil. The fix leaves out the four effects and goes on. The number of rounds is another matter (`breathown`, an open pull request).

## picnicplate

A hungry Sim who serves a basket takes a plate at once. The game always asks for the plate of the blanket (`GrabPlate`), and a basket on a picnic table has no blanket, so the action is refused without a word. Now the Sim takes the plate of the table, the one the game itself uses for townspeople there.

## Left out: a drink nobody took

From the code, customers of the proprietor of a show venue pay although they got no glass. A fix is written, but its game check never got past its set-up (runs solo-2382a to e), so it is not part of this change.

## Test

- `breathend-force`: the game's own end of the turn, first for the Sim who asked (works), then for the one who was asked, with the loser on the ground. Not a whole contest in a pool.
- `picnicplate-force`: the game's own steps on a table. The placing with the mouse is left out, so the check calls the fix's step itself and not the whole Serve action. That the hook sits in Serve is asked separately.

Each check first looks whether the hooks of its switch are in place, and answers `verdict: SETUP` when one is missing.

## Result (2027-01-01, run solo-2382f)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `breathend` | The asked Sim wins, the loser stands on the ground | NullReferenceException, no win, no moodlet | The turn ends well, the winner gets the moodlet |
| `breathend` | The Sim who asked wins (control) | Ends well | Ends well |
| `picnicplate` | A hungry Sim serves a basket on a picnic table | No plate in the queue | The plate of the table is in the queue |

Forced: only the last step of the contest and the steps after placing the basket. The same results came in an earlier run (solo-2382c). Not seen in a natural run.
