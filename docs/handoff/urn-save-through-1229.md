# Urn-only saves go through (bugfix/urn-save-through-1229)

Base: merge/clouding-final-1229 @1c66260fa. Not run in game, no gate, no chain, no fold.

## Change
- `SgKeepWrite`: `strict` now needs a lot (`sh + ns + ouNew > 0`); a grave urn alone is written. Checks that threw are in `ns` and stay refused. Lot cases are unchanged.
- Unarmed, urn-only: the copy is tried at once (op 19) even with a separate save available.
- After the write one notice says a grave may be missing, and whether a copy was made (`<save>.sims3.keep-<time>`; native gives managed no exact name), was made earlier, or could not be made.
- `SaveHook`: a refused save of a late owner (`SbLate`) was silent; it now says `kSepFailed`. Reachability [inferred], selftest covers the branch.

## Native, read in savewrite.cpp [verified by reading]
- `strict=1` with copy result -1: the info step fails before the package write and before the game's backup and copy steps. Nothing is written.
- `strict=0` with -1: the write proceeds as an ordinary EA save. Result 2 = no old file.
- No result -2 from op 13 on this base.

## What can still be lost
No copy (disk full, save hooks off) and urn-only: the written save lacks the urn and its dead Sim. The previous file is only in `<save>.sims3.backup`; the next save of the same name replaces it (docs/1071), and then no file on disk has the urn. `BornUrn` logs ids only, not urn data. A disk-full failure inside EA's own write or backup steps behaves as in the unmodded game [inferred, not tested].

## Port to the save join (save-join-1228 @9b2928fe0, read only)
- The `strict` condition and the `!strict` copy-now test apply there too.
- Its added refusals (`else if (over)` near :1335, `res == -2` near :1389) must not be reached by an urn-only write: `over` must require a lot, and native must not be told to refuse (no set-aside-or-fail) when only urns are left out.
- Its set-aside (rename, needs no free space) would keep the urn's last good file when no copy is possible; use it for urn-only instead of relying on `.backup`.
- Carry over the urn notice (`UrnNotice`), and clear `sSgKeepUrn` once per write.

## Second review fixes (2026-12-29)
- Copies and notices are tracked per save name and urn id (`sSgUrnOut`, `sSgBackupKept`, `sSgUrnTold`), reset at world load. A new urn id gets its own op 34 and notice.
- A town move with no armed copy tries op 19; the move still goes on.
- Op 34 = -1 (`.backup` held): native keeps the note, managed tries once more at the next save before the write, then says so. A 0 is logged by native.
- Finding "a new fallback name at every save on a full disk": not reproduced by reading `CloudedSeparateSave.cs`, not tested [inferred]. The next save reuses `sSgOurs` while nothing more is lost. A failed retry that leaves a partial folder could still move to another name [inferred].
- Seen on the way [inferred]: the save over `sSgOurs` counts as copy held, so the free-space check (op 33) does not run for it.

## Tests
saveguard, saveaudit, savecomplete pass; the five new or updated urn checks fail on fef16241e's `CloudedSaveGuard.cs`. The native checks (log on 0, second try after -1) were not run on the old native. ts3fixes compiles for Steam and EA; EA 1.69 asi builds with `/DTS3A_TABLE`. New `mutant` lines are not run (mutants run at the fold).

## Not done
builds.json registration, queue, gate, game run.

## Third review fixes (12-29)
- Done: returned urn drops out/kept/told/pending keys (SgUrnBack); pending backup retried with op 35 until kept or gone (told); native holds the note per save name (4 slots); "gone" only marked for urn-only writes or a kept copy; e254b9374 cherry-picked.
- Tests: saveguard 576/576, shape 43, saveaudit exit 0; on f2bdd98ec sources 570/576 (6 new fail). Trip case passes on old code too: the trip name ("x.sims3") never equals the urn key ("x"), so that part of the finding had no effect (read).
- Left: ts3fixes Steam and EA compile, savecomplete suite, native build/selftest result of 4804da98c, register, push.
- Native build of 4804da98c: compiled; selftest hit the 590 s timeout on a loaded machine (exit 124, no assert seen). Rerun it.

## Design: one rule from disk (bugfix/urn-keep-disk-1229, replaces ops 33/34/35 and the urn memory state)

