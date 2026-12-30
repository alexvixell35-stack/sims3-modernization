# trip-short-wait-1228: a stuck lot no longer holds a trip

Branch `bugfix/trip-short-wait-1228`, base 64c7d9324. Code and travelhold selftest done; docs and queue not.

## What changed
- `CloudedTravelHoldCore`: one attempt and one retry without progress (`kDryTries` 1), 200 ms gap.
- `CloudedCore.SaveRetry`: while `TripWait` is set, the page-in wait ends after 1100 ms with no lot coming in. Before this, each
  attempt could wait `kSaveRetryTravelMs` (30 s) inside `SgRetry` [inferred from code, not measured]. The flag stays on after a
  stuck hold so the trip's own save does not wait again; it ends with a good hold, a cancelled trip or a world quit.
- Trip home: the 60 s rounds were unreachable (`ThTry` never returns false) [verified by reading]; removed. The one hold now sets
  `sThLast` (loads beside, as the last round was meant to).

## Static review (own diff)
- Household rule: no new teleport, fake or save-data path; only how long a page-in is waited for.
- Full copy before a stuck lot is written over: the trip's own save calls `SgCopyDeferred` (`CloudedSaveGuard.cs:944`), unchanged.
- `TripWait` is a static: a save that ran between a stuck hold and the world quit would also get the short wait.

## Pre-mortem
- A lot that needs more than 1.1 s with nothing else coming in is now left out and warned about, where it would have come in before.
- `sThLast` in the trip home hold can leave a doubled spawn on a lot (same rule as a travel save).
- One slow `CbPageIn` of a stuck lot is not interrupted: the 1.5 s is a wait limit, not a measured total.

## Left to do
1. Top-level design doc (number via `registry.ts reserve`), docs/index.md line, PLAN.md, fix-ledger rows.
2. EA queue, dry form only: one lot forced out, trip, save away, return, lot whole; HOLLOW if no lot was clouded at departure
   (see worktree trip-return-hold-1228).
3. Mutants not run (two new lines in `CloudedTravelHold.cs`, `TripMore`/`SaveRetry` in `CloudedCore.cs`).
4. Confirm the EA 1.69 compile used `game-copy/assemblies-ea169`.

## Second agent (head after 2b1ddfb5e), stopped at the context cap

Done:
- Progress signs (commit 2b1ddfb5e): `CloudedCore.TripMore` + `CloudedTravelHold.ThTripSign`: lot in, more objects on a lot still out,
  flight / slice ticks / finished slices / lag lot changes, a flush still settling. 1100 ms of nothing and two quiet looks end it;
  ceiling `kSaveRetryTravelMs` 30 s per wait (a crawl: up to 2 waits in the hold, one more in the trip's save).
  Replaces the pre-mortem line about a lot needing more than 1.1 s.
- travelhold 20/20, shape 25 checks. Build with `TS3_REF_DIR=<worktree>/game-copy/assemblies-ea169` ok;
  `refs-resolve-check --game <full path>/game-copy/assemblies-ea169`: 0 unresolved (a relative name prints "skipped").
- Doubled spawn (item 2), by reading, no code change: `sThLast` makes the hold run `SgLastTry` (`CloudedSaveGuard.cs`, `SgRetry`
  end). It loads a deferred lot beside what stands there; a placeholder in use stays (`CloudedBorn.cs:1343`), so that one object
  can be doubled in a save. Not new: the trip's own save is a travel save (`CloudedBorn.cs:1930`) and `SgRetry` runs `SgLastTry`
  for `travel` anyway (sec. 233, docs/370 line 10270: a doubled spawn is better than a lost lot). No second load: a lot that is in
  has no row (`CbPageIn` returns early).
  Not proven: that the hold's and the save's last try are equal in every case, that no cleanup removes the spawn
  (`CbSpotTwins` is diagnostics only), that a page never holds a Sim [inferred].

Left: mutants of the new lines (5 in `CloudedCore.cs`, travelhold), savebarrier once, EA queue (item 5), design doc + pre-mortem +
static review, docs/index.md, PLAN.md, fix-ledger.

## Review fixes 2026-12-28
- Done: TripWait scoped to trip saves and cleared on abort; pending drop = progress; set_speed normal before the trips in trip-wait-stuck/slow-1228. See docs/1073.
- Pre-existing fails (not from this diff, by reading): savecomplete shape "no page-out in the save window", directsave shape "recheck right before the write". Both regexes are stale.
- Not run: full selftest, gate, gate mutants, EA compile, game. Packages with these sources need a rebuild.
- tools/selftest/saveaudit/run.ts: stubs and anchors updated for the lane and review changes; if it still fails, finish there.
