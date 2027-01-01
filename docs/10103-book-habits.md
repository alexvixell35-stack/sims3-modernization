# 10103. Books at home (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BookHabits.cs`, checks in `BookHabitsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

To check in game: the name of the order comes from the text "Put All Books Away", which EA stores under `GameObject` like the tuning; the code looks there because the tuning names that class.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `booksputaway` | on | 88060 / 88061 / 88062 | the bookshelves at home have EA's own order "Put All Books Away" |
| `bookreturn` | on | 88063 / 88064 / 88065 | a book from the shelf at home that has been read to the end goes back to its shelf |
| `readstarted` | on | 88066 / 88067 / 88068 | "Read Something" goes on with the book the Sim has begun and carries |
| `readwritten` | on | 88069 / 88070 / 88071 | novels by Sims and comics take part when a Sim picks a book by himself |

88072-88079 are spare.

## booksputaway

- Cause: the order is finished code with tuning (last touched for Into the Future) and a name in every language, but the bookshelf never adds it.
- When: At home every book from the shelf ends in the pocket of its reader. The only way back is "Put Away", once per book.
- Fix: the order is added when a bookshelf starts up, with EA's tuning: a Neat or Perfectionist Sim, a maid, Bonehilda and a cleaning Plumbot also choose it by themselves. At home only, so nobody gives the family's books to the library. Books the Sim has begun stay in the pocket, and so do textbooks, medical journals, sheet music, alchemy recipes and books that are used up by reading. A Sim who tidies up without an order also keeps books he has not read yet.

## bookreturn

- Cause: at home every book from a shelf goes into the pocket of the reader after reading, finished or not.
- When: The shelf at home gets empty, the pockets fill up, and nobody else in the family finds the book.
- Fix: EA's own walk to the shelf follows, the one it uses on community lots. Only for a book that came from a shelf on this lot and is read to the end (or a skill book that has nothing more to teach), and only when no order waits and the player did not cancel. Not for Slobs. In bed, in a rocking chair and on a beach towel the book goes into the pocket as before, because EA's animation ends there.

## readstarted

- Cause: a begun book counts more to EA than any other, but "Read Something" looks at the shelf only, and a begun book is in the pocket.
- When: A reader who is called away has several novels begun and none finished; the wishes and counts for finished books wait.
- Fix: the Sim reads on in the begun book with EA's own order for a book in the pocket. For the click and for autonomy: both leave the choice to the Sim. "Read..." with its list of books stays as it is.

## readwritten

- Cause: the interest in a book is worked out for shop novels only and is 0 for all others, and the choice at the shelf knows shop novels only.
- When: Novels of the family stand in every library, and nobody takes one without an order. A shelf with such novels only has no "Read Something". The moodlet for reading a masterpiece never comes by itself.
- Fix: the same rule as for shop novels (begun, or how long ago it was read) without the bonus for a favourite genre. Skill and recipe books still need an order: their advert is tuning.

**Corrected on 1 January 2027.** The first version let townies read novels by Sims and comics, but at the end of a reading EA's `Book.PutBookInInventoryHandler` (on a towel `Book.StopUsingBook`) calls `Inventory.TryToAdd`, which destroys such a book for a Sim who is not played; only shop novels are spared. Homes of other families would have lost them one by one. In EA's game townies never pick them, so this was a fault of our own. The book now goes into the pocket whole (`TryToAddTemporary`), as a shop novel does. `readwritten-force` checks this too: a townie's novel is destroyed with the switch off and kept with it on.

## Overlap

- `BookCarry.cs` (in main) and #1718 swap other methods. `tendorder` (docs/10100) picks the nearest shelf when a book has no shelf of its own.
- `skillreturn` (docs/10102) takes up an interrupted book again; a finished one is over and goes back to the shelf here.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods. The menu mod of the test install changes the list window of "Read...", which is not touched.

## Looked at and left alone

- The bonus for a favourite genre never applies to a novel by a Sim: a known fault of the genre names, with its own lead.
- `BookSkill.TestReadBook` has a branch for autonomy that nothing can reach in practice: skill books have no advert. Tuning.
- The tablet picks among shop novels as well; it holds no novels by Sims.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

readstarted is SIMULATED: nobody walks or reads. An NPC gets a begun novel into the pocket; one command asks the decision our hook asks
(`BkhGoOn`) and, when it leaves the choice to EA, EA's own `Bookshelf.ChooseBook` with the top books of the shelf, and compares the book.

## Two hooks on Bookshelf_ReadSomething.Run

bookskipunseen (UnseenSkip.cs) and readstarted both hook it. They stack [verified, code]: readstarted goes in second and is asked first;
without a begun book its RunOrig is bookskipunseen's hook, and that one's RunOrig is EA's body.

## Install order of the score hook (2026-12-23)

`Book.GetInterestInBook` is a `[ScoringFunction]`. EA's `Autonomy.FindAllScoringFunctions` binds every such method to a delegate during the
start-up event [verified, decompiled], and EA's handler for that event runs before ours. The hook used to go in from `ApplyTuned`,
after that, and `Patch` refused it in every logged load ("already compiled", 3 of 3 on 12-22): that part of readwritten did nothing.
It now goes in from `Apply` (static constructor, before the event), as main's wish delegate hooks do; those were accepted in
every logged load. `ApplyTuned` has no part in it: the hook reads the switch per call. Not run in game since this change; the applied log must say `GetInterestInBook: ok`.
