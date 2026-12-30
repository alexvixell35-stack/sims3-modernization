# Handoff: save fixes from the 12-22 design audit (bugfix/save-audit-fixes-1222)

Base: merge/clouding-fold-1221 @c12459cb1b. Audit files (untracked, main checkout): .claude/audit-1222-SUMMARY.md section 2, -G1/-G2/-G3.md.

## State after session 4 (12-22); read this first
- F4 (32848e25ea), F2 travel gap + J3b-1 (774b609268), C# usings (15a02ea300). C# build and native build + selftest OK.
- Build save-audit-1222 registered (native.*, ts3native.asi.*, ts3fixes.package.*); queue tools/harness/queues/save-audit-1222.json, dry-run preflight ok, NOT armed. No travel, no A3 throw coverage.
- Left: selftest-all + gate-check, pr-preflight, G2-5/G2-4/G2-3, F5, J3 world-quit clears (below). Untracked .claude/_a3,_f,_g,_h,_i,_j.mjs: a delete hook refuses removal.

## State after session 2 (12-22); read this first
- game-copy junction made in this worktree (remove only via cleanup.ts / worktree-clean.ts). A3 compiles: tools/setup/build-fixes.ts OK, refs-resolve 0.
- Done: A3 (37a4fcf013), G2-2 (0c5c7ae5a3; managed + native, native/ts3native/build.cmd build + selftest OK), F1 (commit after it).
- Tests: tools/selftest/saveaudit/run.ts holds A3, G2-2, F1 cases; cloudedcarry, travelhold updated. Full selftest-all NOT run yet.
- Left, re-checked at the code, not yet edited:
  - F6: call BuSaveAttach() (idempotent) in SbSnapshot (CloudedSaveBarrier.cs), skip kind == kHold; CbStep's BuSaveDetach (CloudedBorn.cs:2761)
    can detach while save A waits in a dialog. BuSaveAttach is CloudedBornUrn.cs:260.
  - G1-1: SbAlive() inside the check drain loop, CloudedBorn.cs:1875.
  - G1: CbSaveFlush (CloudedBorn.cs:1880, :1888) walk new List<CbCheck>(sCbChecks), skip !sCbChecks.Contains(k); new CbCheck.Replaying
    (class at :1639) set in try/finally around CbWorldStartReplay; CbRunChecks (:2009) skips it. Test: cut CbSaveFlush, stub replay mutates the list.
  - Then F2, F3, F4 (details .claude/audit-1222-B2-managed.md in the main checkout).
- At the end: register build, selftest-all, docs/index.md line, fix ledger rows, one queue file (save copies, not armed), A3 included.

