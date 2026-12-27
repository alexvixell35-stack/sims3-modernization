# 12540. A memory's notice uses the wrong Sim (2026-12-26)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MemoryNotice.cs`, check in `MemoryNoticeChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`LifeEventManager`, `LifeEventDialog`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `memorynoticesim` | on | 120497 / 120498 / 120499 | the dialog behind a memory's notice uses the Sim who has the memory; a deleted memory is not counted down twice |

## Cause

- The notice comes for every Sim of the played household, but it opens `LifeEventDialog` with the memory only. The dialog takes the selected Sim for the owner (`mActor`).
- Name and description are then written with the selected Sim. Delete calls `LifeEvent.Forget` with him, so his count of visible memories goes down and the owner's stays too high. The owner reaches the limit of memories early; the other Sim can go over it. Only a trip or a move counts anew (`ImportContent`).
- `Forget` does not look whether the memory is still visible. A memory deleted in the scrapbook and then again through its old notice lowers the count twice.

## Fix

- Two hooks, on `LifeEvent.Forget` and the private `LifeEvent.GetLocalizedString` (all three texts go through it). When the given Sim does not have this very memory in his list, the Sim of the played household who has it is passed on to EA's method.
- `Forget` on a memory that is hidden already does nothing.
- No owner found (a new custom memory that is not in a list yet, another household played since): EA's behaviour.
- The scrapbook and EA's purge after a death pass the owner already; nothing changes there.
- `memorywaitflush` and `memoryonceback` (docs/12538) hook other methods of the same class.

## Not covered

- `LifeEvent.Share` from such a dialog still gets the selected Sim (the skill points for sharing).
- Counts that are wrong in a save already stay wrong until the next trip or move.

## Test

Repro `memorynoticesim-force`, queue `tools/harness/queues/force-memorynoticesim-1226.json` (Baseline-BP-Spring). `make_sim` adds a second Sim first. The selected Sim and the other one get one scratch memory each in empty lists; the other one's memory gets the dialog's calls with the selected Sim: text, Forget, Forget again. The window itself is not opened. Both counts are compared with the visible memories, then lists and counts are put back, all in one command.

- off: the text names the selected Sim, counted/visible selected 0/1 and owner 1/0, after the second delete selected -1/1: `verdict: BROKEN`
- on: the text names the owner, selected 1/1 and owner 0/0 both times: `verdict: FIXED`
