# 10101. Writers and their unfinished work (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WriterWork.cs`, checks in `WriterWorkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

EA's data has one place for an open book, one for an open comic and one for an open screenplay (`Writing.CurrentWriting`, `Writing.CurrentComic`, `Film.CurrentScreenplay`). A second open book cannot be put beside the first: the list of written books is read everywhere as "finished" (royalties, page rate, libraries). So a "Start" order goes on with what is open.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `novelkeepcurrent` | on | 88020 / 88021 / 88022 | an order to start a book, comic or screenplay goes on with the unfinished one instead of throwing it away |
| `screenplaynojob` | on | 88023 / 88024 / 88025 | an order to write a screenplay ends cleanly when the Sim has left the film career |
| `genrecount` | on | 88026 / 88027 / 88028 | the first book of a genre is judged as the first one |
| `novelgoeson` | on | 88029 / 88030 / 88031 | a writer who practises on their own goes on with the open novel |

88032-88039 are spare.

## novelkeepcurrent

- Cause: the menu hides "Start" while a work is open, but the order itself does not check. It puts the new work in the one place EA has for the open one, without a word.
- When: Two books are ordered before the first one starts, and the first is cancelled at 60 percent; or an interrupted "Start" order comes back by EA's own queue rule. The Sim asks for a title and the 60 percent are gone. A consignment shop that is stocked with a book by the Sim deletes the open novel as well.
- Fix: the order goes on with the open work of its kind, without a window. Its name in the queue changes to EA's own "Continue Writing ...", so the player sees what the Sim does. "Stop working on ..." in the computer's menu is still the way to give a work up. After the open work is finished, the next order starts a new one as usual. A shop that stocks a book by the Sim puts the open novel back afterwards.

## screenplaynojob

- Cause: the order starts the computer, finds no film job and stops without switching the computer off again.
- When: The player orders "Write Screenplay", and the Sim loses the film job, or takes another one, before the order starts.
- Fix: the order ends before the Sim goes to the computer when there is no film job.

## genrecount

- Cause: EA gives each earlier book of the genre a small bonus to the quality. The code takes one off the count for the book itself, but that book is only counted later.
- When: Every first book of a genre gets a penalty (flop 1.5 points more likely, hit and bestseller 1.5 less), and each later book is one step behind. The royalty formula next to it uses the count as it is.
- Fix: the count already holds this book while its quality is rolled, so EA's "minus one" gives the number of earlier books. The tuned step and its limit stay. Quality can only get better by this, by one step.

## novelgoeson

- Cause: writing a novel is closed to autonomy, because a start needs a title from the player. Going on with an open novel needs nothing, but is closed with it.
- When: A Sim with a novel at 40 percent sits down at the computer by himself, day after day, and practises writing; the novel waits for a click.
- Fix: when autonomy picks "Practice Writing" and a novel is open, the Sim runs EA's own "Continue Writing" at the same computer. It keeps the rank of an action of autonomy, so any order of the player ends it at once, and EA's need and fun exits stay. It never starts a book. Writing a novel costs fun and gives skill by EA's own rule for it; a finished novel pays and is shown as always.

## Overlap

- #1718 (`novelpartpay`, `screenplaytitle`, `bookidclash`) swaps `PartialWorkPayment`, `CreateNewScreenplay`, `FinalizeWriting` and others; no method is swapped by both.
- `skillreturn` (docs/10102, own branch) takes an interrupted writer back to the open work through the same menu entry.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods.

## Looked at and left alone

- `Writing.GetWritingRate` has the same "minus one" on the number of written books; its shipped rate is 0, so it has no effect.
- Paintings: `Easel.CanPaint` already lets the painter keep an unfinished canvas.
- A finished painting that blocks the easel (lead B8): not built, by decision. A household Sim leaves the finished canvas on the easel until the player takes, sells or scraps it; some players leave it there as decoration. NPCs sell theirs. `TakePainting` is open to autonomy but has no advert, so nobody chooses it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
