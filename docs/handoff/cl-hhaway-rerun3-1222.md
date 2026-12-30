# Handoff: hhaway rerun3 (hs only), 2026-12-22

- Chain hhaway-rerun2b: queue status 6 PASS, hs FAIL (soft, hollow count). No FAIL lot, no census loss.
- hs: 13 of 15 required lots re-clouded. `0xE56F003C72E302C0` and `0xE56F003D39938230` refused twice with "a Sim is on the lot".
- Cause: with unloaddesim on, `RecloudDecide` lifts that rule unless the household walk reaches the lot (`RcFactsBody`, `DesimClear`). Verified for D39938230: rerun1 logged `recloud refers ... house-walk=complete via=Diner`. Inferred from the code for C72E302C0.
- Fix: `tools/harness/clouded-sweep.ts` counts it as by design after the retry, only when `Ts3Fixes.Fixes.UdOn` reads True. The live read is not proven yet: if the reflect call fails, the lot stays a transient refusal and the job goes hollow again.
- mh is a real PASS: 9 of 9 required lots, 6 refused by design, `required kGraveyard,kHangout: ok`. kHangout: 1 swept. kGraveyard: 0 swept, 1 refused by design (rabbit hole, step key `refusedOk`), so mh proves nothing about graveyards.
- The mh HOLLOW came from running master's `verdict.ts`, whose rule `/hollow/i` matches the world name "Midnight Hollow". This line has the fix (88f408231e, with a self-check on that line) and says PASS; master does not have it yet. Read clouding results with this worktree's `verdict.ts`.
- STALE-PIN on all 7 jobs: propagate.ts stopped with ENOENT (doubled worktree path). Every row loaded ts3fixes 1220b, built from 0aa9d3d09c, which holds the keepnear fix; the rerun3 queue pins the same package. STALE-PIN only adds text to the reason, it did not cause the HOLLOW.
- mv reads MISMATCH in both versions (lot `0x08F3004CBB58CD90`, `state=differs n=4`, MagicGnomeBase.mCanKick x2 and more; census 235/235 equal). Another agent has it on its own branch.

## Next
1. When the clouding fold's selftest and gate are done: `node tools/selftest-all.ts` and the gate on this branch.
2. Run `tools/harness/queues/clouded-sweep-venues-hhaway-rerun3-1222.json` (one job, package 1220b, no build; mh needs no rerun). Start it from inside the worktree with `TS3_PROPAGATE=0` and the relative path; an absolute path made propagate.ts double it. test-audit.ts prints a J line for the hs repro (hollow in its last 2 runs): ts3-test-auditor has not judged it.
3. Bring 88f408231e to master (it arrives with the clouding merge, or cherry-pick it).
4. `propagate.ts add` for this fix has not been run.
- The rerun3 queue has its `[/]Users[/]` regexCases sample back, with the placeholder user name `x` that the pre-commit hook accepts (as in `clouded-festival-1209.json`). Audit: no V line. Dry-run: preflight ok, 31 ok, 0 fail.
- By design now also needs `RcRefersLine` (asked right after the refusing poll) to say `house-walk=complete via=<name>`: an incomplete walk, `via=-` or a call error stays `refused`. The answer is in the lot's row.
- Limit: `RcRefersLine` prints the last facts of any lot under the id it is given. A re-cloud check by the game itself between the refusal and the call could answer for another lot. The live call is not proven yet.
