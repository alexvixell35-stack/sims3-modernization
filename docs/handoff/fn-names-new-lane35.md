# Function names, lane 35: handoff (2026-12-24)

Branch `feature/fn-names-lane35-1224`, worktree `.claude/worktrees/fn-names-lane35-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 35 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: save/load 97, host 72, objects 71, world 26. Names go only to `docs/data/fn-names-new-lane35.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## State
Closed: 278/300 names accepted (2026-12-25), plus 14 rows of library template code in the csv that do not count (292 rows). Groups `l35g1` (8 rows), `l35g1b` (14 rows), `l35g2` to `l35g6` (12 rows each), `l35g7` (8 rows, 0x9562A0 to 0x9579A0), `l35g8` (8 rows, 0x959030 to 0x95BE80), `l35g9` (8 rows, 0x957A00 and 0x95C1C0 to 0x95E7B0), `l35g10` (8 rows, 0x95E8B0 to 0x962F10), `l35g11` (8 rows, 0x963830 to 0x963D20) `l35g12` (8 rows, 0x963D60 to 0x9674B0), `l35g13` (8 rows, 0x968D20 to 0x9694F0), `l35g14` (8 rows, 0x969670 to 0x96B6E0), `l35g15` (8 rows, 0x96B730 to 0x96DB90), `l35g16` (8 rows, 0x96E6B0 to 0x96ECB0), `l35g17` (8 rows, 0x971C10 to 0x973500), `l35g18` (8 rows, 0x973670 to 0x9769B0), `l35g19` (8 rows, 0x976A80 to 0x97C7E0, without 0x976FC0), `l35g20` (8 rows, 0x97CDD0 to 0x9855E0), `l35g21` (8 rows, 0x985700 to 0x987C20, two of them library code), `l35g22` (8 rows, 0x9888D0 to 0x98AB30, one of them library code), `l35g23` (8 rows, 0x98ABD0 to 0x98D6A0, one of them library code), `l35g24` (6 rows, 0x98DF80 to 0x98E7B0, two of them library code), `l35g25` (6 rows, 0x98ED50 to 0x98FE20), `l35g26` (4 rows, 0x9905E0 to 0x995330), `l35g27` (6 rows, 0x9953C0 to 0x99AB70), `l35g28` (6 rows, 0x99ABE0 to 0x99B2B0), `l35g29` (6 rows, 0x99B460 to 0x99C0D0), `l35g30` (6 rows, 0x99E420 to 0x99E7A0, one of them library code), `l35g31` (6 rows, 0x99E9D0 to 0x9A2FE0), `l35g32` (5 rows, 0x9A31C0 to 0x9A37F0, two of them library code), `l35g34` (4 rows, 0x9A68E0 to 0x9A7CA0), `l35g35` (4 rows, 0x9A7DB0 to 0x9A8E00), `l35g36` (3 rows, 0x9A8F10 to 0x9A9100), `l35g37` (3 rows, 0x9A96F0 to 0x9A9DB0), `l35g38` (3 rows, 0x9AE2A0 to 0x9AE4D0), `l35g39` (1 row, 0x95FC50) and `l35g33` (4 rows, 0x9A4BD0 to 0x9A6000, one of them library code) are closed: batches 35-1 to 35-4, batch 35-5 without row 10, batch 35-6 and batch 35-7 (without the four library functions 0x969860, 0x969930, 0x969BE0 and 0x969D40, which have no csv row). No rejection.

The lane is closed; `l35g40` (1 row, 0x976FC0) was the last group. 22 of the 300 do not count: 14 csv rows of library template code; 7 library functions without a csv row (0x9A7D50, 0x969860, 0x969930, 0x969BE0, 0x969D40, 0x9AE190 and 0x9AE220); and 0x98F854, which is no function start.

Next step: merge. HEAD to merge is the tip of `feature/fn-names-lane35-1224`, the commit that closes `l35g40`.

### Group l35g40, judged 2026-12-25
- The checksums of the draft (`038a3201`), the notes (`6001db22`) and the blind input (`566ff3c4`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` (`e2e0b792`) has the corrected text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`bec84257`) and `leads0.txt` (`644e0bb2`) before opening the draft and the notes. Not fully blind: `ix.py` and `sq.py` print known names, so the class word CameraControllerMain (vtable and some callees) was seen before the reading was written. The name of this row was not seen. "blind second namer" in the csv means the judge. The drafter had seen the word update in docs.
- 1 row accepted, 0x976FC0 `CameraControllerMain_Update`, the same name in both readings. Game code, counts [verified: disassembly].
- Corrected: position and focus point were the wrong way round. 0x770 is the camera position and 0x780 the focus point [verified: disassembly]: slot 0x2C (0x974770) stores its first argument in 0x770 and its second in 0x780, and the code at 0x96C3F1 passes target plus offset first and the target second; the last call 0x9634F0 takes 0x770 as the point to look from. The judge's reading had it the right way.
- Corrected: 0x96C9D0 does not call this function. It calls the slot of the object at 0xAC, the fly-through controller (0x969CD0, 0x969030) [verified: disassembly]. The receivers at 0x96C3F7 and 0x96C607 were not traced.
- To check at the merge: rows accepted earlier (`l35g17` to `l35g19`) may have 0x770 and 0x780 the wrong way round in their texts. They were not read again for this.
- EA bugs: none proven. Latent, no trigger known: 0x9799E8 calls 0xC5FB00 with the world pointer 0x3C without a test for null, and 0xC5FB00 reads 0x170 of it at once; other places of the function test it, and the constructor sets it to null [verified: disassembly]. Whether an update can run without a world was not checked, so it is neither proven nor disproved. Dropped: the division by the time step (a step of about 0 leaves first) [verified: disassembly].
- Not read by the judge: every vector instruction, 0x9743C0, 0x974F20, 0x971970 and 0xC68ED0 in full, and the sending of event 4.
- Double names: only the test in `addlane.py`. No fetch; `dup.py` and `near.py` were not run.

### Group l35g39, judged 2026-12-25
- The checksums of the draft (`c438b74a`), the notes (`704db0a6`) and the blind input (`0c59499c`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` (`437d5a20`) has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`f838d000`) and `leads0.txt` (`70229fd5`), with callers, helpers, receivers and known names in view, before opening the draft, the notes, docs/76 and the hits in `PLAN.md`. "blind second namer" in the csv means the judge. The drafter knew the name in docs/76, so only the judge's reading is independent.
- 1 row accepted with the name of the draft, `VisualState_SetVisibilityFlags`; the judge had `VisualStateComponent_SetFlag`, the same action. Game code, counts: a component of game objects, not a container or string template [verified: disassembly].
- Changed (text only): 0x95FCB0, the way to bit 1, has other callers besides World.ObjectSetHiddenFlags [verified: call index].
- docs/76 corrected: 0x95FC50 is not the only writer of the flags that sends the event 0x18. Three others do [verified: disassembly]: 0x95FF10 (called at 0x960C3E, event 0x11; bits 4, 0x80, 0x4000), 0x961250 (called at 0x9612FE, event 0x21; sets bit 0x10 when its argument is 0) and 0x960DA0 (vtable entry 0x1044AC4, reads the saved fields; can change bit 0, sends the event unless the flags are 0x939). The sealed notes had only the first one, and their sentence that the conclusion of docs/76 on bit 0 still holds is not right for a load. A handler on 0x18 still sees that change.
- Skip confirmed: 0x9A7D50 is library template code (vector base constructor, elements of 0x34 bytes, only caller 0x9A9485 in 0x9A9460) [verified: disassembly]. No csv row.
- Double names: only the test in `addlane.py`. No fetch; `dup.py` and `near.py` were not run.
- Use: hide and show of objects; the event makes the renderer state, a physics flag and the objects in slots follow. How often it runs was not measured.
- EA bugs: none held. Dropped: the xor would go wrong for a mask of several bits in a mixed state, but all six direct calls pass one bit and no pointer to the function is in the image: no trigger known [verified: disassembly, call index]. The event is also sent when only 0x800 changes, which its three bytes do not show; 0x960650 reads 0x800 itself, so that is no fault [verified: disassembly].
- Error in `leads0.txt`: it lists 0x94A620 as a receiver of 0x18; that one is for 0x1A, the right one is 0x94A5F0 [verified: registration at 0x94D95A].
- Not read: the meaning of 8, 0x20 and 0x800 in the game, the users of byte 1, and other writers of bit 0 that send no event.

### Group l35g38, judged 2026-12-25
- The checksums of the draft (`02924169`), the notes (`85ccc8cd`) and the blind input (`0492e589`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`c5ae0e69`) and `leads0.txt` (`9d64030b`), with callers, helpers and known names in view, before opening the draft and the notes. "blind second namer" in the csv means the judge.
- All 3 rows accepted with the names of the draft. All are game code and count. The judge had `ExportContext_Cleanup`, `ScriptCommand_QueueWithBool` and the same `DownloadContent_InitExportContext`: the same actions.
- Changed (text only): 0x9AE4D0 takes the package id from 0x34 of the export parameters (first argument), not of the context [verified: disassembly, 0x9AE4EC and 0x9AE4F3]; an early failure leaves the manifest pointer null. 0x9AE400: the UI registers all three commands, simexportdone in CASPuck [verified: decompiled script code].
- Skips confirmed: 0x9AE190 and 0x9AE220 are operator[] of a hash map with a 16 byte key (find, else insert a default value, return node + 0x10) [verified: disassembly]; library template code [inferred from the form]. They have no csv row.
- Double names: only the test in `addlane.py`. No fetch; `dup.py` and `near.py` were not run.
- Use: export of Sims, outfits, presets, lots and households to a Sims3Pack. Not a hot path [inferred from the callers].
- EA bug E, a crash, real in the code, not shown live: an export that cannot make its temporary folder reads address 8. 0x9AE4D0 returns 0 from 0x9AE64D when 0x9ADDF0 fails, before the manifest is stored at 0 of the context; the constructor 0x5E5550 set that pointer to null, and all seven callers of 0x9AF7C0 use a context from it. 0x9AF7C0 passes over the export (0x9AF874), but reaches 0x9AF926 in every case: `mov ecx,[edi]`, then `mov eax,[ecx+8]` without a null test [verified: disassembly]. When the package list at 0xD8 of the parameters is not empty, 0x9B9E10 is called with this = null even earlier (0x9AF8A0 loop) [verified: disassembly]. The drafter's note 3 saw the null pointers, but not this read. Triggers: GetTempPathW fails, the temporary folder or the folder with the id in it cannot be made (no write access, or blocked by a security program), or an old folder with the same id cannot be removed [inferred]. Not checked: an exception handler around the export, and whether a player ever met it.
- Not a bug as far as read: 0x9AE2A0 leaves its pointers as they were, but nothing uses them after it; 0x9AE400 drops the message when the command is not registered.
- Not read: 0x9BA120 beyond its start, the meaning of 2 at 0x570 of the content manager, the arguments of slot 0x18, and 0x9AEB70.

### Group l35g37, judged 2026-12-25
- The checksums of the draft (`470665d5`), the notes (`70a4495a`) and the blind input (`e64a8e00`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`dccc5b1a`) and `leads0.txt` (`1f8b2319`), with callers, helpers and known names in view, before opening the draft and the notes. "blind second namer" in the csv means the judge.
- All 3 rows accepted with the names of the draft. All are game code and count. The judge had `DownloadContent_EmbedHiddenProductPackages` (medium), the same `DownloadContent_CommitWorldPackage`, and `BaseExportResource_ReadFromStream`: the same actions. "Hidden" was not taken into the name, because the meaning of bit 0 at 0x64 of the product is not shown by the code that was read.
- Changed (text only): 0x9A9DB0, the size has no start value.
- Double names: only the test in `addlane.py`. No fetch; `dup.py` and `near.py` were not run.
- Use: export and install of content, and load of an exported Sim. Not hot paths [inferred from the callers].
- EA bug C, real in the code, not shown live: a world install that cannot place its world file leaves the package registered. Order in 0x990E10 [verified: disassembly]: uninstall of the packages on its replace list, when there are any (0x9905E0 at 0x9911FD, result only used for the text key), then 0x9A9970 at 0x991268, which deletes the new file and returns 0xF or 1; the code is stored, but 0x98FD70 at 0x991294 merges the content index in every case, and the undo 0x989730 is only called before that point. The error code is returned at the end. Result [inferred]: the package is in the content index without its world file, and after an update the older world file is gone too. Triggers: another installed world with the same file name (0xF) [verified: the test in 0x9A9970]; the older file could not be deleted, for example held open (0xF, the older file stays) [inferred]; the move fails, for example a full disk (1) [inferred]. Not checked: whether an earlier step of the install refuses the name, and whether a second install of the package is refused as already installed.
- EA bug D, real in the code, not shown live: 0x9A9DB0 accepts a cut off resource. Failed reads only clear the byte 0x14 of the reader, which nothing tests; the size at esp+18 is never set before its read, and the buffer is not cleared before 0x4DD510, so the Sim data can hold random bytes; it returns 1. 0x9AC020 ignores the result and returns 1 also when the version or the size is refused [verified: disassembly]. Trigger: a damaged or cut off exported Sim [inferred]. What the import then does with the data was not read.
- EA bug A, waste, not a wrong result as far as read: 0x9A96F0 has no break after a copy, so a package is copied whole once per matching key [verified: disassembly]. The repeat does not fail: with the ninth argument 0, 0x99D760 passes over a resource that the target does not open for writing, else it writes it again [verified: disassembly]. Whether the target file grows was not read. Trigger: export of a world with paid content that uses two or more such objects of one package [inferred].
- Lead B, not counted as a bug: one key without a partner or without a product ends the world export with 0 [verified: disassembly]. It may be meant so (a needed package is missing). No trigger known.
- Not read: what sets the byte 0x58 of the manifest (taken from the row of 0x99BBE0), 0x9ACBD0, 0x98F630, the readers of bit 0 at 0x64, and the writer 0x9A8140.

