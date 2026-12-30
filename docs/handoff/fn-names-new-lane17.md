# Function names, lane 17: handoff (2026-12-24)

Branch `feature/fn-names-lane17-1224`, worktree `.claude/worktrees/fn-names-lane17-1224`. The base is `merge/fn-names-lanes-1224` (6c18ec9929, names of lanes 1 to 4) plus the lane lists of the Lenovo (2f6ed37968). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 17 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 123, renderer 49, routing 38, save/load 27, resource loading 18, script boundary 14. Names go only to `docs/data/fn-names-new-lane17.csv`.
Groups are small (largest 20); a batch holds whole groups except at its two ends.

## State
| Batch | Functions | State |
|---|---|---|
| 17-1 | 25 | closed: 25 of 25 in the csv, none open |
| 17-2 | 25 | closed: 25 of 25 in the csv, none open |
| 17-3 | 25 | closed: 25 of 25 in the csv, none open |
| 17-4 | 25 | closed: 25 of 25 in the csv, none open |
| 17-5 | 25 | closed: 25 of 25 in the csv, none open |
| 17-6 | 25 | closed: 25 of 25 in the csv, none open |
| 17-7 | 25 | closed: 25 of 25 in the csv, none open |
| 17-8 | 25 | closed: 25 of 25 in the csv, none open |
| 17-9 | 25 | closed: 25 of 25 in the csv, none open |
| 17-10 | 25 | closed: 25 of 25 in the csv, none open |
| 17-11 | 25 | closed: 25 of 25 in the csv, none open |
| 17-12 | 25 | closed: 24 of 25 in the csv; 0xA50BF5 is not a function |

The lane is used up: 299 of the 300 rows have a name and the last one (0xA50BF5) is not a function. No step is left in this lane.

