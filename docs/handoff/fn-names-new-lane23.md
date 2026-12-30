# Function names, lane 23: handoff (2026-12-24)

Branch `feature/fn-names-lane23-1224`, worktree `.claude/worktrees/fn-names-lane23-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 23 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 102, renderer 63, save/load 50, animation 36. Names go only to `docs/data/fn-names-new-lane23.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## State
| Batch | Functions | State |
|---|---|---|
| 23-1 | 25 | closed: 25 names in the csv, none open (2 after a second blind reading) |
| 23-2 | 25 | closed: 25 names in the csv, none open |
| 23-3 | 25 | closed: 25 names in the csv, none open |
| 23-4 | 25 | closed: 25 names in the csv, none open |
| 23-5 | 25 | closed: 25 names in the csv, none open |
| 23-6 | 25 | closed: 25 names in the csv, none open |
| 23-7 | 25 | closed: 25 names in the csv, none open |
| 23-8 | 25 | closed: 25 names in the csv, none open |
| 23-9 | 25 | closed: 25 names in the csv, none open |
| 23-10 | 25 | closed: 25 names in the csv, none open |
| 23-11 | 25 | closed: 25 names in the csv, none open |
| 23-12 | 25 | closed: 25 names in the csv, none open |

**The lane is finished (2026-12-25): 300 of 300 names, no address without a row.** Next step: the merge, see "For the merge step".

### For the merge step
- Final count: 300 rows in `docs/data/fn-names-new-lane23.csv`, one for each lane 23 address in `fn-lanes-new.csv`. Addresses without a row: none.
- docs/51: this lane reserved no entries and wrote none.
- Wrong names in other lists, to correct there: 0x799C70 `~Profiler_RecordEvent` (batch 23-4), 0xC175E0 `~VideoCapture_GetViewMatrix` (23-7), 0x72B0A0 `~MemoryDB_Decompress` (23-10).
- EA bug candidates that stay open: 1 and 2 (batch 23-1), 3 (23-4), 4 (23-10), 6 (23-11). Refuted: 5 (23-10); 7 (23-12) for the shipped files. The public list was not changed.
- `run25.sh`, `count.py`, docs/51 and the line in `docs/index.md` were not run or changed here.

### Batch 23-1: result
Two rows were open and are now in the csv, after a second blind reading by a fresh reader that also saw the callees (`l23g1b`, the frozen text was not changed):
- 0x99B530: both readings now say that it copies from the fixed table to the output. 0x500310 copies from its argument to `this`, and 0x72E790 passes the output as `this` [verified: disassembly]. What the 16 bytes mean (id of a pack) is [inferred].
- 0x99D710: with 0x99D120 in the input the reader finds the same action: the key table is found through offset and size, and each key that is in the map is overwritten in the stream.

Changed after the judging: 0x9B5920 is now `Manifest_GetKeysOfOwnIdEntry`. The action agrees, but nothing proves that the id at 0x28 is the main package. The frozen text is in `l23g1/prop0-frozen.txt`; `prop0.sha` belongs to that file, so `sha256sum -c` on `prop0.txt` fails now.

Not settled: what 0x9B0070 does with the start value of 0x99B580, and what the 16 bytes of 0x99C790 are. The names do not claim either.

Use: mostly install and export of downloaded content (loading). No stutter, routing or clouding use found in 23-1.

Possible EA bugs, both open (code [verified: disassembly], effect [inferred], nothing was run):
1. 0x99C9C0 (not in this lane) appends to a fixed string of 256 bytes. When the text does not fit it copies to address 0, without an allocation. 0x99D620, 0x99F0E0, 0x99F7A0 and 0x9C2D60 give it text from files without a length test. Effect: a damaged manifest or preset with a text part over 255 characters crashes the game.
2. 0x9C2D60 does not test how many parts 0x99F0E0 found. With fewer than 4 parts it reads items of the stack buffer that were never filled in this round, also the first one when the text is empty. Effect: a damaged preset can give a wrong key or a crash. 0x99F7A0 does test for 3 parts.