### Group l35g36, judged 2026-12-25
- The checksums of the draft (`b5402e6e`), the notes (`224479de`) and the blind input (`7701bc51`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`cf5943cb`), with callers, helpers and known names in view (also the name of the lot twin 0x9A8E00), before opening the draft and the notes. "blind second namer" in the csv means the judge.
- All 3 rows accepted with the names of the draft. All are game code and count. Two names of the judge are the same; for 0x9A9100 it had `DownloadContent_DeleteSavesOfWorld`, the same meaning.
- Changed (text only): 0x9A90B0 does return the string in eax (0x40E920 gives it back), but no caller uses it; for 0x9A9100 the partly deleted save folder is now verified (0x4DCA80), and 0x9905E0 also ignores the code 0xB.
- Double names: only the test in `addlane.py`, no hit. No fetch; `dup.py` and `near.py` were not run.
- Use: 0x9A9100 deletes saves; the other two are export and install helpers. Not hot paths [inferred from the callers].
- How the player gets there: the only script caller of the uninstall (0x996940, always with keep saves = 0) is `ContentUnInstallTask.cs:83`, which `ContentInstallationController.cs:188` starts for the start switch `ccuninstall`. So it is an uninstall run of the game, not a menu in a running game [verified: script files]. That the launcher starts it is [inferred].
- EA bug 1, real in the code, not shown live: the uninstall of a world loses the saves and keeps the world, and reports success. Order [verified: disassembly]: 0x9905E0 calls 0x9A92B0 at 0x9909AC; that deletes all saves of the world (0x9A936C), then the world file (0x9A93BD). When the second step fails it returns 6. 0x9905E0 only compares with 0x1000 to drop the entry from the world list at 0x688, goes on, takes the package out of its content index, saves the index and returns 0x1000. The script then shows the success text (`BaseContentModify.cs:103`). Trigger: DeleteFileW on the .world file fails, for example read-only or held open by another program [inferred]. The player loses every save of that world, which a working uninstall deletes too; what is wrong is that the world file stays behind and no error is shown.
- EA bug 2, real in the code, not shown live, and the worse one: a save that cannot be deleted completely is damaged and nothing is reported. 0x4DCA80 goes on after a file that cannot be deleted, so the folder keeps only the locked or read-only files; 0x9A9100 stops there, 0x9A92B0 returns 0xB before it touches the world file, and 0x9905E0 ignores 0xB like 6 [verified: disassembly]. Result: earlier saves gone, one save broken, later saves whole, the world file still there but its package out of the index, success shown. Trigger: one file of a save read-only or held open (backup, sync or virus tool) [inferred].
- EA bug 3, a weak match: a save belongs to the world when only the stored world file name is equal, without folder or package id (0xAAD2A0) [verified: disassembly]. [inferred] A custom world with the same file name as another world takes the saves of that other world with it. Not checked: whether the install refuses the file name of a shipped world; 0x9A9970 only refuses a name that is already in the InstalledWorlds folder [verified: disassembly].
- Related: 0xAAC6B0 opens the .nhd that is named in a small file of the save folder, when there is one [verified: disassembly]; it looks like the last active world [inferred]. Then a save made on a trip is matched by the trip world, not by the home world: uninstalling the home world would leave it, and uninstalling a custom world used as a trip target (needs a mod) would delete the whole save [inferred].
- Not a bug: 0x9A9100 ignores the result of 0xAB0C20. A save that cannot be read is not listed and stays, which is the safe side [verified: disassembly]. An update of a pack (0x9911FD) and the dependents (0x990D9C) pass keep saves = 1 [verified: disassembly].
- Warning: the script side has none. `ContentUnInstallTask.cs` runs the uninstall without a question, and no text there names saves [verified: script files]. The launcher is another program and was not read; it may ask first.
- Folders with the ending .sims3.backup do not match *.sims3, so they should stay [inferred].
- Not read: 0x9AE4D0, 0x9AEB70, 0x9AB7A0, 0x996780, the use of the number at 0xB8, and whether the next start puts a left-over world back into the content index.

