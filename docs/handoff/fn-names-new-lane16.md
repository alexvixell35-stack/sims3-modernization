# Function names, lane 16: handoff (2026-12-24)

Branch `feature/fn-names-lane16-1224`, worktree `.claude/worktrees/fn-names-lane16-1224`. The base is `merge/fn-names-lanes-1224` (6c18ec9929, names of lanes 1 to 4) plus the lane lists of the Lenovo (2f6ed37968). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 16 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 94, routing 54, renderer 40, resource loading 33, script boundary 22, animation 18. Names go only to `docs/data/fn-names-new-lane16.csv`.
Groups are small (largest 23); a batch holds whole groups except at its two ends.

## State
| Batch | Functions | State |
|---|---|---|
| 16-1 | 25 | closed, all 25 rows in the csv |
| 16-2 | 25 | closed, all 25 rows in the csv |
| 16-3 | 25 | closed, all 25 rows in the csv |
| 16-4 | 25 | closed, all 25 rows in the csv |
| 16-5 | 25 | closed, all 25 rows in the csv |
| 16-6 | 25 | closed, all 25 rows in the csv |
| 16-7 | 25 | closed, all 25 rows in the csv |
| 16-8 | 25 | closed, all 25 rows in the csv |
| 16-9 | 25 | closed, all 25 rows in the csv |
| 16-10 | 25 | closed, all 25 rows in the csv |
| 16-11 | 25 | closed, all 25 rows in the csv |
| 16-12 | 25 | closed, all 25 rows in the csv |

Total: 300 of 300 closed. **The lane is used up:** no batch is left and nothing is open. Next step: only the merge of this branch into the shared name lists (not done here).

## Batch 16-1: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0x6413A0 had the result of 0xAB1F00 the wrong way round (the blind reader was right); 0x641FC0 sets flag 0x20 on the node before the corner, not on the corner (the blind reader was right), and its jump table at 0x6421AC passes over type 0 instead of stopping there. Wording made more careful for 0xB65380 and 0x6B58F0.
- 0x641B40: the blind reader tests the type for zero and the equal word first; the code tests only the flag, and types 1, 10, 11 before the word. The proposal stays.
- 0x8206E0, 0x822810 and 0x820CA0 are slots 0xF4, 0x10C and 0x110 of the path vtable 0x10214D8; Route_Split, Route_Truncate and Route_Tesselate call them [verified: disassembly].
- Use: routing and stutter: 0x641B40, 0x641FC0, 0x642420 (all under 0x64DD40) and 0x6426B0 run in the path post pass 0x64E380. Load: 0xB64F90 (from Lot_FinishLoad through 0xB675F0). Renderer: the four light grid rows. Script handles: 0xD758A0.

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0x822810: slot 0x54 returns node index 0 for a subpath number that is not on the path, and this function and Route_Truncate (0x755090) do not check it, so the whole path is emptied [verified: disassembly]. Player effect: none in the plain game, see the verdict.
  Verdict (2026-12-24): no script caller can pass a wrong number, because there is no script caller. `Route.Truncate` (SimIFace Route.cs:1302, ScriptCore Route.cs:1060) is the only way to `Route_Truncate`, and no code in the decompiled gameplay systems, gameplay objects, store objects, UI, SimIFace or ScriptCore calls it; the NRaas sources and our own mods do not either [verified: grep of the sources on this laptop]. A scan of the native code from 0x640000 to 0x840000 for calls through slot 0x10C showed no other call on a path object [inferred: a text scan, only some of the hits were read]. So the bug is asleep: no lost route comes from it, and no fix is needed. Only another script mod that calls `Truncate` could wake it.
- 0x6B5EC0 and 0x6B5F40: if the pointer is in the vector twice, all copies are compacted out but the end moves by one entry, so stale entries stay at the tail [verified: disassembly]. Whether duplicates occur is open; player effect unknown [inferred: extra light updates].