### Batch 23-2: result
The blind reader agrees on the action of all 25. Its `>>10` and `+20` are hex: the same as 16 bits and slot 8. One difference was read again: 0x5676B0 does clear the list at 0x30, through 0x566F20 [verified: disassembly].

Still [inferred], and marked so in the csv or here:
- 0x80FA20: that the lists are roads and crossings rests on the text `RoadNetwork` in 0xB7CC50.
- 0x4D68E0: which of the slots 0x44 and 0x40 gives date and which gives time.
- 0x56BF10 and 0x570120: that the floats are durations.
- 0x566650: "done" for the flag that 0x576D00 sets at 0x19 of the table node.

Use: 0x80FA20 to 0x813450 are routing (points and links of the open world); 0x664EA0 is the save of the routing quad tree; 0x4D68E0 is crash reports; the rest is animation and its save and load.

Open, no bug claim: 0x80FF30 does not subtract the grid origin (0xC, 0x10) from the coordinates, but 0x80FBA0 and 0x8112F0 do [verified: disassembly]. With an origin other than 0 it would look in the wrong chunks [inferred]. Nobody checked if the origin is ever not 0.

### Batch 23-3: result
The blind reader agrees on the action of all 25. Two differences were read again [verified: disassembly]:
- 0x5737B0: the blind reader is right. The height change goes to the first two results when it is negative and to the last two when it is positive. The text was corrected after the judging; the frozen text is in `l23g3/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.
- 0x575E80: the proposal is right. 0x50 gets the index of the joint (the counter goes up in the loop), not 0.

Still [inferred] or not known: the purpose of 0x5737B0 (vertex animation), the meaning of the flag at 0x19 (0x576D00), of the value 5 at 0x28 (0x580250) and of slot 0x30 (0x582870).

Use: animation state and its save and load, skeletons; 0x594710 and 0x594740 are the installed packs. No stutter use found.

### Batch 23-4: result
The blind reader agrees on the action of all 25. Two differences were read again, and the blind reader is right in both [verified: disassembly]:
- 0x6E9030: the byte at 0x29C is in the renderer (this), not in the device.
- 0x6EA370: there are two tables, 0xFF8328 (depth 1000) and 0xFF8340 (depth 0); the value at 0x40 of [0x11D753C] chooses.

Both texts were corrected after the judging. The frozen text is in `l23g4/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

Use: visibility tests with the view frustum and shader parameters of the renderer. No stutter use found.

Notes:
- 0x68D2B0: the early test for a sphere outside takes the larger of the two distances per lane, so it leaves early only when the sphere is behind both planes of a lane. The box test after it still gives the right answer [verified: disassembly]: a missed shortcut, not a fault.
- 0x68D440: which corners are near and far was not read.
- 0x68D8A0: with all distances 0 only the origin is inside, until the planes are set.
- 0x594B40 and 0x594BB0: that the texts are folder paths is [inferred].
- 0x6EA490: that 0xCC is the camera position and 0xD8 the camera matrix is [inferred]; the names of those two parameters were not found.
- 0x799C70 (not in this lane) has the name `~Profiler_RecordEvent` in the lists, but it writes a shader parameter: type 2, 4 vectors. The name is wrong [verified: disassembly]; correct it in its own list. 0x799CB0 is the same for a texture (type 5).
- The names of the shader parameters come from the texts at 0x6F4190 to 0x6F4900 (`l23g4/pn.py`, not in git) [verified: disassembly].