## Batch 17-12 (0x4B8700 to 0xC26220)
- Not a function: 0xA50BF5 is the second half of 0xA50B70 (dome mesh of the clouds), reached by the jump at 0xA50BD9 [verified: disassembly]. It has no callers and stays out of the csv.
- The checksum of the frozen proposals was right before judging; the text was not changed. The blind second reader saw only `l17g12/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0x6A8620: the reader took the value at 0x3B8 for width times depth. Counted again with the saved registers: it is the sixth argument, the product goes to the stack slot of the fifth one [verified: disassembly]. The reader was unsure of the argument order there.
- The reader saw no purpose for 0x7532D0 and 0x80C100 (low confidence) and no class for most rows; the actions match, those words come from strings and callers.
- The six open points of the draft [verified: disassembly]: 0x663870 has three arguments, both callers push three; 0x6A8620 stores the low half of the lot id at 0x90 and the high half at 0x94; 0xE0 of the device is the private data block made in 0x611080, and 0x60FFE0 (set viewport) uses it too; 0x94FF00 leaves the script host out when byte 0x11E90F4 is set or slot 0x3C of the host is true; the arguments of 0x7E06E0 are out, first 1, last 1, first 2, last 2, vector.
- 0x571950 has another name than in the draft: it runs the clean up 0x940310 on all animation components when the script host stops its tasks (0xD80750) [verified: disassembly for the calls, inferred for the purpose].
- Use: 0x94FF00, 0x94D4B0, 0xB55A60 load; 0x7532D0, 0x80C100, 0x846AE0, 0x819A00, 0x819A70, 0x622AA0 routing; 0x574500, 0x571950 animation; 0x72F830 to 0x72F900 preloader; 0x6A8620 lot lighting; 0xC26220 terrain; 0x60FFB0, 0x96E900, 0x6F7AB0 renderer; 0x7E03D0, 0x7E06E0 collections; 0x4B8700, 0x4B8770 xml reader.

### Possible EA bugs
- 0x6A8620: the memory for the table at 0x260 is not tested before it is set to 0 [verified: disassembly]. Player effect: a crash while the lighting of a lot is made, only without free memory [inferred].
- 0x94FF00: the script host is used without a null check, the check comes only after the first call through it [verified: disassembly]. Player effect: none known; not checked if objects can load without a script host.
- 0x80C100: the lot at 0x40 is not tested for null [verified: disassembly]. Player effect: none known; not checked if a footprint can be without a lot.
- 0xC26220: with more than 0xFFFF positions it returns without a result and does not write the minimum and maximum [verified: disassembly]. Player effect: none known; not checked if a caller can pass so many.

## Batch 17-11 (0x9B9FD0 to 0x4D2F20)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g11/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0xADE8E0: the reader was right and the proposal was wrong. The smaller child moves up, not the larger one; 0xADDAB0 keeps the smallest key on top too [verified: disassembly, read again]. `prop0.txt` was corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches. The name did not change.
- 0x973450: the reader said that the second argument is not read. The address of the first one goes to 0x4F5E60 (sets an 8 byte value), so both words are used [verified: disassembly].
- 0x8481F0: low confidence, the reader took it for a list in the user interface. The actions match; class and purpose come from the vtable and the callers [inferred].
- Changed against the draft notes [verified: disassembly]: 0x793D30 drops only the first character of the text, not the last one; 0x7938A0 skips the keys of type 0x0341ACC9; 0x5AAA60 writes vtable 0x1006FB4; the third argument of 0x6348E0 is the room; 0x642D40 has nine arguments.
- Script events 0x1A and 0x33 are HandToolAllowPlacement and FamilyFundsCanBeCharged [verified: counted in the enum of WorldEvent.cs].
- Weak words [inferred]: the class of 0x8481F0, 0x7936E0, 0xA6A620 and 0xA6A770, "wall" in 0xB894B0, "turn back" in 0x642D40, "follow" in 0x973450, "impostor" in 0x6EB770.
- Callees not read to the end: 0x4F5800 (branch of flag 8), 0x63D880, 0xA71920, 0xC85CE0.

### Possible EA bugs
- 0x7998B0: the memory for the shader code is not tested before the copy [verified: disassembly]. Player effect: a crash while shaders are made, only without free memory [inferred].
- 0xD697A0 (caller of 0xA6A620, not in our list): the lot that 0xC62D40 returns is used right after the call without a null check [verified: disassembly]. Player effect: a crash when the message comes for a lot that is gone [inferred; not checked if that can happen].

## Batch 17-10 (0x6A63D0 to 0xC4CB40)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g10/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0xC4CB40: the reader was right on one detail. The object of a layer is not tested for null; only the address of the layer slot is [verified: disassembly, read again]. `prop0.txt` was corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- 0xC4CB40: the reader took the mode as an address; it is passed by value [verified: disassembly and four callers].
- The reader saw no class for most rows; the actions match, those words come from strings and callers.
- Changed against the draft notes [verified: disassembly]: 0x68B810 returns 1 when the number of slot 0x10 is below 0, not at 0; the second argument of 0x99AD20 is the size and the third the data; the third argument of 0xD77BA0 is not used; 0x79CD80 has no result of its own and stops at the first entry that fails.
- Weak words [inferred]: "sleep" arguments unit and wait object in 0xD77CB0, "format" in 0x99ADC0, "mode" in 0xC4CB40, the class of 0x6A63D0 and 0x68B810, "sphere" in 0x6E75A0.

### Possible EA bugs
- 0x68B810: the result of the texture lock (0x618DF0) is not tested. That function sets the data pointer to 0 when the texture is missing or the lock fails, and 0x68B2B0 then writes its bytes to that pointer plus an offset (0x68B7E9 and before) [verified: disassembly]. Player effect: a crash while room shadows are computed, for example after a lost device or without free memory [inferred, not seen in a dump]. 0x68B810 itself makes no test before the lock [verified: disassembly]. It is called only through slot 0x1C of vtable 0xFF0594, so its caller was not found and an earlier test there is not ruled out.
- 0xC4CB40: no range test for the level [verified: disassembly]. All four calls (0xC4CE29, 0xC4E2AD, 0xC535A1, 0xC539D1) take the level from the top byte of a packed key in a hash table and make no range test right before the call [verified: disassembly around the calls]. So a bad level needs a bad key in the table; who fills the tables was not checked. Player effect: none known.

## Batch 17-9 (0x74E510 to 0x9C7600)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g9/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0x9AF7C0: the reader was right on one detail. The work folder is also removed when its path was empty at the start, not only when the byte at 0x11 is set; it must exist too [verified: disassembly, read again]. `prop0.txt` was corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- The reader saw no purpose for 0x84BC00 (low confidence) and no class for most rows; the actions match, those words come from strings and callers.
- Read again before the freeze [verified: disassembly]: the third argument of 0x9AF7C0 is an output for the path, not an input. In 0x566CB0 the argument order is clip, float, float, bool (flag 1), object, mode, bool (flag 8). The value at 0x4C in 0x95C030 is the random number r, or a number from a fixed table (0x7D1FB0) when the size variance is about 0.
- Weak words [inferred, from tags, callers and strings]: "Mono" in 0xD74D90 (allocator global 0x11D4BC8, shared with the Glib functions), "end mode" in 0x84AF20, "furthest agent" in 0x84AEB0, "elevation" in 0x77D530, the wall graph in 0xC41220 and 0xC41790, the class of 0x9C7600 and 0x95C030.
- Use: 0x9AE390, 0x9AF7C0, 0x9C7600 export of downloads; 0x4AD6E0, 0xAAC3A0 save and load; 0x74E510, 0x74B320, 0x81ED60, 0x81EEB0 routing; 0x84AEB0 to 0x84BC00 locomotion; 0x566CB0, 0x575490, 0x5757A0 animation; 0xC22670, 0xC80A00 terrain; 0x95BC70, 0x95C030 trees; 0xC41220, 0xC41790, 0x77D530 lots; 0xC97E30 catalog; 0xD74D90 memory; 0x79C050 shaders.

### Possible EA bugs
- 0x95C030: without memory for the default template the pointer at 0xC stays 0 and the loop reads address 0x50; the null check comes only after that [verified: disassembly]. Player effect: a crash while trees are placed or loaded, only without free memory [inferred].
- 0x81EEB0: each segment is compared with the new number of the segment before it, not with its old number. So when the section numbers have a gap (0, 0, 2, 2) the second section is split (0, 0, 1, 2) [verified: disassembly]. Player effect: unknown; not checked if a path can have such a gap.
- 0x4AD6E0: mode 2 (from the end) with an offset larger than the size gives a position below 0; the other modes are limited [verified: disassembly]. Player effect: none known; not checked if a caller does this.
- 0x77D530: no range test for the level or the tile and no null test for the floor manager (0x290) or its layer (0x24) [verified: disassembly]. Player effect: none known; not checked if a caller can pass a tile outside the lot or a lot without floors.
- 0x74B320: the route event is returned after the mutex is free, and the getter 0x74DD30 adds its reference only after that [verified: disassembly]. Player effect: a crash when another thread frees the event in between [inferred; not checked if the getters and the release ever run on two threads].

## Batch 17-8 (0xC57A60 to 0x74E390)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g8/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0xA6E140 and 0xB9F760: the reader was right on one detail each. The reference is added through slot 1 (offset 4), not slot 0; the field at 0x14 is not written by the constructor [verified: disassembly, read again].
- 0xB6E750 has another name now: it is a function of the pool render manager, not of the pool geometry. The destructor 0xB6EC50 of `LotRenderer_PoolRenderManager` clears the same table at 0x20 and tree at 0x40 [verified: disassembly].
- These three were changed after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- 0x74E390: the reader said that the second reference is added when the handle is zero. It is added when the handle is not zero, so the proposal is right [verified: disassembly, read again].
- Ten of the 21 older drafts were read again in the listing before the freeze (0xCBDB30, 0xCBDE70, 0xCBF3D0, 0xCC6EF0, 0x56D470, 0x56E010, 0x4E2D30, 0xB6E750, 0x74E390, 0x70AA20); nothing had to change.
- Read for the four late ones: 0xB9F760 is the base constructor of the roof renderers that the factory 0xBE99E0 makes by roof type [verified: disassembly and allocation tags]. The slots 0x3C and 0x34 of a roof (vtable 0x1072818 and others) are 0xBF53C0 (height at the point is the height in the middle of the roof) and 0xBF45C0 (point on a diagonal) [verified: disassembly for these two; other roof types have other bodies]. "Ridge" and "hip" are [inferred].
- Weak words [inferred, from callers and strings]: "roof" in 0xCBDB30 to 0xCBF3D0, "lighting solver" in 0xADB850, "bounds" in 0xD4EEE0, the class of 0x70AA20, the map in 0xC77A20.
- Use: 0xC57A60, 0xC3DAB0 walls; 0xC77A20 to 0xC77C40 places on roads; 0xCBDB30 to 0xCC6EF0 auto roof; 0xB9F6F0, 0xB9F760, 0xBA06B0 roof renderers; 0xADB850 lot lighting; 0xD4EEE0 build and buy thumbnails; 0x56D470, 0x56E010 random animation clips; 0x4E2D30 start of a thread; 0x74E390 routing.

### Possible EA bugs
- 0xD4EEE0: when no preview bound is found the search goes on with the key at 0x138 of the catalog product, and only a missing product ends the loop. There is no counter and no test for a key that was seen before [verified: disassembly]. 0xC98740 takes that key from the object file (version 0x12 and up) [verified: disassembly]. Player effect: a freeze without crash when the build and buy preview bound is asked for an object from custom content whose key points to itself or back in a ring, and none of them has a bound [inferred; no such file and no hang capture was looked for].
- 0xD4EEE0, second point: the global 0x11ED034 is passed on without a null check [verified: disassembly; whether it can be null is not checked].
- 0xBA06B0: when the roof or its manager is null the three flags are not written, and the pointer at 8 of the roof is read without a null check [verified: disassembly]. Player effect: none known; not checked if the callers 0xBA6D90 and 0xBA9B90 can pass such a roof.

Checked and dropped:
- 0x74E390, reference leak: wrong. The second reference is added only when the script host gave a handle [verified: disassembly].
- 0x56E010, endless loop: no bug. 0x56D470 returns true only when 0x56D180 does, and that function adds 1 to the count at 0x80 on every path that returns true, so two rounds are enough [verified: disassembly]. The count goes down only in the clip event 0x56D770, which queues the next clip itself; the event is registered after the clip is queued [verified: disassembly]. That releasing the old clip in 0x56D180 sends no such event is [inferred].
- 0xB6E750, use of freed memory: no bug found. The node holds a reference and the loop adds one more, so the object stays alive. 0xB67DB0 changes only the object and the renderer lists; none of the 70 functions that it reaches by direct calls, and none of the 38 below its slot 0x1C (0x6FD9F0), is a function that removes nodes from this table (0xB6E830, 0xA60E40, 0x515510) [verified: disassembly and call search]. The delete calls through a vtable for the parts at 0x234 to 0x23C were not followed [inferred].
- 0xCBE040, 0xCBE460, sort without a range test: probably no bug. They run on the rest of a range after its first part is sorted, so a smaller entry stands before it [inferred, from the callers 0xCC65D0 and 0xCC6740].

## Batch 17-7 (0x725A70 to 0xC55A60)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g7/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0xA9DD10: the reader was right and the proposal was wrong. The field is set to 0 in the records whose int at 0x10 is not 1 [verified: disassembly, read again]. Name and text in `prop0.txt` were corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- 0xAEE230: the reader took the key as x + z * 1024. The shift count in the listing is hex 10, so it is x + z * 0x10000 and the proposal is right [verified: disassembly, read again].
- The reader saw no purpose for 0x9CA3B0, 0xB25D10, 0xB25DD0 and 0xC10980 (low confidence) and no class for most rows; the actions match, those words come from strings and callers.
- Weak words [inferred, from callers and strings]: slot 9 in 0x9CA3B0 was not read; the field 0xA4 in 0xA9DD10 and kind 2 in 0x79EB30 have no known meaning; "room" in 0xA9DD70.
- `lot + 0x2C4` is the curved pool manager; a curved pool is an ellipse (0xA55A50 cuts a ray with it).
- Weak words, second half [inferred, from callers and tags]: "pond" in 0xAEE230, "edge vertex" in 0xAF3E90 and 0xAF3F50, "wall pattern" in 0xC45EE0, "level record" in 0xC55A60. Slot 0 of the second vtable of the lot renderer (0x1068EF8, 0xAE71F0) gives the scene of a level: it takes entry (argument minus the field 0x60 of the object) from a deque [verified: disassembly for the index, inferred for the words]; 0xB25D10, 0xB25DD0 and 0xC10980 use it.

### Possible EA bugs
- 0xAB81C0 (body of World.DoesFoundationExistOnLot): the search covers only width by depth blocks, and 0xAB5740 shows that this is one level, the lowest one [verified: disassembly]. Player effect: on a lot with a basement the lowest level is below 0, so a foundation on the ground level is not found [inferred; not checked if the tile data then starts below 0 and what the managed callers do with it].
- 0xA57080: the distance to the ellipse is measured in x and z only (0xA55A50), but is multiplied with the 3D direction of the ray [verified: disassembly]. So for a sloped ray the position is short of the pool side. Player effect: a small shift of the picked position at the side of a curved pool [inferred].
- 0xC0FF90 (callee of 0xC10980, not in our list): when the memory for the scene model cannot be had, the code goes on with address 0 and reads the vtable from it [verified: disassembly]. Player effect: a crash while the models of a lot are made, only without free memory [inferred, not seen in a dump].

## Batch 17-6 (0x9B0CD0 to 0x6E9670)
- The checksum of the frozen proposals was right before judging; the text was not changed. The blind second reader saw only `l17g6/blind/in0.txt`. Its answer matches on 25 actions; agreement was judged by the first reader, not by a third one.
- 0x698F00: the reader wrote a `|` inside the action text, which broke the four fields. Only that sign was changed to `or` in `out0.txt`; `out0-raw.txt` keeps the answer as given. Because of it commit 174a818ad3 says "closed with 25 names" but does not hold them; the next commit adds them.
- 0x6C6D40: the reader gave the two arguments in the other order. Counted again with the saved registers: argument 1 is the room, argument 2 the set [verified: disassembly].
- The reader saw no class for most rows; those words come from strings and callers.
- Weak words [inferred, from callers and strings]: "render view" in 0x698900 to 0x699700, "light probe" in 0x6AE440 to 0x6AEE10, "light smoothing" in 0x6BA840, "room" in 0x6A5E00. The value in 0x6A5F60 has no known meaning.
- Use: 0x9B0CD0 export of a household; 0x688E40 to 0x68AA10 ambient occlusion; 0x698F00 to 0x699700 render views; 0x6A5E00 to 0x6C70C0 lighting; 0x6E1F90 render targets; 0x6E9600, 0x6E9670 sort of draw items.

### Possible EA bugs
- 0x6E1F90: when RttSizeSmall and RttSizeLarge are equal, the four targets of twice the small size (ids from 0x4765A41) are not made either [verified: disassembly]. Player effect: only with such a changed config; not checked who uses these ids.

## Batch 17-5 (0x6D7C00 to 0xC64ED0)
- The checksum of the frozen proposals was right before judging; the text was not changed. The blind second reader saw only `l17g5/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0x6F4860: the reader said that argument 4 is not used and that the result goes to bit 0 of 0x209. Read again with the saved registers counted: bit 0 of 0x209 comes from argument 4 and the result is only returned. The proposal is right [verified: disassembly].
- 0xBA4620, 0xBA4800: the reader took the output of 0xBEB880 for a position. That function sets it to 0 and adds the normals of the roofs at that place (string `NormalSet`), so it is a normal [verified: disassembly for the sum, inferred for the word].
- The reader saw no purpose for 0x6F4A60, 0xB9E5D0 and 0xC638E0 (low confidence); the actions match, the purpose words come from callees the reader did not see.
- Weak words [inferred, from strings and callers]: "snow" in 0xB9E920, 0xBA4620 and 0xBA4800, "roof triangle" in 0xBA4590 and 0xBA5CC0, "material" in 0xB9E5D0, "road record" in 0xB7A200 to 0xB7B5E0, "layer sets" in 0x6F4A60. The flag in 0x6F4BC0 has no known meaning.
- Use: 0x6D7C00, 0x6D80C0 load of model files; 0xB9E5D0 to 0xBA5CC0 roofs; 0x83DF30 to 0x83EEA0 locomotion; 0x6F4860 to 0x6F4BC0 scene models; 0xB79F90 to 0xB7B880 road network; 0x994560 patch notice; 0xC638E0 to 0xC64ED0 terrain and world save.

