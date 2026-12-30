# lot list: no refusal (2026-12-28)

Branch `bugfix/lot-list-norefuse-1228` from 684939ce1. Managed only, selftests only, not run in game, not pushed, no gate.

## Done (0767135af, `CloudedSaveManifest.cs`)
- No full copy and no new name to come (no SaveHook, direct `SaveGame`, late owner, world change, town move): written without the list, warned that no full copy could be made.
- With a new name to come (`SgNewNameFollows`): old save kept, SaveHook writes under a new name and reports a failure with `kSepFailed`.
- One full copy per save (`SaveRun.sSgCopied`, also a copy-first copy). `DsRefuse` (`sCnGoRes == -1`) skipped where a new name follows (checked by clearnpc source shape and mutant).
- A failed write is no longer told as "saved". 0 clouded lots: no lot sentence.

## Open
- Retried tries reset `g_clStageN` in native `ClSavePost` (performance only).
- `SgKeepWrite` with no SaveHook retry: fixed. Direct `SaveGame` and a game/background save during a world change were refused with nobody told by us [verified, offline selftest]; now `allowed = SgNewNameFollows(kind)`: full copy tried, written, warned. Late owner: not reachable there (`SbRun` returns 11 on `SbLate()` before `write()`, no yield after it) [verified by reading].
- Not changed: `SbRun` still refuses a kept name (`SepKept.Refuses`) for a direct `SaveGame`; a late owner's 11 shows only EA's own handling.
- At 221cafeb4 plus the clearnpc anchor fix: saveguard 507/507 (includes sepsave), saveaudit, cloudinggates, savekept 29/29, travelhold 17/17, clearnpc, householdexempt exit 0. Package builds 1.67 and EA 1.69 exit 0 (not registered).
- Manifest mutants and the new save-guard one run by hand: 16 killed; 'a good write does not clear it' (older mutant) survives saveguard, not looked into. Gate and game not run.

## Rule review 2 rest (2026-12-28)
Done: item 3 (`SaveRun.sSgArmed`, set by `SgKeepWrite` around the write; `SgManifestWrite` takes op 13 == 1 as the one copy, only while armed, op 13 is stale otherwise), item 4 (ledger hash 221cafeb4). saveguard 509/509, sepsave 1004, source shape 41. The two new `// mutant:` lines were not run.

Open, design only (no code yet, `CloudedSaveBarrier.cs` `SbRunOnce` / `SbRun`):
- Shared helper `SbCopyOld(file)`: once per save (`sSgCopied`), `CloudedIc.KeepFrom(file)` + `Carry(19)`; `SbNameFree(kind)` = `SgNewNameFollows(kind) && !SaveRun.Cur.sSgNewName`.
- Item 1 (`SbRun`, kept name / `sSgKeepOld`): return 11 only when `SgNewNameFollows(kind)`. Else wrap `write` (inside the save-off wrapper): copy `asked`, notice with the result, write. A direct `SaveGame` cannot be renamed by the barrier [inferred], so no free name there. SepSaveTest rows 244-277 expect 11 and must change; barrier mutant "a kept name is written over" too.
- Item 2 (`DsRefuse` calls in `SbRunOnce`): game save without copy or go: if `SbNameFree`, set `sSgKeepOld`, notice with the Sim names, return 11 (SaveHook writes a new name); else copy `sSgName + ".sims3"` inside `ea`, write, notice with the names after r == 0 (travel case keeps `DsRefuse(true, ..)`). `go` lambda: when not `SbNameFree`, copy then plain `linked()` instead of the strict `GoRun`; `sCnGoRes == -1` then only means new name follows: set `sSgKeepOld`, no dialog. `DsThrowCleanup` (catch after `DsBeforeSave`) must also run when the save will be written. savebarrier harness: stub `SgNewNameFollows`, `CloudedIc.KeepFrom`, `sSgName`; `sWantRefuse` rows expect 11. clearnpc anchors 25, 26, 152, 153 change.
- `DsRefuse` after a copy-only save (`if (r != 0 && asked)`): not in the items; also refuses when the copy FAILED (`sCnAsk` false), which breaks the rule. Fix or decide.
- Item 5 (EA 1.69 .backup step stops before the replace, as 1.67 at 0xAB134E-0xAB1357): not checked, unverified.

