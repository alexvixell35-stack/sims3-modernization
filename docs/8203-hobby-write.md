# 8203. Novels, comics and screenplays (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyWrite.cs`, checks in `HobbyWriteChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `novelpartpay` | on | 69080 / 69081 / 69082 | a writer gets every part payment (20, 40, 60 and 80 percent of a novel) |
| `screenplaytitle` | on | 69083 / 69084 / 69085 | a screenplay with a taken title can be finished; one that is stuck at 100 percent in a save too |
| `bookidclash` | on | 69086 / 69087 / 69088 | a novel or comic whose title and author exist already can be finished |

69089-69099 are spare.

## novelpartpay

- Cause: UpdateWritingProgress pays only when a step ends within one percent after a mark; a step that jumps over that percent pays nothing.
- When: With the shipped tuning a good writer writes up to 0.77 pages a minute, about one percent of an 80-page novel, and each step of the loop covers a minute or more, much more at high game speed. So good and fast writers miss the most payments.
- Fix: the hook works out where the step ends with EA's own `GetWritingRate`, counts the marks it jumped over, and pays each with EA's own `PartialWorkPayment`. A mark that EA pays itself is not paid twice. Articles have no part payments, as in EA's code. Good writers earn a little more, as EA's tuning intends.

## screenplaytitle

- Cause: a screenplay has no author, so its key in the town-wide book list is the title alone, and adding a key twice throws; and CreateNewScreenplay refuses a title this Sim used before without a word.
- When: EA suggests titles at random from a fixed list. When the key is taken, FinalizeScreenplay throws before it clears the current screenplay: the script is lost, Continue ends at once and throws again, for good. A used title, even of a scrapped screenplay, just turns the computer off.
- Fix: before EA files the script, its author is set to the director, as for every novel, so two directors no longer share a key. If the key is still taken, the title gets EA's own numbering ("Title 2"). A screenplay that is stuck at 100 percent in a save is finished the next time its director uses Continue. Starting a used title also takes the next free number instead of turning the computer off.

## bookidclash

- Cause: the same list, keyed by title and author: a novel and a comic begun with one title, or two Sims of one name, throw at the end.
- When: The work stays at 100 percent and can never be finished. Rare.
- Fix: before EA files the book, a taken title gets EA's own numbering ("Title 2"). This frees works that are stuck in a save as well.

## Overlap

No other ts3fixes switch swaps these methods, and docs/data/mod-method-diff.csv lists none of them, so simler90's core mod does not replace them as far as that list shows. That table shows Tiny UI Fix on two other `Writing` methods (journal text); no contact.

## Looked at and left alone

- `UpdateComicProgress` has the same test for the marks, but a comic has no part payments: nothing to fix.
- `Writing.AddBookToLibraries` puts one more copy on every general shelf of every library for each finished book, with no limit. By design as far as the code shows; worth a count in an old save first.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
