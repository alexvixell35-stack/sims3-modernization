# 1073: trip short wait, a stuck lot no longer holds a trip (2026-12-28, selftest only, NOT RUN)

Branch `bugfix/trip-short-wait-1228`, base 64c7d9324. Working notes: `docs/handoff/trip-short-wait-1228.md`.

## Design
- Travel hold (`CloudedTravelHoldCore`): one attempt and one retry without progress (`kDryTries` 1), 200 ms apart, then the trip goes with a lot notice.
- `CloudedCore.SaveRetry`: while `TripWait` is set, the page-in wait ends after 1100 ms (`kTripStuckMs`) with no sign of progress and two quiet looks. Signs (`TripMore` + `ThTripSign`): a lot came in, more objects on a lot still out, flight or slice ticks, lag lot changes, a flush settling. Ceiling stays `kSaveRetryTravelMs` (30 s) per wait.
- Trip home: the 60 s rounds were unreachable (`ThTry` never returns false) [verified by reading] and are removed. The one hold sets `sThLast` (loads beside).
- No new switch. Household rule: no new teleport, fake or save-data path; only how long a page-in is waited for.

## Static review (own diff, 2026-12-28)
- The full copy before a stuck lot is written over is unchanged (`SgCopyDeferred`, `CloudedSaveGuard.cs`).
- Review fixes: only the hold, travel, town-move and Edit Town saves read `TripWait` (`SaveRun.sSgTrip`, `CloudedCore.TripStop`); a player save never does. A thrown `EditOrig` and the sweep of an ownerless freeze clear it (BoardOrig true then no trip, HomeOrig returns without leaving: cleared by the sweep, up to `kStaleMs` later). That the Edit Town save runs inside `EditOrig` is [inferred].
- Review fix: `ThTripSign` counts a pending drop destroy as progress until `RcDropStuck` (`kDropStuckUs` 5 s); before, a lot was left out about 2.1 s after its flush [verified by reading]. Mutants for the two fixes: 4/4 killed (travelhold).
- Mutants (each selftest alone): travelhold 33/33 killed (after retargeting one stale mutant line and dropping one whose code is gone), savebarrier 8/8, save overlap 36/36, queued save 84/84.
- EA 1.69 compile and `refs-resolve-check`: ok (handoff).

## Pre-mortem
- A lot crawling with gaps over 1.1 s and no watched sign is left out and warned about, where it came in before.
- A lot that crawls without end waits up to 30 s twice in the hold and once more in the trip's save.
- One slow `CbPageIn` of a stuck lot is not interrupted: the limit is on waiting, not a measured total.
- A queue run where the whole page-in takes under 1.1 s proves nothing about slow lots: it reads HOLLOW.

## Queue `trip-short-wait-1228` (written, not pinned, not run)
- `trip-wait-stuck`: page-ins refused, trip, save away, return, named lot whole. STUCK within 10 s.
- `trip-wait-slow`: page-ins work, lots clouded at departure, hold ends `go` after more than 1.1 s, named lot in the home save and whole after the return. There is no slow-load test aid, so the slowness is the game's own.
- HOLLOW if no lot is clouded at departure. Pin asi, ini, fixes and agent packages before a run.

## Open, the merger must settle
- One in-use placeholder can be doubled by the trip-home hold: `sThLast` runs `SgLastTry` (`CloudedSaveGuard.cs:707`), which loads beside, and an in-use placeholder stays (`CloudedBorn.cs:1343`). **Not proven harmless.** By reading, the trip's own save already takes the same path for `travel` (docs/370 sec. 233), but it is not proven that the two are equal in every case, that no cleanup removes the spawn (`CbSpotTwins` is diagnostics only) or that a page never holds a Sim [inferred].