### Group l35g35, judged 2026-12-25
- The checksums of the draft (`942a89a3`), the notes (`0bb4b66f`) and the blind input (`34ba2514`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/out0.txt` (`fd218357`), with callers, helpers and known names in view, before opening the draft and the notes. "blind second namer" in the csv means the judge.
- All 4 rows accepted with the names of the draft. All are game code and count. Three names of the judge are the same; for 0x9A8E00 it had `LotExport_ExportWithMetadata`. The name of the draft fits better: the byte 0x11 of the context makes 0x9AF7C0 write the pack.
- Changed (text only): 0x9A7DB0 does not open the stream but sets its grow flag (0x4DEAC0, option 1); the sorting and dropping of doubles in 0x9A87C0 is now verified (0x4AFC60, 0x4AF840), and the first failing key ends the work; the string for 0x9A8E00 is the name from slot 0x58 of the world, because 0x9980C0 only tests its own file name for null [verified: disassembly].
- The judge had missed the unused pointer argument (esp+198) of 0x9A87C0; the draft is right [verified: disassembly].
- Skip confirmed: 0x9A7D50 is library template code (EASTL vector base constructor, elements of 0x34 bytes, only caller 0x9A9460) [verified: disassembly].
- Double names: only the test in `addlane.py`, no hit. No fetch; `dup.py` and `near.py` were not run.
- Use: export of Sims, lots and households. Not a hot path [inferred from the callers].
- Possible EA bug, not shown live: both callers of 0x9A87C0 (0x9AB2E2, 0x9ABC15) and the calls of 0x9AEB70 at 0x9AB2A7 and 0x9ABAE3 ignore the result, and the write stream is opened before the copy at 0x9A8B9B [verified: disassembly]. [inferred] A lot or household pack can be finished without part of its custom content, with old keys, or with a half written resource, and the player sees no error from these calls. It needs a failed read, export or write: trigger not known. A key of unknown source is no trigger: without an export handler for its type, 0x9AEB70 notes it under the base game package and returns 1 [verified: disassembly].
- Small, real: 0x999200 uses the result of 0x9A7F70 without a test, 0x9C52E0 tests it [verified: disassembly]. Trigger: a failed allocation of 0x90 bytes, so only when memory is out.
- Not a bug: every type with a lister (39 calls of 0x989E60) also has a replacer (44 calls of 0x989D70) [verified by script on the type constants]. The script found 39 different types, not the 2 repeats of the draft notes.
- Lead for later: [inferred] a key of unknown source, for example from custom content that was removed, goes into the manifest as base game content, so the pack would not name the missing content. What gives source 0 (0x994EF0) was not read for this.
- Not read: the listers and replacers, 0x9A9DB0, most of 0x9AEB70, 0x9AA6D0, 0x9AB7A0 and 0x9C52E0, the byte 0x88 and the numbers at 0xB8.

### Group l35g34, judged 2026-12-25
- The checksums of the draft (`39b7be1c`), the notes (`0b1bb082`) and the blind input (`4cccd0d8`) were right before the judging. The draft as frozen is now `prop0-frozen.txt`; `prop0.txt` has the changed text.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`52eb6322`), with callers, helpers and known names in view, before opening the draft, the notes, `w/pat.txt`, `w/hits.txt` or `w/ed.py`. `blind/out0.txt` is the same text without its comment line, and "blind second namer" in the csv means the judge.
- All 4 rows accepted with the names of the draft. All are game code and count.
- Changed, 0x9A68E0 (text only): the filter 0xD63A10 ignores the two low bits of the type, so the 24 values stand for more than 24 types; a key that is already in the map 0x54 keeps its old file name (0x9A3DB0) [verified: disassembly]. The judge had taken these keys for dependencies; the readers of the map (0x9A3830 and 0x9A4E00, called from the thumbnail manager code) fit thumbnails, as the draft says.
- Names of the judge, not used: `ExportBin_AddPackage` (0x9A68E0), `ExportWorld_RemapScriptObjectKeys` (0x9A7A80) and `Package_WriteDownloadCategoryMarker` (0x9A7CA0). The fourth is the same.
- 0x9A7A80, the direction the name rests on: 0x9844E0 matches the second key of a pair and gives the first [verified: disassembly]. The second key is the installed one: 0x988E30 tests the second keys for the downloaded group bit [verified: its csv row], and 0x99B9C0 looks for a free new key among them. So the first is the original key.
- Double names: the drafter ran `names.sh` (90 files); the judge ran the test in `addlane.py`, no hit. No fetch; `dup.py` and `near.py` were not run.
- Use: library scan at the start and at each refresh (opens each package of the own folder twice), export of worlds, lots and households. Not a hot path [inferred from the callers].
- Possible EA bug, not shown live: the thumbnail map 0x54 of the export bin goes stale. The refresh 0x9A7400, the reset 0x9A5BD0 and the delete 0x9A4A30 do not remove its entries, and 0x9A3DB0 does not overwrite one [verified: disassembly]. 0x9A4E00 opens the package with the file name from this map and returns 0 when that fails [verified: disassembly]. [inferred] When a thumbnail key comes back in a file with another name in the same session, the library item has no thumbnail, or the one of the old file, until the game is restarted. Whether a player can get the same key under a new file name (delete and save the same lot again, or a renamed file and a refresh) was not read: trigger not known.
- Small, not shown live: 0x9A68E0 takes a package without readable lot and household out of the list and still returns 1; 0x9A6FA0 tests no result and adds its package id all the same [verified: disassembly]. [inferred] Such a pack is not shown but its id counts as present in the bin. It needs a damaged or foreign file with a readable manifest in the library folder; no normal player action is known that makes one.
- Not a bug as far as seen: 0x9A6FA0 overwrites the count at 0x74 for each folder, so the last folder wins. In 0x996000 to 0x9A8000 the export bin only writes, adds to or clears this count [verified by script on the disassembly]; readers outside that range were not looked for.
- Lead for later: 0x9A5010 and 0x9A4A30 delete the file but do not take the package id out of the map 0x8C [verified: disassembly]. The callers after them were not read for this.
- Not read: 0x9B2A00, 0x9B0F50, 0x9A96F0, the meaning of 0x570, slot 0x28 of the package, the list at 0x11CDDE0 beyond its accessors, how thumbnail keys are made.

### Group l35g33, judged 2026-12-25
- The checksums of the draft (`92ca3b4c`), the notes (`1fc4c20c`) and the blind input (`b7b61981`) were right before the judging. `prop0.txt` is unchanged.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`8b10e9c5`), with callers, helpers and known names in view, before opening the draft, the notes, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text without its comment lines, and "blind second namer" in the csv means the judge.
- All 4 rows accepted, no name or text changed. 0x9A4BD0, 0x9A4F00 and 0x9A6000 are game code and count. 0x9A5C20 is library template code and does not count; that it is EASTL's hash_map operator[] is [inferred from its form].
- Names of the judge, not used: `ExportBin_AppendPackageInfoText` (0x9A4BD0), `ExportBin_LoadPackageThumbnail` (0x9A4F00) and `PackageIdNameMap_FindOrInsert` (0x9A5C20). The fourth is the same.
- Double names: the drafter ran `names.sh` (90 files); the judge ran the test in `addlane.py`, no hit. No fetch; `dup.py` is not in `game-copy/names2` and did not run, `near.py` was not run.
- Use: export bin list, thumbnails of installed packs, folder scan and install. Not a hot path [inferred from the callers].
- Possible EA bug, not shown live: the export bin is used by a worker thread and the script side without a lock.
  - [verified: disassembly] The thumbnail job 0x87F270 is made in 0x87F500 and posted through 0x873210 and 0x894490 to the job manager, which puts it in its pool (0x4E2020); 0x87F500 returns without waiting. The job runs 0x8817D0, 0x99AD20 and 0x9A4F00. None of these takes a lock, nor do 0x9A4850, 0x9A2DE0, 0x9A7400 and 0x9A50A0. Critical sections in 0x894490 and 0x8936F0 guard only the job lists.
  - [verified: disassembly] 0x9A7400 (refresh, called by the script through 0x996BE0) frees all nodes of the map 0x8C, while 0x9A4F00 reads the file name from such a node. 0x9A4850 returns 0 while another package is open at 0x78, and tests and sets 0x78 without a lock.
  - [verified: disassembly and decompiled code] When 0x9A68E0 cannot open a package in the scan, it leaves the record without facts and returns 0; BinCommon.GetPackage then returns null and BinModel.PopulateExportBin (BinModel.cs:180) leaves the item out.
  - [inferred] If a thumbnail load meets a refresh, the player can miss a lot or household in the bin until the next refresh, miss a thumbnail, or in the worst case get a crash from a freed node. A refresh runs when new content is installed (BinModel.cs:279); the job starts from the thumbnail code 0xD59C10 for an installed pack. Which panel asks for it, and whether both can happen together, was not read: trigger not known.
- Not a bug: 0x9A6000 keeps the first file when two files have the same id.
- Not read: 0x9A3EE0, 0x9A6740, 0x9A67F0, most of 0x9A68E0, 0x9AC0A0 beyond its call, 0xD59C10 beyond the start of the job, what 0x997E60 and 0x997F90 do when 0x9A4850 gives 0.

### Group l35g32, judged 2026-12-25
- The checksums of the draft (`47c8ece8`), the notes (`6bd51559`) and the blind input (`ce35349e`) were right before the judging. The frozen draft is kept as `prop0-frozen.txt`; `prop0.txt` has one change, see below. `prop0.sha` and `hashes.txt` fit only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`257df1f9`), with callers, helpers and known names in view, before opening the draft, the notes, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text without its comment lines, and "blind second namer" in the csv means the judge.
- All 5 rows accepted, no name changed. 0x9A31C0, 0x9A3410 and 0x9A37F0 are game code and count. 0x9A3570 and 0x9A36A0 are library template code and do not count; that they are EASTL's hashtable find and swap is [inferred from their form].
- Changed, 0x9A3410 (text only): the text at 0x24 is written only by 0x9A46B0 (new package). 0x9A4850 (`ExportBin_OpenPackage`) does not write it, so "open package" in the name means a new package that is not closed yet [verified: disassembly].
- Names of the judge, not used: `ExportBin_GetTravelDatabase` (0x9A31C0), `ExportBin_GetNewPackageName` (0x9A3410) and `PackageDateName_Swap` (0x9A36A0). The other two are the same.
- Double names: the drafter ran `names.sh` (90 files); the judge ran the test in `addlane.py`, no hit. No fetch; `dup.py` and `near.py` were not run.
- Use: export bin (lots, households), travel to another world, install and uninstall. Not a hot path [inferred from the callers].
- Possible EA bug, not shown live (it belongs to 0x9A5010, which is not a row of this group): uninstall leaves the id of the pack in the export bin.
  - [verified: disassembly] 0x9A5010 deletes the file through 0x9A4A30, which erases the record in the map at 0x34, but nothing takes the id out of the map at 0x8C. That map is only cleared as a whole (0x9A50A0, four callers): by the scan 0x9A7240, the refresh 0x9A7400 and the two teardown paths. The uninstall 0x9905E0 returns directly after 0x9A5010 (0x990675) without a refresh. 0x9AC0A0 returns 0x1002 when the id is still in the map.
  - [verified: decompiled code] ContentUnInstallTask.cs does not refresh the bin after the uninstall; the only caller of ExportBin.RefreshExportBin found is BinModel.cs:279, on the event NewContentInstalled.
  - [inferred] Until the next refresh the pack counts as installed, and installing the same pack again ends with 0x1002 and without a file. The refresh in 0x991480 (0x9917FF) may come between. Trigger not known.
- Not read: 0x9A50F0 beyond a look, 0x9A5930, most of 0x9A62C0, 0x9AC0A0 and 0x991480, who raises NewContentInstalled, who holds a lock around 0x9A37F0.

### Group l35g31, judged 2026-12-25
- The checksums of the draft (`0987eac4`), the notes (`175930ae`) and the blind input (`92aa4f06`) were right before the judging. The frozen draft is kept as `prop0-frozen.txt`; `prop0.txt` has one change, see below. `prop0.sha` and `hashes.txt` fit only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`05dac9af`), with callers, helpers and known names in view, before opening the draft, the notes, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text without its comment line, and "blind second namer" in the csv means the judge.
- All 6 rows accepted, no name changed. All are game code and count.
- Changed, 0x9A2E90 (text only): that 0x80 is the UI memory database is now read, not inferred. 0x9A72D0 passes the address of 0x80 to 0x9A3050, which makes the database with that tag and stores it there [verified: disassembly].
- Still [inferred] in the csv: that 8 is the type and 0xC the group of a resource key (0x99F2C0).
- Names of the judge, not used: `ContentManager_IsPackageIdPaidContent` (0x99E9D0), `ResourceKey_ParseVersionedText` (0x99F2C0), `ExportBin_AttachStream` (0x9A2E90) and `ExportBin_ReleaseMemoryDBAndPackage` (0x9A2FE0). The other two are the same.
- Double names: the drafter ran `names.sh` (90 files); the judge ran the test in `addlane.py`, no hit. No fetch; `dup.py` and `near.py` were not run.
- Use: export to a Sims3Pack, import and export through the bin, world shutdown. Not a hot path [inferred from the callers].
- Possible EA bugs (the sealed notes had none; no trigger shown for any):
  1. 0x99F8B0, loop 0x99F9F0 to 0x99FA0E: it walks the dependency vector of the manifest (0x38, end 0x3C) with pointers taken once, and passes a key inside that vector to 0x99C410, which appends to the same vector through 0x9B9E10 and 0x9B9A40. When the vector is full, 0x9B9A40 takes its other path (0x9B9A92). That this path moves the entries and frees the old block, so that the loop reads freed memory, is [inferred]: it was not read to the end. The rest is [verified: disassembly]. It needs a dependency that brings new dependencies of its own.
  2. 0x99E9D0 accepts a dependency file in the folder at 0x110 or at 0xF0, but 0x99F8B0 adds it only from 0x110 and goes on without a sign when it is not there (0x99FC90) [verified: disassembly]. The effect, a pack without a needed package, is [inferred].
  3. 0x99F2C0 does not test the results of sscanf and returns 1 [verified: disassembly]; a bad part leaves what the caller had in the key.
- Not read: 0x9A45D0, 0x9BDA10 beyond the call, the end of 0x9C9710, the function around 0x9C0F79, the meaning of 0x570 of the manager.

### Group l35g30, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`333695f7`); `prop0.txt` (`264d0611`) has one correction, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `8698dcfb`, blind input `f65edbf3`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `badec0ad`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `w/pat.txt` and `w/hits.txt` were not opened. `blind/out0.txt` is the same text without its comment line, and "blind second namer" in the csv means the judge.
- Part 3 of the blind input (added by hand) was compared with the exe: the four table pointers and the compares of 0x99E720 are right.
- No rejection and no name changed. 5 rows count for the lane. 0x99E420 (form of EASTL list push_back) is library template code [inferred from the form]; both readings agree. It has a csv row with that note and does not count. 0x99E4B0 holds an inlined vector push_back, but on a fixed member (0x8C) of the manifest, so it is game code and counts.
- Corrected, 0x99E7A0 (action text only): the draft said that the index goes into the done set only when load or save fails. It goes in when the save worked or the load failed, not when the save failed [verified: disassembly, 0x99E81E to 0x99E841; 0 from the save jumps over the insert at 0x99E83F].
- That also takes away possible EA bug 1 of the sealed notes (test the wrong way round, fabrics saved again each time): it is not a bug. 0x99E880 works the same way after its save.
- Errors in the judge's own reading, the draft is right: 0x99E770 takes the key first, then the text; the number for 0x99E680 is the start of the exported item's key, not a package id (0x9A0180 copies the key to the start of the export context) [verified: disassembly].
- Names of the judge, not used: `List_PushBack_DomAttribute` (0x99E420), `Manifest_AddMetaTag` (0x99E4B0), `StringTableKeyFilter_ctor` (0x99E680), `ResourceKey_FormatToString` (0x99E770) and `DownloadContent_ExportFabricResource` (0x99E7A0). The name of 0x99E570 is the same.
- Confirms two points the drafter left open: 0x9B51C0 reads the `metatags` element into the vector at 0x8C and 0x9B3A10 writes it back [verified: disassembly]. The object of 0x5EB7C0 is the SimService; the map at 0x104 is the one of `TextureCompositorService_EraseByKey`.
- The index starts one caller at 0x9A02CE; the real start is 0x9A02B0 [verified: disassembly].
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py`, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: export of Sims, lots, presets and string tables, and new string keys at import. Not a hot path [inferred from the callers].
- Possible EA bug (no trigger shown): 0x99E7A0 returns nothing and 0x99E880 goes on, so a fabric that cannot be loaded or saved is left out of the export without a sign, while its key is already in the key vector [verified: disassembly]. The effect, an item with a missing fabric, is [inferred].
- Not read: slots 0xC and 0x1C of the resource manager (meaning from use), the remappers beyond their use of 0x99E570, and the use of the key vector after the export.

### Group l35g29, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`17efd099`); `prop0.txt` (`e8a2faf3`) has one correction, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `a424be58`, blind input `3abb1ae9`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `86f8483f`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `w/pat.txt` and `w/hits.txt` were not opened. `blind/out0.txt` is the same text without its comment line, and "blind second namer" in the csv means the judge.
- Part 3 of the blind input (added by hand) was compared with the exe: the table 0x1089780 and both table pointers are right.
- No rejection and no name changed. All 6 rows are game code and count.
- Corrected, 0x99B460 (purpose text only): the draft said that the filter 0x104A684 (slot 0x99B4D0) refuses what this one accepts. It is the same way round: 0x99B4D0 gives 1 only when 0x99B460 gives 1, and 0 for the types 0x0B3A415E and 0x436FEE4C [verified: disassembly, 0x99B4E6 to 0x99B4F9].
- Errors in the judge's own reading, the draft is right: 0x99B460 has one argument (`ret 4`). The judge's text on 0x99B4D0 (that it also takes household and lot) was wrong too.
- Names of the judge, not used: `ThumbnailSizeKeyFilter_Accept` (0x99B460), `DownloadContent_DoesDatabaseContainPaidContent` (0x99BBE0), `ResourceKeyTable_ReadIndexedKey` (0x99BE50), `DownloadContent_ArePackagesInstalled` (0x99C040) and `Sims3PackFile_AreRequiredGamePacksInstalled` (0x99C0D0). The name of 0x99B9C0 is the same.
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py`, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: install and export of Sims3Packs, the launcher's download list, new keys at import, load of CAS and catalog resources (0x99BE50). Not a hot path [inferred from the callers].
- Possible EA bugs (no trigger shown for any of them):
  1. 0x990E10 does not use the result of 0x99C140 (0x990F46): the install goes on with a missing dependency [verified: disassembly]. That the launcher stops it before (state 5 at 0x88039F) is [inferred].
  2. 0x99B9C0 (0x99BA56 to 0x99BA83) and 0x99BAA0 do not test the content manager (0x984550) for null before 0x9858A0, the same as 0x99AA80 in `l35g27` [verified: disassembly]. A crash is [inferred].
  3. 0x99B9C0 and 0x99BAA0 return the last key after 5000 tries although it is in use, without a sign [verified: disassembly]. Practically never reached.
  4. 0x99BAA0 does not pass the caller's list of new keys on for string tables, so 0x99B9C0 cannot test it [verified: disassembly]. It needs two equal 56 bit random values.
  5. 0x880260 stores an out value of 0x99C0D0 at 0x48C that nobody has set when all packs are there [verified: disassembly]. No effect shown; the kind at 0x488 is 0 then.
  6. 0x99BE50 returns 1 with key 0 of the table when the read of the index fails and the table is not empty; only the good flag at 0x14 of the reader shows it [verified: disassembly]. Found by the judge. The callers 0x5A3550 and 0xC95B40 test only the result at these calls [verified: disassembly]; a wrong key from a cut off resource is [inferred].
- Not read: 0x9C9710 and 0x9CAA90 beyond the call sites, 0x9BDA10 beyond the paidcontent part, slot 0x30 of the package, and who fills 0xBC and 0x864 of the Sims3Pack description.

### Group l35g28, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`8050a086`); `prop0.txt` (`d8d8a3ba`) has two corrections, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `cdf54bcb`, blind input `da1b17b7`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `6fbaaa3c`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `w/pat.txt` and `w/hits.txt` were not opened. `blind/out0.txt` is the same text without its comment line, and "blind second namer" in the csv means the judge.
- Part 3 of the blind input (added by hand) was compared with the exe: the 19 texts, both jump tables and the table 0x1089780 are right.
- No rejection and no name changed. All 6 rows are game code and count.
- Corrected, 0x99AFA0 (action text only): the draft had the two categories the wrong way round. The second argument (export context 0x1CC, bits 0x20000000) is the buy category, the third (0x1C8, bits 0x10000000) the build category. The values handled for the second are those of `eBuyCategory` up to 0x4000, without 0x10 and 0x400; the third handles both, and only `eBuildCategory` has them (column, shrub) [values verified: disassembly and decompiled code; the match is inferred, the code that fills 0x1C8 and 0x1CC was not read].
- Corrected, 0x99ABE0 (action text only): 0x34E5247C is the lot record and 0xD063545B the lot name and description (docs/200).
- Errors in the judge's own reading, the draft is right: 0x99B250 has 11 types, not 12, and 0x9C0260 refuses the other types, not these.
- Names of the judge, not used: `DownloadContent_IsLotDataKey` (0x99ABE0), `DownloadContent_GetProductSubType` (0x99AFA0) and `DownloadContent_GetThumbnailSize` (0x99B2B0). The other three are the same.
- Settles a gap of `l35g27`: the branch at 0x9AB2BD calls 0x9A87C0 for the keys of 0x99AB70 and 0x99ABE0 [verified: disassembly].
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py`, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: export and import of packages. Not a hot path.
- Possible EA bugs (no trigger shown for any of them):
  1. 0x99AFA0 compares the category as a whole. Buy values 0x8000 (show stage) and 0x10000 (resort), build values 0x4000, 0x8000 and most later ones, and two categories at once get only the base bit [verified: disassembly and decompiled enums]. An effect in the launcher or the Exchange is [inferred].
  2. 0x99ABE0 lacks 11 types that the similar list at 0xAAB210 has, among them 0x312E7545 (lot walls) and 0x046A7235 (footprints) [verified: disassembly]. New keys or a wrong dependency for them are [inferred].
- Not a bug: 0x99AE70 calls 0x3A65AF29 pethaircolorinfo. `S3L_ContentType` of the launcher has the same meaning (PetHairColor); only `ExportContentType` says MakeupColorInfo [verified: decompiled code].

### Group l35g27, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`c67630cf`); `prop0.txt` (`e2726c13`) has one correction, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `2d5e1f5d`, blind input `7baead83`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `9e802ba7`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `w/pat.txt` and `w/hits.txt` were not opened. `blind/out0.txt` is the same text without its comment lines, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. All 6 rows are game code and count, both readings agree.
- Corrected, 0x99AB70 (purpose text only): the draft said that 0x9AB1A1 passes over these keys. It branches away when the result is 1 (0x9AB221 to 0x9AB2BD) [verified: disassembly], but the code at 0x9AB2BD was not read by the judge.
- Names of the judge, not used: `ContentCrypto_GetGlobalKey` (0x9953C0), `ContentCrypto_Encrypt` (0x995410), `ContentCrypto_Decrypt` (0x995530), `Crypto_Md5HexString` (0x9958E0) and `DownloadContent_IsKeyInUse` (0x99AA80). The name of 0x99AB70 is the same.
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py`, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: headers of protected packages, web cookies, download request, new keys at import. Not a hot path.
- Possible EA bugs (no trigger shown for any of them):
  1. 0x9DC200 (helper of 0x99AB70, not a row), 0x9DC241 to 0x9DC247: the group is cut to 24 bits and then compared with 0xE9928A8, which needs 28 bits, so the test is never true [verified: disassembly]. Images of that group not being seen as user content is [inferred].
  2. 0x99AA80 does not test the content manager (0x984550) for null before 0x9858A0, which then locks at 0x580 of it [verified: disassembly]. 0x9B8D10 and 0x9B9210 test it first; 0xAD69B0 has no call of 0x984550 [verified: disassembly]. A crash there is [inferred]; its caller 0x997E60 was not read. Found by the judge before unsealing too.
  3. 0x9958E0: two error paths (0x99595A to 0x99597C and 0x9959B9 to 0x9959D7) release the provider before the hash is destroyed [verified: disassembly]. No effect shown.
  4. 0x87A330 does not use the result of 0x9958E0; the token then stays empty [verified: disassembly].
  5. 0x996680 does not use the result of 0x9953C0; with an empty key every later 0x995410 or 0x995530 gives 0 [verified: disassembly].
- Not read: the rest of 0x9AB1A1, 0x7C74F0, 0x7C96A0, 0x7C7FD0 and 0x7CB3D0 beyond the call sites, and 0x997E60.

### Group l35g26, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`69fba1df`); `prop0.txt` (`98e5b8ca`) has the corrections below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `dd4bced3`, blind input `cbd6b3c0`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `3c8865b1`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `w/pat.txt` and `w/hits.txt` were not opened. `blind/out0.txt` is the same text without its comment lines, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. All 4 rows are game code and count, both readings agree.
- Corrected, 0x9905E0 (text only): the last byte. With 0 the helper 0x9A92B0 first calls 0x9A9100, which deletes the saved games of the world; when that fails it gives 0xB and leaves the world file. Any other value keeps the saves [verified: disassembly, 0x9A9367 to 0x9A9376, 0x9A9100]. The draft had `keep` as [inferred]; the judge's own text had `force`, which was wrong.
- Corrected, 0x990E10 (action text only): the files at 0x50 of the context are world files that are moved to the installed worlds folder; when that fails the code becomes the result, but the merge still runs and there is no undo (0x99126D to 0x9912A4) [verified: disassembly].
- Return codes of 0x990E10: 0xD, 0 and 2 come from the early returns, which close the pack and do not report to the launcher. All other paths meet at 0x991403, which closes the pack and reports to the launcher [verified: disassembly].
- Names of the judge, not used: `ContentManager_InstallSims3Pack` (0x990E10) and `ContentManager_InstallSims3PackFile` (0x991930). The other two are the same.
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py` and an exact search in `docs/data/fn-names*.csv` here, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: install and removal of downloaded content. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x990E10, 0x991160 to 0x9911A1: a kept code replaces the code of a later failure. When one package of the pack was already installed (0x1002) and the next one fails, the result is 0x1002: no undo (0x989730), the merge runs and success is reported [verified: disassembly]. That a half install stays is [inferred]. Found by the judge before unsealing too.
  2. 0x9905E0 at 0x9909B2: a failed removal of the world file (6, or 0xB when its saved games could not be deleted) is ignored; the content record is removed and 0x1000 comes back [verified: disassembly]. Found by the judge before unsealing too.
  3. 0x990E10: a failed move of a world file (0x991278) gives a failure code, but the rest of the pack is merged and not undone [verified: disassembly]. Found by the judge, not in the notes.
  4. 0x990E10: a failed removal of the older version (0x991207) only makes a text that is not used [verified: disassembly]. Old and new version both staying is [inferred].
  5. 0x990E10: a pack with no files skips the clearing of the first cache database, but still merges it (0x990EE7 to 0x9911D4) [verified: disassembly].
  6. 0xA3DF80 calls 0x9905E0 with 0 in the last byte and then installs a file (0xA3DFD6, 0xA3DFF0) [verified: disassembly]. If the content is a world, its saved games are deleted before the new install [inferred]; whether a world can come there was not read.
- Not read: 0x99C140, 0x9B0150, 0x9895A0, the rest of 0xA3DF80, and which folder names make 0x994EF0 set bit 8.

### Group l35g25, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`c0f9b03e`); `prop0.txt` (`e05b2897`) has two corrections, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `bd85a719`, blind input `9e25de81`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `b7f1ac87`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text without its last line on bugs, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. All 6 rows are game code and count, both readings agree. The list row 0x98F854 is code inside 0x98F630 (same stack frame, no caller, no pointer) [verified: disassembly]; it has no csv row, so it never counts: the lane can reach at most 299 less the library rows.
- Corrected, 0x98F140 (purpose text only): it does not run right after 0x98F5C0, 0x98FF00 is called between them (0x9902E8) [verified: disassembly].
- Corrected, 0x98F5C0 (purpose text only): what the draft had left open. 0x98D040 reads the whole file into memory and opens that; when the memory cannot be had it opens a temporary copy of the file [verified: disassembly]. The judge's own text had only the temporary copy.
- Names of the judge, not used: `ContentManager_GetInstalledPackages` (0x98ED50), `ContentManager_ScanInstalledWorlds` (0x98F140) and `ContentManager_CommitTempCache` (0x98FD70). The other three are the same.
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py` and an exact search in `docs/data/fn-names*.csv` here, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: start of the content manager (0x98F140 opens every installed world file once) and install of downloaded content. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x98FD70 does not use the results of the copy 0x7D8F00 and of the index save 0x985700, then clears the temporary database (0x989490) and returns 1 [verified: disassembly]. Installed content lost after a write error, with success reported, is [inferred]. Found by the judge before unsealing too.
  2. 0x98F630: when the manifest resource exists but cannot be read (0x9BE7C0 gives 0 at 0x98F6B3) the status is still 0x1000: nothing is installed, the id is not given out and success is reported [verified: disassembly]. Found by the judge before unsealing too.
  3. 0x98F630: a failed later step gives 8 when the resources and the index record are already in the temporary cache database [verified: disassembly]. 0x990E10 calls the undo 0x989730 for a code below 0x1000 (0x9911AE to 0x9911CA) in one branch [verified: disassembly]; the script path 0x9968A0 to 0x98FE20 has no undo in the code that was read. By the notes the same happens for a dependency code 0x1003 or 0x1005 of 0x9B9210; the judge checked the test for 0x1000, not these codes.
  4. 0x98F630 at 0x98F9D6: the test for no cache database adds 8 to the first list node and compares with 0, so code 2 cannot come [verified: disassembly]. An empty list there was not shown.
  5. 0x98ED50 tests only lots for a double id [verified: disassembly]. Whether another type can be in both sources is open.
- Not read: 0x98FF00, most of 0x985120, 0x98D4F0, 0x98D5A0, 0x9CC390, 0x9AC0A0 and 0x990E10, the owner of 0x11E96A4 and the meaning of the states 1 to 4 in 0xA3C0B0.

### Group l35g24, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`63512c6f`); `prop0.txt` has two corrections, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `c6b0f0ce`, blind input `55fe5dae`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `0e325682`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. 4 rows count for the lane: 0x98DF80, 0x98E580, 0x98E6C0 and 0x98E7B0. 0x98E090 and 0x98E140 (EASTL vector push_back without a value, records of 0x24 and 0x30 bytes) are library template code [inferred from the form]; both readings agree. They have csv rows with that note and do not count.
- Corrected, 0x98DF80 (purpose text only): package type 0x436FEE4C is a lot. The draft had it as inferred; it is `ExportContentType.Lot` (`SimIFace/Sims3.SimIFace.CustomContent/ExportContentType.cs:8`) [verified: decompiled code].
- Corrected, 0x98E7B0 (action text only): the step returns 0 when an opened resource gives no stream (slot 0x18 returns null), not when it is empty [verified: disassembly].
- Names of the judge, not used: `ContentManager_InstallExportBinContent` (0x98DF80; too wide, only lots come here), `Vector_PushBackWorldFileEntry` (0x98E090), `Vector_PushBackInstalledPackageData` (0x98E140) and `ContentManager_SetEntitledClassPackageId` (0x98E6C0).
- Double names: the drafter ran `names.sh` over all fn-names refs (90 files); the judge ran the test in `addlane.py`, no hit. No fetch was done; `dup.py` and `near.py` were not run.
- Use: install of lots and Store content, and the entitlement table `dcc.ent`. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x98E7B0 deletes the old merged sheet (slot 0x40, 0x98EA24 to 0x98EA43) before it opens the new one for writing (0x98EA97). When that open fails it returns 0 and the old sheet is already deleted [verified: disassembly]. Lost Store data sheets after a write error are [inferred]; whether the delete is on disk before a commit was not read.
  2. 0x98DF80 drops the result of the index step 0x98B5E0 and returns 1; the sister 0x98DDC0 checks it. The result of the copy 0x99F3F0 is dropped in both [verified: disassembly]. A lot that counts as installed without its texts or index record is [inferred].
  3. 0x98E7B0 reads the key list of the database once before the loop: two new sheets of one type in one pack are both written, without a merge [verified: disassembly]. No such pack was seen.
  4. 0x98E580 does not use the result of the load 0x7CB3D0 [verified: disassembly]. A table without its columns after a damaged `dcc.ent` is [inferred].
- Not read: the place that writes `dcc.ent` to disk, most of 0x9D13C0, 0x99F3F0 and 0x990E10. Whether the list at 0xC can be empty when 0x98DF80 has an install context (it takes the first entry without a test) is open.

### Group l35g23, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`b039fd73`); `prop0.txt` (`3edeb697`) has two corrections, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `ee818306`, blind input `21fead2b`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `e8ed0ed2`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. 7 rows count for the lane. 0x98ABD0 (form of EASTL vector reserve, records of 0x98 bytes) is library template code [inferred from the form]; both readings agree. It has a csv row with that note and does not count.
- Corrected, 0x98D6A0 (action text only): the name test is strncmp with count 4 against `Sims3.Store.`, so only `Sims` is tested. The judge had read over the count; the sealed notes had it, the draft text did not. The field 0x28 of the assembly object is the status of the signature check (0x996000: 0 valid, 1 error, 2 key not found, 3 signature wrong) [verified: disassembly].
- Corrected, 0x98C0C0 (action text only): the last two arguments are the out buffer pointer and the out size (0x99C510) [verified: disassembly].
- Names of the judge, not used: `Vector_ReserveDatabaseCacheIndex` (0x98ABD0), `ContentManager_LoadContentThumbnail` (0x98C0C0), `InstallTransactionContext_AddResourceKey` (0x98C860), `ContentManager_AddCacheDatabase` (0x98D430) and `XmlSpreadSheetData_dtor` (0x98D650).
- Double names: the drafter ran `names.sh` over all fn-names refs; the judge ran the test in `addlane.py`, no hit. Script labels exist for the seven addresses other than 0x98ABD0 (`w/hits.txt`); none is a real name. No fetch was done; `dup.py` and `near.py` were not run.
- Use: start of the content manager, Store content install, thumbnails. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x98E3E0 counts `dcdbN` up from 0 and stops at the first result 0 of 0x98CDE0. That is also 0 for a file that exists but cannot be opened, or that has one record that cannot be read (0x98BD50). All files of that kind with a higher number then stay closed, and 0x98F5C0 does not use the result [verified: disassembly]. Store content missing in the game after one damaged or deleted cache file is [inferred].
  2. 0x98CDE0: when only 0x98BD50 fails, the entry with the open database stays in the list although the result is 0 [verified: disassembly].
  3. 0x98D6A0 compares only 4 characters of the prefix `Sims3.Store.` (0x98D9D2 to 0x98D9E8) [verified: disassembly]. A size of a pointer in place of the text length is [inferred]. The check is weaker than meant; no crash.
  4. 0x98D6A0 pairs assembly and class name by the low instance half and the group, not by the high half at 4 (0x98D842 to 0x98D857) [verified: disassembly]. No pack with such a pair was seen.
  5. 0x98D6A0 returns 0x1000 before it notes the tuning keys when the pack has no assembly [verified: disassembly]. That this is not wanted is not shown.
  6. 0x98CDE0 reads through a null pointer at 0x98CF6F when the 0x228 byte stream cannot be allocated [verified: disassembly]. Only out of memory.
  7. 0x98C980 leaves the manager in 0x1C when it returns 0 for an empty folder or a failed last step [verified: disassembly]. The effect was not read.
- Not read: 0x985120, 0x99F3F0, most of 0x98D040, users of message 0x39E4B20, the meaning of kind 2 in the list 0x11CDDE0.

### Group l35g22, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`a334586e`); `prop0.txt` (`7cb246af`) has one correction, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `4773d9ab`, blind input `6d481b62`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `d2f02d76`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. 7 rows count for the lane. 0x98AB30 (form of EASTL hash_map operator[]) is library template code [inferred from the form]; both readings agree. It has a csv row with that note and does not count.
- Corrected, 0x989730 (action text only): 0x9895A0 calls the handlers and deletes the extracted file only when the package id has a record in the first cache database (0x987D50); otherwise it returns 1 and leaves the file. The file is deleted only when the folder at 0x110 exists. The object at 0x664 is the sim storage manager (0x9CAB40, made in 0x990290) [verified: disassembly].
- Names of the judge, not used: `DatabaseCacheIndex_HasCustomContentKey` (0x988E30), `ContentManager_CreateTempCacheDatabase` (0x9893C0), `ContentManager_RollbackInstall` (0x989730), `ContentManager_CopyContentRecord` (0x989B00) and `HashMap_StringToKey_Subscript` (0x98AB30).
- Double names: the drafter ran `names.sh` over all fn-names refs; the judge ran the test in `addlane.py`, no hit. Script labels exist for 0x9888D0, 0x9893C0, 0x989490 and 0x989B00 (`w/hits.txt`); none is a real name. No fetch was done; `dup.py` and `near.py` were not run.
- Use: Store content install, roll back and start of the content manager. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x9888D0 does not test the good flag of the stream before it reserves the key vector nor in the key loop; the loop of the pairs does. The two counts are locals that are not set before the read, and 0x4DD700 does not report the short read in the value [verified: disassembly]. A damaged record that reserves or fills a lot of memory is [inferred].
  2. 0x98FF00 drops the result of 0x9888D0 for each record of the list of missing dependencies [verified: disassembly]. A half read record in that list is [inferred].
  3. 0x98BD50 returns 0 at the first record it cannot read, and the records before it and the list entry that 0x98CDE0 added stay [verified: disassembly]. That a later save writes the shorter list over the full one is [inferred].
  4. 0x989730 drops the results of the extraction (0x9C6800) and of 0x9895A0 and always returns 1; 0x990E10 does not use it either [verified: disassembly]. Items left behind after a failed roll back are [inferred].
  5. 0x989240: when slot 4 (init) fails the unopened database stays in 0x1C. A failed open or init of the social cache makes 0x990290 store 0 in the byte 0xD4 of the whole manager and return 0 [verified: disassembly]. What 0xD4 blocks besides a second start was not read.
  6. 0x9893C0 drops the result of the delete of the old temporary file [verified: disassembly]. Old content in the reopened file is [inferred].
- Not read: 0x9B5F70, 0x9CA6A0, 0x98C0C0, most of 0x98D6A0, the meaning of group 0x0DC267B3, users of the bytes 0x64 and 0xD4.

### Group l35g21, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`414fa76e`); `prop0.txt` (`b39ea3db`) has one correction, see below. `prop0.sha` and `hashes.txt` fit only the frozen file. Notes `e2149c66`, blind input `bc6687bc`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `a389bdb7`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `w/pat.txt` or `w/hits.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge.
- No rejection and no name changed. 6 rows count for the lane. 0x986690 (form of EASTL hashtable find) and 0x986720 (form of EASTL list push_back without a value) are library template code [inferred from the form]; both readings agree on that. They have a csv row with that note and do not count.
- Corrected, 0x987350 (purpose text only): 0x9893C0 does not make the first lasting cache file but the temporary `dcdbt.ebc` (name at 0x117E298, flag 1). It does so when the list is empty and 0xD8 is 0, and first deletes an old file of that name. 0x98D430 makes the lasting ones with an unused `dcdbN` name [verified: disassembly].
- Names of the judge, not used: `ContentManager_WriteCacheIndexList` (0x985700), `ContentManager_IsMappedKey` (0x9858A0), `List_PushBackDBCacheEntry` (0x986720), `ContentManager_OpenDBCachePackage` (0x987350), `DownloadContent_FindCacheIndex` (0x987720) and `CacheIndex_Assign` (0x987C20).
- Double names: the drafter ran `names.sh` over all fn-names refs; the judge ran the test in `addlane.py`, no hit. Script labels exist for 0x986690, 0x986720, 0x987350 and 0x987C20 (`l35g21/w/hits.txt`); none is a real name. No fetch was done; `dup.py` and `near.py` were not run.
- Use: Store content install, uninstall and start of the content manager. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x987350 does not test the result of the registry key read (0x995690), 0x98CDE0 does and gives up [verified: disassembly]. Without the key a protected cache file is made with an empty key text and is refused at the next start; that its content is then missing is [inferred].
  2. The result of 0x985700 (write of the installed content list) is dropped by 0x989490, 0x98B550, 0x98FD70 (which then returns 1) and at 0x990AF3; only 0x98B5E0 returns it. 0x985700 itself drops the result of closing the record (0x7D7840) [verified: disassembly]. An incomplete list after a full disk is [inferred].
  3. 0x987C20 has no guard for the vector 0x7C when source and target are the same: 0x9B52B0 empties the target first [verified: disassembly]. No such caller seen.
  4. 0x9863F0 tests 0x1C before it takes the mutex and not again [verified: disassembly]. Needs two closing threads.
  5. 0x987720 gives a record without a reference and without a lock, and 0x9905E0 does not lock either [verified: disassembly]. Whether its callers hold the lock was not read.
- Not read: 0x4A9B20, 0x9A37F0, 0x9A5010, the meaning of type 0x436FEE4C, most of 0x990E10. That open mode 2 creates the file stays [inferred].

### Group l35g20, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt` (`2f7e1293`); `prop0.txt` (`d9fe523a`) has one correction, see below. `prop0.sha` fits only the frozen file. Notes `b3e11343`, blind input `57e34e5b`.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `cb54f247`), with callers, helpers, known names and the script enums in view (also the listings `l35g20/w/9*.txt` and other helper listings there, not `pat.txt` or `hits.txt`), before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` is the same text without its last comment line, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- Corrected, 0x97F6C0 (action text, not the name): the id that is looked up in the set is the one already kept in the out hit, not the one of the new hit. The key is out + 0x30 (0x97F724, pushed at 0x97F73C, read by 0x97F3D0 as its second argument), while the ray writes to a local at esp+0x50 (0x97F6FE, 0x97F8D1). The caller also pushes a fifth value 3 that is not read (0x980876) [verified: disassembly].
- The two readings agree on the action of the other 7. For 0x97F290 the judge had the component masks mixed up: the place comes from the component of 0x11E9158, and that of 0x11E90FC is only tested; the draft is right [verified: disassembly].
- No name changed. The judge gave the same name to 0x97E590 and 0x984040. Its other names, not used: `CameraControllerVideo_LoadTuning` (0x97CDD0), `PhotoCamera_GetBoneFocusPosition` (0x97F290), `PhotoCamera_IsViewBlocked` (0x97F440), `PhotoCamera_FindLastBlockerReverse` (0x97F6C0), `DownloadContent_OpenPackageForInstall` (0x984F40) and `DownloadContent_SuperBundleContainsPackageId` (0x9855E0).
- 0x984040: the types are kStore constants in `SimIFace/Sims3/ResourceTypes.cs:123-135` (buffs, skills, traits, dreams, set objects, butterflies, beetles, spawners, ingredients, recipes, plants) [verified: decompiled code]. 0xE5105065 is not in that enum. The glow bug type (209652431) is in the enum but not in the function.
- Double names: the drafter ran `names.sh` over all fn-names refs; the judge ran the test in `addlane.py` and an exact search in this worktree, no hit outside this csv. The two script labels are `CameraControllerVideo::ctor` (0x97E590, agrees) and `uses_DownloadContent_00984F40`. No fetch was done; `dup.py` and `near.py` were not run.
- Use: video camera tuning, memory photos (script call World_CapturePhoto), Store content install. Not a hot path.
- Possible EA bugs (code verified, no trigger shown for any of them):
  1. 0x97F6C0 tests the wrong id (see the correction). Found by the judge before unsealing; the notes had the endless loop, but with a test of the new hit.
     - The first test reads an id that nobody has set: 0x97FE00 only reads 0x1A0 to 0x1D8 of its frame [verified: disassembly, direct esp accesses]. From the second candidate place on it is the id of an earlier try.
     - A hit on a photographed object is therefore stored as a blocker. Once an id of the set is kept, the out hit and so the start point stay the same, and the same ray repeats without end while it hits: a freeze [verified: code path].
     - Not shown: that a photographed object has a shape of ray type 3 (mask 8, kind not identified).
  2. 0x97F440 and 0x97F6C0 give the fraction of the last, shortened ray, and 0x97FE00 multiplies it with the full distance (0x9808D8 for 0x97F6C0). After a skipped or earlier hit the camera distance is wrong [by the notes; the judge checked the fraction in 0x686FD0 and the product at 0x9808D8, not the branch at 0x980BF1].
  3. 0x97CDD0 writes the four angle limits in degrees straight to the members and leaves before the change to radians when any value is missing [verified: disassembly]. Needs an incomplete VideoCamera.ini; the shipped file was not read.
  4. 0x9855E0 does not test read errors; the loop is bounded by the count in the file [verified: disassembly].
- Not read: 0x9962B0, 0x995690, what the tile test 0xAFF6D0 means, the bone name of 0xAFAC05CF.

### Group l35g19, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. No correction was needed, so `prop0.txt` is still the frozen text (`a48457e2`; notes `08bb6cbf`, blind input `c5cd2e13`).
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `7903f18f`), with callers, helpers and known names in view (also the listings in `l35g19/w`, not `pat.txt` or `hits.txt`), before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` is the same text without its last comment line, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- The two readings agree on the action of all 8. No name changed. The judge gave the same name to 0x976A80, 0x97C320 and 0x97C410. Its other names, not used: `CameraControllerMain_DampenMoveAtTether` (0x976C00), `CameraControllerMain_ClampToTether` (0x976E40), `CameraControllerTarget_LoadTuning` (0x97A350), `CameraControllerTarget_ctor` (0x97A590) and `CameraControllerVideo_GetFollowPosition` (0x97C7E0).
- For 0x97C7E0 the draft is the better name: the only setter 0x97EBB0 is called only by the script call Camera_ActivatePhotographMode, which the judge had not looked up [verified: disassembly, 0x73E208].
- Prefix of 0x97A350 and 0x97A590: the game allocates this camera as `TargetCamera` and the scripts call its tuning type `kTargetCamera`; `MainOld` is the script name of the controller (enum `CameraControllerType`) [verified: strings and managed code]. `CameraGlue_SetControllerType` (0x96C800, table at 0x96C92C) picks the camera at 0x98 for type 2 (MainOld) and the one at 0xA8 for type 5 (Video), so the prefix is right [verified: disassembly].
- Fact: besides the constructor and 0x97EBB0, the byte 0x6CC is cleared by 0x97E9B0, which also releases 0x6C8 and is called by Camera_ActivatePhotographMode at 0x73E285 [verified: disassembly]. The notes had this as not read.
- Double names: exact search for the 8 addresses and the 8 names in `docs/data/fn-names*` and `tools/ghidra/symbols` of all 86 fn-names refs here, HEAD and master (90 different files, `l35g19/j/hits.txt`). No hit in a names csv. Two script labels in `tools/ghidra/symbols/ts3w-1.67.auto-names.csv`: `vt_01045D70::vf_10` (0x97A350) and `vt_01045D70::ctor` (0x97A590), both "class name unknown". They are not accepted names (as for 0x973B40) and agree with the drafted meaning. No fetch was done; `dup.py` and `near.py` were not run.
- For the merge: lane 26 uses the prefix `CameraVideo` for a neighbour (`CameraVideo_SetPhotographer`, 0x97EBB0).
- Use: main camera tether, the old target camera and the video camera only.
- Possible EA bugs: none proven.
  - Found by the judge before unsealing, latent only: 0x976A80 does not test the byte 0x8B8, which 0x9769B0 does test, so a script call could tether the edit in game camera [verified: disassembly; that the game ever does so is not shown].
  - From the notes of the draft: 0x97C410 answers -100 with the out byte 1 on the active lot while a basement level is shown, and 0x97D530 passes a byte address but never reads it; it limits the goal height to -100 plus MinPosHeight (0x6F4) and MaxPosHeight (0x6F8) [verified: disassembly]. That the video camera is pulled under the lot is [inferred]: it needs a low MaxPosHeight, and the shipped ini value was not read.
  - From the notes, latent: 0x976A80 keeps the old object in 0x860 when there is no object service [verified: disassembly]; no reach known.
- Not read: 0x976FC0 as a whole, 0x97AE20, 0x97AE90.

### Group l35g18, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen draft is kept as `prop0-frozen.txt`; `prop0.txt` (`317d0d23`) has two corrections in the purpose texts, see below.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `3576dc12`), with callers, helpers and known names in view (also `l35g18/w`), before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` is the same text without its last comment line, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- The two readings agree on the action of all 8. No name changed. The judge gave the same name to 7; for 0x973670 it had `CameraControllerMain_CheckLotTether`, not used.
- Corrected for 0x9754A0: the draft had one caller the wrong way round. The update 0x976FC0 ends the follow at 0x977CBB when the routable terrain test 0xC6BBC0 answers true, or when there is no running move or no world to test; false skips it [verified: disassembly, 0x977CA7]. The name and the action are not touched.
- Corrected for 0x9769B0: that 0xC9, 0xCA and 0xCC are world types is now marked [inferred].
- Double names: exact search for the 8 addresses and the 8 names in `docs/data/fn-names*` and `tools/ghidra/symbols` of all 86 fn-names refs here (90 different files, `l35g18/j/hits.txt`). One hit: 0x973B40 is `CameraControllerMain::ctor` in `tools/ghidra/symbols/ts3w-1.67.auto-names.csv` on `feature/fn-names-auto-1224` (here and on dev), a script label from the stored vtable, grade inferred. It is the same meaning as the drafted name, but not an accepted name, so the row counts, as for 0x93E550. No hit in a names csv. No fetch was done; `dup.py` and `near.py` were not run.
- For the merge: lanes 17, 26 and 29 use other class prefixes for neighbours of these rows (`CameraController_NotifyFollowChanged` 0x973450, `CameraMain_EnterMapView` 0x9750C0, `CameraMain_Lock` 0x97A290, `CameraController_IsPositionInBounds` 0x973AA0).
- Use: main camera only (zoom, focus, object follow, tether).
- Possible EA bugs: none proven, none found by the judge before unsealing. Latent only, from the notes of the draft: the camera lock byte 0x8B6 is tested in 0x9759F0, but it does not stop 0x9749C0, 0x9768D0 or 0x9754A0, nor the script calls 0x73DAA0, 0x73DCD0 and 0x97A210, so a script call can move the camera or end the follow while Camera_Lock holds [verified: disassembly]. That a player can hit it, or that it is not on purpose, is not proven.