Rule: a write over a save that may hold a grave the game no longer has happens only after that file is copied (town move: copied or renamed) to `.keep-<time>`; if neither works, the save goes under a new name. "May hold" is the default: only a note on disk says otherwise. Keep files are never deleted or bounded.

Note: `<user folder>\ts3native\urnkeep\<name>.sims3.txt`, 8-byte signature of the save folder, then 8-byte urn ids. Signature 0 = hold (keep before any write over it). Signature + ids = the file with that signature needs no new copy while every missing urn is in the ids. Missing, unreadable or stale note with a missing urn = keep.

Native ops (name from KeepFrom; the lost-lots lane uses 32 and 36, no clash): 33 adds a missing urn id to this write's set (0 empties it); 34 before a write (0 copy only, 1 copy or rename, 2 only mark hold); 35 after a completed non-travel write (ids missing: note the new file; none: note removed).

Write order in SgKeepWrite, every kind but the hold: 33 ids; if urns are missing and the loaded save is not the target (trip, Save As, new name), 34/2 on the loaded save; 34/0 or 34/1 on the target; -1 and a new name possible: nothing written here, SaveHook writes a new name; else write; 35.

| Fails | State left | Grave |
|---|---|---|
| copy (disk full, lock) | hold note, old file untouched, new name | kept in old file |
| copy and rename (town move only) | hold note, move writes over it | LOST, told |
| note write | no note = next write with the urn missing copies again | kept |
| crash after copy, before or during write | keep file | kept |
| crash after write, before 35 | stale signature, one more copy | kept |
| exit, reload, save again | note on disk | kept |

Residual: the note is lost AND the copy failed (disk full) and the player later loads the new name and saves over the old one: that file is not protected. Clouding switched off: notes are not read.

## WIP handoff (context limit), the exact rest
Done: design above. Native code written, NOT compiled, not tested: `savewrite.cpp` ops 33-35 (`SwUrnMiss`, `SwUrnKeep`), `clouded-carry.inl` dispatch; `g_swOldSig`, `g_swHeld`, `g_swFreeTest` removed.

1. `clouded-test.h` ~2666-2700: replace the old "ops 33/34" block (uses the removed `g_swFreeTest`, so the selftest does not compile now). Cases: no note + missing id copies; second write covered; new id copies; hold note with no id copies; unreadable note copies; copy fails how 0 = -1 and hold note; how 1 renames = 2; op 35 none removes note.
2. `tools/selftest/saveguard`: stub `Carry` 33/34/35 (SaveGuardTest.cs line 54, fields UrnRoom/UrnKeep/Urn), rewrite urn cases; sequences with restarts and failed copies for findings 1-6.
3. `CloudedSaveGuard.cs` SgKeepWrite: delete late34/op35 block (~1222-1242), op 33/`urnRisk`/`last` block (~1295-1310), the urn clause at ~1313, op 34 block (~1375-1389), `sSgUrnOut`, `sSgBackupKept`, `sSgUrnPending`, `SgUrnGone`, `SgUrnKept`; `SgUrnBack` keeps only `sSgUrnTold`. `SgUrnOp(op, name, how)`: KeepFrom(name), Carry(op, how, 0); -1 on a throw when urns are missing. Before the first early return, when kind != kHold && CbLive(): Carry(33,0,0), then Carry(33, Lo, Hi) per id of `all`; loaded = SgTripSave(); if urns and (travel or loaded != sSgName + ".sims3") then 34 how 2 on loaded; if !travel: how = (refusable && allowed) ? 0 : 1; r = 34 on target; r == -1 && how == 0: SgDisarm, PatchCounters()[9581]++, notice, sSgKeepOld = true, return 11. After ea() == 0 && !travel: 35. Both exits (early and late) need it. Early return also when urnOnly: `sh+ns+ouNew == 0`. Notice from r: 1 kUrnCopied, 2 kUrnKeptBackup, 3 kUrnNoOld, 0 kUrnEarlier, -1 kUrnNoCopy; reword kUrnNoRoom ("could not be copied, written under a new name"), drop kUrnNotTried/kUrnLost.
4. `CloudedBornUrn.cs:354` unchanged call, but no pending state behind it. `tools/selftest/saveaudit/run.ts` follows the removed names.
5. saveguard, savecomplete, native selftest (background, 1800 s), ts3fixes Steam then EA.
6. PLAN.md line, index, fix ledger, "What can still be lost" (replace by the design table), docs/registry.md:1252 (slot 9581 also counts a new name after a failed urn copy).

