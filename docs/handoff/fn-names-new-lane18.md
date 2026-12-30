# Function names, lane 18: handoff (2026-12-24)

Branch `feature/fn-names-lane18-1224`, worktree `.claude/worktrees/fn-names-lane18-1224`. The base is `merge/fn-names-lanes-1224` (6c18ec9929, names of lanes 1 to 4) plus the lane lists of the Lenovo (2f6ed37968). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 299 rows with `lane` 18 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 115, renderer 69, routing 37, resource loading 24, script boundary 15, animation 13. Names go only to `docs/data/fn-names-new-lane18.csv`.
Groups are small (largest 19); a batch holds whole groups except at its two ends.

## State
| Batch | Functions | State |
|---|---|---|
| 18-1 | 25 | closed: 24 in the csv, 1 open (0x72D300) |
| 18-2 | 25 | closed: 25 in the csv |
| 18-3 | 25 | closed: 25 in the csv |
| 18-4 | 25 | closed: 25 in the csv |
| 18-5 | 25 | closed: 25 in the csv |
| 18-6 | 25 | closed: 25 in the csv |
| 18-7 | 25 | closed: 25 in the csv |
| 18-8 | 25 | closed: 25 in the csv |
| 18-9 | 25 | closed: 25 in the csv |
| 18-10 | 25 | closed: 25 in the csv |
| 18-11 | 25 | closed: 25 in the csv |
| 18-12 | 24 | closed: 24 in the csv |

Total: 298 of 299 in the csv. **The lane is used up: nothing left to name.** Only 0x72D300 has no row; it stays open for good, do not retry it. What remains is the merge (see "Do not run").

## Batch 18-1 (folder `l18g1`)
- Blind read by a fresh reader: 24 of 25 describe the same action.
- Open: 0x72D300, proposal PackedStream_ReadRaw. Two blind readings (`l18g1`, then `l18g1r` with the helper 0x72CF90). The second reader describes the same steps (lock, false when not open, call of 0x72CF90, test for not equal to -1), but could not tell that data is read: it guessed "an I/O request" and named it LockedChannel_Submit. So the word Read is not confirmed by a second reader, and the row stays out.
  Third reading (`l18g1s`, with 0x401400 as an extra helper): again the same steps, again "exact purpose unknown". Three readers did not see a read of data, so the row stays open for good; do not read it blind again.
- Correction after the freeze (`prop0-frozen.txt` is the frozen text): 0x9D2B70, two words marked as [inferred]. No name changed.
- Use: save and load: 0x72C6E0, 0x72D150, 0x72CC60, 0x72CB00 (package open and close), 0x72D8F0, 0x72DC60 (database index file). Stutter: 0x72C930, 0x72DE50 (key lists under the lock), 0x72CAA0 (throttled or normal file). Memory: 0x72C350, 0x72D020.

## Batch 18-2 (folder `l18g2`)
- Blind read by a fresh reader: 25 of 25 describe the same action. No proposal changed after the freeze.
- The words marked [inferred] in the comments (stairs, roof, hidden, visible, world file) come from callers. The reader did not see callers and did not confirm them.
- Differences, body read again: 0x841410, the reader guessed that the divisor is a maximum, it is the VelocityScalar of the file; 0x7D00F0, the reader guessed XML, the resource type 0x1F886EAD and the callers say ini; 0x471A50 also returns true when the next block parses to an empty list.
- Use: stutter: 0xB26530, 0xB26670, 0xB26BB0, 0xB26F40 (walks over all stair models of a lot), 0x57E560, 0x57E730 (copy of every node for each blended animation), 0xBE87A0, 0xBE8880 (linear walk over the roofs of a level). Load: 0x582120, 0x7D00F0, 0x986470, 0x72E8A0. Crash: 0xB26F40, see below.
- Constants [verified: bytes]: 0xF9A5AC is 0.5, 0x106B278 and 0x1071480 are 1.5e-5, 0xFAA210 is -1.0, 0x107A538 is 1.0. File names [verified: strings]: 0x11661EC points to RailPath.ini, 0x117DE30 to CameraFlyThroughPath.ini.