### Possible EA bugs
- 0x994560: when the memory for the file stream cannot be had, 0 is used as the object [verified: disassembly]. Player effect: a crash after the patch notice, only without free memory [inferred].
- 0x6D80C0: the size test multiplies the count of the file by 0x34 in 32 bits without an overflow test [verified: disassembly]. Player effect: a crash with a damaged skin file (custom content) [inferred].
- 0x6F4BC0: with a count of 0 at 0x19C the loop runs past the list. 0x6F7B40 sets the count to the number of meshes plus 1, so it is 0 only from the constructor 0x6FD710 or when 0x6DC5B0 gives no model [verified: disassembly]. 0x6DC5B0 also gives none while the model pointer (handle at 0x210, field 8) is set but the state at 0x30 of that model is not 2 or 3; 0x6F7B40 then stores 0 and the pointer stays set [verified: disassembly]. The draw function 0x6F6250 calls 0x6F4BC0 without a test of the count or of that state [verified: disassembly]. So the state needed for the fault can exist; if a scene model in that state is ever in a draw list was not checked. Player effect: a crash while drawing an object whose model is still loading [inferred, not seen in a dump].
- 0x6D7C00: an index list of length 0 with the difference flag makes the loop count 0xFFFFFFFF, so it writes past the buffer; a version above 1 with fewer than 0x10 bytes gives a negative size [verified: disassembly]. Player effect: a crash with a damaged mesh file (custom content) [inferred].
- 0xB7B880: when the memory cannot be had, only the first pair is skipped and the next is written to address 8 [verified: disassembly]. Player effect: a crash only when memory is full [inferred].

