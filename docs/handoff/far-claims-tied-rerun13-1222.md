# far-claims-tied rerun13 handoff (2026-12-22)

State: WIP. Only the merge of `bugfix/gap2-faraway15-1221` (84e918d3f) into 203c6529e is done. The fix for the missing residents is NOT written.
No package, queue, counter reservation, ledger or docs/51 row yet. The merged mod has NOT been compiled.

## Merge
- Cause of the whole-file conflicts [verified]: the claims-tied branch had turned three LF files (CloudedRecloud.cs, RecloudCore.cs, RecloudTest.cs) into CRLF and docs/405 from CRLF into LF. All four are back to the merge base's endings.
- RtCrossesOp kept; RtFeedScan, its selftest case and three of its mutants dropped. RouteCancelsKeeper (early cancel) and RouteWaitStep (route wait) both kept.
- householdexempt/sites.json: the RtCrossesOp row plus both RouteCancelsKeeper rows.
- On the merged tree: recloudtrigger, unloaddesim and householdexempt exit 0; recloud 298 checks PASS, its mutant pass was stopped at about 115, unfinished.

## Facts for the fix [verified in the rerun12 ts3native.log]
- Line 3788: home 6C11001D6BAE29A0 was clouded once (343 objects), so FFD200F68991EE10 did not block then. It appears only at line 6808, the refusal.
- Order at the second try: 6780 far-take, 6787 answer `desim kept: desim in flight 2` (a retry), 6797 far-held, 6798 far-confirm, 6808 final refusal.
- The class of the object is not in the log. The refusal line prints only the id: add type name and current lot to it (CloudedRecloud.cs RcObjectsRefusal).
- Order in RcOutIter: ClearArea (takes the residents), then RcRouteClear, then RcObjectsRefusal. The object check therefore always runs after the takes.

## Plan
1. Refuse before the takes: run only the "its current lot is another lot" test over rkDrop before RcRouteCancelEarly / ClearArea. Do not move all of RcObjectsRefusal: "in use" and "held by a Sim" are what the takes clear. Whether the condition exists before the takes is unknown (the takes could cause it), so step 2 is needed in any case.
2. Release on a final refusal:
   - Final or retry: reuse the test at CloudedCore.cs:1000 (`(retry)` or ` in flight` = retry). Check the ` in flight` time limit in RcStep (CloudedRecloud.cs, LimitHit "queued-take-out"): there a retry text becomes final. `census moved, retry in flight` is a retry.
   - Hook where every op ends, not inside RcOutIter's many `yield break`s: find the shared end next to `sRcRouteCancel.Clear`.
   - Keep the take lot for resident takes too (sUhFrom holds visitors only; UhTake.L is lost in UhTick).
   - Both orders: Sim already held = mark it for one wake; take still pending in sUhTakes = mark the take, wake it once when UhTick holds it.
   - Wake through Ft4Frame's existing home wake (one Sim per real second). Clear the mark at the wake, at Ft4 drop (FarSimT4.cs:127) and in UhReset. Unmark if the lot does go out.
   - Loop risk: the born-second-pass feed may take the same home again after the release, be refused again, and so on. Check its cooldown after a final refusal; step 1 removes the known case.
3. Cases and mutants in tools/selftest/unloaddesim: final releases exactly once, retry releases nothing, refusal before the takes.
4. Then package, queue from rerun12, dry run, test-audit, docs/51, docs/405, PLAN.md, fix ledger.

## Counters
Reserve with THIS worktree's tools/registry.ts. The main checkout's copy is older and lacks the maintainer block 9200-9999, so it answered "maintainer blocks full, ask Rodney" (C:\ts3wt\_reserve-rerun13.log). No row was written. 9671-9677 is taken by fpsafecap-1221.

## Gate base
203c6529e is gated. 84e918d3f is NOT gated or pushed as of the lane line, so with base 203c6529e this lane's gate also covers all faraway15 changes. That is correct, only larger. If faraway15 is gated first, the base stays 203c6529e.
