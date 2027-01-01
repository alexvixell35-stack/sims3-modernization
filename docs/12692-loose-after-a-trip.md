# 12692. What a trip or a load leaves loose (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2407a). Sources `mods/ts3fixes/src/TripLoose.cs` and `BirthRoute.cs` (checks: `TripLooseChecks.cs`). No tuning file changes, nothing new in a save.
Two bugs of the game and one of ours. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `localwish` | on | 122700-122703: checks that threw (off) / answered (on) / errors / of those answered, checks other than the three below |
| `gifttravel` | on | 122710-122712: mornings without a parcel, lost (off) / noted (on) / errors |
| `birthroute` (not new) | on | 122720-122722: births still on record when the world quits (off) / forgotten (on) / errors |

## What happens

- **A wish about a local.** A Sim met abroad exists at home only as a `MiniSimDescription`. Promised and shown wishes about him travel home. Every 2 hours the game asks the check of each such wish again, and two checks do not expect this kind of target:
  - `CanGiveWhatForCheckFunction` ("Give ... what for", a wish of Sims with the Proper trait) and `StartSnubCheckFunction` (a teen's "Start Snubbing ...") cast the target to `SimDescription` and read the age without a null test.
  - The exception leaves `DreamsAndPromisesManager.Update` in the middle. The retest stays due, so each full update (about every 30 minutes) fails again: no wish of this Sim runs out, wakes up or is refreshed until the player cancels that wish. Our `dnpupdateguard` (on by default) keeps the exception from the sender of the event, not from the wishes: what the update had not done yet stays undone.
  - A third check, `CelebrityIsInRomanticStcCheckFunction`, reads `CreatedSim` of a `SimDescription.Find` that found nothing. The shipped trees use it once, in a wish that is never shown or promised. So it does not break the two-hour check; it can break the choice of a next wish.
  - All other casts of the target in the check, feedback and count functions are tested for null. An exception in a feedback function is caught by the event tracker.
- **Wedding gifts.** `BuffInstanceJustMarried.OnSendWeddingGiftAlarmCallback` notes a missed morning only when `GameUtils.IsOnVacation()`, which means World Adventures. At university and in the future it draws givers at once. Locals and fellow travellers are found, and their parcel goes to the mailbox of the household's home there. Friends left at home are not in that world, so a morning on which nobody there gives is lost. When only one of the couple travels, the other has no data in that world, the game's draw of givers stops with an error, and the morning is lost too. The delivery at home (`GiveWeddingGiftsIfOwed`) does not ask for the kind of trip.
- **Births (ours).** `birthroute` counts the tries of a birth by the Sim's id, and nothing emptied that table when the world quit. Who loaded the same save again and again to replay a birth got a longer wait and then the other kind of birth at about the fourth time.

## The fix

- `localwish`: `ActiveDreamNode.RunCheckFunction` is the one way to every check, so an exception is answered there. For the three checks the answer is what the game's own code would say, with the age read from the mini description. For any other check that fails, a wish that is promised or shown **stays as it is and is asked again next time**; the player can cancel it as before. A new candidate is not offered. One line goes to the log per check. A script reset is never caught.
- `gifttravel`: the game's own code runs first. Only a morning that put no parcel in the mailbox is noted, as on vacation, and the game's own code delivers at home, also when the Just Married moodlet has run out by then. The same when the draw stops with an error because the spouse stayed at home. If givers were drawn but there is no mailbox, they are taken off the list of those who have given.
- `birthroute`: at a world quit the table and the count of failed hospital births are emptied. Not on a trip and not on the way to another town in Edit Town: both come back to the same births. A quit to the menu while the other town is open does empty them: the game is then in its state `LeaveInWorld`, which trips and town switches never use. The watchdog alarm is the save's and stays. After a load there can be two; the second finds the birth done or in the queue and does nothing.

## Not covered

- A morning on which a local gives counts as delivered. The friends at home do not give for that day.
- A wish about a local stays open at home. It can come true when he visits.
- Givers are drawn anew when the moodlet has run out, so a friend who gave before the trip can give once more. That is the game's own delivery.
- `dnpupdateguard` catches every exception of the update, also a script reset. Not changed here.

## Test

`localwish-force`, `gifttravel-force` and `birthroute-force` (function `BirthQuitCheck`). No real trip, save or load is made. The local is a mini Sim made by hand, the name of the world is set by the game's own override. The quit handler is called by hand after the check has proved that it is registered, and the trip, the open other town and the game state are set for the moment of the call.

## Result (2027-01-01, run solo-2407a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `localwish` | A wish about a local of a travel world is tested at home | Stops with an error, for every age tried | Judged by age like any other wish |
| `localwish` | The wish next to it, due to be thrown away | Not looked at | Thrown away as it should be |
| `localwish` | The test of a wish fails for another reason | The error goes on | A promised wish stays, a new one is dropped |
| `gifttravel` | A wedding gift is due in the future or at university, nobody there can give | The morning is lost | Noted, and a parcel comes at home |
| `gifttravel` | A friend who can give lives there | One parcel there | The same |
| `gifttravel` | The spouse stayed at home | Stops with an error | The morning is noted |
| `birthroute` | Three tries of a birth on record, then back to the main menu | The next save starts with them | Cleared |
| `birthroute` | The same on a trip | Kept | Kept |

Forced: the wishes, the gift alarm and the quit handler. Not seen in a natural run.
