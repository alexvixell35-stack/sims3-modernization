# 8802. Objects around the Ambitions careers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AmbObjects.cs`, checks in `AmbObjectsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `junkempty` | on | 75060 / 75061 / 75062 | a junk pile two Sims dig in runs empty |
| `junkmessage` | on | 75063 / 75064 / 75065 | the message after digging counts all the scrap, also with the challenge done |
| `clotheshome` | on | 75066 / 75067 / 75068 | laundry from a clothesline on a community lot freshens the home of the Sim who hung it up |
| `tattoopay` | on | 75069 / 75070 / 75071 | a tattoo that cannot be chosen costs nothing |
| `housecallload` | on | 75072 / 75073 / 75074 | the follow-up exam of a house call is there again after a load |
| `consignlist` | on | 75075 / 75076 / 75077 | consignment shops forget items that count as fresh again |
| `stylistweights` | on | 75078 / 75079 / 75080 | makeovers no longer change EA's tuned odds of the reactions for everybody after them |

75081-75089 are spare.

## junkempty

- Cause: a pile is empty only at exactly zero pieces, and nothing keeps a second digger from taking one more after the last.
- When: Two Sims dig in the same pile, or it is set to zero while somebody digs: the count falls below zero, and the pile gives scrap for ever. It never fills up again in the normal way either. The state is saved.
- Fix: a pile with nothing left counts as empty, whatever the number says. A second digger stops before the next piece is made. Piles in old saves with a count below zero are set to empty ten sim-minutes after the load, and fill up again the normal way.

## junkmessage

- Cause: the message counts how often the Sim got something, not how many pieces.
- When: With the Scrap Collector challenge done each dig gives three pieces, but the message at the end names a third of the scrap.
- Fix: the message counts the pieces of each dig with EA's own formula.

## clotheshome

- Cause: the clothesline gives Clean Sheets and Fresh Clothing to the lot it stands on, while the washing machine and the dryer look for the home of the owner on community lots.
- When: Do the laundry at a laundromat with clotheslines: nobody gets the moodlets.
- Fix: on a community lot the two moodlets go to the home of the Sim who hung the laundry up, with EA's own methods and hours. Who that was is remembered within a session; after a load it is the home of the Sim who takes the laundry down.

## tattoopay

- Cause: the money is taken before the tattoo screen is opened, and the screen gives up without a word while the game is being saved or when another Sim holds it.
- When: A save runs, or another Sim uses a mirror, a dresser or a stylist at that moment: the Sim pays and gets no tattoo.
- Fix: what was paid is given back when EA leaves the tattoo screen without opening it. The discount of a celebrity is respected, because the difference of the money is used.

## housecallload

- Cause: the exam is added to the patient and the doctor when the job begins and is not saved with them, and medical jobs have no step after a load that adds it again.
- When: Save and load during a house call: the patient waits, but the exam is not in the menu, and the job runs out.
- Fix: ten sim-minutes after a load the exam is given back to patient and doctor when the house call is set up and not done, as EA's setup does it.

## consignlist

- Cause: every item that was ever offered keeps an entry in a saved list, also when its count is back at zero or the item is gone.
- When: The lists of the three kinds of consignment shops grow for ever, are walked every day and written into every save.
- Fix: after EA's daily step, entries at zero are dropped; EA reads a missing entry as zero.

## stylistweights

- Cause: the odds of the customer reactions are changed in place in the tuning tables, once for every trait of every customer.
- When: A dramatic customer takes the neutral reaction away from everybody after him, a snob or a diva makes all later customers harder to please, an easily impressed one makes them easier, and one makeover that may not fail takes the bad reaction away for good. It lasts until the game is closed.
- Fix: the six tables are put back as they were after each reaction is worked out. The reaction of this customer is exactly EA's. This is the only other place, besides the spirit capture (docs/8800), where code of the game changes its own tuning and nothing repaired it: every write to a tuning value in the game code was listed, also through a second name for a table. Lightning and fairy gifts have fixes already; haunted houses copy their table first; the table of the sculpting station gets a zero only for finds that are not installed, which gives the same result each time.

## Overlap

- `privateeyecase` already keeps the lock of a door that an investigator broke open, so that lead needed no new fix.
- `tattoolate` (#1720) stops a tattoo that was cut off; `tattoopay` covers one that could not start. `consignreturn` and `elixirshop` touch other methods of the shops; the daily step is also swapped by an existing fix, and the hooks stack.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `TattooChair.DisplayCAS`, `LaundryManager.AddCleanSheetsBuff` and `OnDryerCycleFinished`. This fix runs around the first and calls the other two, whichever body is installed.

## Looked at and left alone

- "A pile of scrap counts as one piece for the Scrap Collector": not true. The rest of the pile is added to the inventory as single pieces that are not marked yet, and each of them is counted.
- Every fire station alarm listens to all lot changes: a few alarms per world, and the first test ends the call. Not worth a change.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
