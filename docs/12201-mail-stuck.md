# 12201. Mail that blocks the mailbox, and missing thank-you notes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MailStuck.cs`, checks in `MailStuckChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**A plain love letter.** It ends in an error when the first Sim is gone. When only the second one is gone it ends in an error only if the first one has a travel record; otherwise EA shows no message and goes on. A reply ends in an error in both cases. The fix asks exactly this, so all other letters run EA's method.

**A mailbox that is stuck already.** The item that stops "Get Mail" is still in the mailbox. At the next "Get Mail" it no longer ends in an error, and all the mail comes out. No repair of the save is needed for that.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `mailgonesender` | on | 109030 / 109031 / 109032 | a love letter or wedding gift of a Sim who is gone no longer blocks the mailbox |
| `mailleftover` | on | 109033 / 109034 / 109035 | after a load, letters and gifts that such a stop left in a pocket are cleared or opened |
| `thankyoulist` | on | 109036 / 109037 / 109038 | the givers of wedding gifts are listed for thank-you notes |

109039-109059 are spare.

## mailgonesender

- Cause: a love letter reads both Sims, and a wedding gift both spouses, without a test whether they still exist. The error ends "Get Mail" at that item, before it is taken out, so every later try ends at the same item and all mail behind it, bills too, stays.
- When: A Sim writes a love letter, and the other one is removed from the game before the reply is read. Or one of the couple is gone when the wedding gift is opened.
- Fix: the letter shows no message and changes no relationship (one of the two does not exist), and the wedding gift skips the note about whom to thank. The presents are handed out as before where EA can do it. EA's own two loops then run to their end, take the item out and remove it. `Mailbox.GrabMail` itself is not touched.

## mailleftover

- Cause: "Get Mail" moves each item into the pocket first and removes the read letters and opened packages in a second loop at the end. When it stops half-way, that loop never runs. Wedding and day care gifts that are still in the mailbox when a trip ends are put into the pocket unopened, where nothing can open them.
- When: Any save in which "Get Mail" has failed once; coming home from a trip with such a gift still in the mailbox there.
- Fix: one game minute after each load, for each Sim in the world: a love letter in a pocket is removed (it was read, or it cannot be read any more). A package with no givers left was opened and is removed. A package that still has givers is opened with EA's own method first, so the presents reach the family inventory. Bills, books, trophies and other mail that belongs in a pocket are not touched.

## thankyoulist

- Cause: the givers are taken off the list one by one while the presents are made, and the rest of that list, normally nobody, is then noted for thank-you notes.
- When: Every opened wedding gift: "Write Thank You Notes" at the mailbox never appears, and the relationship gain for it cannot be had.
- Fix: the givers are noted before EA's method empties its list, and that list is handed on when EA's own came out shorter. Givers who are gone are left out. The note action writes to the first Sim on the list without a test, so a giver who is removed later would end it in an error; he is taken off the list when the menu asks whether there are notes to write. The relationship gain per note is EA's value.

## Overlap

- simler90's core mod corrects the missing thank-you notes itself: its `Gift.OnRemovalFromMailbox` hands over the whole list before the presents are made. The list is then never shorter than ours, and `thankyoulist` changes nothing there. Seen in game on 2026-12-24 with that mod: switch off, the giver of an opened gift was on the list. The repro therefore opens a gift first; when the installed core lists the giver itself, it calls EA's last line (`PostGiftTransferToSim`) with the emptied list that EA's own body leaves (SIMULATED). With that body the couple is asked for first, so for a couple of whom one is gone the error comes before the presents; `mailgonesender` covers this too. It changes neither `LoveLetter.OnRemovalFromMailbox` nor `WeddingGift.PostGiftTransferToSim`.
- `lettermailnull` (#1294) hooks `LoveLetter.CreateLetterAndPlaceInMailbox`, and the future mail fix hooks `Mailbox.PreReturnHome` and `OnPostWorldLoad`. No method in common.
- `fix/resorts-1215` already tests for a missing guest at both places in `ResortManager.UpdateCheckins`, which has the same fault. Nothing here.

## Looked at and left alone

- The insurance letter for a boat lost to the Kraken can stay in a pocket in the same way. It pays when it is taken out, and in the pocket one cannot tell whether it has paid, so it is left there.
- A leftover in the pocket of a Sim who is not in the world at that moment is cleared at a later load, when he is.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