## Batch 18-3 (folder `l18g3`)
- Blind read by a fresh reader: 25 of 25 describe the same action. No proposal changed after the freeze.
- Differences, body read again: 0x9CC9E0, the reader thought both lists are saved, but both loops use the first one (second reading, see EA bugs); 0x7100B0, the reader saw a test of the first material only, the code tests both; 0x9CB660, the reader said load, but the result goes to slot 0x1C of the resource manager and the EA text names SaveCompositorToDatabase; 0x70E330, the last value uses the sum a + b, not b alone; 0x98BA90, the tested dword is the one at 0xC of the entry.
- 0x70EB00: the reader took "end = begin" for a copy of old values; same action, the meaning (emptying) is from us.
- 0xB66030: the reader chose the word decompress; the steps are the same.
- Words marked [inferred] in the comments (cutout, tree, wind, light, fabric) were not confirmed by the reader where the input has no text for them.
- Constants [verified: bytes]: 0xFC149C is 0.005, 0xFFB464 is 0.999, 0x115B46C is 0.25 (distance limit of 0x70D8D0). 0x115B488 points to the settings object 0x11D28C0, which is zero in the file and filled at run time [inferred].
- 0xC36560 [verified: code]: the destination starts 0x20 bytes (four 8 byte blocks) and one block row after the given place.
- Use: stutter: 0x70FCC0, 0x70D8D0, 0x70EA30 (trees, each view), 0xB85070 (temporary hash set for each query), 0xC36850 (atlas packing). Save: 0x9CB660, 0x9CC9E0, 0x9CB7B0 (exported Sims). Memory: 0xB65A80. Routing: 0xA6B6D0, 0xB85070.

## Batch 18-4 (folder `l18g4`)
- Blind read by a fresh reader: 25 of 25 describe the same action. No name changed.
- Corrections after the freeze (`prop0-frozen.txt` is the frozen text), found by the reader and confirmed in the code: 0xA66060 gives false when the switch at 0x1182E88 is off, not when it is set; 0x69AA90 makes the plane test as well as the edge test, not instead of it. The constants below were added to the text of 0x6BB270 and 0x6B7BC0.
- Constants [verified: bytes; no code writes to the last three]: 0xFF31AC is 0.01 (an opening at or below it counts as closed), 0x1158D4C is 0.2, 0x1158D60 is 0.1, 0x1158D64 is 0.01.
- 0x6B7BC0: the vector at 0xF0 stays without a meaning in the comment. In 18-5 the same offset is set by 0x6BDA90 as the colour of a light, but the reader guessed a position here. Open question, the name does not depend on it.
- Words marked [inferred] (portal, light, opening, atlas, room) were not confirmed by the reader: it said wall for portal.
- Use: stutter: 0x69D4C0, 0x69D720, 0x69AA90 (walk over all openings for each light), 0x6B66B0, 0x6B8250, 0x6BB270. Load: 0x9A2EC0, 0x9A0A00, 0xC9BD90. Memory: 0xEC6550.

## Batch 18-5 (folder `l18g5`)
- Blind read by a fresh reader: 25 of 25 describe the same action. No proposal changed after the freeze.
- Difference, body read again: 0x6BC0E0, the reader said a word at 8, the code tests the whole dword.
- 0x6BDB00: the reader also saw a weighted sum of the colour at 0x28; brightness stays [inferred]. 0x6BDA90: the reader also chose colour. 0x6C96F0: the meaning of the id 0xC906C375 stays unknown.
- Words marked [inferred] (terrain, indoor, scene model, fence, swarm) were not confirmed by the reader.
- Use: stutter: 0x6BB3E0, 0x6BBDE0 (light rig of each object), 0x6DD2C0 (bubble sort), 0x6EEB70, 0x6EEE60, 0x71AC50, 0x71ACB0 (sorts), 0x6E63B0 (linear search for a free place). Save: 0xA773C0. Memory: 0x6C96F0.
- Texts of the hashes [verified: FNV-1 of strings in the exe]: 0xAD528A60 SpecularMap, 0x6E56548A NormalMap, 0x6CC0FD85 DiffuseMap, 0x707F712F MaskWidth, 0x849CDADC MaskHeight.

