# Handoff: lot-source-keep-1227 (keep a clouded lot's last good source)

Step 2 of the "never refuse a save" design. Branch bugfix/lot-source-keep-1227 on top of no-empty-lot-1227. [verified] = read or tested here.

Done:
1. Bad-lot mark: `<guid dir>\bad.txt` (one 16-hex id per line). Set by native on a failed page-in (not -2/-7/-8, not -21 with objects) and by ts3fixes (Carry op 20) for short or no-scripts lots; cleared (op 21) when SgJudge proves the lot whole (count and classes) and it has no scripts entry; native ignores the clear unless the mark was made this world load or the lot loaded from its own page.
2. `ClPruneRun` deletes no page of a marked lot; unreadable mark file, or a mark that could not be written, deletes nothing.
3. Re-cloud trigger asks Carry op 22 first (no CL_IC_VERSION change). `ClOutBegin` refuses a marked lot (-7); no wait, no message.
4. `SgCopyDeferred` (op 19 `SwKeepNow`) before `SgKeepWrite` writes; failure returns -1 and is logged, the existing arm path then behaves as before. `SwKeepCopy` compares a same-second copy byte for byte, else makes `-2`..`-9`.

Left before a gate row:
- Full `node tools/selftest-all.ts`, build the managed and native pair, register in builds.json, repro queue (failed or short page-in, then save, reload, prune, re-cloud; older page still there, lot not clouded; HOLLOW with no mark; short smoke first), limits54 (93824743e) and the 12 native selftest load commits.
- Design step 4 (refusals to warnings) is not in here; `SgKeepWrite` still refuses on a failed copy.

Remaining ways to lose a last good source: see design (.keep has no repair path; EA .backup after two bad saves; never-saved game has no copy). A marked lot that stays loaded and is saved keeps the loss in the save; only the older page and .keep copies hold the rest. A lot short while no judge runs (guard off) is not marked. A prune already on the worker when the mark is written can still delete.

Tests (targeted only, no selftest-all): native `clouded: PASS`; the full native selftest stopped later at gcmark-test.h:512 (earlier run: rwait-test.h:109), both outside this change, so no clean full run yet. saveguard 397/397, travelhold, householdexempt, cloudinggates, cloudedretryrefs pass. savebarrier and saveaudit hit the 100 s limit while running their mutants; rerun them whole at the gate.

Review fix pass (2026-12-27): review findings 1-5 fixed (a496af7c7, 413762d58). Carry op 22 added; CL_IC_VERSION not changed. limits54 was already in; 11 of 12 native selftest load commits picked, 16feda97c skipped (selftest.cpp conflict).
Tests: saveguard 399/399, travelhold, cloudinggates, cloudedretryrefs, recloudtrigger, savebarrier (8/8 mutants), saveaudit ran clean; native `--clouded` PASS after the picks. Full native selftest NOT finished (stopped).
Next: item 7 (repro queue, package builds, register, pin, dry run).

## Third-review minor fixes (2026-12-27)
Fixed a-f: -1/-3 page-in results mark nothing (a); early deferred copy of a file written without one warned as late (b, 618b8272b); whole load-now mark documented, not judged (c, 291ac5f89); no world folder to mark logged once (d); RcOut asks Carry op 22 (e, 953ee5bf9); per-GUID marks documented in docs/370 section 248 (f). Result -13 (drain gates not ready) still marks a lot; same "before the source is read" class, not in the review, decide at the next pass.

Left: managed tests travelhold, householdexempt, cloudinggates, cloudedretryrefs, recloudtrigger, savebarrier, saveaudit after e/b (rerun if not listed PASS in the final report); one full native `selftest.exe` run; step 3 (EA 1.69 asi + package pair, register, repro queue, dry run, gameplay-preconditions row if a new agent command, fix ledger, PLAN.md).

Repro lead: `tools/harness/repros.json` job `clouded-half-load-beside-sv` already makes a short page-in (`saveguard-half:<lot>`), saves to Repro-SaveLotRef/Repro-SaveLotTest after `delete_scratch`; copy it, add reload + prune + re-cloud (expect `marked: its older page is the last good copy` or the RcOut "is marked" refusal; older page file still in the guid dir; lot not clouded), and keep an undamaged lot that still clouds. HOLLOW when no `clouded: bad-lot mark` line.
