# native-stale-review-1229 handoff (from 8cb94ce3cb)

All eight findings are fixed: 1 `b3c878a067`, 2 `aafaad7b08`, 3 `e05c62a6d6`, 7 `22ee7b5e35` + `55680ff9d2`, 8 `22ee7b5e35` + `55680ff9d2`, 4, 5, 6 `45587c2864`. Finding 6 was not fixed on the sliced branch.

Offline tests in `clouded-test.h`: 1 to 8. Behaviour mutants of 1 (line 596) and 2 (line 1870) fail the selftest; the new 3-8 tests were not run against reverted code. `native/ts3native/build.cmd out`, then `out\selftest.exe --clouded` PASS.

Behaviour to know:
- A busy `.older` mark answers the page-in with -8 (asked again). A lasting denial counts as no mark after 30 s (`ClBusy`).
- A save check that found records missing no longer stands for the next save, so the accepted save also gets the backstop copy (second safety copy).

Left: join with the other four save branches, then selftest-all, gate, builds.json. Game run needed: clouding correctness queue (save, load of an older list, recskip short save).

Overlap with `bugfix/native-save-review-1229`: both edit `clouded-test.h`. `bugfix/native-sliced-review-1229` edits `clouded.cpp` and `clouded-test.h` in other hunks.

## Second review round (2026-12-29)

Done, built with `build.cmd out`, full native selftest PASS on the first run (no rerun), `clouded: PASS`:

- Denial clock restarts on every `.retry` / `.older` read (`ClMarkErr`).
- Mark unreadable for good = taken as there. `.older`: page loads filtered, damaged mark stays. `.retry`: page kept and told (existing "may be missing" notice), never restored, older row loads filtered. ERROR logged. The lot is not held.
- Stale log no longer says "page kept, not restored" when the row took an older page (log text only, no test).
- Safety copy once per save and missing set (`RkCopyHolds`); existing copies never deleted.

## Third round (review of 7a7dbd0ccc)

- Major fixed: a complete save clears `g_rkCopied.made`, so the same records missing again are copied again.
- A gap over 30 s between two denials starts a new denial (`ClBusy`).
- `ClOlderCarry` / `ClStaleCarry` wait for a busy mark, up to 2 s each per save. The save is never refused.
- Finding 5 done: each fix reverted and `selftest.exe --clouded` run; each fails (two by access violation: -8 on a busy `.older`, busy `.older` not overwritten).

Known limits:

- A mark still busy after 2 s, or unreadable, at save time does not get that save's clock. `.older`: a later load of that save loads the page unfiltered (objects may load twice). `.retry`: a later load of that save does not take the newer page as its own (lot shows the older state; the page stays under its `.keep` mark).
- `ClOlderRow` -8 has no end on a sharing or lock violation, out of memory, or over 64 denied files (slots recycle).
- A retry mark denied for good: the row's page is filtered only when no other page of this save was judged; else duplicates are possible, as before. (Replaces "older row loads filtered" above.)

Finding 2 claim (`.older` through the duplicate filter loses nothing): verified for what is dropped, with one limit. A record is dropped only if another copy exists: the object is live off the lot (`clouded.cpp` `ClBesideSkip`, `away`), or listed in a re-clouded lot's newer page or a deferred lot's id line (`ClElseSkip`). Limit: the second kind is on disk only; if that lot's page later fails to load, the object is only in the older page file. Records past the skip cap stay (`ClElseAdd`).

Left: join with the other branches, selftest-all, gate, builds.json. Game run: clouding correctness queue (save, load of an older list, recskip short save). Expected conflicts: `clouded-test.h`, `clouded.cpp`, `savewrite.cpp`.

## Fourth round (delta review of fb6b3bfca7)

- The red build at fb6b3bfca7 was C4456 (`/WX`): test locals shadowed outer ones in `clouded-test.h`. Renamed (`marks`, `closer`).
- Older mark busy at save time is logged once per row, after the wait ends.
- A denied file polled slowly never reached the 30 s ceiling: the page-in backoff (`CloudedBorn.cs:1816`, 5 s doubling to 5 min) exceeds the 30 s restart gap once a lot has earlier counted failures [verified, read]. Now: reads over 30 s apart need a third denial; over 10 min apart they start over (`ClBusy`).
- `build.cmd out` and the native selftest PASS on the final tree. Mutants killed: "denial gap", "slow poll", "retry busy not rewritten"; control PASS.
- Mutant runs need a fresh TEMP each: an aborted mutant leaves files that fail later runs.