## Batch 18-6 (folder `l18g6`)
- Blind read by a fresh reader: 25 of 25 describe the same action, ten of them with medium confidence. No proposal changed after the freeze.
- Differences, body read again: 0xAFBB40, the reader found the index of the bit grid at 0x274 (x times the dword at 0x270 plus y) turned against the index of the heights (y times the dword at 0x224 plus x). The other users of that grid number it the same way (0xAFBCB0, 0xAFA0E0), so this is only another layout. 0xAFBE60, the reader found that x and y are sign extended for the test of the diagonal, so values above 127 would go negative; no fault as long as a lot has fewer than 128 tiles on a side [inferred].
- 0xA8D960: the reader found on its own that the mask always has all 8 bits set.
- Words marked [inferred] in the comments (fireplace, floor flags, patterns, face flags, room, water, exported) and the class names were not confirmed by the reader; they come from callers and EA texts.
- Use: load: 0xA8D960, 0xA94910, 0xA97360, 0xAEBAC0, 0xCB3210 (placing of a stored lot), 0xC0A7A0. Save: 0xA77420, 0xC0A340, 0xC0A400. Stutter: 0xADB2E0 (all light tiles of a level), 0xAFBE60 (all water triangles), 0xC0A500, 0xC0AD80 (overlap query for each rug). Crash: 0xC0A7A0.
- Constants and tables [verified: bytes]: 0x106A794 is 0.001, 0x1183DA4 is 1.0 (start speed), 0x1183DA8 is 8.0 (acceleration), 0xF98A58 is 2.0, 0xFAA210 is -1.0; the masks at 0x1183554 are 03 0C 30 C0, the shifts at 0x1183558 are 0, 2, 4, 6; the case order of 0xCB3210 and 0xB017C0 was read from their jump tables.
- 0xB017C0 passes an undefined corner for a triangle other than 1, 2, 4 or 8, but 0xAF9580 gives only these four: harmless.

## Batch 18-7 (folder `l18g7`)
- Blind read by a fresh reader: 22 of 25 describe the same action. 0xC184A0, 0xC49380 and 0xD47A60 went to another fresh reader with their callees as helpers (`l18g7r`): the same action for all three, so 25 of 25.
- Corrections after the first freeze (`prop0-frozen.txt` is that text), found by the first reader and confirmed in the code; no name changed: 0x577A80 looks up the main object only when none is stored at 0xC8, gives false for id 0 without setting bit 4, and counts a track without an id at 0xE8 as resolved; 0xC49380 also gives false when 0xC48D30 fails.
- 0xD47A60: the second reader left open whether the test changes the terrain (0xD476A0 calls 0xD474F0, which calls 0xCB0860). Not followed to the end; the word Check rests on the use of the result [inferred].
- 0xC49380: the third argument stays unknown; the reader called it a filter object.
- Words marked [inferred] in the comments were not confirmed by the readers.
- Use: load: 0xAF282D, 0xC184A0, 0xC86AB0, 0xC863C0, 0xC32250, 0xC32480 (terrain and weather textures). Stutter: 0xC49380, 0xC34A50 (walls), 0xCC8E50, 0xCC8F90 (sort), 0x577A80 (two lookups for each unresolved track). Memory: 0xC56A30, 0xC31DA0.
- 0xAF282D is not a function of its own: it is the main part of 0xAF2820, which our list splits in two. A hook belongs at 0xAF2820.
- Constants and tables [verified: bytes]: 0x1071AE0 is 1/255, 0x1020A7C is 1.5, 0x10757D8 is 0.2, 0xFCC250 is 128.0, 0xFE3770 is 127.0, 0x107789C is 0.05, 0x1077894 is 0.01, 0x1044F78 is pi, 0x1044F7C is 2 pi; the cases of 0xCA7180 and 0xCA7200 were read from their jump tables at 0xCA71E4 and 0xCA72A8.