## Batch 16-2: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the points below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0x4A6860 had the condition of the second try the wrong way round (the blind reader was right).
- 0x4A4860: the blind reader puts argument 1 at 0x10 and calls argument 2 unused. The first read of the stack is before the push of esi, so 0x10 gets argument 2; the proposal stays [verified: disassembly].
- 0x4AB0A0: the reader describes the same test but calls it "is free". The tree at 0xC holds free ranges (0x4AA4E0, 0x4AC610), so true means given out; the proposal stays.
- 0x4A6E00: the reader guessed versions. 0x4A7950 fills the fields from header offsets 0x18 and 0x1C, the two dates of the DBPF header.
- Use: save: 0x4A6F10, 0x4A7E70, 0x4AB0A0, 0x4A6F80, 0x4A6FD0. Load: 0x4A6860, 0x4A7F20, 0x726690. Animation load: 0x7F44F0, 0x7F7700, 0x7FEC90. World: 0xC06500 (from 0xB49E40).

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0x4A6860: when opening a package fails, a second try as read only is made only if both low bits of 0x14 are set. The open function 0x4A76E0 resets 0x14 to 0 on failure (through 0x4A75C0), so the second try never runs; the test probably should use the wanted mode at 0x18 [verified: disassembly; the intent is inferred]. Player effect: a package wanted for writing that is write protected or locked by another program is not read at all [inferred].
- 0xA681E0: the search for a free id starts at 1 every time, so many distinct records cost more and more [verified: disassembly]. Player effect: small, only while the records are made [inferred, not measured].

## Batch 16-3: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0x4ACBB0 writes the two dwords of the record first, then the two of the bucket (the blind reader was right), and returns the number of records.
- The 6-byte elements of 0x651550, 0x652AB0 and 0x652B40 are shoreline points: 0x65CAD0 (from World_FindPlacesToDisembarkOnShoreline) makes the vector with the tag Routing/shorelinePoints and sorts it by distance [verified: disassembly].
- Use: load: 0x4AC8B0, 0x4AC930, 0x4ACF80 (under 0x4AD020). Routing: 0x650B70 and 0x6519A0 (world path 0x65E0D0), the sort and vector helpers. Renderer: 0x6B0AB0, 0x6B0B50.
- Possible waste, not an EA bug yet: 0x6B0B50 calls 0x6C4CF0 for the room also when the color did not change; 0x6B0AB0 tests for a change first [verified: disassembly]. How often equal colors are sent is open; player effect: extra light updates at most [inferred].

## Batch 16-4: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; the proposal names stay. The purpose of 0xB24DE0, 0xB18E70 and 0xB51190 stays inferred (the reader gave 0xB24DE0 low confidence).
- 0x7DA7E0: the reader guessed the text of the element, not its name. 0xCA2500 stops by the name SlottedObject; the proposal stays.
- 0xAD25B0: the reader did not say what is returned; 0xB19230 tests the result as a mask.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0xB51090 does not always clear the new rows (see the bug below).
- 0xB18E70 is called from 0xAC01E0 (lot unload); slot 0x3C of the lot was not read.
- The object of the 0xB18CB0 to 0xB19230 group hangs at 0x2B4 of the lot; stair table at 0x1C, lot at 0x18 [verified: disassembly].
- Use: load: 0xCA2500, 0x7DAD20, 0x7DAF80, 0x7DB0A0. Routing: 0xB18F00. World: the stair group, 0xB4FB40, 0xB51090. Renderer: 0x6B1610, 0xB51190.

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0xB51090: adding levels at the top of a lot whose lowest level is below 0 clears rows of levels that exist in the bit grid at 0xA4. The readers index a row by level minus the lowest level at 0x1C (0xB4E9F6, 0xB51CFC); the clear at 0xB51117 starts at row highest level plus 1 and leaves the lowest level out. So with a basement of B levels and N added levels the bits of the top min(B, N) existing levels are lost [verified: disassembly].
  The new rows are right anyway: 0xB509F0 grows the store through 0x405410, which fills new bytes with 0 [verified: disassembly]. Adding at the bottom clears the right rows.
  A bit says which way the floor of a tile is split in two triangles: 0xB51C10 sets it from the direction of a diagonal wall, and 0xB4E960 sends changed bits in the message Lot/MessageData/TriangulationChangeInfos [verified: disassembly; the word floor is inferred].
  Player effect: on a lot with a basement, adding a floor may split tiles with a diagonal wall on the top floor the wrong way, so floor pieces stick out or are missing at those walls until the walls are set again [inferred, not tried in the game].

