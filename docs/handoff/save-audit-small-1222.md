# Handoff: save-audit-small-1222 (2026-12-22, second agent)

Branch `bugfix/save-audit-small-1222` from c12459cb1b, worktree C:/ts3wt/save-small-1222 (game-copy is a junction). Pushed to dev.

## Done
- J3-1..J3-4 (8175c77672), G2-5 (6406525ba6), G2-4 (26a87cf6d3), G2-3 (29d1c0eec8).
- F5 park gate only (06b4f038b0): FpGate reads SaveInProgress() besides sSaveBarrier. savebarrier shape check updated; selftest PASS (17 shape checks, 7/7 mutants).
- Managed build (tools/setup/build-fixes.ts) on 06b4f038b0: 0 errors, 0 unresolved refs. G2-4 now compiled. Output build/ts3fixes.package; native build/small/ts3native.asi (native source unchanged since 29d1c0eec8).

## F5: rest of the design is wrong, not built
- "Move thaw to the completion CbStep polls": not needed. SbRunOnce freezes again around the write (CloudedSaveBarrier.cs:209, 235). Only the queued gap is open, and clouding steps there already read SaveInProgress().
- "Move FarSaveDone / StoneSidecarSave to that completion": CbStep's poll (BuSaveDetach) sees only SaveInProgress false, not whether the write succeeded. The point that knows the result is CbSaveHook.SaveGameHook (r == 0; it already runs PlayedSyncKey there), but it is installed only with the clouding hooks, and editing its IL needs a kept legacy copy (docs/1021 section 5). Needs its own design.
- What that leaves open [verified in decompiled OptionsModel.SaveGame: async unless synchronous]: on an async save FarSaveDone / StoneSidecarSave commit before EA writes. A failed save leaves a sidecar stamp that no save matches. [inferred] An async Save As commits under the OLD save key, so the old save's far block is replaced.
- FarObj lot re-parking in the gap: not gated; FlushParked sets a park dwell of sim time [inferred enough while the clock stands].

## Not done
1. G2-3 mutant marker ("a copy cut off by a crash has the final name"): NOT run. The selftest-scope guard denies mutant runs to lane agents; not worked around. The merger runs it at the fold. [inferred] killed: with `WCpy(part, dst)` the planted .part is never removed, so the test assert fails.
2. docs/index.md line, fix ledger rows (docs/data/fix-ledger.jsonl: J3-1..4, G2-3, G2-4, G2-5, F5 gate), PLAN.md top bullet.
3. builds.json: `node tools/builds.ts add <file> --name ts3fixes.package.save-small-1222` and `ts3native.asi.save-small-1222` with a lane lineage (not `integration`: `register` would repin integration queues to a build without integration fixes). Also pin ini and agent set entries as the queues need.
4. Queue files (design below), `node tools/selftest-all.ts`, then `node tools/harness/gate-check.ts --branch bugfix/save-audit-small-1222 --json` (check no other gate or TIMING run holds the lock).

## Queue design (two new repros in tools/harness/repros.json, one queue each; do not arm)
J3-1 `clouded-lottype-nextsave-sv`: steps 0..10 of clouded-lottype-sv; save_game Repro-J31; recloud-kind:vacant; set_speed pause; reflect_call CloudedBornCheck recloud-lottype:out:kMisc_NoVisitors; value_check reflect_get Ts3Fixes.Fixes.sSmPend.Count atLeast 1 (hollow); main_menu; load_save Repro-J31.sims3 with waitS 0 (8 passes, one a second, would empty the list anyway); value_check sSmPend.Count atMost 0 at once; delete_scratch. Check reflect_get can walk a static list's Count.
G2-5 `clouded-pageout-hhswitch-sv`: clouded-frozen-pageout-sv up to recloud-kind:venue (step 14); right after "begun" call switch_household {household:"@other"}; then the repro's recloud-in, RecloudPending 0, roundtrip differs 0; compare household inventory / owned objects of both households before and after. Need an observable that the switch landed while the job ran (recloud-poll running after the switch, hollow otherwise). switch_household refuses on vacation, University, future.
Queue format: copy tools/harness/queues/clouding-worldquit-reset2-1220.json; set gateBranch to this branch.

## For the merge
CloudedRecloud.cs, CloudedBorn.cs (CbWorldQuit line) are near bugfix/save-audit-fixes-1222 edits. FarSimPark.cs one line added.