## Batch 18-8 (folder `l18g8`)
- The draft notes of the second agent were checked against every body before the freeze. One correction: 0xA9BA20 clears the layer in every case, not only when it exists already.
- Blind read by a fresh reader: 25 of 25 describe the same action, three of them with medium confidence (0x68F7A0, 0x68FC20, 0x6A0430). No proposal changed after the freeze.
- Room names of 0xAE75A0, 0xAE7640, 0xAE76C0, 0xAE7750 [verified: strings]: the caller 0xAEA680 gives each function the vector with that name (sunnyRooms, blackLitRooms, strobeLitRooms, lightableRooms).
- 0x6A0430: the flag at 0xCC is read only through 0x6A9610 in 0x6A3500, as far as the functions around it were read; there a cell without it is skipped for records whose dword at 4 is 1 [verified: code of 0x6A3500]. The word shadow stays [inferred].
- Words marked [inferred] in the comments (choices, shader parameters, path points, portals, joint, delays) come from callers and were not confirmed by the reader.
- Use: stutter: 0x6A0430 (all cells and objects of a light grid at the start of a light pass), 0xAE75A0, 0xAE7750 (room flags of all floors), 0x68F7A0 (one matrix for each joint). Routing: 0x625AB0, 0x625E50, 0x625E90, 0x625F20, 0x626DA0, 0x626E80, 0x626EF0 (quad tree of a lot). Load: 0x83CDF0, 0xA9BA20. Memory: 0x68FC20, 0x79FF50.

## Batch 18-9 (folder `l18g9`)
- 0x960050, 0xA65BF0 and 0x95FCF0 were read again before the freeze, with the hidden pushes (`l18g9/raw.py FROM-TO` shows them).
- Blind read by a fresh reader: 25 of 25 describe the same action, six of them with medium confidence (0x95FCF0, 0x960050, 0xA65BF0, 0xC69D70, 0xD63A60, 0xD83140).
- Corrections after the freeze (`prop0-frozen.txt` is that text), found by the reader and confirmed in the code; no name changed: 0x960050, the first word is 0x381 when the slot gives 2 and 0x385 when not (we had it the other way round); 0xB02050, the tested bit is 0x1 of the byte at 8; 0xC69D70, the area test takes x of the start and z of the end (see EA bugs).
- 0xA65BF0: the reader could not tell what a true result means; from 0xA657D0 [verified: code] it means that 0xAB23B0 does not allow the tile. 0x960050: the reader could not number the arguments; ours come from the raw listing.
- 0x81E310: the reader saw that an empty path would give a wrong last index. Both ids then give the index 0, unless slot 0x54 finds one, and the function returns 0 before that [inferred].
- Words marked [inferred] in the comments were not confirmed by the reader.
- Use: save: 0x4AE6E0, 0xB48F30, 0xD83140. Routing: 0x81E310, 0x74ED90. Load and thumbnails: 0xD63980, 0xD63A60. Stutter: 0xA71270, 0x95FCF0, 0x960050. Memory: 0x838550, 0xCA1FB0.
- Constants [verified: bytes]: 0x10786D4 is the largest float, 0x10786C0 is 0.01; the script name of 0xD83140 stands next to it in the table at 0x108C100.