## Batch 17-4 (0xABFF20 to 0x6CACE0)
- The checksum of the frozen proposals was right before judging; the text was not changed. The blind second reader saw only `l17g4/blind/in0.txt`. Its answer matches on 25 actions; agreement was judged by the first reader, not by a third one.
- 0x6CACE0: the reader could not tell if slot 1 adds or releases a reference. Both callers (0x6CAE10, 0x6CAE90) call it right after they fill the block, and call 0x6CAD50 before the block is freed, so it adds [inferred, from the callers].
- 0xACE0A0: the reader did not see what the two calls do; 0xACD7B0 takes the object out of the cells [verified: disassembly].
- Weak words [inferred, from strings and callers]: "floor grid" in 0xC7CC80, "light flag" in 0xC7D120, "terrain pass" in 0xC2AE20 and 0xC2BE10, "circle" in 0x823BC0 to 0x823E50 (string `Routing/PlacementCircle`, caller chain from `RouteManager_Place`).
- Use: 0xABFF20 to 0xACE0A0 object lists of lot tiles; 0xB3B910 to 0xB3BD50 placement outline; 0xC7CC80 to 0xC7D780 world renderer; 0xC2AD40 to 0xC2BE10 terrain; 0x7D73D0 import of a household; 0x8104E0 to 0x823E50 routing; 0x6CAA60, 0x6CACE0 materials.

