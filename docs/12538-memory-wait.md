# 12538. Memories that come late or never (2026-12-26)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MemoryWait.cs`, checks in `MemoryWaitChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`LifeEventManager`) unless marked otherwise. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `memorywaitflush` | on | 120485 / 120486 / 120487 | a waiting memory is shown when its wait is over, and before a trip or a move |
| `memoryonceback` | on | 120488 / 120489 / 120490 | a once-only memory whose page was dropped outside live mode can come again |

## memorywaitflush

- Cause 1: a memory with a priority waits 3 sim minutes for a better one, and a few rows (a birth, a caught fish, throwing up) wait for a delay. EA looks at both lists only when the next tracked event of the same Sim comes (`ProcessPendingLifeEvents`, called from `ProcessLifeEvent`), so the page and its notice can come much later.
- Fix 1: once per sim minute in live mode, Sims of the played household with something due get EA's own `ProcessPendingLifeEvents(false)`, in a task of its own because it can open the limit dialog. A Sim without a body is left alone: EA would lose the page.
- Cause 2: on a trip or a move `ExportContent` settles the contest, but only queues the delayed memories. The copy is written while they are still hidden, so they are lost.
- Fix 2: before EA's export the same forced settling runs with a queue of our own, and the delayed memories in it are made visible at once. Entries of other Sims that come in while a dialog is open go back to EA's queue. Such a memory has no snapshot, only its default picture.

## memoryonceback

- Cause: outside live mode (and shopping) `ShouldEnqueueLifeEvent` is false. EA still writes a hidden record, but drops the page. The record of a memory that can come only once (time-out -1) then blocks it for good.
- Fix: the hook notes the sim time of a drop. The next live pass takes out the hidden once-only records made at that time.
- Kept as EA has them: records made while characters are imported, memories still waiting in one of EA's lists, and Sims outside the played household.
- How often this happens in play is unknown.

## Works with other fixes

`memorypicturefree` (docs/8704, own branch) swaps `ProcessPendingLifeEvents`; it is only called here, by delegate, so both work together.

## Proof

- `memorywaitflush-force`: scratch memories in empty lists of the selected Sim: one whose wait is over, one with a long delay that goes through EA's hooked `ExportContent` with a writer that notes the visible flag. Off BROKEN, on FIXED.
- `memoryonceback-force`: a hidden once-only record, then the minute pass. Off BROKEN, on FIXED.
- Both put the Sim's own lists back in the same command.
- `memorywait-play`: real memories in play. A skill learned in build mode, then again in live mode; the game's own minute alarm and the drop hook do the work, only the skill level is given by the agent. `memorywaitflush` is not in it: in play the Sim's next tracked event showed the waiting page within 8 minutes, so its effect on pages is small; what it saves is memories waiting at a trip or a move. The trip is not in it.
- Not shown by the two forced ones: the alarm and its task (the pass is called directly), and the drop hook (the drop is reported by the test).