Possible EA bug 3 (code [verified: disassembly], effect [inferred], nothing was run): a procedural motion (0x570120, made only by the script call Animation_PlayProcedural.. at 0x73ABC0) cannot come back from a save.
- Its type id 0xBA185DF is in the exe only in its own two getters (0x5700E0, 0x5700F0; byte search of the whole image). The types that can be loaded are registered with their id through 0x565D50 (0x572F80 and on). So 0x565B70 finds no factory for it.
- The writer 0x5657A0 writes the id and then the body (0x570080). The reader 0x565C80 returns null without a factory and does not skip the body, so the next reads start at the wrong place in the stream.
- Its own load 0x5704B0 also does not restore the way that is left (0x40), and 0x570080 does not write it.
- Length guard: none in 0x565C80 and none one level up. The track reader 0x583810 (called by 0x941E10) reads a count and then an id and a controller for each track. When 0x565C80 returns null it leaves the loop to its exit at 0x5839C5 [verified: disassembly], and that exit returns false for the whole track list [verified: disassembly].
- Can the game save in that state: the track writer 0x5832E0 writes the controller of every track, with no test of the type [verified: disassembly]. So the bad data is written when the motion is the controller of a track at the save. 0x93E890, its only caller, does not filter either: it writes the track list whenever the object at 0x24 has one at 0xB0 [verified: disassembly].
- 0x941E10 has no length guard: when 0x583810 gives false it returns false at once, does not move the stream and does not reach its last steps (0x5833A0, 0x940310 or 0x93E340) [verified: disassembly].
- Still open: 0x941E10 is slot 8 and 0x93E890 slot 0xC of the vtable 0x104341C, called only through that table. The code that calls these slots was not found or read, so it is not known if it has a length for each part or what it does with false.
- Effect: not wrong values in the next track, as said here before, but the rest of the track list of that Sim is lost [inferred]. If nothing above has a length, later reads of the save also start at the wrong place [inferred].

### Batch 23-5: result
The blind reader agrees on the action of all 25. Three differences were read again, and the blind reader is right in all three [verified: disassembly]:
- 0x71A540: slot 0x48 is called when the value at 0x18 is not 0.
- 0x71CEB0: without an id (0) it still draws, with no light rig; only a missing object or rig stops it.
- 0x9A3900: the name is the second argument and the unused hash the third.

The texts were corrected after the judging. The frozen text is in `l23g5/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

Use: particle effects (0x71A540 to 0x71CFB0), visibility of placed objects, and the export bin of downloaded content. No stutter use found.

Still [inferred] or not known:
- 0x6FE890: the two values of a zone (0x20 and 0x24) and the meaning of the level (0x30 to 0x3C) are not known. The caller 0xC13310 is in lane 23 too (a later batch) and was not read.
- 0x71BE40: that the part from 0x6FB3A0 is a light rig is [inferred] from the use in 0x71CEB0.
- 0x71A590: the flags come in eax; the listing cannot show that as an argument.
- 0x9A3830: that the table at 0x54 holds the keys of the export bin is [inferred] from the caller 0xD4CE10 and the neighbours.
- 0x9A4A30: the count at 0x74 goes down also when the name is not in the map [verified: disassembly]; the effect was not looked at, no bug claim.
- 0x7DFE60: the purpose of the .sig file is [inferred].

### Batch 23-6: result
The blind reader agrees on the action of all 25; nothing had to be corrected, and `prop0.sha` still fits.

Use: 0x9A58A0 to 0x9A7240 are the export bin of downloaded content; the rest is the water of lots and the sky. One possible stutter source, the first point here. Still [inferred] or not known:
- 0xAFA6A0 and 0xAFA950, possible stutter: the water nearest to the camera draws the scene six times, one face of a cube after the other, inside one call [verified: disassembly]. This happens the first time, and again when 600 seconds of game time have passed and the box is in view. At high game speed that is often. The cost was not measured [inferred].
- 0xAFA4D0: the global 0x11EB868 has no other direct use, so nobody knows what the object is.
- 0xC11AD0: the values a and b (0x6ADD60, 0x6ADE40) and 0xC11A90 (what sets the weight at 0x988) were not read.
- 0xC12EF0: 0x6C0 as the direction of the moon is [inferred].
- 0x9A62C0: what the number at 0x254 of a node means is not known.
- 0x9A71D0: what slots 0x1C and 8 of the object at 0x78 do was not read.

### Batch 23-7: result
The blind reader agrees on the action of all 25. 0xC13310 and 0xC14860 were read again in full. Texts corrected after the judging [verified: disassembly]:
- 0xC13310: it is fog. 0xC11BB0 gives 0x7A0 to the shader parameter `FogParams` (index at 0x524, set in 0xC10D40). Near, far and the last value each have their own limit; the values are in the csv text.
- 0xC14860: the sky type of at least 0x89C times 3 holds only while the 11 colours are read; then the normal weights come back. The normal weights are set in 0xC16FE0, which 0xC11970 calls, not in 0xC14860. The light vector uses the sun angle in steps of 0x9D4.
- 0xC167B0: the value at 0x898 is a lower limit, not an upper one. After half the length plus 12 hours the type is the start type again.
- 0xC16B20: gives 0 when the sum of the weights is below 0.1.
- 0xD56AA0: modes 2 and 3 never write the box.
- 0xD56760: two resource types use the region flags and a fixed key.

The frozen text is in `l23g7/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