### Group l35g17, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. No correction was needed, so `prop0.txt` is still the frozen text.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `88286558`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `l35g17/w` was not opened. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- The two readings agree on the action of all 8. The judge was only medium sure of 0x972810: it inferred that the states 2 to 5 are vehicles; the draft takes them from `docs/143` (car, bicycle, paddleboat, rail), which the judge did not read again. For 0x972B70 the draft has more detail (which level, the lot types); the judge did not read all of its branches a second time.
- No name changed. The judge used the class prefix `CameraControllerSims`; the draft's `CameraControllerMain` stays, because the lists use it for vtable 0x1045CF8 [by the draft]. Other names of the judge, not used: `LoadHouseboatTuning` (0x971C10), `GetTargetDistance` (0x972550), `SetMapView` (0x973270) and `CheckObjectTether` (0x973500).
- Facts: 0x971D60 is not a function start, it is the last jump of 0x971D40 [verified by the draft: disassembly]. Script camera event 3 is `OnCameraMapViewEnabled` (`SimIFace`, enum `CameraEvent`) [verified: managed code].
- Not read: what 0x4BC of a lot means, what 0xB9B8C0 below 0xAB93F0 measures, who sets the byte 0x8B8.
- Double names: `addlane.py` found none in the csv files of this worktree; the draft found none for the class prefix and the 8 addresses in the fn-names refs here. `dup.py`, `near.py` and a fetch were not run.
- Use: main camera only (houseboat follow, tether, map view, height above the ground); 0x976FC0 runs most of it each update.
- Possible EA bugs: none proven, none found by the judge before unsealing. Latent only, from the notes of the draft: with 0x8B8 set, 0x9750C0 still starts the map view camera move (0x9749C0) although 0x973270 refuses the state [verified: disassembly]; whether the byte is ever set at that time was not read.

