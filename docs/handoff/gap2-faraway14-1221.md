# Handoff gap2-faraway14-1221 (2026-12-21, EA laptop)

Done: fix 7689d3859 (RtCrossesOp, docs/416 sec. 8b), selftest-all 217 PASS 0 FAIL (stamp VOID: docs edited mid-run, rerun needed),
EA build ts3fixes.package.gap2-faraway14-1221-ea169 sha256 b3af2d76805a3602f22b4419431cb4c91220526ae3fa04dc5b77e62ee66e5c72
(staged in main game-copy, builds.json 8cdb2da5b, lineage gap2-rerun7-ea169), queue clouding-gap2-rerun14-faraway-1221 (dry run green),
pushed to dev. Worktree now has a game-copy junction (unlink before removal).

Next:
1. `node tools/selftest-all.ts --max-hours 2` in the worktree (lane stamp on the final tree).
2. `node <main>/tools/harness/gate-check.ts --branch bugfix/gap2-faraway14-1221 --base 190a35df2` (merge-base of the last gated head 7e5f75b49).
   Stale stamp after a clean `--failed`: cherry-pick ecce67e64 (bugfix/selftest-failed-stamp-1221).
3. Main checkout: `node tools/harness/hide-spawns.ts --lint`, then detach.ts chain gap2-faraway-rerun14-1221 --after cancel-first-ab-rerun2-1221
   (order timestatue7-rerun6 > festival-rerun12 > cancel-first-ab-rerun2-1221). Audit `unregistered-pin`: auditWaive for that only (dev 4833a33c6 form).
4. propagate.ts add bugfix/gap2-faraway14-1221 --kind game --scope recloud,routecross --queue tools/harness/queues/clouding-gap2-rerun13-faraway-1221.json --job gap2-far-away --any-world --fail "<rerun13 FAIL text>".
5. PR #3 post: cause (C:\ts3wt\_selftest-logs\handoff-gap2-faraway14-1221.md top), fix 7689d3859, chain name.

Fold overlap: ca914df93 (bugfix/far-claims-tied-wake-1221, also in feature/far-take-child-beeper-design-1221, feature/far-take-teen-elder-1221)
edits the same RcRouteClear line (`bool cross = ... || Cb2Feeding`, RtFeedScan) and the same selftest pins (recloudtrigger run.ts line 51/245,
householdexempt sites.json). Conflict expected; keep RtCrossesOp (it covers the feed op), RtFeedScan then redundant; keep their mutants that still apply.
t4 lanes (t4-wake-reentry*, farsimt4-nosim) not checked for RcRouteClear edits.