## Batch 18-10 (folder `l18g10`)
- Blind read by a fresh reader: 25 of 25 describe the same action, two of them with low confidence (0xC73820, 0xD831D0) and ten with medium (0x64C580, 0x690F20, 0x7D61D0, 0x808130 and six functions of the agent parts).
- Correction after the freeze (`prop0-frozen.txt` is that text), found by the reader and confirmed in the code; no name changed: 0x8398B0 calls slot 0xC of the list elements without an argument, only its own slot 0x1C gets the float.
- Differences, body read again: 0x64C580, the reader turned the last argument round, but the code skips entries without the byte at 0x1D when it is set; 0xD831D0, the reader said the variable that covers the place, the code tests for exactly the same offset.
- 0xC73820: the reader could not tell what is asked; the words world, routable and agent come from us and the callers. Words marked [inferred] in the comments were not confirmed by the reader.
- 0x8399E0, 0x839A10: the reader noted that a null element would be written through; whether a caller passes null was not checked.
- Use: routing: 0x64C580, 0xC73820, 0x677DE0, 0x839850 to 0x859890. Stutter: 0x8081C0, 0xA8B920, 0x946520, 0x690F20, 0x691120. Load: 0xC95B40, 0x9CF440. Save: 0xD831D0, 0x7D61D0.
- Settled against the draft [verified: code]: 0x690F20 sets the bit 0x20 of the byte at 0xC1 when the dword at 0x74 is not negative (the draft had it the other way round); 0x691120 works only for format 0x20; 0x677DE0 takes the ray first, then the half size of a box around the origin; 0xA8B920 gives the lowest height first, then the highest; 0x859890 is the destructor of the vehicle body.
- Agent part [verified: allocation texts in 0x956850]: 0x28 is the body (AnimatedSimBody, CarBody, ...), 0x24 the brain (SimBrain, CarBrain, ...).
- Constants [verified: bytes]: 0xFEF9A4 is 1.19e-7, 0xFEF9A8 is 1e10, 0xFEF9AC is 1e-10, 0x106D6CC is 0.01, 0x1184490 is 0.7071.

## Batch 18-11 (folder `l18g11`)
- Blind read by a fresh reader: 25 of 25 describe the same action, five of them with medium confidence (0x619C10, 0x740A10, 0x7D2030, 0x947DD0, 0xADAD20) and one with low (0x56A7D0). No proposal changed after the freeze.
- Words marked [inferred] in the comments, and the class names, were not confirmed by the reader where the input has no text for them. 0x56A7D0: the reader could not tell what the two values are; header and version come from us.
- 0x947DD0: the buffer has room for 0x44 bytes and 8 for each point, but 0x32 and 8 are written and hashed.
- 0x4B3200 is ResourceManager_RegisterCache [verified: code]: 0x4B0070 (FindCacheWithKey) walks the same list at 0xA0; 0x738670 registers one cache with priority 1000 and 0x737060 removes it.
- 0xABE720 is Lot_SetAddress [verified: code]: the script call World_GetLotAddressKey (0x795B40) reads the text at 0x3F0.
- 0xD73250, 0xD732A0: key maps of the enum name lookup [verified: allocation text Scripting/GetEnumSimpleName in 0xD79FB0]; unsigned and signed byte keys.
- 0x836410: used for the tile array of terrain footprints [verified: allocation text in 0x8369A0]. 0x79E1E0: sort in 0x79EED0 (ShaderPass_ReadStates), through 0x79EE40.
- 0xADAD20: the second and third argument are not used [verified: raw listing].
- 0x4B2D00 (named ResourceManager_RegisterDatabase already) is the sister of 0x4B3200 for the list at 0x30.
- Use, first look: stutter: 0xAB2FD0 (many callers), 0x7D2030. Routing: 0x62E500, 0x8365B0, 0x836610, 0x836670, 0xAB2FD0. Save of imposters: 0xADAD20.

## Batch 18-12 (folder `l18g12`)
- Blind read by a fresh reader, who opened only the copy of `in0.txt`: 24 of 24 describe the same action, 9 with high and 15 with medium confidence. `prop0.txt` did not change after the freeze (sha256 2fc8f8dc430b3550b070ed93895630f74b4032a4c04fc29b2f4211369186fb72, checked again).
- Two comments in the csv differ on purpose from the frozen proposals, because the reader differed and the code was read again [verified: code]. A new run of `addlane.py 18 l18g12` would bring the old text back.
  - 0x579950: an empty first or second range returns first1; the proposal said last1 for an empty second range. The caller 0x579A10 handles an empty search text itself, so this does not matter there.
  - 0xC03100: the segment covers only the whole-number part of the edge length, and the points stop before the corner; the proposal said that they fill the rest.