### Group l35g16, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. No correction was needed, so `prop0.txt` is still the frozen text.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `d1bc8d63`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `l35g16/w` was not opened. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- The two readings agree on the action of 7. For 0x96ECB0 the judge had one case wrong (outside the bounds of the world: y of the position); the draft is right: -100 (0x10459A4), stored before the first jump of the bounds test. The y is returned only without a world [verified: disassembly, read again].
- No name changed. Other names of the judge for the same actions, not used: `CameraManager_RemoteCallCreateGlueSync` (0x96E6B0), `CameraLotFrame_WorldToLot`, `CameraLotFrame_LotToWorld`, `CameraLotFrame_UpdateCamera` and `CameraLotFrame_SetLot` (0x96EA20 to 0x96EB50) and `CameraControllerHomeVideo_SetMouseLook` (0x96EBE0).
- Still [inferred] in the csv: that kind 5 of 0xB00720 is a platform.
- Index: the function that calls 0x96E6B0 is listed as 0x96E7B2, but starts at 0x96E7A0 [verified by the draft: disassembly].
- Double names: `addlane.py` found none in the csv files of this worktree; the draft found none in the fn-names refs here. No fetch was done.
- Use: 0x96E890 runs in the mirror pass of the renderer; 0x96E6B0 only makes the camera glue; the rest is the home video camera, also on houseboats.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven):
- 0x6F24A0 returns at 0x6F25ED when the first word of its list is 0, before it empties the mirror camera list 0x11D1C40 and before its call of 0x96E890 (0x6F3BCF, the only caller). The cameras of the last mirror pass then stay in the camera glue, and 0x980E00 goes on testing them, so things can count as visible in a mirror that is no longer drawn. Whether 0x6F0DB0 calls it with an empty list was not read.
- 0x9713E0 clears only the lot id of the link at the start and calls 0x96EB50 only for a houseboat. The camera fields 0x6E8 to 0x6F8 and the matrix 0x1B0 are not cleared there, nor by 0x96EB50 with 0. The main camera does clear 0x6E8 to 0x6F8 (0x9728B0). A new start on land after a houseboat could keep the old houseboat in the camera; the other writers were not all read.