## Batch 16-5: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; the proposal names stay, apart from one. The reader gave 0x6A80E0 low confidence, but its action is ours step by step [verified: body read again].
- Renamed after the blind read, the frozen text is in `prop0-frozen.txt`: 0x6F9540 is now FixedVector8_AllocateAndCopy, because 0x4AB140 of batch 16-2 has the first name. The text did not change.
- Still inferred: which objects 0x94EBC0 loads, the element type of 0x9B4490 and 0x9B4510, the first two dwords of the record of 0xD71D50, the two totals of 0x6A9070.
- Use: load: 0x622100, 0x94EBC0, 0x9B4490, 0x9B4510. Renderer and stutter: 0x6A80E0 (solves all rooms of a level in one go), 0x6C5C20, 0x6C5FE0, 0x6A8190. Routing: 0x795F80. World: 0x6686C0. Script: 0xD71D50, 0xD72620, 0x73FC40. Freeze: 0xB36D10.
- 0xB36D10 is slot 1 of the interface at 0x10 of the design service (vtable 0x106BE64). 0xB34710 takes that interface off the list at 0xE4 of the graphics device, the list that 0x610590 (Device_NotifyLost) and 0x610AB0 (Device_TryReset) use [verified: disassembly]. So it runs after a device reset, for example after switching back to a full screen game [inferred].

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0xB36D10: loops without a wait or a limit until the flag at 0x4C (0x5C of the service) is 0. In the code from 0xB34000 to 0xB3A000 and in the service update 0xB3A960 the only clear is at 0xB3ABCA, at the end of that update [verified: disassembly; other code was not searched].
  The update leaves earlier, with the flag still 1, when 0xB33BF0 fails, when the scene refresh 0x6F5400 at 0xB3AA10 gives 0, or when the scene at 0xC8 still has pending work (0x6DB760). A texture build in progress also sets the flag to 1 again (0xB3AC1B, 0xB3ACE1). The service list update 0x59ED20 does nothing at all when its 0xC is 0, and skips a service whose byte at 0x1A is 0 or whose bit 0 at 0x14 is off [verified: disassembly].
  So the loop never ends if one of these states lasts, for example a load that fails or that needs the waiting thread itself. Whether that happens is open.
  Addresses for a later fix (Steam 1.67) [verified: disassembly]: the loop is 0xB36DA3 to 0xB36DC0 (`je` back at 0xB36DC0), the first test is at 0xB36D9B to 0xB36DA1, the call of the service list update at 0xB36DB5; the way out with the unlock of the mutex starts at 0xB36DC2.
  The early exits of the update 0xB3A960 all go to 0xB3AC25: 0xB3A9AA (0xB33BF0 gave 0), 0xB3AA17 (0x6F5400, called at 0xB3AA10, gave 0) and 0xB3AA30 (0x6DB760 gave true, work still pending). The order after a hit of the first exit: the 64-bit value at 0x78 of the service stays, so the next round tries it again.
  Player effect: the game would freeze after a device reset while design textures or thumbnails are pending [inferred, not seen in the game].

## Batch 16-6: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the point below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0x692B80 gives false when bit 0 of the dword at 4 of the copy is clear, not when it is set (the blind reader was right; the test is at 0x692BAA) [verified: body read again].
- The reader gave 0x692B80, 0x6AC070, 0x6CA1B0 and 0x6E45C0 medium confidence; the actions are the same step by step. What the objects of 0x692B80 are, the area light of 0x6AC070, the light data of 0x6B9470, the number of 0x6688D0, the masks of 0x6E45C0 and the element of 0x71E820 stay inferred.
- Use: routing: 0x6688D0, 0x668980, 0x674220 (world path 0x65E0D0), 0x676EB0, 0x76E330. World: the polygon and segment helpers from 0x7CD7E0 to 0x7CE8A0. Renderer and stutter: 0x6E45C0 and 0x6E48C0 (culling), the sort helpers. Load: 0x6CA1B0.
- No possible EA bug seen in this batch.