- The blind input shows the library name `thunk_floor` in 0xC03100. It is not one of our names and does not count as blind evidence.
- 0x77F130 and 0xA5C2C0: the reader's names are close to ours because the listing shows the allocation texts, so these matches are weaker evidence for the name.
- Use, first look [inferred]: routing: 0x62F340, 0x625650, 0x811E70, 0x667D20. Package files: 0x4A8440, 0x4A8F10. Load of animations: 0x579690, 0x57B5C0. Exit: 0x6E36C0, 0xC7E6D0.
- Corrected against the draft [verified: code]:
  - 0xD2B580 is the commit, not the undo: it hands over the value at 0x38, which 0xD2B9B0 fills with the new one. Undo and redo are 0xD2B8E0 (value at 8, then swap).
  - 0x57B5C0 stores a difference of bone indexes, not the number of steps in a chain.
  - 0xC8F370 belongs to the catalog: 0xC92CE0 fills the map at 0x188, allocation text Lot/CTCatalog/UserToolProxyProductKeyList.
  - The mask 0x11E9290 is the SpeedTree component (World_GetNumSpeedTrees reads it).
  - 0x9355A0: the text after the factory vtable 0x1042C2C is Objects/NameGuidMapResourceFactory.
- Still [inferred], the reader did not confirm these words (the input has no text for them): 0x6B2900 (class name), 0xB87B60 and 0xB87C30 (road, intersection), 0xC03100 (stair railing), 0x667D20 (blocker), 0x62F340 (direction).
- Constants [verified: bytes]: 0x1182938 is 100, 0xFEB5C0 is 1.5e-5, 0x106B4B4 is 0.15, 0xFB8D90 is 8.0, 0xFB2F6C is 4.0, 0x1183BA0 is 6.0, 0x1183BA4 is 1.0.