Use: the sky and its light and fog for each frame; the camera of thumbnails. No stutter source and no EA bug found.

Still [inferred] or not known:
- 0xC16470, 0xC16530, 0xC16B20: "layer". 0xA51190 takes both floats and five colours for each of two indexes [verified: disassembly]; that these are cloud layers is [inferred].
- 0xC130B0: that 0x780 is the strength of the stars.
- 0xC14860: what the parts of 0x830 and the four values for 0x915A30 (two pairs, each a value and 1 minus it) mean.
- 0xC16700: a type of 4 with a fraction mixes the last record with the first [verified: disassembly].
- 0xD56AA0: which species the test 0x55D9E0 accepts. Without product 10 mode 3 returns true and writes neither camera nor box [verified: disassembly]; no bug claim.
- 0xD56760, 0xD56FC0: the kinds of thumbnail behind the ids.
- 0xC175E0 (not in this lane) has the name `~VideoCapture_GetViewMatrix` in the lists, but it reads a colour of the sky type table at the present time. The name is wrong [verified: its body and its use in 0xC14860; that it is a colour is inferred]; correct it in its own list.

### Batch 23-8: result
The blind reader agrees on the action of 23. Two differences were read again, and the blind reader is right in both [verified: disassembly]:
- 0x892B50: moduleId is 4 and groupId is 0x19; the proposal had them the wrong way round.
- 0xD628A0: the camera goes to (0,0,1) and looks at (0,0,0) with (0,1,0) as up; the proposal had it at 0.

One more difference, and the proposal is right: 0xA924A0 reads one number before the entries (the count), not a version and a count [verified: disassembly].

Purposes that were [inferred] and are now [verified: disassembly]:
- 0xA99190: 0xA8D600 was read in full. It turns and moves each tile with 0xCB3210 and the record of the lot, adds the height at 0x34 and writes into the elevation layer. The only call chain is DownloadContent_ImportLotContentsImpl (0x997540), 0xAD5000, 0xACE4A0. So it is the import of saved lot contents, not the normal load.
- 0xD62140: both exits of 0xD62950 that restore state give the two saved vectors to 0x6ACDF0, in the same order.
- 0xB412B0: 0x11E9158 is the transform component and its 0x30 the parent (0x958560 and 0x958EE0 use it, see the docs on the transform).