### Group l35g15, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g15/prop0-frozen.txt`; `prop0.txt` has the correction below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `91c90c38`), with callers, helpers, known names and the script enums in view, before opening `prop0.txt`, `notes-sealed.txt` or `l35g15/w`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. No rejection; all 8 count for the lane.
- The two readings agree on the action of 7. For 0x96BB40 the judge had one condition wrong (a new focus point when both controllers answer yes in slot 18); the draft is right: only when the old one answers no and the new one yes (jumps at 0x96BBB9 and 0x96BBCA) [verified: disassembly, read again].
- One name changed: 0x96BA10 is `CameraManager_GetClipPlaneSettings` (draft: `CameraManager_GetDefaultCameraParams`). 0x96C1D0 fills the six values from the config names ClipPlaneDistances, ClipPlaneMapViewDistances, ClipPlaneExponent, ClipPlaneZoomClose and ClipPlaneZoomDistant [verified: disassembly]. The near and far distances were [inferred] in the draft.
- Other names of the judge for the same actions, not used: `CameraGlue_ReadConfigOptions` (0x96B730), `Camera_GetCurrent` (0x96B820) and `CameraGlue_SwitchController` (0x96BB40).
- Still [inferred] in the csv: that message 0xFC6AA1FE means changed options, that slot 18 means a controller that turns about a target, and that the early update in 0x96C9D0 is there for the first picture.
- Camera glue (at 0x14 of the manager 0x11E9400): camera 8, saved camera 0xC, debug camera 0x10, mutex 0x48, photo camera 0x88, active controller 0x8C, type 0x90, controllers Main 0x94, MainOld 0x98, Debug 0x9C, Fly 0xA0, CAS 0xA4, Video 0xA8, FlyThrough 0xAC, EditInGame 0xB0, HomeVideo 0xB4, world 0xB8, saved camera valid 0xE0, options 0xE1 to 0xE3 [verified: disassembly, jump table 0x96C92C and the script enum].
- Double names: the drafter ran `names.sh`, the judge only the test in `addlane.py`. No fetch was done.
- Use: camera modes and options; 0x96B820, 0x96BF60 and 0x96DB90 are in the visibility test for animation (0x980E00). None is on a save or routing path.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven):
- 0x96DB90: returns 1 also when there is no photo camera (0x96DBAB, 0x96DBBF). 0x980E00 asks 0x96BF60 first, under a lock of its own; if 0x96E180 clears the camera between the two calls, the visibility test uses a camera with constructor values only. At most one wrong answer; the threads were not read.
- 0x96C800: a type over 8 is stored at 0x90 and sent to the scripts, but no controller is switched. Camera_SetControllerType (0x73D3E0) does not test the number. Needs a mod: latent.
- 0x96B730: the invert options go to Main, Fly and (only the vertical one) Video, not to HomeVideo (0xB4), MainOld or EditInGame. Whether HomeVideo has the same input blocks and gets the options in another way was not read: open, not a proven bug.

### Group l35g14, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g14/prop0-frozen.txt`; `prop0.txt` has the correction below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`, `f4e07977`), with callers, helpers, known names and the decompiled scripts in view, before opening `prop0.txt`, `notes-sealed.txt` or `l35g14/w`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both agree on the action of all 8. No name changed, no rejection. All 8 count for the lane.
- Comment corrected: 0x96B6E0, status 0 of the recorder is Stopped in the script enum VideoRecording.Status [verified: decompiled script]; it was [inferred] in the draft.
- Other names of the judge for the same actions, not used: `CameraControllerFlyThrough_StopPlayback` (0x96A1F0; the function also clears the playing byte and the imposter mode, not only the lead-in points), `CameraControllerFlyThrough_StartPlayback` (0x96ABA0) and `CameraManager_OnVideoStatusChanged` (0x96B6E0; the lists call this object CameraGlue).
- Left out as library template code (by form [inferred]), with no csv row: 0x969860, 0x969930, 0x969BE0 and 0x969D40. They do not count.
- Fly-through controller (vtable 0x1045040): path table 0x38, eased move 0x60, position 0x120, angles 0x160, world 0x188 (slot 24, 0x96B330), point list 0x18C, path index 0x190, running time 0x194, number of lead-in points 0x198, playing 0x1A0, start from the present camera 0x1A1 [verified: disassembly].
- Double names: the drafter ran `names.sh`, the judge only the test in `addlane.py`. No fetch was done.
- Use: the camera flight at the start of a game or world; none is on a save or routing path. 0x96B6E0 is video recording.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven):
- 0x96ABA0: with fewer than 4 points it calls the end 0x96A240, which clears the world's imposter mode, but then goes on at 0x96ACF9 and sets the imposter mode to 1 again. No flight runs, so it stays on until a later flight ends or a script changes it. The loader 0x96AFA0 repeats the last point, so this needs a path of one point started without the present camera (1 + 1 + 1 = 3): a damaged or odd custom world. What the player sees was not read.
- 0x969CD0: changes the path at once, while 0x198 and 0x1A0 still belong to the one before. A start during a flight does not run 0x96ABA0 (0x96BB40 returns early for the same controller): the new path goes on at the old time, and the end then removes the first 1 or 2 real points of it. The same loss follows when the controller is switched away in the middle of a flight (slot 5 with 0 undoes nothing) and another path is started. Lasts until the paths are loaded again.
- 0x969CD0: when neither the index nor 0 is found, the old path pointer and index stay. After a finished flight the pointer is null, so the new flight ends at once and the script event gives the old index.
- 0x96ABA0 through 0x96C9D0: with a missing or too short path the scripts get "finished" before the start returns, and then a last event "switched to FlyThrough" (event 2 with 6, from 0x96CA45), although the Main controller is active.
- 0x96A240: sends the script event before it sets 0x18C to null, so a flight started from that callback loses its path. The two EA callbacks do not start one directly (LiveModeState, PlayFlowModel).

### Group l35g13, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g13/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt` or `l35g13/w`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both agree on the action of all 8. No name changed, no rejection.
- Library rows: 0x9693A0, 0x9693F0, 0x969450 and 0x9694F0 are template code (forms of EASTL fill, uninitialized_fill_n, copy and promote_heap) for the 0x30-byte point of a fly-through path. They have a csv row, as 0x942F50 in `l35g1b`, and the comment says "library template code"; they do not count. Rows of earlier groups were not counted again.
- Comments changed: that note on the four library rows; 0x969040 names its other caller by address (0x8572E0); its name `RailBody_Update` stands only in the csv of another fn-names branch, not in this worktree.
- Other names of the judge for the same actions, not used: `CameraControllerFly_ProjectToCurrentHeight`, `FlyThroughKey_Fill`, `FlyThroughKey_UninitializedFillN`, `FlyThroughKey_Copy` and `FlyThroughKey_PushHeap`.
- Camera fields used by 0x968F60: 0x60 is the position, 0x200 the focus point: 0x9621E0 sets 0x200 to the position minus the third row (0x50) times the distance [verified: disassembly].
- Path point: position 0, angles 0x10, field of view 0x20, time 0x24, kind 0x28 (1 straight, 2 jump, else curve), from 0x96A320 [verified: disassembly].
- Double names: the judge ran only the test in `addlane.py`. No fetch was done.
- Use: camera moves asked for by scripts and presets, and the fly-through camera; none is on a save, load or routing path.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven):
- 0x968D20: position equal to target gives a zero vector, and the normalising (rsqrtps, from 0x968D62) makes it not a number; neither 0x968EF0 nor 0x73D950 tests for it, so the camera would move to an invalid place. No EA script calls RequestLerpToPositionAndTarget [verified: search of the decompiled scripts, only the wrappers have it], so it needs a mod or a bad camera preset (0x9811A0): latent.
- 0x968D20: for a level view (abs of the direction's y not over 0.00001) the height difference is used undivided as a distance along the view: the camera shifts by up to 10 per axis and does not get to the height. Needs an exactly level view.
- 0x968D20: the x and z shifts are held to 10 one by one and y is not, so a far shift leaves the line of view. May be on purpose.

### Group l35g12, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g12/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers, helpers and known names in view, before opening `prop0.txt`, `notes-sealed.txt`, `l35g12/w` or the entry of `l35g11`. `blind/out0.txt` is the same text with abs(v) for a pipe sign, and "blind second namer" in the csv means the judge. Both agree on the action of all 8.
- One name changed: 0x967160 is now `CameraControllerFly_LoadTuning` (draft: `CameraControllerFly_SetMotionFactors`). The draft called the two tables the two zoom ends; they are default and boost speeds [verified: disassembly and decompiled script]. `Camera_LoadTuning` (0x73D5B0) calls 0x96B580, which calls slot 10 for camera type 2 at 0x96B64E and 0x96B66B; type 2 is the fly camera in the script enum, and the script gives 8 floats in that order. The draft named the call at 0x96B5B1, which is for type 0.
- Other names of the judge for the same actions, not used: `CameraLerpWithZoom_ctor`, `CameraMotion_Evaluate`, `CameraController_ComputeFocusPoint`, `CameraInput_ApplyAxisCurvePow8` and `Pow5`.
- Message 0x2541000 in 0x967820 selects the boost table (value over 0.5) or the default table with 0x963B60 [verified: disassembly]. That it is the boost key is [inferred].
- Still [inferred] in the csv: that the vector and the float of 0x963F20 are angles and distance, that 16 in 0x964C60 is a priority, and that input device 1 is an analog stick.
- Double names: the drafter found no clash in the csv files of the fn-names refs; the judge ran only the test in `addlane.py`. No fetch was done.
- Use: all 8 are camera controllers and camera input; none is on a save, load or routing path.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven):
- 0x963F20: clears 0x60, but not 0x80, 0x90 and 0xA0. A read of 0x80 (slot 12, 0x8584F0) before the first move starts gives what was in memory. No such read was looked for: latent.
- 0x967160: 0x963A60 puts the default speeds in use at once. If the boost input is held while the tuning loads, the speed stays at default until the next message 0x2541000. Small; whether that message comes each frame was not read.

### Group l35g11, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g11/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both agree on the action of all 8; no name changed.
- Two comments are more exact. 0x963CE0: the two controllers switch it on in 0x96EBE0 and 0x97C320 (called from slot 5); the draft named 0x9700C0 and 0x97D410, which are resets that switch it on again. 0x9638B0: the receiver at 0x704611 changes only the bits of the mask.
- The three drag rows have the same code but for the bit. 0x964330 tells them apart [verified: disassembly]: bit 2 sends the mouse motion since the last frame (0x500 - 0x510) to the turn input 0x1E0; bit 4 makes a speed from the distance to the drag start (0x500 - 0x4F0), less a dead zone of 8.0 (0x117DDDC), in the move input 0x170; bit 8 counts only with bit 4 and puts the up and down part in y instead of z.
- The rest of 0x964330 (in batch 35-6) [verified: disassembly]: clears both outputs; scales the mouse zoom sum (0x1C0, 0x1F0) by 0x108 or 0x10C and adds it to the second output; adds the offset 0x520 to both references and clears it; without a bit in 0x4E0 clears the mouse inputs of block 1; calls 0x963920 for the four blocks.
- Motion state: at 0x40 of a controller, at 0x60 in the one of 0x96EBE0. Four blocks of 0x100 bytes, tuning 0x400, bits 0x4E0, drag start 0x4F0, newest mouse 0x500, mouse of the last frame 0x510, offset 0x520 [verified: disassembly].
- Still [inferred] in the csv: that the bits of 0x9638B0 stand for shadows (only from the config name); what each bit does was not read.
- Double names: the drafter found no clash in the csv files of the fn-names refs; the judge ran only the test in `addlane.py`. No fetch was done.
- Use: all 8 are camera input and camera controllers; 0x9638B0 also sets renderer flags for the map view.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x963CA0, 0x963CE0, 0x963D20: each press or release copies the newest mouse position to both references, also for another button that is still held. With 0x963D20 held, the scroll speed drops to 0 until the mouse is more than 8 away again, and the motion since the last frame is lost. Needs two of the buttons.
- 0x963C10: keeps only the longest offset of a frame. For a frozen cursor 0x5989C0 calls canvas slot 0x84 with the frozen position for a move message that is elsewhere (0x598A78 to 0x598AA4). If that puts the cursor back, two moves in one frame are separate steps and the shorter one is lost. That two such moves come in one frame, and what slot 0x84 does, is [inferred].
- 0x972510 (not in the list): calls 0x963920 with two local outputs, does not clear the second one, uses neither and always returns 1. Only wasted work.
- Not a bug on the paths read: the base destructor 0x964200 leaves the entry of 0x963830 in the trigger list, but the camera manager calls slot 5 of the current controller at 0x96B487 before it deletes the controllers. The argument is edi, which the code after it uses as 0. Other owners of a controller were not looked for.

### Group l35g10, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g10/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers, helpers and known names in view, before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both agree on the action of all 8; no name changed.
- The judge misread the float 0x14 in 0x962490 (as the vertical angle); read again, the draft is right: it is the given angle in radians.
- Now [verified: disassembly]: 0x962490 is the horizontal angle (0x9625D0 uses 0xC for the x scale and 0x10 for the y scale). In the renderer 0x48A2325 goes to 0x702A90 (opacity byte only) and 0x48A0F45 to 0x702490 (three low bytes, a tint). 0x95FEA0 calls 0x95F8B0 with byte 0, which sends event 0x24.
- Still [inferred] in the csv: that the receiver of event 0x24 takes the byte 1 as remove; that the key of 0x95EB30 is a room or level.
- For the merge: 0x9623E0 has the known name Camera_SetVerticalFov, but writes the same fields as 0x962490 (from radians), so it is the horizontal angle too [verified: disassembly].
- Double names: the drafter found no clash in the csv files of the fn-names refs; the judge ran only the test in `addlane.py`. No fetch was done.
- Use: 0x95E8B0 and 0x95EB30 are the grouping of trees; 0x95F580 is object fades; 0x9601D0 runs after a scene model is made; the rest is the camera.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x9601D0: tests the object for null (jump at 0x96021C), then reads its id at 0x9602F0 without a test. All 8 callers pass the owner (4) of a component; that it can be null was not seen: latent.
- 0x95F580: compares only the stored target (0x95F5E4), not the time. During a fade a call with the same opacity and time 0 is dropped, so the fade goes on to that opacity. The renderer would have set it at once (0x702270, branch at 0x7022D3) [verified: disassembly]. Only a fade that ends later than asked.
- 0x9601D0 and 0x9607E0 differ for an object without a visual state: flag bit 1 counts as 0 in the first (0x9601F3) and as 1 in the second (0x9607F0). Whether such an object gets here is open.

