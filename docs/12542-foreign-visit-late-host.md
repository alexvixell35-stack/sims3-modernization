# 12542. A visit from abroad is called off while the guests are on their way (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ForeignLate.cs`, check in `ForeignLateChecks.cs`. No tuning value changes.
Code claims are read in the decompiled code (`ForeignVisitorsSituation`, `HostedSituation`); that the guests need longer than one pulse is inferred. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `foreignlate` | on | 120503 / 120504 / 120505 | the visit is not called off while a sent guest may still arrive |

## Cause

- Friends from abroad are booked for 9:00. When nobody of the household is home, EA tries again every 15 minutes and sends the guests when a host is there.
- After sending, the visit is in the state `FailedToStart`, also when sending worked. From two hours after the booked time on (11:00), the 15-minute `Pulse` takes "nobody has arrived, not inviting any more" for a no-show and ends the visit.
- So guests sent close to 11:00 or later have at most 15 minutes. `Exit` also clears the callbacks of their way to the lot: when they do arrive, they are ordinary visitors.

## Fix

- One hook on `ForeignVisitorsSituation.Pulse`. It leaves the pulse out while nobody has arrived, EA has finished inviting, a sent guest is on the list and it is before 23:00 of the booked day. Before the first arrival the pulse does nothing else.
- The end of the wait:
  - EA takes a guest who fails to reach the lot four times, or who is deleted, off the list. With nobody left, EA's no-show comes at the next pulse.
  - 23:00 of the booked day, the fixed hour at which EA gives up inviting. A guest who was reset on the way loses his invitation and EA's retry alarm; the visit then ends here.
- Guests sent shortly before 23:00 have only until then, as in EA's game.

## Save and load in the middle

The fix stores nothing. Guest list, arrival mark, booked time and the pulse alarm are EA's saved data, so the wait goes on with the same end. EA saves the guest's queued way to the lot and the retry alarm too; when EA's load check drops them, the visit ends at 23:00. Without the fix in a later session, EA's next pulse calls the visit off.

## Not covered

- A visit that has begun still ends when all guests are off the lot at a pulse (EA's rule from 11:00 on).

## Test

Repro `foreignlate-force`, queue `force-foreignlate-1227`, in an ordinary home world at 13:00. It needs no World Adventures world, no trip and no known foreign Sim; the class is in the base game's code. With World Adventures or University Life installed the notices have their text.
One command makes a scratch guest away from the home lot and three visits without foreign Sims, gives each one EA pulse, and takes everything away. No visit is booked. The arrival itself is not played.

- off: guest on the way "called off": `verdict: BROKEN`
- on: guest on the way "open"; no guest left and past the give-up hour "called off" in both arms: `verdict: FIXED`