## Possible EA bugs
- 0xC03100 (18-12) [verified: code]: the points on the rest of an edge are placed at i / (density - 1) of that rest, with density 8 or 4, not divided by the number of points. When the rest is shorter than one unit the points crowd near its start and leave a gap before the corner. Effect [inferred]: uneven or missing small parts on that ring; not checked in the game.
- 0xA5C2C0 (18-12, found by the blind reader) [verified: code]: the result of the buffer lock is not tested, and 0x619E80 returns null when the lock fails. Effect [inferred]: a crash in the preview of a curved pool when the graphics device cannot lock the buffer.
- 0x77F130 (18-12) [verified: code]: when the allocation of the text window fails the null pointer is used at once. Effect [inferred]: a crash only when the debug layout names are switched on with memory exhausted, so players do not meet it.
- 0x4B3200 (18-11) [verified: code]: adding looks for the same object only until it reaches an entry with a lower priority, so an object that is already in the list with a lower priority is added and started a second time; removing takes out only the first. Probably no effect in the game [inferred]: the calls found through slot 0x54 register one cache at the start (0x738670) and remove it at the end (0x737060); the search covered only calls near a resource manager or a priority of 100 or 1000.
- 0x6C9760 (seen next to 18-11, not in our list) [verified: code]: when no material value has the hash the result is null, but the function still writes to it (0x14 and 0x1E). Effect [inferred]: a crash when a material lacks the wanted value; whether the callers 0x6CEC70, 0x6CED00 and 0x6CF170 can ask for a missing one was not checked.
- 0x947DD0 with 0x7CFD10 (18-11) [verified: code]: the hash of the footprint data turns every byte to lower case first, although the data are numbers, so two different footprints can get the same hash. Effect [inferred]: very rarely a wrong footprint resource is reused.
- 0xADAD20 (18-11, found by the blind reader) [verified: code]: when the allocation of the LOD creator fails the null pointer is used at once. Effect [inferred]: a crash when memory runs out while a lot with holiday lights is stored.
- 0x746830 (18-11, second fault, found by the blind reader) [verified: code]: the result of CreateProcessW is not tested. Effect [inferred]: when the launcher cannot be started nothing tells the player.
- 0x746830 (18-11) [verified: code]: the result of the allocation of the command line is used without a test. Effect [inferred]: a crash when the launcher is started with memory exhausted.
- 0x691120 (18-10) [verified: code], two faults. For a glyph that starts above the surface (y below 0) the first rows of the glyph are skipped, but the target pointer still starts at row y, so it writes in front of the surface. At the lower edge it tests against the surface height, but then cuts with the row length in pixels (row bytes divided by 4), which is right only for a square surface. Effect [inferred]: damaged memory or missing or stray rows of text; whether 0x691450 ever passes such a y or a surface that is not square was not checked.
- 0x677DE0 (18-10) [verified: code]: for a ray parallel to an axis it tests only one side of the box (minus start larger than the half size), so a ray past the other side counts as a hit on that axis. Effect [inferred]: a needless walk of the terrain in 0x67EA80 for such rays, perhaps a wrong hit; whether the following code 0x67E740 catches it was not checked.
- 0xC69D70 (18-9) [verified: code, stack offsets counted with the pushes]: the test whether a lot area holds the point uses x of the moved start point with z of the moved end point, so a mix of two points. Effect [inferred]: the wrong houseboat, or one too many, is chosen for the sound; it needs a segment whose ends lie apart. The caller 0x86D250 was not read again for this.
- 0x4AE6E0 with 0x4A9150 (18-9) [verified: code]: 0x4AE6E0 returns the number of records it copied and never -1, but its only caller 0x4A9150, which writes a compact copy of a package and puts it in the place of the old file, takes only -1 as a failure. Records that 0x4AE510 could not copy (read fault, no memory) are not noticed. Effect [inferred]: a package, perhaps a save, can lose records without an error after compacting. Not checked: which files are compacted this way, and whether a failed write is caught later by slot 0x1C.
- 0x4AE510 (18-9, helper) [verified: code]: the last argument has opposite effects on its two paths: the direct path calls slot 0x40 of the source with the key when it is 0, the other path when it is not 0. Effect unknown: the meaning of slot 0x40 was not read.
- 0x838550, 0xCA1FB0 (18-9) [verified: code]: the result of the allocation is used without a test. Effect [inferred]: a crash when memory runs out.
- 0x6A0430 [verified: code]: both loops use a grid cell (0x6A9760 reads at 0x7C of it) before they test it for null, while 0x6A3500 tests first. Effect [inferred]: a crash in the light pass when the grid has an empty cell; whether that occurs was not checked.
- 0xA9BA20, 0xC4D240, 0x79FF50 [verified: code]: the result of the allocation is used without a test. Effect [inferred]: a crash when memory runs out.
- 0xAE6480 [verified: code]: compares the counts and looks up each id of the vector, so a vector with a double id can count as equal to a different set. Effect [inferred]: rooms keep old light; whether the vectors can hold double ids was not checked.
- 0x83CDF0 [verified: code]: 0x471070 returns null when an XML attribute is missing, and `name` and `slot` are then used without a test. Effect [inferred]: a crash when an effect entry in LocomotionConfig.xml lacks one of them, so only with a damaged or modded file.
- 0x709330 [verified: code of this body]: when no filter or no effect fits the type and value, the random pick still reads from the empty list. Effect [inferred]: a crash or a wrong look of a painting or photo; whether the data of the game can give an empty list was not checked.
- 0xCC8E50, 0xCC8F90 [verified: code]: records with the same three dwords are compared by the second float only, others by the first float first. When records with the same dwords can have different first floats this is not a valid order. Effect [inferred]: a wrong order; whether that occurs was not checked. Both also leave the dword at 0x24 of a record where it is when they move the record [verified: code]; whether it holds data or is only padding was not checked.
- 0xC184A0 [verified: code of this body]: the result of the texture lock is not tested and the row length is taken as 0x400 bytes. Effect [inferred]: a crash when a weather colour texture is missing or cannot be locked.
- 0xA8D960 [verified: code, read once more for the shift counts]: the mask made from the four rotated edge numbers sets all 8 bits for every rotation, so the flag byte of a floor tile is copied without turning its bits; the sister functions 0xA94910 and 0xA97360 do turn their data. Effect [inferred]: wrong floor flags on tiles of a lot that is placed turned; the meaning of the bits was not checked.
- 0xC0A7A0 [verified: code]: when the allocation of a rug fails the null pointer is used at once. Effect [inferred]: a crash when a lot is loaded with memory exhausted. Second fault, found by the blind reader [verified: code of 0xC0A7A0 and of the destructor 0x624F80]: when the same object id is stored twice the older rug is freed by the map but stays linked in the list, so the list holds a freed object. Effect [inferred]: a crash later on that lot; needs a save with a double id, not checked whether that occurs.
- 0x9CC9E0 [verified: code, read twice, confirmed]: copies two lists of an outfit (0x14 and 0x38), but both save loops walk over the first one; the second list is never saved and the first is written twice. Effect [inferred]: an exported Sim can miss the textures of the second list, and the export takes longer.
- 0x68B0D0 [verified: code]: with a count of 1 at 0x20 of the AO solver the table is filled with 0 divided by 0. The count is NumHeightBands in [WallParams] of AO.ini [verified: loader 0x6883A0]; the default is 4 (0x6886C0) and no lower limit is applied. So it needs a changed AO.ini with the value 1 [inferred; the value in the AO.ini of the game was not read]. Effect [inferred]: wrong shadows.
- 0xB26F40 [verified: code]: the result of the lookup in the table at 0x40 is used (dword at 0x20 of the node) without a test for the end mark; the sister function 0xB26BB0 does test it. Effect [inferred]: a crash when a staircase is shown or hidden and its render group is already gone.
- 0x582120 [verified: code]: when 0x581AD0 fails, or 0x582090 refuses the entry, the new SceneEntity is not freed; the loop also does not test the state of the reader. Effect [inferred]: a small memory leak, and a long loop when the count in a damaged animation is large.
- 0x7D00F0 [verified: code]: the result of the ini parser (slot 7) is ignored, so a damaged ini file counts as loaded. Effect [inferred]: settings silently keep their defaults.
- 0xBE86E0 [verified: code]: equal within a tolerance is not transitive, so it is not a valid order for a sorted map. Effect [inferred]: points very close to each other can be missed or stored twice.
- 0x72D300 [verified: code]: tests the read result for not equal to -1, but 0x72CF90 returns only 0 or 1, so a failed file read counts as good and the buffer goes on with undefined contents. Already in docs/51 as I-549-7. Player effect [inferred]: a broken resource or a crash after a disk read error.
- 0x72C350 [verified: code]: removes the old record before it allocates the new one; when the allocation fails the record is lost and the result is false. Effect [inferred]: a missing thumbnail or cache entry when memory runs out.
- 0x72DC60 [verified: code]: a block that is read only in part is not noticed, keys from the undefined rest of the buffer enter the index. Effect [inferred]: wrong entries after a damaged index file.
- 0x9A9B20 [verified: code]: a read or write fault in the middle stops the copy without a result, the target record stays incomplete. Effect [inferred]: installed content with missing references.
- 0x72D150 [verified: code]: the temporary index buffer is not tested for null. Effect [inferred]: a crash when a package is opened with memory exhausted.

Looked like a bug, but is harmless:
- 0x6B66B0 [verified: code, read twice]: with a grid of size 0 the upper limit would become -1 and the unsigned loop would read cells that do not exist. That grid cannot occur: the constructor 0x6B6FE0 calls 0x6B6EC0 at once, and 0x6B6EC0 raises both sizes (0x30 and 0x34) to at least 1. Its only other caller is 0xC622D0. No other write to the two sizes was found in the code from 0x6B5700 to 0x6B6B00.

## Batches
12 batches of 25 (the last one has 24). The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==18' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 18-1, folder `l18g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l18g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l18g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l18g1/prop0.txt > l18g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l18g1/prop0.txt l18g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l18g1/blind/out0.txt`.
   If an answer has a `|` inside a field, `addlane.py` stops with an assertion: write "or" for it in the copy (done for 0xB80600 and 0xB66030 in 18-3).
7. Check `sha256sum -c l18g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l18g1/approved.txt`, one per line, then run `python addlane.py 18 l18g1`. Run it twice: the second run must change nothing.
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