### Possible EA bugs
- 0x7D73D0: the key numbers come from the file (0x7D6170 reads them); for a number that is missing the end marker of the hash table is used as a node [verified: disassembly]. Player effect: a crash when a damaged household file is imported [inferred, not seen in a dump].
- 0xB3B910, 0xB3BBB0, 0xB3BD50: the lock result of the vertex or index buffer is not checked before the write, and 0x619E80 returns 0 when the lock fails [verified: disassembly]. 0xC7D780 also ignores the result of the outline setup 0xB3C0D0 [verified: disassembly]. Player effect: a crash while placing an object or elevator, or at world load, when the device is lost or memory is full [inferred].

## Batch 17-3 (0xC8C380 to 0xABD400)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g3/blind/in0.txt`. Its answer matches on 25 actions; agreement was judged by the first reader, not by a third one.
- 0xA6ABB0: the reader was right on one detail. The arguments of slot 0x34 are (1, visible), not (visible, 1) [verified: disassembly, read again]. `prop0.txt` was corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- 0x931210: the reader took the text as the argument of 0x4E1270; it takes none and gives a value of the current thread [verified: disassembly].
- The reader saw no class for most rows; those words come from strings and callers. Weak words: the class of 0xA6ABB0 and 0xA6AE10 (fences), "not in normal play" in 0x931210, "ground height" in 0xABD060, all from callers or callees [inferred].
- Use: 0xC8C380 to 0xC8F7F0 build and buy catalog; 0x931210 debug trace; 0xA6ABB0 to 0xA6B180 fences; 0xA5CC20 to 0xA5E750 curved walls (vertex upload); 0xAC3BA0 to 0xAC4270 tiles and tile data of a lot; 0xABD060 height under the camera.

