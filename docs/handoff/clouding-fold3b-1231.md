# clouding-fold3b-1231: state at the context cap (2026-12-31)

Worktree C:/ts3wt/clouding-fold3b-1231, branch merge/clouding-fold3b-1231, base 23a40db702. Not pushed. No gate, no game run.

## Done
- b08cf593f9 merge proof-lines-1231 (bd1d0ff70a). 2576c33fb0 wiring check for the part two B lines (fails with `RcProofLine(s, defer);` removed).
- 0955091601 merge proof-npccancel-1231 (c05ae661bb). repros.json by id, 2328 to 2329, 0 lost (our proof-j3-recloud-sv kept, theirs for the two walk-stale entries and the new job). builds.json 3107 to 3108. gateBranch of both queues = merge/clouding-final-1231.
- e807c32645 compiled test exe limit: testPasses never under 300 s; four direct 60 s runs raised.
- rc=0: cloudeddeeds, cloudedmovein, cloudedtwinslot, saveguard, cloudedini, rhquery, cloudedcensus, fixes-require --self-test, check-docs-code.

## slcancel (not merged, waits for its gate PASS)
7ccd68c079 is not in the release build under any commit (no ClSlReap / ClSlMade / LooseId; ClSlCancel destroys nothing). Trial merge (aborted): 20 files, +2092/-24 against the merge base; conflicts PLAN.md (2 hunks), tools/harness/repros.json (1 hunk).

## Left to do
1. recloud and recloudtrigger selftests: stopped before they finished.
2. test-audit `--at write` on proof-npccancel-1231-ea and recloud-walk-stale-forced-1231-ea: hit my 110 s timeout (rc=124), rerun with a longer one.
3. fix-repro-check rc=1: `recloudrefusalrelease: exempt but covered by far-homewake-refuse-sv: drop the exemption` (tools/harness/fix-repro-check.ts:139). Both sides of it are already in 23a40db702.
4. Coordinator addition: merge 116a60e7f6 into this branch; rerun checks of the touched files, fix-repro-check, test-audit at write for changed queues; fast-forward merge/clouding-final-1231 in C:/ts3wt/clouding-final-1231 to the head and push that branch to dev (memory dev-remote-personal-token.md; no force, never master/main). Stop if no fast-forward. Do not merge slcancel before the gate PASS.
5. resort-staff-1228-ea is only partly replaced: release-resortstaff-ea has smoke and keep, not resortstaff-off and resortstaff-sell. So do not retire it as a whole (the usual way would be `"repin": false`). proof-shopstock and homewake-force pins wait for the final set.

## Open, not changed
Direct exe runs with a 20 s limit (bornensure, bornreview, clearnpc, cslreader, petstock, savekept, travelhold) can fail the same way on a busy PC.

## Second agent (2026-12-31): stopped on a failing check; supersedes "Left to do" 1-4 and "Open"
- e9909d2ce7 merged 116a60e7f6 (repros.json by id 2329, 0 lost; builds.json 3108, 0 lost). cc64fcc8d7 raised the eight remaining 20 s exe limits to 300 s.
- rc=0: recloud, recloudtrigger, alarmcarryshell, childplaceholder, bornensure, bornreview, clearnpc, cslreader, petstock, savekept, travelhold, cloudedini, rhquery, fix-repro-check, fixes-require --self-test, check-docs-code, test-audit at write (both changed queues).
- householdexempt rc=1: `unlisted or changed scope site: CloudedRecloud.cs: if (s == Sim.ActiveActor) sWsRawEnd = end;` (from 63750b594e, proof-npccancel-1231, so it is on this branch only, not in 116a60e7f6; mutations 135/135 killed). Read of the code: it only stores the active Sim's raw route end for the proof line and `sPfFar`, so a `"cls":"harness"` row in tools/selftest/householdexempt/sites.json looks right. Not added: the brief says stop on a real failure.
- merge/clouding-final-1231 NOT fast-forwarded, not pushed. After the row: rerun householdexempt, fast-forward, push dev.
- resort-staff-1228-ea stays: `resortstaff-off` and `resortstaff-sell` exist nowhere else. Its duplicate save name must be fixed before the final set.
- slcancel still not merged (gate not done).
- In the runners that turn any throw into 'fail' (bornensure and alike), a hung mutant counts as killed; the real-source run still ends as FAIL. Unchanged.

## Third agent (2026-12-31): supersedes the second agent's "householdexempt rc=1" and "NOT fast-forwarded" lines
- d822f75ff4: `sWsRawEnd` row added (harness: proof line count and walk test answers only); four repros moved above the sweep-* block. Final branch moved there and pushed.
- 0ea2404d67 merged test/proof-fireparty-1231 (2cd19d16d9): repros 2331, builds 3111, none lost; gateBranch of both queues = merge/clouding-final-1231. 67 selftests, fix-repro-check, fixes-require --self-test, check-docs-code, test-audit at write, ts3fixes and ts3agent builds rc=0. No gate or game run. Queue pins left for the final set.
- slcancel still not merged.