## Background runs
None alive.

## F5: sidecar check (static read of 8cdf506425, no game run) - open, low priority
Nothing built. This is the only record.
- [verified] On an async save, FarSaveDone and StoneSidecarSave (called at DisposeSpread.cs:201-204) commit before EA writes: EA's async path (OptionsModel.cs:511-523) queues a task and returns true. Sync saves commit after the write result. Travel saves skip SaveHook, so neither sidecar is committed.
- [verified] Neither sidecar holds Sims or objects. The far file gives back only a seed, and FscCheck (farsidecar.cpp) detects a stale block. The stone line holds only a lot id and has no mismatch check.
- [inferred] After a failed async save, or an async Save As followed by loading the old save, a stone that changed lots since then can page in the wrong lot, and EA may spawn a duplicate stone.
- [verified] Far needs kFarObj, kFarObjLot or kFarObjLotShadow plus [Far] Sidecar=1, all off by default. Stone needs kCloudedBorn and [UserDiag]. One async caller found: NRaas Traveler's Save As before travel (Traveler.cs:239), when its prompt is on.
- [inferred] v0.3.6 not affected: rc4 and master lack the calls, rc5 was not read.
- Proposed fix: both functions return while SaveInProgress(); write the stone line from HmSave, which SaveGameHook calls at r == 0, using a version without that guard; leave far out of async saves. Check first: HmSave's other callers and early returns, and whether the SaveHook install (Fixes.cs:578) is conditional.
- Revisit before the far file ever holds data that cannot be rebuilt: this order would then lose real data.

## Records (third agent)
- Builds (builds.json, lineage save-small, sha256): asi eb30143bab19, ts3fixes 7a3d0955253b (rebuilt from 8cdf506425), ini b0daf342053a, ts3agent 9e8034f9b30d; files in game-copy/*.save-small-1222.
- Queues save-small-j31-1222 / g25-1222 dry-run only, not armed. G2-5 has no owned-objects observable for the two households; only job-still-running (hollow) plus round trip.
- pr-preflight push warning: its default base origin/main is stale, and `git diff` against it overflows (ENOBUFS). Against c12459cb1b: no problems.
- Left: full gate if not run below, G2-3 mutant (merger).
- NOT run (context cap): node tools/selftest-all.ts, then gate-check --branch bugfix/save-audit-small-1222 --json. No gate or selftest was running at 8cdf506425+records.

## Review fixes (all five items done; no game run, nothing armed, no merge)
- 1: .part rename retry (71f28b834f). 4: HhTest byte (06fa5060e2).
- 2 (G2-5, 356a0c732f): repro and queue require the owner re-ask line with asked > 0. It only logs when a later ask of one take-out runs under another household, so a job cannot pass without the switch between asks. Timing unproven: a miss FAILs although the fix may be right (ledger queue field says so).
- 3 (J3-1, 0ff7e573cb): requires the world-quit cleared line n >= 1. Arm j31-old (cfold1222d asi/ini/fixes, not repinned) is expected to FAIL.
- 5 (f98f649c41, 79ea9ca82c): ts3native 0.36.373-savesmall1222; asi and fixes package rebuilt, re-registered (lineage save-small), queues updated.
- db4bbdfaa4: the new log line listed in householdexempt sites.json.
- Checks: native build + selftest ok; managed build ok; householdexempt, savebarrier, worldquitreset, savecleanup, frozenpageout, fixes-require pass; both queues dry-run 0 fail (g25 1 WARN: "frozen done" line matched only through a %s value; reach WARN on picker_play steps); pr-preflight vs c12459cb1b no problems.
- Not run: selftest-all, gate, any game job. Background runs: none alive.

## Review findings, second round (2026-12-22)
- J3-1: log_match step removed; j31-old now fails only on the leftover sSmPend list (drained list = passed = expectFail FAIL).
- G2-5: line logs kept= / gen-moved=; repro and queue require before>0 kept=0 gen-moved=0. Test hold recloud-askhold (off, 120 s ceiling) before the last ask; hold not reached / ceiling = HOLLOW. Unproven without a run: that Edit Town switching leaves the frozen job alive.
- ts3fixes rebuilt with --tag save-small-1222 (e958acbf060e); supersedes the hash in "Records".
- Not run: selftest-all, gate, game. Mutant 'seen.Gen != sHmGen' and others run inside householdexempt: 141/141.
