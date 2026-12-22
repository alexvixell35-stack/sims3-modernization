# 3603: foreignvisittime, "Invite visitors" before 8:00 brings them a day late

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `foreignvisittime` (tuning `kForeignVisitTime`), **default ON**: an EA bug fix (EA's own formula from its sibling calls). Counters 35230-35232.

## The bug [verified, decompiled]
- `Phone.CallInviteOverForeignVisitors.OnCallConnected` (the "Invite visitors" / "Invite foreign visitors" call) sets the start `24 - (hour - kForeignVisitorArrivalTime)` hours ahead (arrival 9:00), plus 24 only when that is under 1 h.
- After 9:00 that is right. Before 8:00 it adds a day: a call at 7:00 gives 26 h, at 3:00 30 h. The visitors come tomorrow at 9:00 while EA's dialog only says "9 AM".
- EA writes the same idea correctly with two branches (`hour > T ? 24 - (hour - T) : T - hour`, then +24 under 1 h) in `CallThrowParty` (Phone.cs), `Podium` and `Megaphone`. A sibling sweep over all gameplay code found no other copy of the one-branch form.

## The fix
- `OnCallConnected` uses the two-branch form and keeps EA's "at least 1 h ahead" rule.
- From 8:00 on both forms agree, so the hook hands the call to EA's method unchanged. Before 8:00 the hook runs EA's own steps (the same checks, EA's dialog and text, a `ForeignVisitorsSituation` with the picked guests) with the corrected start.
- No tuning changes, no Sim moved, no player order changed: the player's invitation now arrives when the dialog says.

## Counters
| Slot | Meaning |
|---|---|
| 35230 | would: a call before 8:00 got tomorrow (runtime switch off) |
| 35231 | arrivals set to today |
| 35232 | errors |

## Proof status
Not run in game yet. Forced repro `foreignvisittime-force`, queue `tools/harness/queues/force-foreignvisittime-1222.json`: at 7:00, EA's own call interaction on the active Sim's phone with an empty guest list runs `OnCallConnected` on its own task (EA's dialog is modal; `auto_dialog` closes it); the step reads the new situation's start and ends it. Off: due in 26 h, would 35230 up (BROKEN). On: due in 2 h, 35231 up (FIXED). Errors 0.

## Overlap
`datecallhours` (#1456) changes the date-call alarm hours, not this call. No NRaas, zoezoe or simler90 code read.