## State after session 3 (12-22); supersedes "Left" above
- Done, pushed, one commit each, saveaudit + travelhold + savebarrier selftests with mutants PASS: F6 (e50b2de3ba), G1-1 (a14254c93f), G1 (24d1818b09), F2 (94c1e4c621), F3 (25543e80f6).
- No C# compile and no full selftest-all since F1.
- Left: F4. Script ready, untracked .claude/_g.mjs (node .claude/_g.mjs f4): its first anchor also matches the mutant comment at the top of CloudedTravelHold.cs, so prefix it with 16 spaces; check the other anchors the same way. F4 real by reading: guard the SaveThaw calls in CloudedTravelHold.cs (ThHomeHold, ThEditStays, BoardHook, F3's two finally blocks) with !SbBusy().
- Then J3b-1 (.claude/audit-1222-J3b.md), then index line, ledger rows, queue file on save copies (not armed, A3 included), build registration, selftest-all, pr-preflight warnings.
- F2 note: the travel-save freeze (sSbTravel) is never swept; a killed travel save still stays frozen until world quit.
- Commit messages: last line exactly "Assisted with AI" (the hook refuses a Claude-Session trailer).

## Session 5 (12-22)
Review 3 (03aee24396), 4 (27efac33d8), 5 (ledger + PLAN) done; lane build re-registered. The 11 named selftests pass. SgRetry note below still open. selftest-all and gate not run. pr-preflight: savebarrier and saveaudit "SLOW claim not verified" (runs as TIMING). Queue agent pin is cfold1222d (repin.ts says cfold1222e exists).

## Done (session 1)
- A3 (37a4fcf013): re-checked at the code, real. CloudedRecloud.cs: RcDetach checks all containers, unparents; RcEmpty runs last;
  drop record built before the first step that can throw; catch calls RcDropThrew (hull step too).
  Selftest tools/selftest/saveaudit (lib.ts: method(), behaviour(), wiring() for the next fixes); cloudedmasterpush wiring rule updated.

## Not yet run for A3
- C# compile: tools/setup/build-fixes.ts needs game-copy/assemblies, absent in this worktree (junction it, or point the build at the main copy).
- Full incremental tools/selftest-all.ts (only saveaudit and cloudedmasterpush ran, both PASS).
- No build registered, no docs/index.md line, no fix ledger row, no doc number reserved.

## Left, in order
1. G2-2 (real by reading; latent, CarrySaveArmed=0). Plan:
   - savewrite.cpp: answer 1 = [SaveWrite] hooks installed (ts3native_counters.saveReady) and g_st.spanEnd < 0 (backup, copy, final
     never entered); else 0/2. Forward-declare it for clouded.cpp (included at ts3native.cpp:7121, savewrite.cpp at :6820, so
     savewrite comes first) and return it from ClIcPageInCost(101) (clouded.cpp:3120). Old native returns 0 there.
   - CloudedCarryCore.Redo gets `bool untouched`; CloudedSaveBarrier.SbRunTwice passes
     CloudedIc.Version() >= 3 && PageInCost(101) == 1 (throw = false). Also update the cloudedcarry selftest, the comment at
     CloudedSaveBarrier.cs:176 and docs/1001:81-83 (old save does NOT survive a failed copy step).
   - Do not turn CarrySaveArmed on.
2. F1+F6, G1-1 (SbAlive in the CloudedBorn.cs:1875 check drain).
3. G1 (CbSaveFlush walks a changing list). 4. F2, F3, F4. 5. G2-5, G2-4, G2-3. 6. F5 (small or design only).
Line numbers above are from the audit; re-check each at the code.

## Game runs (queue not written yet)
- A3: harness throw after the n-th kept item (one in a container, one on a slot), save, reload; save copy only.

Stray file: .claude/_a3.mjs in this worktree (patch script, untracked; a delete hook refused removal).

## Added by the coordinator: one commit after item 5 (not started, not re-checked)
World-quit clears from .claude/audit-1222-J3.md (main checkout): J3-1 sSmPend (clear at world quit and world load; can apply an
old lot-type cleanup to the next save), J3-2 sCiOut, J3-4 sRhHhTrips, J3-3 sRcDamaged (reset for the next world, keep it after a
native fault). Re-check each at the code first. One selftest that quits a world and checks all four. Skip J3-5 and sRcKeptCancel.
Note for J3-3: the A3 catch also sets sRcDamaged.

## Review findings on ec2f6adab4 (12-22, second builder)
Done: review 1 (ef95bd9094, save gate under a travel save), review 2 (commit after it, ResetException rethrown at the three sites).
saveaudit, savebarrier, travelhold, cloudedcarry, saveguard, savecomplete PASS on that head.
Not done, in order:
- Review 3: CloudedSaveBarrier.cs, the wait loop's `catch (ResetException)` in SbRun has no log. Real by reading: the waiting save never
  enters the gate, so if EA's SaveGameInProgress stays true and the running save has left, SbSweep's `(!SaveGate.Held() && SaveInProgress())`
  skips a left freeze (e.g. a trip hold's) until world quit. Plan: log, set `sSbDead = true`, rethrow; sweep condition becomes
  `(!SaveGate.Held() && !sSbDead && SaveInProgress())`; clear sSbDead at SaveGate.Enter, after a sweep thaw and in SbReset.
  The f2-sweep stub in tools/selftest/saveaudit/run.ts needs the field (and its `ea-flag-blocks` mutant text updated).
- Review 4: `try { BuSaveAttach(); } catch {}` in SbSnapshot drops urns silently, and a throw half way leaves sBuSaveAttached false
  (attached logics never detached). Plan: per-urn try with one retry inside BuSaveAttach, log failures, keep the lost count; in
  SbRunOnce's write delegates refuse a refusable save while lost > 0 (as an out lot: every time; SgNotice; 11), write travel/move/hold
  with a log line; nothing when sSgOff. DisposeSpread.cs:197/218 call BuSaveAttach too.
- Review 5: confirmed, neither docs/data/fix-ledger.jsonl nor PLAN.md has any save-audit row. Add both.
- After these: C# build, the selftests above, re-register the lane build, pr-preflight --base c12459cb1b.
Not run: C# build, pr-preflight, bornensure, cloudedidentity, cloudedtimestatue, csldeferredcatchup, savekept selftests (they name the
touched methods). Untracked .claude/_*.mjs and _*.log files are patch scripts and logs (delete hook).
Also seen, not changed: SgRetry's per-lot `catch (Exception)` around CbPageIn would swallow a ResetException too.

## Findings 1-5 of the second review (5cbebae27e)
- Done: urn refusal once with a notice then full copy (NoScriptRefuses pattern, SgKeepWrite); sSbDead cleared in SaveFreeze; BuPark.Stuck for a failed detach; saveaudit + savebarrier listed TIMING. C# build, saveaudit, saveguard, savebarrier PASS; package re-registered.
- Follows the guard, not proved: travel/move with a failed copy is written with a warning (old save file untouched by a trip; a later save retries the copy only while the same world stays loaded, see session 7). [guess] savewrite.cpp:435: the travel info step holds the save file's path.
- A cancellable move save is now written after the copy (was refused every time), as the no-scripts rule does.
- Not run: selftest-all, gate-check, any game run, queue dry-run, mutation record; no AttachObject-failure game repro.
- pr-preflight vs c12459cb1b: 1 item, 'self-checks of 8 changed scripts FAILED' with 2 PASS, 0 FAIL printed; cause not looked at (run tools/pr-preflight.ts). Also saveguard stubs updated; queue regexes: no queue names the changed log lines.

## Session 6 (12-22): preflight + travel copy
- Done: preflight cause = UNLISTED tools/selftest/saveaudit/lib.ts, hidden by pr-preflight's filter; both fixed.
- Done: travel copy (review B above, the `[guess]` is resolved): CloudedNative.KeepFrom + SwTripSource (savewrite.cpp), SgTripSave/TripSave (ts3fixes). C# build, native build + selftest, saveguard 288/288 (run.ts --no-mutants) OK. New cases not run against the old code (old native would answer 1 to the no-name travel save by reading); mutants not run, check the escaped `wcspbrk` mutant comment in savewrite.cpp applies.
- v0.3.6 (public tag v0.3.6, 20887deade): no SwKeepCopy / SgKeepWrite in native or mods: fault not there.
- Left: C (CloudedBornUrn.cs:315 log once per urn via CloudedBorn.cs:2768; CloudedBornUrn.cs:244 BuReattach keep the park on a detach throw; correct "retried next save" above, world quit clears parked urns, check the urn is not lost by that), saveaudit/savebarrier cases for C; docs/index.md line if wanted; TS3NATIVE_VERSION bump, re-register asi + package, builds.ts check, pr-preflight --base c12459cb1b; fix ledger / PLAN row for the travel copy.
- Untracked .claude/_b.mjs, _t3.mjs, _t4.mjs, _*.log: patch scripts and logs.

## Session 7 (12-22): part C done
- Done: stuck urn logs once and keeps its park (BuReattach); freed urns are moved by BuSaveDetach; a trip with no copy armed no longer counts as copied. Tests + mutant lines; five travel mutants run and killed. Version 0.36.373-saveaudit1222, asi + package re-registered, builds.ts check OK. saveaudit, savebarrier, saveguard, cloudedcarry, householdexempt PASS; pr-preflight vs c12459cb1b: no problems (run before the last householdexempt list commit).
- "Retried next save" holds only without leaving the world: world quit (BuReset) drops the parks. An urn that could not attach to a trip's departure save is missing from the trip's data and lost once the player saves there; the old save and its .keep- copy still hold it. Not fixed (parked logics cannot cross worlds; not small).
- Left: full selftest (clouding fold), gate, game run, merge; G2-5/4/3, F5, J3 world-quit clears. Queue save-audit-1222 not armed; builds.ts says it pins cfold1222d while integration has cfold1222e (repin.ts cfold1222e-steam167 --queues save-audit-1222). Native selftest failed once at clouded-test.h:1183 right after mutant runs (assert aborts leave temp folders), PASS on rerun.
- Untracked .claude/_* files: patch scripts and logs (delete hook).
