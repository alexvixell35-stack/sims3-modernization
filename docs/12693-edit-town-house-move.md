# 12693. The family's house is moved in Edit Town (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2408b). Source `mods/ts3fixes/src/EditTownMove.cs` (checks: `EditTownMoveChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `edittownmail` | on | 122740-122744: moves that lost mail (off) / moves that kept it (on) / errors / things put back / things handed to a Sim |
| `edittownmaid` | on | 122750-122752: maids left at the old lot (off) / brought along (on) / errors |
| `edittowncar` | on | 122760-122762: athletes with cars to the old lot (off) / cars ordered anew (on) / errors |

## What happens

Edit Town's move tool calls `BeginMoveRotateLotContents`, `RotateLotContents` (again for each turn) and then `EndMoveRotateLotContents` or `CancelMoveRotateLotContents` of `EditTownModel`. The lot is stored, the target lot is torn down and built from the store. That also happens when a house is only turned on its own lot.

- **Mail.** Mail the carrier has not brought yet stands in `Mailbox.mInvisibleObjectList`, which is no part of a stored lot: a cut gem that was paid for, a mounted fish, a book, a wedding gift, all gone without a word. Mail on show is stored, but as a copy. `Gift`, `KrakenInsuranceLetter`, `LoveLetter` and `Certificate` do not store who sent them or what they are worth, so the copy is an empty one.
- **Another world.** `GameStates.MoveToWorld` exports the Sims with their pockets. Nothing reads the mailbox, so all mail is lost.
- **The maid.** Requests for services are kept for each lot. The family gets a new lot and the request stays at the empty old one, where the maid goes on coming.
- **The match-day car.** When the Sim is selected again after the move, `Occupation.ScheduleCarpool` renews the cars of normal work days. `ProSports.ScheduleGameDayCarpool` does so only when asked with `bReschedule`, so the two match cars keep the old address.

## The fix

The end of `EndMoveRotateLotContents` is the moment at which the game is done: the family is on its lot, the old lot is torn down and the selected Sim is back. The game lets nobody quit before that, so a save right after it has everything in place.

- `edittownmail`: before the lot is stored, everything on show but the bills is taken out of the mailbox and the list of mail on its way is remembered. After the end, or after a cancel, the same things go into the mailbox the family then has, and only if they are not there already. Mail on its way stays on its way. Without a mailbox and without room for one, a Sim of the family gets the mail in the inventory, also when it is not the played family or nobody is selected. Before a move to another world (`GameStates.MoveToNewWorld`, called after the last question) the selected Sim gets everything but bills and love letters, as the game does it before the trip home.
- `edittownmaid`: each repeated service the old lot had asked for is asked for at the new lot. The mail carrier and the newspaper come to every lot without being asked for; they are left alone and not counted. The old lot's request goes only when nobody lives there and it is no property of the played family. If she came today, she does not come a second time.
- `edittowncar`: an athlete whose match cars still have the old address gets them ordered anew with the game's own `RescheduleCarpool`, as after a move by phone. When Edit Town was opened from the choice of a household, nobody is selected and the game orders no car. The two old match cars are then only taken away, and the game makes new ones when the family is selected again. That counts as done too.

Other cases, read in the code:

- **Cancel.** Only a move to another lot can be cancelled. The house was not touched then, and the mail on show goes back into the same mailbox.
- **Undo.** The move tool has none; a turn back is a new move.
- **Another family's house.** Mail and maid work for every family. Cars exist only for the played one.
- **Houseboats.** The old boat lot is removed after the end of the move, so nothing is left to clear there.
- **Apartments.** The family and its mailbox wall are found as for a house.
- **A party or a fire.** The game's own steps are not changed: it ends the party and sends everybody off the lot first. Requests made once (fire brigade, police, repairman) are left as they are.

`movemail` (docs/12691) does the same for a move by phone or computer. The two hook different methods and never see the same move. `maidmoveoutreq` (docs/2511) clears an old lot when another family moves in or when the game is loaded; the request is read here before it can do so.

Not covered: bills on their way are still lost, as before. Love letters in the mailbox are lost on a move to another world, as on the trip home. A family that is evicted in Edit Town leaves its maid at the empty lot until the next load (docs/2511).

## Test

`edittownmail-force`, `edittownmaid-force` and `edittowncar-force` call the game's own begin, build, end and cancel on the family's home, in the tool's order but outside Edit Town's screen, and read both lots. The house is put back. On the way back in `edittowncar-force` nobody is selected, and the cars are read after the family is selected again. The step before another world is called alone, the family does not leave. Not tested: Edit Town's own screen, a home without a mailbox, a real move to another world, a houseboat, an apartment.

## Result (2027-01-01, run solo-2408b)

Sunset Valley, simler90's core installed. No errors counted. The home was really turned and moved by Edit Town's own steps.

| Switch | Case | Off | On |
|---|---|---|---|
| `edittownmail` | The home is turned on its own lot | Mail on its way and mail on show are gone | Both are still there |
| `edittownmail` | A move is cancelled | Nothing lost | Nothing lost |
| `edittownmail` | The step before a move to another town | The newspapers stay in the old mailbox | They are in a Sim's pocket; the bill stays |
| `edittownmaid` | The home is moved to another lot | The maid is asked for at the old lot | She is asked for at the new lot |
| `edittowncar` | The home is moved, a Sim has a match day | The car comes to the old lot and brings the Sim back there | Both use the new lot |
| `edittowncar` | The home is moved back with nobody selected | The same fault | Right |

Forced: Edit Town's steps were called by the test, not by hand. Not seen in a natural run.