## Batch 16-7: notes
- The checksum of the frozen proposals was right before judging. The judge read all 25 bodies before looking at the proposals. All 25 blind answers describe the same action, apart from the point below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0xAD1530 allows only level 0 when 0x408 and 0x40C do not have the special values (the blind reader was right); 0xA88B20 adds nothing for a tile whose one pattern key is empty or not in the table.
- 0xA5FA80 (reader: low): the reader took the target of the writes at 0x30, 0x41 and 0x42 for a table entry. It is the `this` pointer, saved at the start; the proposal stays [verified: body read again].
- 0xB17260 (reader: low) and 0xB170B0: the reader could not see the jump tables. Read from the exe, 0xB17204 and 0xB17414 give the types as in the proposals [verified: table bytes].
- The class names of 0xA77AB0, 0xA77B30, 0xBF1210, 0xC20830 and 0xC20AC0 fit the allocation tags Lot/FireplaceManager, LotRenderer/RoofRenderManager and LotRenderer/StiltedFoundationRenderManager.
- Still inferred: texture in 0xADED70, LOD in the 0xAF71F0 to 0xAF78E0 group, exempt and product in 0xAFE290, railed in 0xB17260, wall in 0xB4B390, place in 0xA77B30.
- Use: load and build: 0xA88110 and 0xA88B20 (floor mesh, both under 0xA89F80), 0xAEECF0 (LotRouting_FinishBuild). Renderer and stutter: 0xA84EB0, 0xADED70, the sort group. World: 0xAD1530, 0xAFE290, the stair pair. Script: 0xA5FA80 (World_DesignModeSwap_SetSourceBuildBuyImpl).
- 0xA5FA80: the flag is 1 for design type 2 (floor) and 0 for type 8 (ceiling) [verified: jump table at 0xA607B4 and eDesignModeType in SimIFace].
- 0xB4B390 was renamed before the freeze: 0xA681E0 of batch 16-2 has the name IdHashMap_FindFreeId.

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0xB4B390: the search for a free id starts at 1 every time, as in 0xA681E0 of batch 16-2, so many distinct records cost more and more [verified: disassembly]. Player effect: small, only while a new record is made [inferred, not measured].

## Batch 16-8: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the point below; the proposal names stay. The reader gave 0xD655F0 low confidence, but its steps are ours.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0x9CC2D0 runs 0x9CBB30 when the folder exists (0x4DBF60 tests for a folder), not when the cache file is missing (the blind reader was right); 0x9CBB30 goes over the *.sim packages of the folder [verified: disassembly]. The reader had the two arguments the other way round; the folder is first [verified: body read again].
- The purpose stays inferred: what the 16-bit id of 0xC57570 is, the layer of 0xC856E0, the use of 0xC3A280, the edge of 0xCBD210, the entry of 0x82C030 (key 0x17). The blind read proves the action of these, not the purpose.
- The callers of the three sorts at 0xC8B5A0 lead to the featured items of the catalog (0xC90710, 0xC90A50).
- 0xB34DE0 sets the dword at 0x5C of the design service, the flag that the loop of 0xB36D10 waits on (batch 16-5) [verified: disassembly].
- Use: routing: 0x82C030, the tree helpers at 0x66F280. Load: 0x9CC2D0, 0x40BD00. Renderer: 0xC20D40, 0xC2F390, 0xC57570, 0xC856E0, 0x6B2410, 0xD655F0, 0xD65850. Animation: 0x8047E0. World: 0xCBD210, 0xCBD5F0.

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0xD65760 and 0xD655F0: 0xD65760 calls 0xD655F0 to draw the weather map of a lot again, does not look at the result and clears the request flag at 0x20 [verified: disassembly]. So a failed draw (device lost, no temporary target) is not tried again by this flag. A change of the count from 0x6C93D0 (kept at 0x28) sets the flag again; whether that count changes after a device reset is open. Player effect: rain or snow cover on a lot could stay old or missing until something requests the map again [inferred, not seen in the game].

## Batch 16-9: notes
- The checksum of the frozen proposals was right before judging. 22 blind answers describe the same action; the other three were corrected.
- Corrected after the blind read (the blind reader was right each time), the frozen text is in `prop0-frozen.txt` [verified: bodies read again]: 0x714EA0 finds the first character that is one of the characters of the text, not the text itself, and is now WString_FindFirstOf; 0x805460 is true for a record whose dword at 8 is equal to 0x14 of the monitor, not different from it (the word pending in the name is inferred); 0xA44E40 destroys a vector of hash tables at 4 and 8 of each element, not one table.
- 0x98D4F0 and 0x98D5A0: the reader took argument 1 for the package, the code reads argument 2; the proposal stays [verified: disassembly for 0x98D4F0].
- The owner of 0xC38B80 and 0xC38C30 is the wall geometry, not the terrain: 0xC3A430 passes its own `this` on after a walk over 0x270 and 0x28C, and the constructor 0xC3E910 makes the maps SideSubsets and TopSubsets there and clears the byte at 0x3BA [verified: disassembly]. Renamed before the freeze.
- Still open, marked in the rows: the meaning of the resource type 0x4CB763D9 of 0x98D4F0; the name of the message 0x53426A9 of 0x7561C0; that the member of 0xAD9D20 is a scene model (0x6F5130 of Renderer_SceneModel tests its own 0x210 the same way) [inferred]. What 0x861C50 once did for 0xAE1A20 cannot be read: it is one shared empty function with many users.
- 0xD71200 writes to a managed array without a test of its length [verified: disassembly]. No wrong range found in the script callers: they are called through slot 0xA8, found with a scan. FindPlacesOnRoad, FindPointsOnRoofs, FindPointsOnRoofsAbove and PlaceGroupSocial get arrays that SimIFace or ScriptCore makes from the same count (SimIFace World.cs:3260, 3295, 3324, 3347; ScriptCore RouteManager.cs:333) [verified: decompiled code]; most other callers make the array in native code with the same count just before the write [verified: disassembly]. Only a mod that calls the interface behind `World` with a too small array could overrun it. The scan misses calls in another form, and that the native searches keep to the count they were asked for was not read [inferred]. Not listed as a bug.
- Use: save: 0x743470 (first step of LoadSaveManager_SaveWorld, asks for lot thumbnails). Routing: 0x7561C0, 0x8477B0, 0x8477F0. Animation: 0x801C50, 0x805460. Load: 0x98D4F0, 0x98D5A0, 0x714AF0.
- No possible EA bug seen in this batch.