Findings 1-6: all read as real from the code, none fixed yet (C# unchanged). Design covers 1-3 (no retry state), 4 (check is for every target), 5 (no `urnOnly` condition), 6 (no armed copy needed).

## WIP handoff 2 (context limit): no code changed, the steps above still stand
Start at the tests (step 2 above, written red first), then CloudedSaveGuard.cs (step 3), then 1, 5, 6. Read from this pass, not tested:
- Test harness: saveguard/SaveGuardTest.cs: Carry stub line 54 (UrnRoom/UrnKeep/Urn), stubs line 152, helpers UrnWrite/Ran line 940-941, RuleReset line 994, urn cases 948-990 and the `sBuKept` cases 1019-1140 (expect new names and `Did()` strings to change). Shape check in saveguard/run.ts names SgUrnBack.
- Town move: a new name seems possible there too. CloudedSaveBarrier.cs:489-491 gives a failed move write a second try with sSgKeepOld, and :539-542 sets sSgKeepOld for a move; CloudedSeparateSave.cs:351 has MoveNewNameNotice. But :328 skips the new name under WorldChange/sSgMoveRedo. Settle which of these a `return 11` from SgKeepWrite reaches before keeping "move: copy, else rename, else LOST"; if the second try takes a new name, use how 0 for a move too.
- Keep count [inferred]: one per distinct holder, because op 35 notes the written file (copy, write, note covers = 0 next save). Exceptions: a write with a missing urn and a damaged lot can make two identical copies once (urn keep, then the armed copy; same-second ones are merged by SwKeepCopy); anything that changes the save folder after op 35 makes SwSig stale and gives one copy per save (needs a test or a game run).
- Note lost + copy failed + load new name + save over old: a missing note already means keep, but only while an urn is missing in that session. A session loaded from the new name has no parked urn for it [inferred], so op 34 returns 0 for the old file and EA writes over it. Not closed by the "missing note" default.

## WIP handoff 3 (bugfix/urn-keep-managed-1229): managed rule written, old suite cases not updated
Done:
- `UrnRule()` in `tools/selftest/saveguard/SaveGuardTest.cs` with a fake disk for native ops 12/13/19/33-35: cases (a)-(f), town move rename, no second copy. Red on b383ef93a: a, b, c, d, e, move rename, f all failed (577/584).
- `CloudedSaveGuard.cs` SgKeepWrite: one urn rule before any early return (ops 33, 34), op 35 after a written non-trip save; retry, `sSgUrnOut`, `sSgBackupKept`, `sSgUrnPending`, `sBuKept`, `kUrnLost` removed. Move: copy, else rename, else return 11 (CloudedTravelHold MoveHook then writes a new name or moves unsaved; old file untouched) [verified by reading]. New name is chosen on native -1 with or without a missing urn.

The gap (note lost, copy failed, player saves the new name over the old one): no new code needed [inferred from reading]. A session loaded from the new name can reach the old name only through Save As or the Passport; EA deletes the file first and `SgReplaceDelete` renames it to `.keep-` (else copies, else keeps it). Not covered: `CloudedSaveGuardCore.Separate` false (patch failed, ERROR logged). Still to add: a SepSaveTest assert that a successful replace keeps the old file as `.keep-` with no lot lost and no note.

Left, in order:
1. Update the old urn cases in SaveGuardTest.cs (FAIL lines of `node tools/selftest/saveguard/run.ts`): they expect the old ops and `Did()` strings. `UrnSaveThrough` is largely replaced by `UrnRule`; move its notice cases onto the fake disk. Check each "mark:" / "unsure:" / "displaced note" failure really is an expectation change (urns no longer arm the full copy).
2. `tools/selftest/saveguard/run.ts` shape check names SgUrnBack; `tools/selftest/saveaudit/run.ts` follows removed names. Check the new `// mutant:` lines.
3. Comments in CloudedSaveGuardCore.cs / CloudedBornUrn.cs still speaking of a full copy for urns.
4. Run saveguard, savebarrier, savecomplete; compile ts3fixes Steam and EA; register.
5. PLAN.md, fix ledger, docs/registry.md slot 9581, replace "What can still be lost" with the design table.

## WIP handoff 4: the 33 old cases judged, saveguard 576/576
Two real regressions found and fixed in CloudedSaveGuard.cs:
- A town move that renamed the old save (op 34 = 2) was told as "no copy, the save had no file yet". `SgUrnState` now maps 2 to `kUrnKeptBackup`.
- An urn write with no copy (-1) or a new file (3) no longer marked the name in `sSgNoCopy`, so a later lot copy of it was not called damaged. Marked again.

The rest were expectation changes (urns no longer arm the full copy; op 33 room check and the `.backup` retry are gone, the on-disk hold note replaces them). Notice cases now run on the fake disk and assert the surviving file and the notice.
Separate-save patch not installed: already closed by the rule (`RefuseAllowed` false gives how=1, copy else rename) [verified by reading]; asserted by the "no separate save ... renamed" case.

Left: SepSaveTest gap case (note lost, copy failed, new name, load it, save over the old name; replace keeps the old file as `.keep-`, no lot lost, no note); saveguard run.ts shape check and saveaudit names; mutant lines; comments on urn full copy in CloudedSaveGuardCore.cs / CloudedBornUrn.cs; savebarrier, savecomplete, saveaudit; Steam and EA compile; PLAN.md, fix ledger, registry slot 9581.

## Managed half finished (scope cut by Rodney, 12-29: no more work on very rare faults)
- ts3fixes compiles for Steam and EA from e7f72ec92 sources (not registered in builds.json).
- Gap test added in SepSaveTest.cs: passes with no code change (the Save As delete renames to `.keep-`).
- Known issue: urn note lost AND the copy failed is covered only by that offline test; not run in game.
- Not done: new mutant lines; existing urn mutants not run; comments in CloudedBornUrn.cs (about lines 46 and 371) still speak of the armed full copy.

Join (managed expects, via KeepFrom(<name>.sims3) == 1, else 0):
- op 33: (0,0) empties the missing-urn set, (lo,hi) adds one; return ignored.
- op 34 (a = how: 0 copy, 1 copy or rename, 2 mark hold only): 0 = no new copy needed, 1 = copied, 2 = renamed, 3 = no old file, -1 = neither.
- op 35, after a written non-trip save; return ignored.

## saveaudit NOT green (stopped at the context limit)
saveguard 576/576, sepsave 1165, shape 43, savebarrier and savecomplete pass. saveaudit (run.ts adapted to the new rule, still failing):
- keep-travel returns 11: last case (Separate = false, unarmed) expects the "U" notice, gets " ". Cause not found; harness state [inferred].
- native half: marker "no missing urn still copies" does not match savewrite.cpp, and the run stops at `method not found: static int SwUrnSave(`. Both need the joined native code (keep-disk branch); native files untouched here.

## Join with native ops 33-35 (8824eaa96), 12-29
Green: saveaudit, saveguard 576/576 (includes SepSaveTest, 1165 checks), savebarrier, savecomplete; ts3fixes Steam and EA compile. Not registered, not run in game. 08e138cee not merged: uncompiled second version of the save guard, no extra case found.
- Trip save with a missing urn [verified by reading]: only a hold note on the loaded save (CloudedSaveGuard.cs SgKeepWrite, op 34 how 2). The trip does not write that file; the next write over it copies first, also when no urn is missing then (savewrite.cpp SwUrnKeep, `hold`).
- Refused write retried under a new name [verified by reading]: no urn note for the new file, and none needed: the urn is not in it, so writing over it loses no grave. The old file keeps its hold note.

Known issues (two faults or an exact kill needed; not fixed):
- Hold note cannot be written (native log line) and the next save over the old file has no missing urn: no copy.
- Town move when the old save can be neither copied nor renamed: settled, left as is (docs/1061 §10). The move goes on; the redo takes an unused name, so no second refusal from the urn rule.
- The kUrnNoRoom notice now names both causes (disk full, file in use).

## Lane closed for merge (2026-12-29)
Open point settled: left as is (docs/1061 §10). Packages and Steam/EA 1.69 asi of 0273138f2 registered in builds.json (lineage clouding-release). saveaudit, saveguard, savebarrier, savecomplete pass on 6bc7339b0; only mutant comments added since. Left: mutants (another machine), gate, game run.
