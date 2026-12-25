# 12348: a roommate no longer empties the family's mailbox

Status 2026-12-25: decompiled, checked in the IL, built. First game run (2026-12-25): the test could not put the order into any queue, so nothing is shown yet. Code: `mods/ts3fixes/src/RoommateMail.cs`. Switch `roommatemail`, default ON (EA bug). No tuning value changes.

## Cause

1. `Lot.CheckMail` (alarm "Neighbor activity: checking mail") runs once a day on every lot, the played one too, at a random time between hours 6 and 22 (shipped tuning). It takes the first Sim on the lot who lives there, is a teen or older, has an empty queue and is not selectable, and sends him with `Mailbox.GetMail.FakeSingleton`, whose test is always true.
2. An NPC roommate belongs to the played household but has `IsNeverSelectable` (`RoommateManager.AddRoommate`), so he fits.
3. `Mailbox.GrabMail` moves the whole box with `Inventory.TryToAdd`. `Inventory.AddInternal` destroys the item when the owner is a Sim with `IsNPC` (= not selectable) and the item is not `INonPurgeableFromNPCInventory`. `TryToAdd` still answers true.

So the mail is not in his pocket, it is gone. For neighbours that is EA's way of keeping their pockets empty.

| Mail | In a roommate's hands (EA) |
|---|---|
| Bill | destroyed with its alarm: never due, no repoman, the family pays nothing |
| Cut gems, smelted metal, gnomes, mounted fish, consignment returns, SimFest trophy | destroyed |
| Imaginary friend doll | destroyed before EA hands it to its owner |
| Certificates, `BookGeneral` | protected by EA: they stay in his pocket |
| Love letter | takes effect as usual (message, relationship), but counts as read by somebody else, which can make the affair known |
| Wedding or party gift | opened by him |
| Kraken insurance letter | pays the household as usual |

## Who else

The rule is not "roommate" but "member of the played household who is not selectable", on their own lot. That also covers a simbot not yet introduced and a family ghost who can't be played.

A live-in butler, maid or sitter is not affected: service Sims are in the service household, which has no home, so `IsAtHome` is false for them. Residents of other apartments in the building only have a virtual home and don't fit either.

## Change

`Lot.MakeSimCheckMail(Sim)` does nothing for such a Sim. Its only caller, `CheckMail`, then sets the timer for the next day itself. Neighbours fetch their mail as before. The daily trash and garden routines have the same choice of Sim and are left alone: there a roommate only helps.

Side effect: bills that used to vanish now have to be paid.

## No repair of old saves

A second switch that hands back mail from a roommate's pocket was considered and not built: the items are destroyed, there is nothing to hand back. The few protected ones are not worth moving things at load.

## Other mods and our other fixes

simler90's core: `CheckMail`, `MakeSimCheckMail`, `GrabMail`, `AddMail`, `Inventory.TryToAdd` and `AddInternal` have the same IL as EA's.

`mailempty` (docs/12273) hooks `GetMail.Run` and lets this order through on purpose. This fix acts one step earlier, when the order is given. Different methods, both hold together. `mailgonesender`, `mailleftover` and `thankyoulist` (docs/12201) work when mail is opened or after a load, and are not touched.

## Proof

Queue `roommatemail-1225`, repro `roommatemail-force` (simulated). Counters 119971-119973: would, not sent, errors.