### Possible EA bugs
- 0xA5CF40: the result of the index buffer lock is not checked, and 0xA5CD00 writes the indices to that address; a failed lock gives 0 [verified: disassembly]. The vertex copy before it has an exception handler and survives. Player effect: a crash when a curved pool or wall is rebuilt while the device is lost or memory is full [inferred, not seen in a dump].
- 0xAC4270: when levels are added at the low end the cells move up, but the new low levels keep the old values instead of -1 [verified: disassembly]. Player effect: unknown; a caller may fill them later [not checked].

## Batch 17-2 (0x989A70 to 0x4E2450)
- The checksum of the frozen proposals was right before judging. The blind second reader saw only `l17g2/blind/in0.txt`. Its answer matches on 24 actions; agreement was judged by the first reader, not by a third one.
- 0x98B550: the reader was right and the proposal was wrong in two words. The index is written unless the int at 0xD8 is 1 (not when it is 1), and the last node of the list is taken, not the first [verified: disassembly, read again]. `prop0.txt` was corrected after the freeze; `prop0-frozen.txt` and `prop0.sha` keep the old text, so the checksum of `prop0.txt` no longer matches.
- The reader saw no class for 0x989A70 to 0x9BE7C0 and 0x4E8890; those words come from strings and callers. Weak words: "dependencies" in 0x989CA0 and the class of 0x4E8890 [inferred].
- Use: 0x989A70 to 0x9BE7C0 installed packages; 0x4A0AC0 to 0x4A3640 the resource config at startup; 0x4E7350 to 0x4E8890 heap, pools and timer; 0x4E2450 the read and write lock.