### Group l35g9, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g9/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers and helpers in view, before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` holds the names of that reading, and "blind second namer" in the csv means the judge. Both agree on the action of all 8.
- Name changed: 0x957A00 is `RenderMessage_InitCutoutFixupPayload` (was `RenderMessage_InitSlotAttachPayload`): the handler 0x6FE5F0 of message 0x57F931A only makes or removes the Renderer/CutoutFixupLOD of the parent [verified: disassembly].
- Comment completed: 0x95E7B0 gets the lower bound as hint, and that key is never below the new one, so its fast insert is not reached from 0x95E8B0 [verified: disassembly].
- The judge called the fallback for the float 0x4C random; the draft is right that it comes from the low dword of the object id (0x7D1FB0), so it is the same on each load.
- Still [inferred] in the csv: that the component of mask 0x11E8FC8 is the physics component.
- Double names: no clash on 88 refs here (`l35g9/j/dbl9.py`); only a tag label for 0x95CF50 and a vtable label for 0x95DAC0. No fetch was done.
- For the merge: lane 17 calls 0x95C030 `TreePlacementGroup_InitInstances`; it is the same class as TreeComponent.
- Use: 0x95C320 is the outdoor environment score; 0x95CFD0 runs on each move of a tree object; 0x95C610 makes the model; 0x95DAC0 is import; 0x95E7B0 is the grouping of trees.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x95DAC0: does not look at the answer of 0x7D5290, which leaves the buffer as it was when the key is missing. A tree without the key transform gets its place from what was on the stack. 0x95BD60 always writes the key, so it needs a damaged or foreign file.
- 0x95DAC0: does not compare the count with the size of the data, as 0x95D7A0 does (0x95D877). A damaged count makes the list ask for count times 0x50 bytes. Only damaged files.
- 0x95C1C0 (0x95C1F0) and 0x95CFD0 (0x95D357) read the template (0xC) without a null test. The draft says 0x95C030 always crashes first; that holds only when the component has a tree at that time. With an empty list 0x95C030 goes on, and 0x95DAC0 then reaches 0x95C1C0. Either way it needs a failed allocation: only with no memory left.
- 0x95C320: gives a null transform component to 0x959060 without a test. It needs an object with trees and no transform component; none was looked for.

### Group l35g8, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g8/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers and helpers in view, before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` holds the names of that reading, and "blind second namer" in the csv means the judge. Both agree on the action of all 8. The judge had the success code of 0x95B4E0 wrong (1); the draft is right: 0 is success, 1 is already in that slot [verified: 0x95A360, returns at 0x95A670 and 0x95AB71].
- Name changed: 0x95BD60 is `TreeComponent_Export` (was `TreeComponent_SaveProperties`), as `ModelComponent_Export` (0x94B1E0), which is the same slot 5.
- Comment completed: the three keys of 0x95BD60 are the FNV-1 hashes of count, transform and scale [verified: computed].
- Still [inferred] in the csv: that the float 0x58 of the tree template is the depth of the trunk in the ground, and the use in 0x582930 and 0x5835C0. The template load 0x7B7A30 copies 0x58 from the word at 0x28 of its source, after size and variance (0x7B7B11) [verified]; what the file calls it was not read.
- Double names: none on 88 refs here (`l35g8/j/dbl8.py`). No fetch was done.
- Use: 0x959900 runs on each set of a position; 0x9594F0 in the visibility test for animation (0x93EAF0); 0x959030 in routing through portals; 0x95B4E0 is attachment by script; 0x95BD60 is export; 0x95BE80 is the grouping of trees.

Possible EA bugs of this group:
- 0x95BC30 reads the template (0xC) without a null test [verified]. The case given in the draft (resource missing and no memory left) does not get that far: 0x95C030 itself reads the null template at 0x95C11D, before its own test at 0x95C147, as the component has at least one tree [verified: disassembly]. So with no memory left the crash is in 0x95C030. A call of 0x95BC30 before the first 0x95C030 was not traced.
- 0x95BD60: a tree whose nested writer cannot be opened is left out, but the count written before still has it, and the function returns 1 [verified]. When the import 0x95DAC0 cannot open a nested reader it skips the entry (0x95DB35). Needs a failed allocation or a nested writer left open; no such case found.
- For 0x957770 of `l35g7`: the four other callers of 0x959900 move an object to 0 (0x5A95A6) or to -20000 on all axes (0xC6EC56, 0xD27774, 0xD449B5) [verified: code near the calls]. Whether one of these objects has a parent was not read, so that bug stays [inferred].

### Group l35g7, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g7/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote and hashed `blind/judge-own.txt` (`blind/judge-own.sha`), with callers and helpers in view, before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` holds the names of that reading, and "blind second namer" in the csv means the judge. Both agree on the action of all 8.
- Name changed: 0x9562A0 is `AnimatedSimBodySavedState_Clear` (was `SavedClipChain_Clear`): the block at 0x68 holds the playback state as well as the clip list [verified: disassembly of 0x84EA00].
- Comments made more exact [verified: disassembly]: 0x9564A0, the flags are the bitwise or of 0x4C and 0x54; 0x957770, the answer of the renderer to 0xECFF5D63 (not read by the draft) sets or clears bit 2 of byte 0x29E of the scene model, and the old transform is the stored one, without a parent.
- Still [inferred] in the csv: the meaning of the bits of 0xBC, of bit 1 at 0x34, of the second byte of 0x957910, and that 0x957770 hides the Sim until its pose is new. The answer to 0x7727AD2E (0x93EA40) was read only in part, slot 2 of the slot classes not at all.
- Double names: the names of this group are in no file of `docs/data` or `tools/ghidra/symbols` of this worktree; the draft found no name for the addresses on 88 refs here. No fetch was done.
- Use: 0x9562A0 and 0x9564A0 run at the start of a route and on a change of the walk style; 0x957510 and 0x957770 on each set of a position; 0x9575A0 writes frame data for interpolation; 0x957910 is used by the save; 0x9579A0 sends the matrix of an object to the renderer; 0x957630 is only for picking.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x9564A0: uses the steering object (0x10C) without a null test from 0x956584 on, while 0x953C00 tests it. The allocation at 0x957188 gives a null pointer when it fails (0x957192 to 0x95719D): a crash only with no memory left.
- 0x957770 [inferred]: tests the camera with the stored transform, which is relative when the object has a parent, so the answer would be wrong for such a Sim. 0x959980 calls 0x959900 only without a parent; the four other callers of 0x959900 (0x5A95A6, 0xC6EC56, 0xD27774, 0xD449B5) were not read. It would at most change whether the Sim is hidden for a moment.

### Group l35g6, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g6/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote `blind/judge-own.txt` (with callers and helpers in view) before opening `prop0.txt` or `notes-sealed.txt`. `blind/out0.txt` holds the names of that reading, and "blind second namer" in the csv means the judge. Both agree on the action of 11; for 0x956100 the draft had the direction of the stop mode wrong.
- Names changed: 0x953A70 is `AnimatedSimStairsBody_GetPositionAndRotation` (was `LocomotionBody_`): interface 0x6FAFAF6 belongs only to the vtable 0x1027390 of that class [verified]. 0x9558F0 is `LocomotionComponent_GetAnimationStyleSpeed` (was `_GetWalkAnimationSpeed`): the code does not show that the style is a walk.
- Comments corrected [verified: disassembly]: 0x956100, 0x85A8C0 stores the stop mode only when it is lower than the value at 0x1C (start value 2), so the hardest request wins; the draft had "raises". 0x953AF0 has one more caller, the jump at 0x953D57.
- For the merge: this lane uses `LocomotionComponent_`, as the name of the save 0x954050; `LocomotionAgent_GetOwnClassFlags` (0x953690) in `fn-names-outward-2.csv` and three names in the symbols are the same object (0x1044618, agent part at 8 with vtable 0x1044590).
- Double names: none on 88 refs here (`l35g6/w/dbl.py`, `sym.py`, `git grep`); only a placeholder for 0x953D60 and a tag label for 0x9558F0. No fetch was done.
- Use: 0x953D60 is load, 0x953A70 save; 0x953810 and 0x953860 choose the classes of body and brain (off-screen Sims get the simple ones); 0x953AF0, 0x955EF0 and 0x955F50 are avoidance (routing); the rest are script calls and speed.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x9558F0: when 0x84B430 cannot load the clip (0x84B531 to 0x84B582), or 0x8492B0 has no pose (0x849504), the out value is not written. The caller reads it all the same at 0x9559CA, and it was never set: the zeroed block starts 4 bytes higher. The speed at 0xC0 is then what was on the stack, and 0x956850 gives it to the simple body of an off-screen Sim. It needs a missing or broken clip, for example custom content; the effect (wrong speed off screen) is [inferred].
- 0x953D60: writes to 0xB8 of the steering object at 0x953ED1 without a null test, while 0x953F9A tests it. The pointer is null only when the allocation in the constructor failed [inferred, the constructor was not read here]: only with no memory left.

### Group l35g5, judged 2026-12-25
- The checksums of the draft, the notes and the blind input were right before the judging. The frozen text is `l35g5/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- Order: the judge printed the draft before making its own reading, against the order of this handoff, so `blind/judge-own.txt` is not blind to the draft; it was written before `notes-sealed.txt` was opened. For that reason a fresh reader made the blind reading (`blind/out0.txt`) from `in0.txt` alone. "Blind second namer" in the csv means that reader here, not the judge as in l35g2 to l35g4.
- The blind reader agrees on the action of all 12. It has only general words (element, entry) and low confidence for 0x952D90, because the listing does not show what the pointer at 0x40 is. It also named the helper 0x951750, which is not a row.
- No name changed. Comments corrected, all were [inferred] or open in the draft [now verified: disassembly and the C# names]:
  - 0x9517B0 and 0x953170: the hash is the one of the bone name (boneNameHash of 0x76E8F0, at 0x76EC19, to 0x95B4E0).
  - 0x952FD0: flag bit 0 stands for visible (0x78D360 clears it for HiddenFlags Model and Darklot), so the word visibility holds. The bits 8 and 0x20 are not explained.
  - 0x953090: the byte is argument 6 of 0x95A360, 1 for a bone (0x95B4E0), 0 for a slot (0x95B460).
- Still [inferred] in the csv: that 0x38 is the instance part of the resource key (0x952470).
- Double names: only the placeholder `shared_vf_00951510` on 88 refs here (`l35g5/w/dbl.py`); no fetch was done.
- Use: 0x952F80 runs on each move of an object with attached children; 0x952FD0 on a change of visibility; 0x952470 and 0x952D90 set up the slots; 0x9517B0, 0x951EA0, 0x953090 and 0x953170 attach objects to slots and bones; 0x9524F0 is also used by the routing check 0x82E340.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x952470: a resource without interface 0xADAD1D gives a null pointer, which goes to 0x951F20 without a test; that reads address 0x2C at 0x951F74: a crash. It needs a wrong resource under a slot key, for example broken custom content; whether the resource manager can give one back was not read.
- 0x952F80 and 0x952FD0: they post an event to a child while they stand on its list node, and read the next pointer from that node afterwards. If a handler detached the child, 0x952E80 would have freed the node: a use after free. No handler that does so was found, but not all handlers were read. 0x797B20 and 0x95B5A0 copy the children first.
- 0x953090 and 0x953170: a failed allocation writes to address 8. Only with no memory left.
- 0x952470: a resource that is not found is not reported; while the component has no rig and no slot, each of the events 0, 1, 2 and 7 asks for it again. A small cost, not a crash.

### Group l35g4, judged 2026-12-25
- The checksums of the draft and the notes were right before they were opened. The frozen text is `l35g4/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote `blind/judge-own.txt` before unsealing. `blind/out0.txt` is the same text (only the name of 0x9514B0 is written without spaces), and "blind second namer" in the csv means the judge. Both agree on the action of all 12.
- Name changed: 0x94ED50 is `ScriptComponentIOContext_CancelLoad` (was `_EndLoad`). It drops the load without binding the queue; the normal end is 0x94EF80, which calls the managed EndLoadObjects (host slot 0xF8).
- Comments corrected [verified: disassembly]: 0x94ED50, the caller 0x94F390 runs it with the byte at 0x42 set, 0x94FB60 with it clear (the draft had clear for both); 0x950C00, the rig in the message can be null; 0x94EDF0, DisableIncompleteScripts is an option read with default 0, where it is set was not read.
- 0x9514B0 is kept: the lane keeps `EffectComponent_dtor`, and other lists keep deleting destructors of EA classes. It is shared by three slot classes, so the name gives only the size (0x18).
- Double names: none on 88 refs here (`l35g4/w/dbl.py`, `ovall.py`, `claims.py`); only placeholders and script labels. No fetch was done.
- The class called ScriptBind in the older name `ScriptBind_ProcessLoadQueue` (0x94EF80) is the same class as ScriptComponentIOContext (tag at 0x94FC56) [verified]. For the merge.
- Use: 0x94E760 and 0x94EEA0 are save; 0x94ED50 and 0x94EDF0 are load; 0x94E940 runs in the simulator frame loop (0xD81840 through 0x7FD520); 0x94E8D0, 0x94EA40 and 0x94EB60 are script calls and set-up of animation; the Sim component rows are outfit load and CAS.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x950C00: when the rig resource of the outfit does not load, the rig is null (jump at 0x950CA0 to 0x950CAE) and message 0x7334B554 is posted all the same. The handler 0x950DD0 reads the rig without a test and crashes at 0x575651. A crash with exactly these values is on record (docs/171); that 0x950C00 posted that message is [inferred], 0x9504E7, 0x950EFF and 0x9511B4 also hold the message id. It needs an outfit with a missing or broken rig, for example custom content.
- 0x950C00: while the outfit is not loaded, a new body shape is dropped without a sign. The script function 0x5A82B0 does not read its callback argument.
- 0x94EA40: a null driver ends the function at once, so later drivers go on and the list is not emptied. 0x94E760: a null driver makes the save function return 0 after part of the list is written. No code that puts a null entry in the list was found (0x94EB60 refuses null, 0x94E940 and 0x94E9C0 move the last entry), so both look out of reach.
- 0x9508A0 [inferred]: takes the job pointer at 0x38 without a reference and then waits for it, while the job function 0x950AE0 clears the cell and releases the job on another thread: a possible use after free in a very small window. The lifetime of the job was not traced.