## Batch 16-10: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the points below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt` [verified: bodies read again]: the grow path of 0x936420 does not allocate, it copies to address 0 (the blind reader was right); 0x827740 tests the sum of the counts; 0x7376F0 restarts the time only when the item is new; 0x55E340 also takes the point behind when the path distance sum is negative.
- 0x55E340: the reader has the way back for a distance above 0. The test at 0x55E3B0 skips it unless 0 is above the distance, so it is for a distance below 0; the proposal stays [verified: disassembly].
- 0x936420 is not listed as a bug: its only caller 0x936870 has room for 0x20 dwords and tells the reader 0x7D5190 so, which cuts the count from the file to that number [verified: disassembly]. An object resource with more than 0x20 component types silently loses the rest [inferred].
- Use: load: 0x583810, 0x56BAF0, 0x936420, 0x937BB0, 0x937DA0, 0x827740, 0x98F0C0, 0x7376F0. Save: 0x56B6C0. Renderer: 0xB63580, 0xB638A0, 0xC83C10, 0xBE8110, 0x6DF010. Routing: 0x6495E0, 0x55E340. World: 0xCC5B60. Catalog: 0xC979D0.
- No possible EA bug listed in this batch; three open questions are below.

Settled from the bodies and their callers [verified: disassembly unless marked]:
- 0x968FA0 is a Catmull-Rom spline with the arguments t, t squared, t cubed, v0 to v3: a step by step run of its FPU code gave the weights of the formula at t 0.3 and 0.7.
- 0xBE8110 uses all three arguments (hash, index, object); the draft was wrong there.
- 0x56B6C0 and 0x56BAF0 belong to TransformController (tag in the constructor 0x56B950). 0x583810 is called from slot 2 of the AnimationComponent vtable 0x104341C.
- 0xC979D0 fills the build category; the new bits fit `eBuildCategory` in SimIFace BuildBuyProduct.cs:216 [inferred].
- 0x7376F0 is the callback of a file watcher made in 0x737950, next to a ShadowedDBPF. The meaning of argument 1 is [inferred].
- 0x55DD40 does not stop at the first key: before it, the line of the first two keys goes on; after the last key the last value stays. Whether a caller gives such an early time is open, not listed as a bug.
- 0x937BB0 leaves the loop when one resource does not load, so later records add nothing. Whether a spec has more than one such record is open, not listed as a bug.

## Batch 16-11: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the point below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0xABB150 takes the heights of one level only, the byte at 0x180, not of all levels (the blind reader was right) [verified: body read again].
- 0xEC2F80 (reader: low): the reader saw a request object, not a script string. The caller GameUtils_WorldFileSearchGetCurrentImpl and the string variant fit a script string [inferred]; the steps are the same.
- 0x578C60: the reader could not see what 0x578B80 does; it swaps the two vectors [verified: disassembly]. 0x577EA0: that the bone index at 0x54 is the mirrored bone is [inferred].
- 0xA61190: the reader says the job is cancelled; it calls 0x59A500 (JobManager_Wait), so the proposal stays [inferred from that name].
- 0xD83D50: the first dword is a count in the low byte and a 24-bit number, not a 4-byte number and then a count [verified: disassembly].
- 0x579D80: rows of the table at 0x114F6B0 that were read: b, p, c, t, h, e, ad, cd, al, ac, cc and a all give "a" [verified: table bytes, first 12 rows].
- Still inferred: the class behind 0xC12790, the key of 0xA78180, the priority of 0x943260, the blend of 0xC170A0, the words place and cancel of 0xD43DB0, the writer of 0x99E880.
- Use: load: 0xA78180, 0x99E880, 0x59CD90, 0xD83D50. Routing: 0x6318B0, 0x81D160, 0x75FD80, 0x620450. Animation: 0x577EA0, 0x577F80, 0x578C60, 0x579D80, 0x943260. Renderer: 0xC170A0, 0x6B0170, 0xC12790. World: 0xABB150, 0xD43DB0.
- No possible EA bug seen in this batch.