## WIP 2026-12-28 (stopped at the context cap)
Item 1 coded (before-write, go-on write without a copy, and `DvRecheck`, which now returns the names): a new name while one can follow, else full copy (`SbCopyOld`) + write + notice. `DsRefuse` is now only called with `ignored` = true, so its dialog branch is dead code (not removed).
savebarrier: rows and overlap tests ran green; the one failure was the mutant "a refused save on top clears the running save's alarms", removed after that run (a game save on top of a travel save is stopped by the busy gate before the path, [inferred]). Not rerun since. Row "alarms, B refused" now starts B as a game save.
Not run: clearnpc, directsave (anchors edited), saveguard, saveaudit, savekept, householdexempt, both builds. No mutant added for item 1; "list i2" / "list i3" mutants still not run. No ledger rows, no PLAN.md line.
Next: items 2 and 3 are written but NOT applied: `node docs/handoff/lot-list-norefuse-1228.items23.js.txt 2`, then `... 3` (copy to a `.js` name first), from the worktree root. Then in SaveOverlapTest.cs put "copy-only", "copy-only failed" (item 2), "kept name" (item 3) back in the `how` list; make CnCopy honour a failed copy for "copy-only failed" if wanted; update clearnpc "copy-only" regex (`SbNewName(kind, noSim)`) and check SepSaveTest rows 244-277.

## Check 2026-12-28 (d3c43be1d)
Step 1 done: package builds for 1.67 and EA 1.69 exit 0 with item 1 as it is (not registered); refs-resolve-check 0 unresolved against `game-copy/assemblies` and `assemblies-ea169`. No source change.
`lot-list-norefuse-1228.items23.js.txt` is WRONG: it holds no edit for items 2 or 3, only `BlockedUse.cs` / `waitinglocals` route-plan edits of another lane. Do not run it as items 2/3. Not applied, not deleted (find its owner first). Items 2 and 3 have to be written from the design above; there is no prepared list.
Correction to the WIP note: `DsRefuse` is still called with `ignored` = false after a copy-only save (`if (r != 0 && asked) DsRefuse(false, noSim);` in `SbRunOnce`), so its dialog branch is NOT dead until item 2 is done.
Still not done: steps 2 to 6 (items 2 and 3, busy-gate proof for the removed overlap mutant, dead-code removal, mutants, selftests), ledger row, PLAN.md line.

## Items 2 and 3 applied (2026-12-28, after 90235f0a2)
- Code committed (90235f0a2): item 2, item 3 (`SaveRun.sSgKept` added: the edit script left `kept` local to `SbRun`, compile error). Both builds and refs-resolve-check pass. The edit script is deleted; the "script is WRONG" note above is obsolete.
- `DsRefuse` stays: still called for ignored saves (barrier line 556 area and `DirectSave.cs:134`). Only its dialog branch is unreachable.
- Selftests green: savebarrier (mutants 84/84; overlap cases "copy-only", "kept name", "refused A under move B" added), directsave 40/40, savekept 20/20, clearnpc 70/70, saveguard 509/509.
- Overlap mutant restored as "a refused save underneath clears the other save's alarms". Reason: keep `&& !SaveGate.Shared()`. In the game it is covered only by the SaveName claim, not by the busy gate; if the claim failed, a refused save underneath would clear the alarms of the save on top and silently lose an NPC. This replaces the busy-gate reasoning in the WIP note.
- clearnpc: removed the obsolete mutant "refused though a new name follows" (its code went with item 1).

## Test side done (2026-12-28, a8de15547)
- saveaudit anchor follows the moved writes; `list i2` / `list i3` mutants killed (the i2 marker now replaces with `;`, the empty replacement did not compile). They stay `// mutant:` rows of saveguard, the only runner that compiles that code.
- savebarrier: mutants for free new name, failed copy, no older save (test row added for no older save).
- `DsRefuse`: dialog removed. Every caller passes ignored = true, so the rest after the early return is unreachable too (`DsRefuseText`, `sCn.Warn`, `UD.SaveRefuses`); not removed.
- Tests on the final code: saveaudit, savebarrier, directsave, savekept, clearnpc, saveguard, householdexempt (stale write-delegate anchor fixed), hookbodies, waitinglocals (needs TS3_REF_DIR) exit 0. Builds 1.67 and EA 1.69 exit 0, refs 0 unresolved, not registered.
- Left: gate, mutant run at the fold, game run, push.