### Group l35g3, judged 2026-12-25
- The checksums of the draft and the notes were right before they were opened. The frozen text is `l35g3/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft: the judge wrote `blind/judge-own.txt` before unsealing; `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both agree on the action of all 12.
- Prefix changed: 0x9480F0 and 0x948470 are `FootprintComponent_...` (were `FootprintComp_...`), as the other rows.
- Comments corrected [verified: disassembly]: 0x94C980 posts 0x2F704CAB when mask 8 of 0x81 is set (the draft had 0x2F708CAB, a slip in the sum); 0x948860 passes null as text target from both calls, so 0x946A40 returns at once and draws no names; 0x947A00 changes the capacity only; 0x94C030 also returns 0 when there is no key table and the word at 6 of the header is below 14.
- Property names of the model component come from FNV-1 hashes, computed again by the judge: modelKey, diffuseCompositor, specularCompositor, compositorsCount, flagBits, materialName, modelMaskBits, diffuseCompositorKey, specularCompositorKey, sceneModelInstance. All fit.
- Double names: none on 88 refs here (master and all `fn-names` refs, `l35g3/w/dbl.py`); no fetch was done.
- Model component: owner 4, model key 8, diffuse key 0x18, specular key 0x28, compositors 0x38, preset 0x48, material 0x4C, mask 0x50, kind 0x54, bounds 0x60 and 0x70, state byte 0x80, bits 0x81. Vtable 0x1043BB0: 0 assign (0x94D4B0), 1 init, 2 load, 3 save (0x94BBE0), 4 import, 5 export [verified].
- Use: 0x94C030 is load; 0x948BA0, 0x948E20 and 0x948470 build footprints (routing); 0x94C980 and 0x94D650 make the model of an object; 0x94AF30 is save; 0x948860 is debug drawing.

Possible EA bugs of this group (code verified in the disassembly; that a player can hit it is not proven for any):
- 0x948470: with more than one instance, each source polygon is added twice for each instance (0x9483F0, then a copy at 0x9484F5 to 0x948513). Results stay right, because the copies lie next to each other and 0x948200 divides by the flag count, but every user of 0x34 does double work. A cost, not a crash.
- 0x948E20: when the length of 0x68 (flags of the slot footprint) differs from the polygon count, it is resized with zeros and not filled from the resource, unlike 0x58. Those polygons then match no search that needs a flag bit. It needs a component whose stored flags have another length; not traced.
- 0x948E20: stores new pointers at 0x28 and 0x30 without a release of the old ones: a leaked reference when it runs on a component that already has footprints. Not traced.
- 0x93CF30 (helper, not our row): a model resource that is found but is null or lacks interface 0xB7B8BAAF gives a null pointer, and 0x93CFB4 on reads address 0x40: a crash. Reached from 0x94A7E0 and 0x94C980; needs a broken model resource, for example custom content.
- 0x94CD90: key numbers are compared signed with the list length, so a negative number reads before the list. Only damaged exported data.
- 0x94AF30: a failed allocation writes to address 0x10. Only with no memory left.

### Group l35g2, judged 2026-12-25
- The checksums of the draft and the notes were right before they were opened. The frozen text is `l35g2/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- One reading besides the draft, not two: the judge read `blind/in0.txt`, then the bodies, callers and helpers, and wrote `blind/judge-own.txt` before opening the draft. No separate blind reader was used, so `blind/out0.txt` is the same text, and "blind second namer" in the csv means the judge. Both readings agree on the action of all 12.
- Name changed: 0x945260 is `EffectComponent_dtor` (small letters, as `EffectComponent_ctor`).
- Comment corrected: 0x944BF0, argument 2 is 3 from 0x84C4C8 and 0xD68BCB, 2 from 0xD67E5E, and 0 (not 3) from 0x84C4D5 [verified: disassembly].
- Double names: none on 87 refs (master and all `fn-names` refs here); only placeholders and a script label exist for five of the addresses. No fetch was done.
- Effect component: owner 4, name 8 to 0x14, byte 0x18: bit 0 started, bit 1 destroy when finished, bit 2 was running when saved, bit 3 effect object made, bit 4 name is simcensorfx [verified], bit 5 stops creation [inferred]. Vtable 0x1043750: slot 0 copy the name, 1 init, 2 load, 3 save [verified].
- Footprint component: resources 0x28, 0x2C, 0x30; 0x34 is made only when the object has more than one instance (0x95BBE0) [verified]. That these are trees is [inferred], from the callers of 0x95BBE0 and 0x948F30.
- For the merge: the labels ThumbRenderer_* of 0x719D40, 0x71A0F0, 0x718840, 0x718890 and 0x71DA00 do not fit; these functions answer the effect messages for Renderer_SwarmObject [verified: disassembly]. Not our rows.
- Use: 0x945830 is load; 0x9465C0 is the loop step of the footprint hash and the lot intersection test; 0x948090 is routing set-up; the rest is start, parameters and end of visual effects.

Possible EA bugs of this group (the code is verified in the disassembly; that a player can hit it is not proven for any):
- 0x9465C0, division at 0x946601: with 0x34 set, the polygon count is divided by the number of flag dwords at 0x58 without a test for 0. 0x948A40 makes 0x34 also when the first list of the footprint at 0x28 is empty, and 0x948BA0 makes one flag dword for each polygon, so an empty list crashes (division by zero). It needs an object with more than one instance and a footprint without a polygon in that list; no such object was looked for. 0x948200 (not our row) divides the same way, for the lists at 0x58 and 0x68.
- 0x945AE0: parameter type 5 is "destroy when finished" in native code, but the script enum calls 5 kParamIntUser1. A script that sets that parameter changes the flag. No EA script uses the enum name; the plain number was not looked for.
- 0x945AE0: type 5 reads the first int before the count is looked at, so an empty array is read past its end. No caller seen that does this.
- 0x9459A0 with 0x945DA0: when the allocation fails the pointer is null and 0x945DA0 goes on with address 8. Only with no memory left.
- 0x945830: a failed bool read clears only the ok byte of the context; the function goes on and can return 1. Harmless if the caller tests that byte (not read).

### Group l35g1b, judged 2026-12-25
- The checksum of the draft was right before it was opened: `92aefb9027e4affc2fa808b843a6db545ef9508169e6c9ea6e8de81574fd775d`. That text is now `l35g1b/prop0-frozen.txt`; `prop0.txt` has the corrections below, so `prop0.sha` fits only the frozen file.
- Two readings besides the draft, both made without it: `blind/out0.txt` and `blind/judge-own.txt`. All three agree on the action of all 14.
- Names changed by the judge: 0x942E90 and 0x942F50 are now `ActiveClipInfo_CopyCtor` and `ActiveClipInfo_UninitializedCopy`. The one user of the vector (0x767930) allocates it with the tag Debug/Animation/ActiveClipInfo [verified: disassembly].
- Comments corrected: 0x9449E0 (a sound with only flag bit 1 does not play while 0x4C is 0; 0x9442D0 only notes it), 0x943560 (0x9442D0 gives new sounds the mute property when 0x4D is set: verified, was inferred), 0x941FC0 (the null state also comes from a failed allocation).
- Blind reader, low agreement on words only: 0x943030 as "offer to tracks until handled". That it stops a clip comes from 0x566E20, which detaches the entry with the given id [verified: disassembly].
- Use: 0x9436A0 runs for every object with sounds in the audio update (0x865E10) and does work only after a move; 0x943030 copies the track list for each clip that is stopped (allocations, small); 0x93F7B0 is the load of old saves; the rest is set-up of animation and sound.

Possible EA bugs of this group:
- 0x941FC0 [verified: disassembly]: when the scene model has no render state (0x298) and the rig resource does not load, or the block of 0x50 bytes is not allocated, the code goes on with a null state (jump at 0x94203D to 0x94209B) and 0x5740B0 reads address 0x24 (at 0x5740B4): a crash. Whether a player can hit it is not proven: it needs a missing rig (for example broken custom content) or no memory left. The path from 0x5E0B20 gives the model a render state first (0x700400), so there only the allocation can fail. The other callers (0x7045CF, 0x950E79, 0x950FA0) were not traced to the end. No crash report in `docs` names this address.
- 0x93F7B0 [verified: disassembly]: for data of version 5 or less with an unknown kind, the size is used for a move of the stream before the ok byte is tested again. Only damaged or unknown old data gets there; not proven that a player can hit it.

### Group l35g1, judged 2026-12-25
- The checksum of `prop0.txt` was right before it was opened and again before the names were added: `a8a4dc43e9eb883aea920b27adc9886baa4dea54af2f1e03f6c1a77000863052`.
- Two readings besides the draft: the blind reader (`blind/out0.txt`) saw only `in0.txt`; the judge wrote its own reading (`blind/judge-own.txt`) before it opened the draft, with callers and helpers in view. All three agree on the action of all 8. The blind reader left the area words out and gave low confidence for 0x93EAF0, because the listing does not show what is tested.
- 0x93EAF0: 0x980F70 and 0x981070 end in 0x980E00, which tests the current camera, the mirror cameras and one more camera of the camera manager [verified: disassembly]. So the word "visible" holds without the earlier name.
- 0x93E100: slot 7 of the sequence controller (0x566320, vtable 0xFC1AB8) adds the node lengths and takes off the played part, never below 0; a node of endless length (largest float) counts as 0 [verified: disassembly]. The unit is [inferred] from the factor 1/30 in 0x8005E0.
- 0x93E1C0: slot 6 of the interface runs after the message is posted and before the handler of the message is called [verified: disassembly]; the comment in the csv does not say this order.
- Use: 0x93EAF0 decides in 0x93F920 whether an object off screen gets an animation record (stutter); the other seven are animation set-up, script calls and debug lines.
- No EA bug found. 0x93EAF0 reads address 0x30 when the object is null or has no transform component, but its only outside caller passes the owner that it has already read; the case without a transform component was not traced.

## Checks of the list (2026-12-25)
- The 300 rows (`grep '^35,'`, without CR) have the sha256 `c94501131bd8f1ff36a324573d785a719fc4386591f16b2580f5991a1bb13643`. Do not change them.
- No address is in another lane of the shared list, or in a names csv in `docs/data` on master or any `fn-names` ref here, and none is in a frozen draft of another worktree (756 files) [verified by script: `ovall.py`, `claims.py`]. No fetch was done before the check; drafts that exist only on the Lenovo are not visible.
- `tools/ghidra/symbols` has only placeholders and script labels for rows of this lane (`l35g1/w/sym-all.txt`). They count as unnamed. One of them is close to a real name: `ComponentRuntime::ctor` for 0x93E550 on `feature/fn-names-auto-1224`, grade inferred; the draft agrees with it.
- `l35g1/w/start.py` (run in `names2` with `PYTHONPATH=.`) lists 25 rows to look at. None is in batch 35-1; the lowest is 0x98F854.
  - 24 of them (0x99AA80 to 0x9A2DE0) are real function starts: each has at least one direct call. They are listed only because the index gives 0x996A20 a false end at 0x9A2E4C; that function is 18 bytes long and jumps to 0x9A2E40 [verified: disassembly].
  - 0x98F854 is not a function start: it is code inside 0x98F630 (0x98F630 to 0x98FD17), after an early return, on the same stack frame, with no caller and no pointer to it [verified: disassembly]. Do not name it as a function of its own; settle the row when its batch comes.

## Helpers
`game-copy/names2` is a copy from lane 34 without its batch folders. Helpers are in `l35g1/w`, described in the handoff of lane 34. Run `sym.py`, `claims.py`, `ovall.py` and `near.py LO HI ..` (all names in address ranges) in the worktree root, the others in `game-copy/names2`. `q.py b` stops at an address that is not in the index. Keep the output short: the first draft used about 110k tokens for 8 rows.

## Facts for the next rows
- Animation component (constructor 0x93E5C0, component bit in 0x11DC484): owner 4, interface 8 (vtable 0x10433EC), rig 0x20, runtime 0x24, look-at controller 0x28, flags 0x2C, forced 0x38 [verified].
- Runtime (0xC0 bytes): track manager 0xB0, floats 0xB8 and 0xBC [verified].
- 0x93F1E0 turns the origin by the second matrix but not the axes [verified]; it only draws debug lines.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane35-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Make the worktree (done 2026-12-25 with lane 34 as the source of the copy; kept for reference)
In the main checkout, Git Bash. Needs the branch `feature/fn-names-lanes23-38-1224` (local, or fetched from dev) and only reads the lane 23 worktree.
```
N=35; W=.claude/worktrees/fn-names-lane$N-1224
timeout 300 git worktree add -b feature/fn-names-lane$N-1224 $W feature/fn-names-lanes23-38-1224
mkdir -p $W/game-copy/names2
(cd .claude/worktrees/fn-names-lane23-1224/game-copy/names2 && tar -cf - --exclude='l23g*' --exclude=__pycache__ .) | tar -xf - -C $W/game-copy/names2
sed -i "s/fn-names-lane23-1224/fn-names-lane$N-1224/g" $W/game-copy/names2/*.py
```

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==35' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 35-1, folder `l35g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l35g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l35g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l35g1/prop0.txt > l35g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l35g1/prop0.txt l35g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l35g1/blind/out0.txt`.
7. Check `sha256sum -c l35g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l35g1/approved.txt`, one per line, then run `python addlane.py 35 l35g1`. Run it twice: the second run must change nothing.
9. In this file: state, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py`, rows in docs/51 and the line in `docs/index.md`: for the merge only. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Do not name functions outside your own list, also not callees: note them here.
- Addresses are those of the Steam exe 1.67; the EA exe 1.69 has others.
- `game-copy/names2` is a real copy (no junctions or links); the paths in all scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only. No decompiled code in git.
