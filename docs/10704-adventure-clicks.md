# 10704. Fewer clicks on an adventure (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripQuest.cs`, checks in `TripQuestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Both repros run on a real trip to France.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `boardnext` | on | 94120 / 94121 / 94122 | after a refused offer the adventure board (and the board at university) shows the next one at once, up to the day's number; closing the window ends it |
| `treasuresweep` | on | 94123 / 94124 / 94125 | after a player's Collect in a tomb room the Sim also takes the other loose coins and treasure of that room |

94126-94149 are spare.

## boardnext

- Cause: the board shows one offer per order. After a "no" the Sim steps back and the player has to click on the board again for the next one.
- When: A player who looks for a certain kind of adventure.
- Fix: the board goes on by its own rule: a new offer while the day's number allows it (shipped `kOpportunitiesPerDay`, "Number of unique opportunities the job board gives per day": 5 and 6 in the two board tunings), then the others that are already on it. No offer comes twice in one visit. Accept ends it, and so do Esc, a new order or a Sim who has to leave. With the window's "no" button up to five or six offers can follow each other. If nothing else is there, the visit simply ends.

## treasuresweep

- Cause: every pile of coins and every treasure on a pedestal needs a click of its own.
- When: Every tomb: rooms hold several piles.
- Fix: the next nearest pile or treasure is taken with EA's own order, one after the other. Only in the same tomb room, only after an order that worked, only what the Sim can reach. Never: an autonomous Sim, treasure that opens a door or starts a trap when it is taken, chests, anything hidden, or a room with an armed trap in it. Any other order in the queue or a cancel stops it.

## Overlap

- `fix/tombtreasure1222` (#1693) changes what a pile or a pedestal gives, `treasuresweep` only orders the next one.
- `fix/oppworldavail-1222` (#1507), `fix/opppickorder-1222` (#1510) and `fix/oppreject5d-1222` (#1503) change EA's pick; `boardnext` calls that pick.
- simler90's core mod does not change these methods.

## Looked at and left alone

- A room with several levels or a locked part: what cannot be reached is left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
