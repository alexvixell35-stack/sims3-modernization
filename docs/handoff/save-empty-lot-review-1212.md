# Save guard: independent review (2026-12-13)

Reviewed: `bugfix/save-paged-empty-1212` at 661e0bb02, `git diff a51a05941 -- mods/ts3fixes native` (7 C# files, +324 / -31; native changes only the version string). Read-only, nothing compiled, nothing run in the game. Fix handoffs: `save-empty-lot-1212.md`, `save-empty-lot-run-1212.md`.

Every claim is marked [verified] (read in the source of this branch), [log] (counted in logs on disk) or [inferred].

## Verdict

- **First game run: yes.** The original fault is closed in the source: a lot that is out after the settle is retried with frames and, if still out, the save returns 11 before EA's write [verified]. Nothing found that can damage a save in the planned five jobs.
- **Release: no.** Three things first: a lot that can never page in blocks every save of the session with no way out (F1, F2), a partly loaded lot whose row is gone is written without a refusal (F3), and no game run has shown yet that healthy saves log no `save-guard: lot=` line (F5, F6).

## Pre-mortem: how this could hurt a player's save

| # | What happens | Likelihood | Finding |
|---|---|---|---|
| 1 | A lot stays out for good (foreign objects -7, household on a born lot, a page that loads 0 objects). Every normal save waits 10 s and is refused until the world is reloaded. The player loses the whole session. | medium: it needs one such lot per session; `born foreign-objects` is logged 229 times in the 78 logs since 12-10 [log], how many of those stay refused at a save is not counted | F1 |
| 2 | A false "lost" on a lot that is fine. With `kRefuseWhileShort = true` no save works any more. | low to medium, not measured on this build | F2, F5 |
| 3 | A page-in ends with -20 or an I/O error after part of the objects loaded. Native drops the row, managed queues no check, the guard never looks: the lot is written short, no refusal. | low | F3 |
| 4 | A lot loses objects at a page-in during play, not during the save. The guard judges only page-ins made while the barrier is up, so the next save writes it. | low to medium (same rate as today's `differs` page-ins) | F4 |
| 5 | A second save starts while the first one yields frames (autosave mod, up to 10 s window). The inner save thaws the barrier; the outer one goes on unfrozen and unjudged. | low | F7 |
| 6 | Quit with save: the save is refused, EA shows its error; whether EA then still quits is not read. The old file stays, the session is gone. | unknown | F8 |
| 7 | Travel: after 30 s the lot is written empty, only our page holds it. Known and open (handoff, open 4). | low | - |
| 8 | A household Sim stands on a short lot: logged only, written short. By rule, see section 4. | low | F9 |

## Findings

### Blocker for release

**F1. A lot that never pages in refuses every save, with no ceiling.** `CloudedSaveGuard.cs:70-81` (`SgOut`), `CloudedSaveGuardCore.cs:37-40` (`Out`), `CloudedSaveLoad.cs:704-721`.
Proof [verified]: in complete mode `Out` is true for every row that is not carried. Rows that cannot leave the set:
- `CbClearEnsure` returns -7 for good for a household-born lot (`CloudedBorn.cs:1274`, "never touched"), for a lot whose Lot object is missing (`:1265`), and for foreign objects after the retry rule (`:1280-1286`). Native then flags the row `CL_FOREIGN`, "stays born" (`clouded.cpp:2007-2011`).
- §86 "objects beside" (`CloudedRecloud.cs:2442`), which was saved as its page until now.
- a row that loads 0 objects every time (`CloudedSaveLoad.cs:481` names such a case: "rc=-21 forever").
Each save then burns `kSaveRetryMs` (10 s, 20 s when the carry redo runs: `SbRun` calls `SbRunOnce` twice and `SgBegin` resets `sSgT0`) and returns 11. Nothing ends this but a world reload. The handoff knows it (open 7) and waits for a design.
[log] 2 of 17 `clouded-savecomplete` lines on disk show `left=1` with `save=game:0` (build 1208b, cause not read): saves that worked then and would be refused now.
Smallest fix: after N refusals in a row for the same lot (2 is enough) write the save and keep the loud line and counter, or let "Save As" through. Either keeps the old file once and never costs the session. Needs Rodney's decision, same question as `kRefuseWhileShort`.

**F2. `kRefuseWhileShort = true` has no heal path.** `CloudedSaveGuard.cs:177-199`, `CloudedSaveGuardCore.cs:33`.
Proof [verified]: an entry leaves `sSgShort` only when `SgIsShort` finds nothing lost (`:188`) or at `SgShortReset` (world quit). A lost id comes back only if the object is valid again or a new object of its class appears on the lot. A later re-cloud and page-in of the same lot makes a new, healthy judgement, but the old entry keeps its old source and still counts the same ids as lost. So one alarm, true or false, ends saving for the session.
Recommendation: ship `false` (refuse once, then write, log and count every time). The player gets EA's error once and keeps the session; the harness still fails the job on the log line. Use `true` only in test builds until the sweep worlds show zero alarms.

### Before release

**F3. A partial load that removed the row is not guarded.** `CloudedBorn.cs:1661-1695`, `clouded.cpp:1967-1969`, `:2013-2015`.
Proof [verified]: `ClPageInEnd` returns -20 (load or context failed) or an I/O error; `ClDoneImpl` removes the row whenever the lot holds any object (`rc == 0 || now != 0`). Managed takes only 0 and -21 as "in" (`:1667`), so no `CbCheck` is queued, `SgJudge` never runs, and `SgOut` no longer lists the lot. The save writes it. The new -22 covers only "-21 and the row is still there".
Smallest fix: in the failure tail of `CbPageIn`, when `sSaveBarrier` and `CbIndex(id) < 0`, add an `SgEntry` for the lot (source from `SgSource`), so the write judges it.

**F4. Losses at page-ins during play are outside the guard.** `CloudedSaveGuard.cs:114` (`if (!sSaveBarrier ...) return`).
Proof [verified]: `SgJudge` returns outside a save. A page-in during play that fails its check (counter 6010) uses up its page; the next save writes the short lot. The stated guarantee ("never writes a lot that lost objects without refusing") does not hold for these.
Smallest fix: judge every page-in but only log and count outside a save for now (one line, no refusal), read the rate from the next runs, then decide. Not for the first run.

**F5. Count rule for deferred lots can raise false alarms and hide real ones.** `CloudedSaveGuard.cs:136-143`.
Proof [verified]: with no source ids the guard compares `CbStateMk(...).Count` plus kept set pieces with `k.N`. `CbFinish` passes its `st` after `CwtPassAdjust`, `CbPageInTreeMerged`, `CbLeftDuringWait` and `CbSettleKept` (`CloudedBorn.cs:2074-2079`), but the look at the write (`SgRefuse`, `st == null`) builds a fresh state without those four. A lot that passed at the finish cannot enter the list later, so this only matters for checks still pending at the write (`:180`): there a save-time tree merge or an object a Sim took reads as short. `CbFinish` also accepts `PageInCountSame(count, st.Outside, N, markOut)`; the guard uses a plain `<`.
Smallest fix: for a pending check call the same four adjust steps before the compare, or use `PageInCountSame`.

**F6. Most likely false alarm, by reading (not measured).** Ranked:
1. Count path, pending check at the write (F5).
2. Born lot, id path: an object of the mark that EA deletes in its own load fix-up and does not replace with the same class. Known from old logs: `RabbitHoleDoorJig` (real), `MovieSetPiece` (handled by the same-class rule), six unexplained "short by 1, diff none" on builds 1208j-p (handoff, second session). On int1212c 0 of 37. `CbRandomObj` objects (fruit, auto mushrooms, stock, transient, late pieces) are not in the mark [verified `CloudedBorn.cs:2069`, comment], so they cannot alarm.
3. Re-cloud lot: the page restores the same ids, 465 page-ins with 0 below the source [handoff]. Lowest risk.
Not alarms [verified in `Lost`, `CloudedSaveGuardCore.cs:56-75`]: food eaten or items picked up or stolen after the judgement (`StillLost` only keeps what was lost at the first look), objects in an inventory (`valid(id)`), merged trees and reassembled stations (`gone`), effects ("FX" lines have no id). Sims, pets and cars that left the lot are valid elsewhere. A bulldozed or edited lot: its ids are gone and not replaced, so it stays refused when the player does not own it (handoff lists this as open; with F2's `false` it costs one save).
The first game run must show no `save-guard: lot=` line on the healthy job; the queue should also forbid `save retry tries=` on it.

**F7. No re-entry guard on the barrier, and the yield window grew from a few frames to 10 s (30 s travel).** `CloudedSaveBarrier.cs:107-190`, `CloudedSaveGuard.cs:93`.
Proof [verified]: `SbRun` has no depth flag. Yields existed before (`CbSaveFlush`, `RcSavePageInOne`), so this is older, but `SgRetry` now holds the save open with `Simulator.Sleep(0)` for seconds. A save started by another task in that time runs a full inner barrier: `SgBegin` resets `sSgT0`, `sSgSaved` is replaced, `RcSaveBegin` clears `sRcSaved` again, and its thaw sets `sSaveBarrier = false` while the outer save is still settling. From then on the outer save's page-ins are not judged (`SgJudge` returns) and page-outs may start.
Smallest fix: a static depth counter in `SbRun`; an inner call returns 11 with one log line.

**F8. Not read: what EA does with result 11 on "save and quit" and on "Save As".** Both go through `SaveGameHook` (`CloudedBorn.cs:1801-1807`) [verified], so both are refused the same way. Whether EA quits anyway after the error, and whether Save As leaves a partial new file, needs the EA source or one game job each. The planned queue has a refused save but no quit-with-save and no Save As.

### Minor

**F9. `CarryExempt` is true for a missing Lot and for no active household** (`CloudedCarry.cs:27-39`), so "an unreadable lot is refused" (handoff, fourth session) holds only when the Lot object exists: `SgRefuse` sets `bad = true`, then `hh = CarryExempt(null) = true`, and only logs (`CloudedSaveGuard.cs:186-190`). Unknown scope = household is the project rule, so this is consistent; the handoff sentence is wrong. The mutant "unreadable lot is written" passes only because the model world has a Lot.

**F10. Retry spam and backoff.** A real refusal (-7, -22) in `SgRetry` counts a failure every 50 ms: up to about 200 `pagein-retry-refused` lines per lot per save and a backoff of 5 min afterwards (`CloudedBorn.cs:1686-1693`), which delays the next fill of that lot in play (must-load paths call `CbPageIn` directly and are not delayed). Fix: do not count failures while `sSaveBarrier`, or stop retrying a lot after its first counted refusal.

**F11. `catch (Exception)` around `Simulator.Sleep(0)`** (`CloudedSaveGuard.cs:93`) also swallows a task reset. Bounded by the 10 s ceiling, same pattern as `RcSavePageInOne`. No endless wait found: every loop has the wall-clock ceiling of `CloudedCore.SaveRetry` and the pass cap of 4.

**F12. Name clash.** `SgPagedIn` (`CloudedSpawnGate.cs:349`) is the spawn gate; the save guard uses the same `Sg` prefix. Rename one when the file is next touched.

## The five points of the brief

1. **Barrier (`SgOut`, `SgRetry`, `SgRefuse`, `SbPass`, `SbRunOnce`).** No deadlock or endless wait found [verified]: the retry ends on wall time, `Settle` on 4 passes, and outside a task `Sleep(0)` throws and the loop spins on wall time only. What the retry waits for: the 1 s flush wait is wall time; the queued script destroys need simulator ticks, and a returning `Sleep(0)` is itself proof of a tick [inferred: that a paused game with the save dialog up still ticks script tasks; the yields in `CbSaveFlush` have relied on it since docs/412]. After a refusal: `Run`'s `finally` rolls the keep data back and thaws, `SbRunOnce`'s `finally` clears carry and queues the paged-in lots for re-cloud; no flag stays set [verified]. A second save repeats the 10 s and is refused again (F1). Travel is never refused. Save As and quit: F8. Autosave mods: F7.
2. **Guard rule.** See F2, F5, F6.
3. **rc -21 to -22 and `EndLoadHook`.** -22 is set only when the row is still listed, which native keeps only when the lot holds 0 objects (`clouded.cpp:2014`), so a healthy -21 (most born page-ins) is untouched [verified]. All 40 callers of `CbPageIn` read only the bool; they now get `false` where they got `true` plus a doomed check, which is the honest answer; `CloudedHbSailLive.cs:111` and `CloudedRecloud.cs:1973` test `rc == -21` on paths that -22 never reaches. Side effect: F10. `EndLoadHook`: with a hold it now calls `EndLoadOrig` only. The hold is dropped at world quit (`CloudedBorn.cs:539`) and when the last deferred lot is in (`CslAfterDone`), so a stale hold from another save is not possible [verified]. Not checked: which EA path calls `EndLoadObjects` a second time while the hold exists (the 1212c smoke shows it happens).
4. **Carried, deferred, household.** Carried lots are out of `SgOut` and of `ScPageInAll` [verified]; carry-save writes them itself. Deferred lots have only the count (F5); a loss hidden behind an extra object is possible and is marked `shortcut:` in the code. Household or unknown scope only logs on the short path (F9), but the out path has no household rule at all: a household-born lot refuses every save (F1). That is the one place where the household is worse off than before.
5. **Cost on a healthy save** [verified by reading, not measured]: three `SgOut` walks over a set that is empty after the page-ins, and one extra `RcCensus` per lot paged in for the save (`SgIsShort`; `RcFinish` already has that census in hand and could pass it). Estimate under 1 ms per lot, so under 5% of the page-in time the save already pays. No wait is added when nothing is out. A save that meets a running sliced drop now waits about 1 s by design.

## Not checked

- No game run, no compile, no selftest run by this review.
- `CbTreeMergedIds`, `CbStationsNow`, `CbStateMk` and `RcCensus` were not read line by line; their use in the guard is taken from their comments.
- EA's handling of result 11 in the quit and Save As flows (F8).
- The log sample is small: 78 logs since 12-10, 17 save-complete lines, 91 save page-ins (0 with `missing`, 0 `differs`).
