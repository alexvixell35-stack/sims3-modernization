# Clouding final release head (2026-12-29)

Branch `merge/clouding-final-1229`, worktree `C:\ts3wt\clouding-final-1229`, from 6e5dbf01f. Not pushed. Nothing run in game.

## Merged, one commit each, no text conflict
1. 0344036f6 family switch (1f6534c88)
2. 6a543ad68 lot-copy minors (c2a7c6828)
3. bugfix/resort-staff-dispose-1228 @62d54a403 (5b42cda60), then @a3f90be03 (f286c06fd)
4. redemptor/unproven-lot-copy-mutants-1229 @91cd017b8 (b8c1b233f), tests only
5. redemptor/save-queue-ceiling-mutants-1229 @ca870f878: merged (f86b31161) and REVERTED (35aae9571). To bring it
   back, revert the revert after fixing the test clash below.

## Why merge 5 is out
Its mock caps op 24 length at 1024 ("as native: one read"). The family-switch case at SepSaveTest.cs "a long note file:
rewritten, no cancel line added past what the native shows" expects the uncapped result, so saveguard FAILs with both.
Open question for review: with a real 1024-byte read, `SbNoteUnmark` (CloudedSaveBarrier.cs) cuts at the last newline,
finds no other mark and clears the whole note file, so bytes past the read are dropped. Not fixed here.

## Checks
- ts3fixes + ts3agent build rc 0, 1.67 (build/steam167) and EA 1.69 (build/ea169); refs-resolve 0 unresolved on both.
- ts3native build/native: sha256 91805a08ea37. Selftest: run 3 rc 0 (quiet machine). Runs 1 and 2, with builds and
  suites running beside them, failed on timing asserts: p5c-test.h:391 (`k.hgAdmit[10] > hgA10`), p5b-test.h:455
  (`mean(1, C_STEER) < mean(0, C_STEER) && ...`). Native source did not change after the build.
- Suites rc 0: saveguard, savebarrier (86/86), switchdialog, playpick (40/40), householdexempt, waitinglocals,
  hookbodies, resortstaff, cloudedidentity (71/71). Rerun on the final head: savekept, saveguard, savebarrier.

## Builds (docs/data/builds.json, lineage clouding-release, copies in game-copy)
Set `clouding-final-1229` (+ `-ea169`): ts3fixes 125627be81ae / 65dfd41fae78, ts3agent 32393adfd7eb / a6bd0436bf36,
ts3native.asi 91805a08ea37. resort-staff-1228-ea.json repinned (asi, fixes, agent; gateBranch = this branch; ini stays
follow-up-fold-1224); dry run 0 errors, one WARN on resortstaff-off (log line not checkable).

The asi still reports 0.36.379-clrel1228, the same string as set clouding-release-1228 (05216b3a...) although native
source changed since. A version read-back cannot tell the two apart; the sha can.

## Required fixes on the head
a0b098567, 9a136a475, 06344a93d, 301a00c2d, resort staff (bf4687559, f7a9ddb73), lot repair (d46c610b3), lost-Sim list
acd7b6f2e (`ClSavedMark` no longer empties the path, `ClSavedMarkPeek` gone). farsimshadow: untouched since 6e5dbf01f,
no tracked ini or tuning turns it on.

## Next
Rule review, then (fresh agent) selftest-all --full, gate, mutants, push. Also open from the Part 25 handoff: PLAN.md and
fix-ledger rows, save-queue-ceiling finding 2.

## Pre-full-run fixes (2026-12-29)
Five checks red before the full run, all fixed, all rerun alone rc 0: check-log-paths, apply-tuning-gate, pageincollections,
swap-stack-audit (7 swaps added to the table, all with stubs), interaction-sweep-report (repros reordered only).
Source edits: queue-switch log moved to ApplyTuned, `log-path: ok` in clouded.cpp, Fixes.Bind in the deferred family
switch, `bind-ok` in the test agent (method not virtual). New set `clouding-final-1229b` (+ `-ea169`): ts3fixes
7cee2cc10d24 / fc0c0f535db5, ts3agent 32393adfd7eb / a6bd0436bf36 and ts3native.asi 91805a08ea37 unchanged bytes.
refs-resolve 0 unresolved on both; resort-staff queue repinned.

Open (fresh agent, started with this worktree as its session folder so the scope guard sees the merge branch): the full
selftest with TIMING, then push this branch to dev. The suites that read DisposeSpread.cs and CloudedFamilySwitch.cs have
not been run alone (the full run covers them).