### Possible EA bugs
- 0x4A0AC0: for a path part without separator at its end the returned count is 1 too high (length + 2, while the text with the added backslash is length + 1) [verified: disassembly]. The caller 0x4A2A70 copies that many characters and adds the count to the path length, so a 0 lands inside the path and later parts come after it [verified: disassembly]. Player effect: such a pattern in Resource.cfg would not find its files [inferred; not checked if a pattern can get there without a separator].
- 0x4A0E80, 0x4A0B40 (word copy): when the arena gets no memory the text is copied to address 0 [verified: disassembly]. Player effect: a crash while the config is read at startup, only without free memory [inferred].

## Batch 17-1 (0x61B030 to 0x989800)
- The checksum of the frozen proposals was right before judging; the text was not changed. The blind second reader saw only `l17g1/blind/in0.txt`. Its answer matches on 24 actions. Agreement was judged by the first reader, not by a third one.
- 0x9895A0: the reader said that the handlers run unless 0x987D50 returns true. Read again: the caller leaves without the handlers when the result is 0, and 0x987D50 returns 1 only for a package that is registered and in the list at 0xC. The proposal is right [verified: disassembly].
- The reader saw no class for the counted pointers and the 0x3C byte cell; those words come from the pool function 0x66BB50 and the callers [inferred].
- Not in our list, met on the way: 0x984F40 opens an installed package (plain or protected), 0x987D50 is the registered test, 0x989910 copies a package to the backup folder.
- Use: 0x61B030 to 0x61BEC0 routing (life of nodes and cells in the path search); 0x986DF0 to 0x989800 load, install and uninstall of downloaded content. 0x988250 is on the thumbnail path and takes the lock at 0x580 of the content manager.

### Possible EA bugs
- 0x61BB90 and 0x61BEC0: a failed pool allocation is not handled. 0x61BB90 then writes to address 4, 0x61BEC0 reads address 0x38 [verified: disassembly]. Player effect: a crash while routing when the address space is full [inferred, not seen in a dump].
- 0x9895A0: a package that is not registered leaves without the file delete and still returns true [verified: disassembly]. Player effect: the extracted file stays on the disk, nothing else [inferred].

## Batches
12 batches of 25 (the last one has 25). The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==17' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 17-1, folder `l17g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l17g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l17g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l17g1/prop0.txt > l17g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l17g1/prop0.txt l17g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l17g1/blind/out0.txt`.
7. Check `sha256sum -c l17g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
   No `|` may be inside the text of the answer (tell the reader), or `addlane.py` stops.
8. Put the addresses that hold in `l17g1/approved.txt`, one per line, then run `python addlane.py 17 l17g1`. Run it twice: the second run must change nothing. Look at the output of both runs and check that the csv has 25 more lines before you commit.
9. In this file: state, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py`, rows in docs/51 and the line in `docs/index.md`: for the merge only. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Do not name functions outside your own list, also not callees: note them here.
- Addresses are those of the Steam exe 1.67; the EA exe 1.69 has others.
- `game-copy/names2` is a real copy; the paths in all scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only. No decompiled code in git.