## Batch 16-12: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, apart from the points below; the proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt` [all verified: bodies read again]:
  - 0x5A8E40: an index past the end gives the value of the first node, not the address behind the list head (that only for an empty list). The blind reader was right; the first reading was wrong.
  - 0x806640: "waiting on events" is written when the byte at 0xF is 0. 0x96BA90: a sum equal to 0.0001 is already passed on. 0x4E4020: the global is set to 0 also when other references are left.
  - 0x56E7C0: which distance goes to which list when one list is empty. 0x59AB40: a null pointer is not caught.
- 0x76A730: the reader says the value is added to the container at 0x20; 0x5270E0 takes it out (unlinks the node, frees it, count minus 1), so the proposal stays [verified: disassembly].
- 0x59AB40 (reader: low): the reader could not see what 0x59A9F0 does; it cancels the job and the jobs it depends on [verified: disassembly; that the flag means wait is inferred from the name of 0x59A220].
- 0x830250 (reader: low): the reader saw entries of two dwords; that they are object ids comes from the name of 0x82D2E0 [inferred].
- 0xBF7AB0, the weak one of the first reading: no rotation. It makes the 8 corners of an octagon and one triangle per side; 1.414 only turns the size into the width [verified: disassembly and constants 1.414, 1/3, 0.5, 1.0]. That it is a roof is [inferred].
- 0xCDCA00: sends the outlines of elevators (strings of the message type); that the flag 0x10000 means elevator is [inferred].
- Seen, not listed as bugs: the caller of 0x5A8E40 (0x5AA2C0) tests the index first. Six looked-at call sites of 0x59AB40 test for null first (0x5B0970, 0x5E6E32, 0x5FB552, 0x8199D3, 0x95108C, 0xD5C13C); 0x72839E in AsyncLoader_CancelAll does not, although it tests the same job pointer before and after the call [verified: disassembly]. The add path (0x729C2A to 0x729C50) puts the request in the table and then sets its job at 0xA8, so null there needs a failed job creation or a look between the two steps; that the lock at 0x40 is held there was not checked [inferred: no harm].
- Use: load and script handles: 0x76A730, 0x59AB40, 0x4B0AB0. Routing: 0x947880, 0x6713D0, 0x750730, 0x830250. Animation: 0x56E7C0, 0x806640. World: 0xA91610, 0xCDCA00, 0xBF7AB0. Camera: 0x96BA90. Memory: 0x4E3F00, 0x4E4020.
- No possible EA bug seen in this batch.

Push: use the personal token through a credential helper, `git -c credential.helper= -c credential.helper='!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev feature/fn-names-lane16-1224`.
Note to 16-10, from the first reading:
- 0x6495E0, judged: it does write the whole flag word, so other bits of the changed nodes are lost [verified: disassembly]. Not listed as a bug, no harm found. The changed nodes are always wading (0x80) or swimming (0x100) nodes; the classes come from 0x6415F0, the height against the water level [verified: disassembly].
  The splitter 0x81A340 looks at 0x100 and 0x80 before the test of 0x40 for the later path types [verified: order of the tests]. Bits 0x01, 0x02 and 0x400 are set only in later passes, 0x200 in 0x64A950, also later [verified: disassembly for 0x01 and 0x400; others inferred].
  What can be lost is 0x40 (set by 0x643210, read later by 0x64D5B0, both only with option 0x800) and 0x800 (boat, 0x8000) on a route that has such an option together with 0x1000000. Whether a route has both is open; player effect unknown [inferred].
  A 0x80 run from node 0 is left alone on purpose: only a 0x100 run is started at node 0 (0x64977C) [verified: disassembly; the intent is inferred].

## Batches
12 batches of 25 (the last one has 25). The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==16' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 16-1, folder `l16g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l16g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l16g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l16g1/prop0.txt > l16g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l16g1/prop0.txt l16g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l16g1/blind/out0.txt`.
7. Check `sha256sum -c l16g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l16g1/approved.txt`, one per line, then run `python addlane.py 16 l16g1`. Run it twice: the second run must change nothing.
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
