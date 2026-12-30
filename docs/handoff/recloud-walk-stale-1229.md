# Re-clouds after a save cancelled as "walk stale" (bugfix/recloud-walk-stale-1229)

Evidence: the per-lot stamp changes when any household-scope Sim starts or ends a far route (inferred as the usual part; the
stale log names the part since 457324e4f).

## Change
- Switch `cloudedrecloudfarroute` (kCloudedRecloudFarRoute, default ON): a route ending far from the lot stamps as no route
  (`RecloudTriggerCore.StampEnd`). Near and unreadable ends still cancel.
- The commit's `RtNpcHold` re-reads every household-scope Sim: on lot, exit slot, posture, queued target, route end,
  crossing. References of a far route were not re-read there, so `RtRouteTo` now walks them for household-scope Sims (same
  roots and caps as the walk-start route walk; unfinished walk = holds).

## Checks
- Suites recloudtrigger (106 shape checks) and recloud (236/236 mutations) ok. 7 hand mutants of the new rules killed.
- fix-repro-check: 1 FAIL, `clouded-lot-repair-save-mid-sv` regexCases `pagefiles lot-back`: that entry is unchanged by
  this branch.
- No full selftest, gate or game run (release selftest running).

## Open (2026-12-29, gate work)
- Builds registered (6 rows, lineage recloud-walk-stale, commit 63764bf79); game-copy `-ea169` copies are the ea169 builds.
- EA 1.69 native `ts3native.asi.clouding-final-1229-ea169` (e883aacab3dd, source 8cb94ce3c, lineage clouding-release) built and
  pinned in the queue; dry run exit 0, `test-audit.ts --at write` ok. EA native selftest not run.
- recloudtrigger (106), recloud (236/236), fix-repro-check, fixes-require ok. No selftest-all, gate or game run.
- Merge on merge/clouding-final-1229 @8cb94ce3c: one conflicting file, tools/harness/repros.json (2 hunks; keep both, sweep-* block last).
- Design, static review, pre-mortem: docs/416 sec. 8d. Not proven: cause, gain in game, cost of the reference walk.