The frozen text is in `l23g8/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

Use: floors of a lot (load, save, import, build mode), thumbnails, telemetry, and the test for placing objects. No stutter source found.

Still [inferred] or not known:
- 0xA92390: the meaning of the bytes at 0x34. The temporary buffer has the name floorPatternContents. The reader is 0xA962B0 (not in this lane).
- 0xA924A0: this is the floor manager plus 0x150 [verified: call at 0xA9AD00]; the use of the three keys is not known.
- 0xB41310: that the set is there so that the placement test ignores the own contents of the object.

No bug: 0xA99460 counts the border of the default pattern as 2(w+h)-2 tiles, but its loops set 2(w+h)-4 [verified: disassembly], so the use counts are wrong by 8 for lots with the byte at 0x4BC. It is repaired: 0xA93C80 sets all counts to 0 (0xA8F470), counts every tile part again and only then deletes the patterns with count 0 (0xAA6AF0) [verified: disassembly]. This runs at the save (0xA975C0) and at the end of the load of a lot saved with a version below 7 (0xA952C0).

### Batch 23-9: result
The blind reader agrees on the action of 22. Three differences were read again [verified: disassembly]:
- 0xBAB820: the blind reader is right. Covered triangles are dropped only when the virtual at 0x38 returns false; the proposal had it the other way round.
- 0x6D0A80: the blind reader took the entries for positions, the proposal for face normals. They are copies of the normals that 0x6D5630 adds. The name is now `ModelBuilder_GetNormal`.
- 0xBAFCC0: the blind reader (confidence low) saw a test of the w values that chooses between a line and a curve. The proposal is right: the position always uses the curve; the test is on the step number and only chooses the half of the normals.

The frozen text is in `l23g9/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

The four checks [verified: disassembly]:
- Jump table 0x6D07F0: kinds 0, 1, 2, 5, 6 go to 0x148, 0x14C, 0x150, 0x154 and 0x15C; kinds 3 and 4 give false. The byte table 0x6D1294 covers the element types 0 to 16; 0x6D127C has the six cases.
- Tail of 0xBAFCC0: only triangles, zeros for the texture values and freeing.
- The four addresses are not vtables but the last slot of the primary vtable of a class, and `this` is the object itself, not object+8 (the draft was wrong). 0x107036C is in 0x1070330 (HippedRoofRenderer), 0x10703AC in 0x1070370 (DiagonalHipped), 0x10703F0 in 0x10703B0 (Mansard), 0x1070438 in 0x10703F8 (DiagonalMansard). 0xB9CA90 makes the classes by roof type; the class names are the allocation texts there.
- 0xBA44D0 is the constructor of the RoofData object: it copies the list of other roofs to 0x94, the value at 0x240 of the roof to 0 and a flag to 0xA4.

Use: roofs, floors of a lot (load, build mode), and the writing of model resources. No EA bug and no stutter source found.

Still [inferred] or not known:
- 0x6D0780: that kind 0 is the position and kind 1 the normal; 2, 5 and 6 are not known.
- 0x6D0BB0, 0x6D0BF0: what the range counts.
- 0x6D0F20: that the codes 1 and 2 are swaps of 32 and 16 bits.
- 0xC6DA00: the class name; not all users were read.
- 0xBAFCC0: that the strip is the rounded ridge.

The long wait: `waitfor.ts` in the foreground is moved to the background after 180 s; start it with run_in_background.

### Batch 23-10: result
The blind reader agrees on the action of all 25. Two differences were read again [verified: disassembly]:
- 0x742110: the blind reader is right. For all types except 0x1001 the result of 0x7801E0 is returned, not always false. The text was corrected.
- 0x72B800: the blind reader took the second argument for a tag and the third for the value. The proposal is right: the second is the value, the third is not used.

