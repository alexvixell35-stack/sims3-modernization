# Re-clouded lots come back nearly empty (2026-12-13)

## The line of a short page-in (part 2)
`recloud: FAIL page-in short lot=0x<16 hex> found=<objects on the lot> stored=<objects of the row> lost=<n> source=<census lines> first <lines> rc=<native> after=<re-cloud drop end | re-cloud drop flush (why)> <ms> ms before why=<who asked> path=<sliced|one-call> load=<n>`
- Forbidden in every job: `NEVER_LOG` in tools/harness/queue.ts (`recloud: FAIL page-in short lot=0x\\w+`), also when a retry repairs the lot. A job that breaks a lot on purpose uses `neverLogControl`.
- Repaired: `recloud: short page-in repaired lot=`. Given up on: `recloud: ERROR short page-in not repaired lot=`.
- Counters: 9336 short page-ins, 9337 repaired, 9338 given up on.

## The shared "short" mark
`Fixes.sSgPartial` (CloudedSaveGuard.cs, Dictionary lot id -> loads so far). `sSgPartial.ContainsKey(id)` = part of the lot's page is in, the rest is not: the native row and the page file are kept and the lot is still out, so `SgOut()` lists it too. Set in `SgPageInEnd`; cleared by a page-in that is whole and at world quit. A page-in that gave 0 objects is not marked: only `SgOut()` lists it. It was a Dictionary to bool before: read it with ContainsKey.

## Part 2, built (not run in the game)
- `SgLoaded` (called by `CbPageIn` right after the native load, before the binds and native `Done`) compares a re-clouded lot with the census of its page by `SgPageShort`, the rule `RcFinish` already used. Short = rc -23: `ClRowEnds` keeps the row and page, `RcFinish` does not run. It does not depend on timing and also judges rc 0. No native change.
- Not counted as lost, by the existing rules: effects (no object id in their line), objects alive elsewhere, replaced ones of the same class, boat objects, trees and stations EA merged. No tolerance.
- [measured] 92 re-cloud page-ins in 40 logs of 10 days: 54 ended census=equal although native had loaded fewer objects than the row (35/47, 694/726). [inferred] None of them would be short: an equal census with a new object id is possible for effect lines only.
- Retry: after 5, 10 and 20 s, at most 4 loads, from the same page. `ClBesideSkip` skips what is in; placeholders that are on the page are no longer destroyed first. After the 4th load only a save loads it again.
- EA 1.69: `ClBesideSkip` is off, so `SgHold` stops every second load. No duplicates; the lot stays short and normal saves are refused until the world is loaded again.
- Household: the re-cloud gate takes no lot of the active household (home, property, active lot, near, unknown scope; `CldHeld` as a hard check) [read in code, gate list only]. A household can move into a lot that is short: the rest of the page then loads, and nothing on that lot is destroyed first.

## Not done
- NOT compiled: ts3fixes and native (Steam, EA). Native selftest NOT run (no native file changed). selftest-all and gate-check NOT run.
- queue.ts: the NEVER_LOG entry and its cases are written, its self-check was NOT run (no queue.ts process while a chain runs).
- Mutants of CloudedSaveGuard.cs: 98 of 100 killed; the test of one and the text of the other survivor are fixed, see the commit for the rerun.
- Pre-mortem: (1) an object the page cannot hold and that is neither an effect nor alive would read as short, and its saves are refused; (2) an object the player sells from a short lot comes back with the retry; (3) a placeholder on a household's short lot stays beside the page's own; (4) page-ins that gave 0 objects now fail jobs too.
- PLAN.md and the fix ledger have no entry for part 2.
- Live proof: ip-clouded-sweep-1208x3 on a build with this branch: no FAIL line and `recloud in ... census=equal`. The retry itself needs a job that breaks a page-in on purpose; no such op exists yet.

Branch `bugfix/recloud-drop-settle-1213` from `merge/integration-1212d` (b87fec520). Found in `ip-clouded-sweep-1208x3`, build 0.36.348-int1212c.

## Facts [verified, log]
- Final object counts after the page-in: 0x08F3005353628460 1/22, 0x3A7A005540D45F10 5/122, 0x3A7A005540D45F00 5/102, 0x08F3005363F382A0 1/14 (two NPC houseboats and their ports). Nothing filled them until the next world load.
- Native read `objects 1 (vanilla 22)` from a page written with 22 objects (check passed), rc -21. `ClRowEnds` ends a row at rc -21 with objects > 0, so no retry follows.
- All four page-ins came right after the unit's drop ended by itself (`must-load: near the camera`). In 202 native logs of 9 days no other page-in has this pattern.

## Cause
- [inferred] The game finishes a drop's destroys between frames; a page-in before that loads almost nothing. docs/370 section 114 has the same symptom for a flushed drop and waits 1 s. A drop that ended by itself had no wait.
- Why EA skips the records is not known (`identity collisions=0`).

## Part 1, done
`RcSliceEnd` stamps every drop end, so the 1 s wait covers it. Recloud selftest passes (mutations caught). ts3fixes NOT compiled, full selftest-all NOT run, NOT run in the game.

## Save guard in 1212d [read in code, not run]
`RcFinish` calls `SgJudge(k, r.Census, ...)`, so a short re-clouded lot is counted (9335). It refuses the FIRST save only; later saves write the short lot unless `kCloudedSaveRefuseShort` is on.

## Proof run
`ip-clouded-sweep-1208x3` first, on a build with this branch. Wanted: `pagein-after-flush lot=` deferred lines for lots whose `recloud: sliced lot=` line has no `flushed-by`, then `recloud in ... census=equal`. To prove the trigger: a build without this line and a forced page-in in the frame of the drop end gives `objects 1 (vanilla N)`.

## Open
- clouded-sweep-ip step 12 (recloud asked while a unit is busy) is NOT fixed; sv/bp/ap entries not checked.
- Refused snapshot (`thread 36128 (start msvcr80.dll+29e1) exited after the snapshot`) and the stall at step 15 (left 5, 102 s): not investigated. Step 15 ran after the world went back to a snapshot or a fresh load.
- BP movie set 0xF590003350CDCE20: slot empty (`has=0x0/none:own=0xA820F8A6`), kept piece alive: the case `CbMovieSetReslot` repairs. Not run.
