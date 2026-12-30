# Handoff: trip smoke, harness fix for the chain190 FAIL (2026-12-30)

Cause: C:/ts3wt/_selftest-logs/triage-chain190-1230.md (harness bug). No code changed yet; only the run rows are committed.

## Done
- Step 1, order confirmed in the 0702 rerun1 ts3native.log (log-lines, file order), lot 0xF5900032D8AD2250: page-written, recloud out objects=15,
  pagein-after-flush deferred cause=settle, 6x page-in rc-fail, born pagein-native rc=0 objects=15, recloud in census=equal 15/15, save: start #5,
  save: end #5 result 0. No "save kept paged". The log has no per-line time.

## Next (all in tools/harness/save-matrix.ts unless said)
1. lotsInCheck (~line 741): own-lot proof = in [max(off, previous save start, world quit), save start): "born pagein-native lot=X rc=0 objects=N"
   then "recloud in lot=X census=equal". N>0, or N=0 when the last "recloud out lot=X" had objects=0. The old "recloud save page-in objects>0" line
   alone no longer counts: update the self-check cases at ~line 487. Also fail on "save kept paged lot=" in the window. Mutants: rc-fail only,
   census=differs, success after save start, other lot's success, kept paged.
2. New whole-log check: every "recloud save page-in lot=X .*rc-fail" needs that same success before the next "save: start" (none = FAIL).
   Needed because travel saves (made by EA) are not in saveChecks. Add as a row after the case loop (~line 1455) only when rc-fail lines exist.
3. Queues release-0-trip-smoke-ea, -rerun1-1230-ea, release-1-matrix-ea: logForbid "(threw|rc-fail)" -> "threw" (+ regexCases); note: save-matrix.ts
   judges rc-fail (a regex cannot express "followed by success"). All their jobs are run.matrix.
4. Found bug: record() (~line 1318): a pending case prints "PENDING" and its failed checks without "FAIL", so queue.ts reloadFinal can drop them and
   PASS. Print "FAIL: <check>" lines for pending cases. Do this before item 5.
5. Reload proof: new flag --trip-reload on the travel case (not default: other queues use this case). After save travel-home/away take
   householdsNow() + takeCensus(); takeLotCensus() before the travel-home re-cloud, cloud={lot: s2.lot, objects}. Write PENDING with
   on=travel-home, off=travel-away, each side with own expected/census (reload-check: p[side].expected ?? p.expected, same for census); set
   pending: true and log "reload: PENDING" (queue.ts ~5252 then does both restarts). Extend reloadFinal's summary filter to "pending: travel".
   Loading a vacation save is untested. compareReload then compares ScriptErrors across two worlds.
6. timeoutMin: trip jobs (smoke 90, release-1 bp-trip 90) -> 120 (estimate: trip ~30 min + 2 restarts ~12 min; rerun1 ran 15.8 min to its FAIL).
7. Refusal list (brief item 7): recloudFirst why() already joins every asked lot as "lot: reason"; the run row shows the first entry without the
   "0x..: " prefix. Check the io.out "refused (N lots)" lines in the job log before changing code (they list every lot with its reason).
8. Forced version (save < 1 s after "recloud: sliced"): not a small step (recloud job is polled); describe in docs/1020.
9. Rerun queue release-0-trip-smoke-rerun2-1230-ea.json, docs/1020 (pre-mortem + static review), PLAN.md, fix-ledger row, self-checks,
   interaction-sweep-report.ts --self-check, check-docs-code, dry runs, "READY FOR GATE: trip smoke (6)" in _selftest-logs/gate-line-state.md
   (base 0e6e926ae50ae182c5b0f88d302aa34b9551c59c).