The blind reader called 0x72B2A0 a checked read; the action is the same, and 0x72B0A0 decides the purpose (compress, below). The texts of 0x72B2A0, 0xAD5F50, 0xAD6330 and 0x742360 were made more exact. The frozen text is in `l23g10/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

For the merge step: 0x72B0A0 (not in this lane) has the name `~MemoryDB_Decompress` in the lists, but it compresses [verified: disassembly]; its only caller 0x72B2A0 keeps the result only when it is smaller. The name is wrong; correct it in its own list.

Window hooks [verified: disassembly]: UI_Window slot 0x108 is 0x515900 (adds a hook, sends message 0x1000) and slot 0x10C is 0x5154F0, which calls 0x515450 (sends message 0x1001 to the hook, releases it and takes it out of the list at 0x218). The two stand side by side in 26 vtables; no window class with another function in these slots was found, but the classes were not all listed.

Use: package in memory and the sort of a package index (loading), import of downloaded lots and Sims, roofs, UI events. No stutter source found.

Still [inferred] or not known:
- 0xAD6330: that the fourth argument is the size of the part before the key list, from 0x9B1890 and 0xAD6150.
- 0xBF3820: that the turn is for the texture side.

Possible EA bugs:
4. 0xAD5F50 returns true when the source or the target cannot be opened, and both callers (0xAD68C5, 0xAD73E9) do not use the result [verified: disassembly]. Effect [inferred]: a resource that cannot be copied is missing after the import of a lot or Sim, without an error, and its key was already changed. How often is not known, probably rare: 0xAD7190 opens each key in the same source first and gives a missing one the key 0 [verified: disassembly], so there only a later failure of the source or a failure of the target is left. A write failure is also ignored by the callers.
5. 0x7421F0 and 0x742360: refuted [verified: disassembly]. The old mask does stay in the hook, but slot 0x10C of the window (above) sends 0x1001, and 0x742110 then calls 0x742010, which takes the hook out of the table and releases it. A later RegisterEvent makes a new hook.

`l23g10/raw.py FROM TO ..` prints the full disassembly with all pushes.

### Batch 23-11: result
The blind reader agrees on the action of 22. Three differences were read again [verified: disassembly]:
- 0xA8C260: the blind reader is right. An object is added only when bit 0 of its field 0x44 is set; the proposal had it the other way round.
- 0x9D6DF0: the blind reader took it for a load from the package. The proposal is right: 0xD63940 gives the image a format and a quality of 100, the stream is then closed with slot 0x34 as in the writer 0x9D6B40, and the key is added to the manifest.
- 0x9B33C0: the blind reader counted 22 texts. There are 19 different ones in the code.

Changed after the judging: 0xA8C7E0 is now `FloorManager_FreeShellInfoLayer`. The object at 0xD4 is the layer with the allocation text Lot/FloorManager/BuildableShellInfoLayer, made in 0xA9BA20 [verified: disassembly]; the blind reader confirms only the action. 0xA95AA0 reads the same layer. The frozen text is in `l23g11/prop0-frozen.txt`, so `sha256sum -c` on `prop0.txt` fails now.

Still [inferred] or not known:
- 0x82AE30: that the id is a room. Who fills the map at 0x174 was not found.
- 0xACFA00: what the kinds 1 and 2 at 0x88 are.
- 0xA95AA0: the first byte is limited by 0x174 of the lot and the second by 0x178 [verified: disassembly]; the names x and z for them are a convention.
- 0xA95C80: what the ids of 0x11EB8E0 (default) and 0x11EB920 mean.
- 0xA8C720: that the commands belong to lots; the blind reader could not tell if the calls add or remove.

Use: import and export of downloaded content, UI events, floors of a lot (build mode). No stutter source found.

EA bug 6: 0xA96B60 and 0xA96F50 mix up blocks of the underside layers of a lot (0x4C rotation, 0x48 pattern). The fault is verified; how often a player meets it is not.
- Both swap blocks into cell order and look up a moved block only one step (0xA96D09 to 0xA96D0F, and 0xA970F9), not along the chain [verified: disassembly].
- The real code of both was run offline in unicorn (`l23g11/emu.py`, not in git): with three blocks only the order 1, 2, 0 changes the content of cells, with four blocks 9 of the 24 orders do, the same for both [verified: emulation].
- The simple path without swaps is never taken: the lowest offset starts at 0xEFFFFFFF, negative in the signed compares [verified: disassembly].
- Correction: 0xA99A70 does not run it after every change. It returns early for a level that is already in the list at 0x34, so it runs once when a level gets its underside [verified: disassembly].
- The order can arise in the pattern layer. For a new level 0xA95C80 asks 0xA942C0 for a writable block for each tile; new blocks go to the end of the vector [verified: disassembly], in cell order (first coordinate outside, second inside, 0xAF7FC0). When a higher level already has a block and the lower level then adds two or more that are not uniform, the order is 1, 2, 0. The emulation with the real 0xA942C0 and 0xA96F50 and two levels, on a made-up small grid: upper first, then lower, exchanges two cells; lower first, then upper, does not [verified: emulation].
- 0x4C: 0xA96B60 has the same fault, but which code writes the rotation was not read, so for this layer the order is [inferred].
- Not repaired by a later pass, because the level is then in the list; both layers are written at the save (0xA975C0) [verified: disassembly].
- Effect [inferred, not seen in the game]: after a ceiling is painted on an upper floor first and then on a lower one, areas of 4x4 tiles can show the pattern of another area, perhaps only after the lot is drawn again or loaded, and the save keeps it. No crash: the blocks are only exchanged.

### Batch 23-12: result
The blind reader agrees on the action of all 25; nothing had to be corrected, and `prop0.sha` still fits. One difference was read again:
- 0x79A130: the blind reader took both stored values from the second argument. The proposal is right: a pop between the two reads moves the stack, so the word at 6 is the third argument [verified: disassembly]. The listing hides that pop.

The points to read again [verified: disassembly]:
- 0xB0BF30: seven arguments; with two bytes the larger one is given, or -1 when one is negative. With the fourth argument set the result is true only when 0xB061F0 gives room 0.
- 0xAD1C00: passes its third and fourth argument to 0xAD1B90 in the same order: also kind 6, then the flag for 0xA56420; the output is null.
- 0xAD00A0: the ten "tables" (0x10B75FC and on) are not pointers but pairs of rising 16 bit numbers that look like the address by chance. Its only caller is 0xB3D180.

Still not known:
- 0xAD0380, 0xAD0770, 0xAD07F0, 0xAD0860, 0xAD1D70: what the product kinds 3, 4 and 6 (0x88) are. The names keep the number.
- 0xB0BF30: what the byte of a room means.
- 0xAA88E0: what the tree at 0x1182CC0 holds.
- 0xACFEC0: what bits 4 to 7 of the layer at 0x28 of the floor manager mean.

Use: placement rules and pools of a lot (build and buy mode), shader parameters, shutdown. No stutter source found.

EA bug candidate 7, refuted for the shipped files: 0x799FF0 adds a shader parameter without comparing the count with the capacity (0xC), which the constructor sets to 0x400 at 0x7A07C0 [verified: disassembly]. The names were counted offline (`l23g12/passp.py`, not in git):
- The shader file (local copy of Shaders_Win32.precomp) has 632 different keys in its 196645 pass records, read in the layout of 0x79EED0. One match of the record tag could not be read as a pass [verified: count].
- The code registers 308 different texts and about 42 fixed hashes; 282 of the texts are also in the shader file. Together 670 different keys, against 1024 places [verified: count]. Six or so more calls build the text at run time and are not counted.
- One way stays open: 0x6C9520 registers the key of every entry of a material (0x79A130) [verified: disassembly]. Whether materials of custom content can bring keys that no shader has was not read; it would take more than 350 new ones in one session. So a player effect is very unlikely [inferred].

`python l23g6/nm.py ADDR..` prints the names that the lists have for addresses.

A blind reader can run as agent type `ts3-lean`; for 23-5 it needed 3 minutes and 60k tokens of its own. Wait for its file with `node tools/harness/waitfor.ts file PATH --timeout 9m`.

Helper scripts, new in `l23g1` (not in git): `rd.py ADDR..` (float and text at an address and behind it), `ptr.py LO HI` (who uses a global), `find.py HEX` (instructions with that number). Cut long output with `cut -c1-900`: the listings of batches 23-1 and 23-2 have 28 and 37 KB.
Token use: preparing 23-1 with the output of all helpers took a whole agent; read the callees only where the action depends on them.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane23-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==23' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 23-1, folder `l23g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l23g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l23g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l23g1/prop0.txt > l23g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l23g1/prop0.txt l23g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l23g1/blind/out0.txt`.
7. Check `sha256sum -c l23g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l23g1/approved.txt`, one per line, then run `python addlane.py 23 l23g1`. Run it twice: the second run must change nothing.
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
