# Function names, lane 31: finished parts and EA bug notes

## Part 31-1a, judged (2026-12-25)
Approved: 0x594AB0, 0x59CD10, 0x59CDF0, 0x5A20A0, 0x5A22F0, 0x5A2620, 0x60E6C0. No name changed, none rejected. The blind reader (`ts3-lean`, input file only) described the same action for these 7; it had no area words. The frozen sha (starts 1b383f573a01) was right before judging. After that four texts changed; the frozen text is `l31g1/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`:
- 0x594AB0: the list holds world folders [verified: 0x595C70 adds an entry to the list at 0x4BC, 0x596450 calls it at 0x56C with GameData/Shared/NonPackaged/Worlds of a product; 0xEC38E0 lists *.world in the folder, 0xAABA40 adds the ending world]. That the dword of the entry is the product number stays [inferred].
- 0x5A2620: the draft was wrong about saved games. Its caller 0xAAD5B0 looks for the file in the world folders with 0xAAB790; it serves UIManager_GetWorldNameMetadataImpl and the search over *.world files in 0xAAFDA0 [verified].
- 0x5A22F0: "or a save" taken out, no evidence.
- 0x60E6C0: 0x611080 and 0x610AB0 copy 14 dwords from 0x14C to 0x184 [verified]. That these are the present parameters, and so the refresh rate, stays [inferred].

0x594680 was open after the first reading; approved in 31-1b, see there.

## Part 31-1b and the second try of 0x594680, judged (2026-12-25)
Approved: 0x60E900, 0x60F8B0, 0x60FA10, 0x60FA70, 0x60FC30, 0x60FE50 (`l31g2`) and 0x594680 (`l31g1r`). No name changed, none rejected. Two fresh blind readers (`ts3-lean`, input file only, neutral brief) described the same action for all 7: high for 0x60E900, 0x60FA10 and 0x60FA70, medium for the rest. Both frozen sha were right before the judging.
- 0x594680: with the four helpers in its input the reader found the walk up the folders by itself, so the action agrees. That the folder is the Mods folder was not in the input; it rests on 0x597604. The brief did not say that it was a second try.
- 0x60FE50: argument order checked at the callers 0x691958 (4N, N, 7), 0x69C7B5 (6, 2, 3), 0x69CB48 and 0xB6390E [verified]: declaration, primitive type, primitive count, vertex count. 0x60FF40 draws type 7 as two indexed triangles for each primitive and moves the offset at 0x78 on [verified], so "quads" is no longer inferred. 0x619E80 turns flags 1 and 2 into 0x2000 and 0x1000 [verified]. One text changed for this, not read blind; the frozen text is `l31g2/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`.
- 0x60F8B0: 0.99609375 and 49152.0 read from the exe [verified]; the result is the value times 255. The tables of 0x60F8B0 and 0x60FA10 hold what the draft says [verified].
- 0x60FC30: 0x60EAD0 skips the bits set at 0x7D4 and 0x87C [verified]. 0x60E990 is still not read.
- State numbers as those of Direct3D 9 stay [inferred].

**Undo stack question (0x60E900, 0x60E860): not confirmed as an EA bug.**
- The code does set the "saved" bit when there is no room, so the old value would be lost [verified]. 0x60EC50 (push) also does nothing with less than 25 free places, and 0x60FCE0 (pop) would then take back the level before it [verified].
- The stack has 0x400 places (0x610F4A, allocated in 0x611080) [verified]. A level takes 24 places plus 2 for each state changed for the first time [verified].
- The callers of 0x60E860 pass 25 different state numbers, those of 0x60E900 6 types for at most 16 samplers [verified: `t/st61.py`]. So a level takes at most 24 + 2 * (25 + 96) = 266 places, and it needs at least 4 nested levels that change nearly everything. One to three levels cannot fill it.
- Push and pop are paired in number in every function that uses them, or have one pop for each exit; the UI pair is split over 0x723DF0 and 0x724810 [verified: counts, `t/st62.py`; the exits were read only in 0x68FD80].
- So overflow in play is very unlikely [inferred]. The deepest nesting was not measured.
- `ix.py c` lists at most 25 callers: use `t/st62.py` as the pattern for a full count.

Possible EA bugs: none confirmed in 31-1a and 31-1b.
Use [inferred]: world list and world loading 0x594AB0, 0x5A20A0, 0x5A22F0, 0x5A2620; save messages 0x59CD10; mods 0x594680; render state cost 0x60E900, 0x60FC30, 0x60FE50.

## Parts 31-1c and 31-1d, judged (2026-12-25)
Approved, all 11: 0x617580, 0x617650, 0x617BB0, 0x618EB0, 0x618FB0, 0x619070, 0x6192E0, 0x6194E0 (`l31g3`), 0x619A00, 0x619D00, 0x619D50 (`l31g4`). Two names changed, none rejected. Two fresh blind readers (`ts3-lean`, input file only, neutral brief) described the same action for all 11, each with high confidence, apart from the two points below. Both frozen sha were right before the judging (starts e2ed665346ee and 04e179176938). The frozen texts are `prop0-frozen.txt` in each folder, so `prop0.sha` fits those files and no longer `prop0.txt`; the changes are in `t/judge34.py` and were not read blind.
- 0x617580 is now RenderSystem_SetTextureEntry and 0x617650 RenderSystem_SetRTTEntry (drafts: RenderTargetTable_SetSurface and _SetTexture). It is the same table: with a null object they call the shared RenderSystem_EraseTextureEntry (0x617440) and RenderSystem_EraseRTTEntry (0x6174A0) on the same object and key [verified]. The float at 0x107A538 is 1.0 [verified]; that 0, 0, 1, 1 are texture coordinates stays [inferred].
- 0x617BB0: the list at 0xD8 is no longer inferred. 0x610370 links the object in there; 0x610AB0 calls slot 0x14 of each object in it before device slot 0x40 and slot 0x10 after it [verified]. That slot 0x40 is Reset comes from the slot number.
- 0x618EB0: the reader took field 0xC of the record for the height. It is the flags, as drafted [verified: 0x618F81 pops a register before the read at 0x618F86; the listing hides pops].
- 0x619D50: the draft was wrong. The fields 4 and 8 of the removed hook are not cleared [verified: disassembly]. Harmless, 0x799DC0 frees the hook right after.
- 0x619A00: "light map" is weaker now: the textures belong to the lighting solver (0x69FA40 is called by LightingSolver_RunSteps) [verified]; that they are light maps stays [inferred].
- 0x618EB0: that the textures of 0x9D9BC0 are the planes of a video frame rests on ~VideoRenderableOps_SetVtable (0x9D9C70) and the half size after the first [inferred].

EA bug candidates:
- **0x619070 and 0x60D290, volume textures with mip levels: confirmed in the code, effect inferred.** 0x619070 locks a box with the width and height of level 0 at every level (0x6190A6 to 0x6190C9, no shift), while the size it stores is shifted [verified]. Second fault, in the caller: the slice loop of 0x60D290 runs to the depth of level 0 ([ebp-54], compare at 0x60D5F6) at every level, although the depth of the level is worked out at 0x60D538 ([ebp-70]) and used for the size [verified]. So at level 1 and up it also asks for slices that do not exist and reads on past the data of the level. A null pointer gives up the whole texture at 0x60D6AA [verified]. Direct3D 9 should refuse such a box, so a volume DDS with mip levels that needs a pixel conversion would not load [inferred]. Only the conversion path does this; the other path uses 0x6193B0. Whether the game has such a file is not known.
- **0x619A00, size shifted twice: confirmed, no effect today.** The width and height it passes come from the record of 0x618DF0 and are already those of the level; 0x6191D0 shifts them by the level again and takes the smaller size [verified]. Above level 0 it would copy too small a part. The only caller 0x6A8FD0 passes level 0 [verified].
- **0x6194E0 and 0x6194B0, result not checked: confirmed, no failing case known.** The surface pointer comes back in the stack slot of the level argument, and the result is not looked at; if the call fails and leaves the slot alone, 0x617A70 uses the level number as a pointer and crashes [verified; that Direct3D leaves the slot alone is inferred]. Four of the five callers of 0x6194E0 pass level 0, so that would be a read through null; 0x610660 passes its own argument.

Use [inferred]: crash after a lost device 0x617BB0; render targets and memory 0x617580, 0x617650; texture loading 0x619070, 0x6192E0; lighting cost 0x619A00.

For the merge: "TextureEntry" is a poor word for the first map, which holds surfaces (surface at 0x24), while the second holds textures (texture at 0x30) [verified]. If 0x617440 and 0x6174A0 are ever renamed, rename 0x617580 and 0x617650 with them.

## Parts 31-2a and 31-2d, judged (2026-12-25)
Approved, all 10: 0x619FD0, 0x61A300, 0x61A380, 0x61A530, 0x61A580, 0x61A600, 0x61A820 (`l31g5`), 0x625480, 0x625560, 0x625600 (`l31g8`). No name changed, none rejected. Both frozen sha were right before the judging (starts e16da41374e5 and 71e984a8a258). Three fresh blind readers (`ts3-lean`, neutral brief; the input of 31-2a was split in two so that nobody had more than 5 rows) described the same action for all 10: high for 9, low for 0x61A380, whose steps agree but whose class cannot be seen in the input.
- The class of 0x61A380 rests on 0x61A1C0 (device slot 0x68, number only) and on the name of 0x61A410 [inferred].
- Two texts changed, not read blind: `t/judge58.py`; the frozen texts are `prop0-frozen.txt` in each folder, so `prop0.sha` fits those files.
- 0x61A600: only the third argument is unused; the fourth goes on to 0x61A530, which does not use it [verified].
- 0x625560: type 0 is a leaf [verified: 0x667B10, called by LotQuadTree_CreateLeaf, clears the type bits] and type 1 an inner node [verified: 0x628B70].
- 0x61A820: 0x4E09B0 does decide about growing: it compares count + 1 with the limit at 8 of the policy and returns a flag and the new bucket number [verified: whole body].
- 0x625480: 0x621110 and 0x832890 store the mask in bits 24 to 27 of 0x4C; all four callers pass 0 as the last argument [verified: call sites].
- 0x625600: "portal" and "room" stay [inferred].

EA bug candidates, both read again in the code, none seen to happen:
- **0x625600, result not checked:** it can return null, and all three calls in Routing_PlanPath (0x64034D, 0x640515, 0x640997) read 0x34 of the result at once [verified]. A bad or old portal id would crash there with a read at 0x34. That such an id can get there is not shown.
- **0x5D3A7D, result not checked:** 0x61A9B0 returns false and leaves the pointer at 0x11CE620 alone when the allocation or 0x61A010 fails; 0x5D3A00 then reads through that pointer, which it set to null before [verified]. Needs a failed allocation or a refused vertex declaration, so unlikely [inferred].

Use [inferred]: 0x625480, 0x625600 routing and portals; 0x625560 routing memory; 0x61A300 to 0x61A820 renderer, one vertex declaration for each layout.

## Part 31-2c, judged (2026-12-25)
Approved, all 8: 0x624900, 0x624990, 0x624B20, 0x624B60 (`l31g7`), 0x624680, 0x624880, 0x624D20, 0x624FA0 (`l31g7b`). No name changed, none rejected. Both frozen sha were right before the judging (starts d3ac39a4cade and c4b90c2d320d). Two fresh blind readers (`ts3-lean`, neutral brief, 4 rows each) described the same action for all 8: high for 0x624900, 0x624990, 0x624B60 and 0x624D20, medium for the others.
- The jump table at 0x624730 was added to the blind input of `l31g7b` as raw values, checked in the exe.
- 0x624680, text corrected after the freeze (`prop0-frozen.txt` fits `prop0.sha`): the key is x * 0x10000 or y, not x * 0x400; the shift is `c1 e0 10` [verified: bytes]. The shift counts in the listings are hex.
- 0x624680: all six callers look the key up in the hash map at 0x140 of the lot [verified: the two open ones, 0x63A66F and 0x63C314, read now].
- 0x624880: that the class is age, gender and species stays [inferred].
- 0x624FA0: the word PortalVariation comes from the caller 0x637C30, reached from the managed call AddPortalLocationVariation 0x74D3F0 (docs/101). What the four points stand for is not known.
- 0x624B20 is shared by the A* and the portal open list [verified: 0x61BC90 and 0x626A50 have the same steps].
- 0x624990 and 0x624900: that the float is a path cost stays [inferred].

Use [inferred]: all routing; 0x624900, 0x624990, 0x624B20 and 0x624B60 are the inner steps of the portal search. No EA bug candidate.

## Part 31-2b, first five rows, judged (2026-12-25)
Approved, all 5, no name or text changed. The frozen sha was right before the judging. A fresh blind reader (`ts3-lean`, neutral brief) described the same action for all 5: medium for 0x61EE90, high for the others. The judge read all five bodies again without a difference.
- The blind reader saw a possible leak in 0x61EE90 (four dwords set to 0 without a free). Not a bug candidate: see the first weak point below.

Use [inferred]: routing data in memory and its load; no crash or stutter lead.

Notes of the drafter:
`l31g6`: 0x61EDC0, 0x61EE90, 0x61F120, 0x61F1F0, 0x622200. sha256 of `prop0.txt`: 78548fe7b8fbb1cc4a6e1e6bb8dffc91ecb298da24444ff82be26f5c08180aac.

Weak points:
- 0x61EE90: "passability" rests on the string PathPlan/PassabilityMap in the caller of the resize, 0x61F5C0, which works on the same object, 0x7A0 of the water grid [verified: 0x672AC2 and 0x671FF0]. The four dwords set to 0 are those of the object itself, not of the second vector, so nothing leaks there [verified].
- 0x61EDC0: the elements are bytes (no scaling of the size); the first argument is the size, the second the pointer to the allocator word [verified: saved registers counted, call in 0xC42D90].
- 0x61F120 does the same as 0xC42D90 (EastlVectorU8_CopyCtor), with memmove; the name ByteMap follows 0x61F550 and 0x61F330, which are named that way already.
- 0x622200: -1 as a count is not used by its only caller, 0x622ED4.
- Names searched for on the local and fetched `fn-names` refs only: all five are free.

No EA bug candidate in these 5.

## Batch 3, second five rows, judged (2026-12-25)
Approved, all 5 (`l31b3b`: 0x626760, 0x6267B0, 0x626A50, 0x626C80, 0x626EC0); no name changed, two purpose texts made more exact. The frozen sha256 (fade01ef06cf8315...) was right before the judging. The blind reader described the same actions: high for 0x626760, 0x6267B0 and 0x626C80, medium for the other two. The judge read the five bodies again. After a fresh fetch no other `fn-names` ref has these addresses or names [verified: `t/ov.py`, `t/clash31.py`].

The weak points of the drafter, all checked in the disassembly:
- 0x626760: the key is 64 bits [verified]: 0x6643E0 compares two dwords of the node with the key. 0x62D9F0 looks up the complement of the two dwords it got; the purpose text now says so.
- 0x626A50: the float at 8 is a cost [verified]: 0x63E340 stores the cost so far plus the distance from 0x6274D0 there. A node that was taken out has bucket index -1, which 0x626A50 does not test; 0x63E340 skips such nodes before the call, so this is no bug on that path [verified]. The path through 0x63EC40 was not read for this.
- 0x626C80: slots 0x90 and 0x94 add and release a reference [verified]: in the vtable 0xFEB720 they are 0x915880 and 0x915890.
- 0x626EC0: 0x6583E0 gives the object to 0x67B130 and frees it with 0x799330, 0x832890 gives it to 0x67B990 [verified]. The class name itself still rests on the allocation tag [inferred].
- The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 2754a81713043292053349a2883eae88327044c6687379b598b3b6207963cd57.

Use [inferred]: portal search and load of the footprints of a lot; no crash, stutter or memory lead.

Notes for `l31b3c` [verified in the listings unless marked]:
- 0x6271A0: the first stack argument is not used. It walks the path nodes behind the field at 0xBC and adds entries with 0x64E7E0 to the obstacle info in the second argument, until that has 10 entries (0x64E550). docs/94 (I-94-90) describes the 40-byte entry. All five calls are in 0x63F6E0; which cells and footprints are skipped is not written out yet.
- 0x6274D0: distance between the points of two portal keys (0x626540 twice); the height difference counts 9 times in the square (0xFBBFF0 = 9.0).
- 0x628690: allocates room for n dwords and copies a range into it; both callers are growth code of dword vectors.
- 0x628840: releases the object at 8 of a node and puts the node on a free list, with trace events 0x2B and 0x2D; both callers are in 0x6659D0.
- 0x628C00: looks up a number in the table at 0x88 of the object in ecx, 0 gives null; three calls in the load code of the lot graph. The code pointer at 0x46438C is a false match inside an instruction.

More for the drafter of `l31b3c` (2026-12-25, from the disassembly; all five addresses are free after a fresh fetch):
- 0x6271A0: ecx is the lot planner, 0xBC is its cAStarSearch (docs/94), ret 8, only the second argument is used. For each path cell it takes the object from 0x72C920 and skips it when it is the same as for the cell before. It adds a footprint when its kind (virtual slot 8, called with 0 and the byte at 0x10 of the entry) is 2 or more and not 0xD, and the bit from the table at 0xFEB3C0 is set in the 8 byte mask of the entry. Correction: the index of that table is not an agent or cell type (that was inferred, and wrong) but the shape of the sub-cell, byte 0x1C of the quadtree position, 0 to 84 (docs/98, 3.2); the table is the same as the one at 0xFEDE48 in all 85 values [verified: file read]. The record gets the footprint type (slot 0xC), the owner id (slot 0x7C), the 64-bit value at 0xC (slot 0x80), the two floats at 0x28 and 0x2C of the cell, and the low 4 bits of its byte 0x32 minus 4 [verified]. The limit of 10 is tested once per cell, so one cell can go past it [verified]; the info holds a growing vector (0x64E640), so this is no overflow.
- 0x6274D0: thiscall (agent data holder with the pointer at 0x40, lot graph, key, key), ret 0x10; `this` goes on to 0x626540 [verified].
- 0x628690: thiscall (count, first, last), ret 0xC, allocator word at 0xC; count 0 gives null [verified]. 0x4AB140 does the same for 8-byte elements and is named `Vector8_AllocateAndCopy`.
- 0x628840: same code as 0x6281A0 (`FootprintMap_FreeNode`), except that the object at 8 is released through virtual slot 4. The codes 0x2B and 0x2D are the characters + and - of the trace line [verified: format text in 0x931210].
- 0x628C00: correction: the object in ecx is not a load context of the file but the lot planner, `this` of 0x63C8E0, passed on by 0x6236D0 [verified]. 0x62C670 makes and frees the table at 0x88. The table holds the portals of the file by their number: 0x62C670 allocates it with the tag Routing/PathPlanner/PortalLoadMap, and 0x62C920 fills it with new objects tagged Routing/Portal [verified]. 0x62F8A0 does not use it: its 0x84 and 0x88 are fields of a lot table entry [verified].

No new EA bug candidate in the rows of `l31b3b` and `l31b3c`.

## Batch 3, third five rows, judged (2026-12-25)
Approved, all 5 (`l31b3c`); no name changed, one purpose text changed. The frozen sha256 was right before the judging. The blind reader described the same actions: high for 0x628690 and 0x628C00, medium for the other three. The judge read the five bodies. No other `fn-names` ref has these addresses or names after a fetch [verified: `t/ov.py`, `t/clash31.py`].
- 0x6271A0: the reader took the first argument for the output object. It is the second, as drafted: the hidden pushes were counted, [esp+34] and [esp+50] are the same argument [verified]. The path is the found one: 0x61DD40 (`~AStarSearch_ExtractPath`) fills the vector at 0x14 of the search [verified].
- 0x6274D0: argument order and the constant 9.0 read from the exe [verified].
- 0x628840: the object at 8 is the quadtree. 0x666A40 compares it with its own `this`, gives the two dwords at 0 to 0x666750 (`~LotQuadTree_ApplyRemove`) and then erases the node, so the map holds footprint removals that were put off [verified]. The purpose text now says so; it was not read blind. The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 05108217348688efe5d59c9ad324d52e4362206e7376e1ca6c1024b785e1d7f9.
- 0x628C00: 0x62C920 looks up the table at 0x88 and inserts into it [verified].
- For the merge: `LotQuadTreeMap_EraseNode` (0x665950) and `LotQuadTreeMap_EraseOneRefNode` (0x6659D0) work on two different maps, at 0x30 (footprints to add) and 0x3C (footprints to remove) of the object at 0x20 of the quadtree [verified: 0x666A40]. The names hide that.

Use [inferred]: path planning in a lot and load of its portals; no crash, stutter or memory lead. No EA bug candidate.

## Batch 3, fourth five rows, judged (2026-12-25)
Approved, all 5 (`l31b3d`: 0x628C50, 0x628CA0, 0x629090, 0x629640, 0x629830); no name or text changed, none rejected. The frozen sha256 was right before the judging. The blind reader described the same actions: high for 0x628CA0 and 0x629090, medium for the other three. The judge read the five bodies.
- 0x628C50 and 0x628CA0: 0x62C670 stores the table with the tag Routing/PathPlanner/FootprintLoadMap at 0x98 [verified].
- 0x629640 and 0x629830: 0x62E290 calls 0x629640 for the map at 0x3C and 0x62A1B0 for the map at 0x30; 0x666A40 applies removals from 0x3C and additions from 0x30 [verified]. The names go with `LotQuadTreeMap_FreeNode` (0x628840, map of removals).

**The EA bug candidate below (more than 10 extension footprints) is disproved for the callers found.**
- The room is exactly enough: 0x628CA0 stores 10 pairs and refuses the 11th; 0x807400 makes one extension for each different 64-bit id [verified].
- Calls of slot 0x50 on footprints: 0x80E200 (nine calls, nine different ids), and 0x80EF50, 0x80B909 and 0x80CA7E (the id with all bits set, the same in all three) [verified]. That is 10 ids at most.
- The search (`t/slot50.py`) covered every function of the list for a call through slot 0x50 with a float as the first argument. That no other form of the call exists is [inferred].
- The load 0x8077A0 empties the list first, and pairs of kind 2 go to the entry of the extension, not of the parent [verified].
- If the routing load of a lot fails for another reason: 0xACF170 (`~Lot_FinishLoad`) does not test the answer of 0xAB4920 and goes on with the architecture and the objects [verified: 0xACF22C]. So the lot is not refused and the save is not lost at this point; that the routing data is then built again is [inferred].

## Batch 3, fourth five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged above. `l31b3d`: 0x628C50, 0x628CA0, 0x629090, 0x629640, 0x629830. sha256 of `prop0.txt`: 73fcc99e7d27c9681b480e65dd1d8a979fc5df64bdcfd137d261c8c2dbe5edf8. The blind input is `blindread/r5/in0.txt`, the answer `blindread/r5/out0.txt`, copied to `l31b3d/blind/out0.txt`. The drafter did not compare the answer with the draft.

| Address | Proposed name |
|---|---|
| 0x628C50 | LotRouting_FindLoadedFootprint |
| 0x628CA0 | LotRouting_AddFootprintLoadLink |
| 0x629090 | VectorFloat2_EraseRange |
| 0x629640 | LotQuadTreeMap_FreeNodes |
| 0x629830 | LotQuadTreeAddMap_FreeNode |

The open point is closed: **0x62CB20 walks the pairs** [verified: disassembly]. It is called only by 0x63C8E0 and makes the footprints of the lot file by type. When all are read, its last loop (from 0x62CF8F) goes through the entries of the table at 0x98 and through the pairs of each entry, and calls slot 0xA4 of the footprint with (lot planner, kind, other number) for the kinds 1 and 2. Other kinds are passed over. If a call returns false, the whole load returns false.
- Kind 1, 0x807990: finds the extension footprint, adds it with a reference to the list at 0x24 of the parent (0x8073A0), and gives it the cost at 0x30 of the parent when that is above the constant at 0xF98964.
- Kind 2, 0x806ED0: stores the parent at 0xC of the extension footprint, without a reference. docs/94 (cause 2) describes both.

Weak points for the judge:
- 0x628CA0: an entry has 0x60 bytes, pairs from 0xC to 0x5B, the next pointer at 0x5C, so 10 is the room there is [verified]. A load of a file of a version below 5 stores one pair of kind 1 at most [verified: 0x8077A0].
- 0x629090: only four of the twelve calling functions were read (one call in each); the statement about their use covers those.
- 0x629640 and 0x629830: the two maps are told apart in 0x666A40 [verified: removals at 0x3C with the quadtree at 8, additions at 0x30 with the footprint at 8 and the quadtree at 0xC]. `LotQuadTreeMap_EraseNode` (0x665950) belongs to the map of additions, so its name does not fit `LotQuadTreeAddMap_FreeNode` well: a point for the merge.
- Addresses and names are free on the fetched refs [verified: `t/ov.py`; names searched in the new `other.csv`]. `t/clash31.py` reads the csv only, so run it again after `addlane.py`.

**EA bug candidate, disproved by the judge (see above): more than 10 extension footprints on one footprint, save and load do not agree.** The save code 0x807680 writes the number of extension footprints and all their numbers without a limit; the load code 0x8077A0 stores each with 0x628CA0, which returns false at the 11th; then 0x8077A0, 0x62CB20 and 0x63C8E0 return false, and 0x63C620 marks the load as failed and, when the lot was not in the lot table before the load, throws its graph away with 0x62E420 (`~LotGraph_Reset`) [verified: disassembly]. 0x807400 (`Routing_FootprintBaseImp::vfunc20`) adds a new extension for each new 64-bit id without a limit [verified]. That a footprint really gets more than 10 in play, and that the lot is then built again at a time cost, is [inferred]; the callers of slot 0x50 and the reaction of 0xAB4920 (`Lot_LoadRoutingData`) were not read.

Use [inferred]: load of the routing data of a lot, and its teardown; no lead for slow loads or crashes.

## Batch 4, second five rows, judged (2026-12-25)
Approved, all 5 (`l31b4b`: 0x62C670, 0x62E290, 0x62E550, 0x62F070, 0x62FB90); no name changed, none rejected, two texts completed. The frozen sha256 was right before the judging. The blind reader described the same actions: high for 0x62C670, 0x62E550 and 0x62F070, medium for the other two. The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 197b21349889ab36eaf70b7841cc5b58ec215e5229c199682fb5c460c8442b2a. No other `fn-names` ref has these addresses or names after a fetch [verified: `t/clash31.py`].
- 0x62E290: 0x62D710 gives the maps at 0x24, 0x30 and 0x3C the tags FootprintKeyMap, FootprintAddDataMap and FootprintRemoveDataMap, so "removes" is now [verified].
- 0x62FB90: 0x63C5B0 is the counterpart; it lowers 0xC8 and calls 0x63AF30 (apply the waiting object changes) when it reaches 0 [verified]. 0x631BF0 (LotRouting_PinLotQuadTrees, not our lane) is the constructor of a guard: it stores the planner and the lot id and calls 0x62FB90. The two names are close; the merge may rename 0x631BF0.
- 0x62F070: 0xAB2F00 builds its matrix from 0xAB2D30, the inverse of the lot transform from 0xAB2C50, so world to lot holds [verified again].

EA bug in 0x62C370, second independent reading: it holds [verified: disassembly; effect in the game inferred].
- One polygon, the third argument, is used in both ways: its bounds are rounded and go to 0xC43270 as lot tiles, and it is compared by 0x7CE8A0 with walls whose corners are x * row 0 + z * row 2 of the lot-to-world matrix. The lot position is never added. So the function contradicts itself for every angle but 0, whatever place the caller means. 0x634930 gives the same polygon to the quadtree of the lot, which is in lot places too.
- 90, 180 and 270 degrees: every turned wall lands at a negative x, a negative z or both, outside the lot. Real walls are missed; only walls along a lot edge or at the corner 0,0 can still touch a footprint, and then mostly the wrong one.
- Free angles: a wall is moved by 2 * r * sin(angle / 2), r being its distance from the corner 0,0. Small angles close to that corner can still match; the rest is missed or matches a wrong place.

## Batch 5, ninth and tenth row, notes of the drafter (2026-12-25)
Judged since, see the section "ninth and tenth row, judged"; it corrects the effect of the first and third bug candidate below. Drafted in `l31b5e`, frozen sha256 694f442381a982e2bd06fb35062268ca69d7ba7d0b973fb4f748c4d64f6a6e48. No other lane has them and neither name is in use [verified: `t/ov.py`, no new fetch].

| Address | Proposed name |
|---|---|
| 0x649890 | RoutingNodes_AddOceanPortals |
| 0x64A950 | RoutingNodes_MarkFrozenPondCrossings |

Evidence: the only outside caller of both is 0x64E380 (0x64E4C0 with option 0x1000000, 0x64E4D8 with option 0x8000000); 0x649890 also calls itself at 0x64A36D [verified]. The id at 0x988 of the routing world is written only by 0x829520, the call behind SetOceanPortalOwner, which Ocean.cs:527 uses [verified]. 0.595 and 0.888 are kAdultStand2SwimForwardDistanceTraveled and kAdultSwim2StandForwardDistanceTraveled (Ocean.cs:724 and :740) [verified]. 0x81B2A0 fills the tuning object (0x81B5D6 to 0x81B632) with other values for other Sims [verified: both defaults and other constants there; which Sim gets which was not read].

What the judge should check first:
- 0x649890: nodes not farther than D1 from the anchor are left out (0x649A1A jumps past the append); the insert before the entry (index = size - 2, 0x64E7C0) and its direction; which node gets type 0 after the erase (0x649FB4 to 0x64A01A); the end case at 0x64A398.
- 0x64A950: in front of the first node behind the strip, the new node copies the node before it from the OLD vector (pointer kept at 0x3C), so it has no pond flag (0x64B286 to 0x64B36C); 0x641450 adds 0x200 only to the copy, not to the old vector.
- Both: the order of the pushes for 0xC6A540 and 0xC60E70.

EA bug candidates, read once in the code, none seen in the game:
- **0x64A950, node on the ice without a pond flag:** the node at 0.5 m inside the edge has neither 0x200 nor 0x400 when a route goes onto the ice [verified: code]; on the way off the ice the same node gets 0x400. 0x64C7C0 takes the height for nodes with 0x600 from 0xC6A540 and for others mostly from 0xC6A250 [verified]. If the second one gives the pond bed, a Sim that walks onto a frozen pond dips a little half a metre from the edge [inferred; what 0xC6A250 gives over ice was not read].
- **0x649890, no way out of deep water:** the node that gets the exit in front of it is not tested for a change after it, and changes among the left out nodes are lost [verified: code]. 0x6495E0 removes only deep runs up to 1.0 m. So on a short swim, or a longer one for a Sim with a large D1, the change from swimming to wading can stay without portals [inferred].
- **0x649890, portal broken by the next one:** on the way out the walk back can go past the exit of the pair before, or stop at it and make it type 0, so an entry stays without its exit or the pair is lost [verified: no test of the type; that it happens needs a swim of about 1 to 2 m, inferred].
- **0x649890, end of the path:** when the last two nodes are at the same place, the direction comes from a reciprocal root of 0 and the last two places are not numbers [verified: no test; whether it happens inferred]. The new end lies up to D1 + 0.25 behind the anchor, without a test for obstacles [verified].

Not checked: 0xC6A250 over ice, the splitter with such pairs, other hooks, the EA exe 1.69, any effect in the game.

## Batch 5, seventh and eighth row, judged (2026-12-25)
Approved: 0x647EB0 and 0x648BE0 (`l31b5d`); no name changed, none rejected, both texts corrected (`t/judge5d.py`, not read blind). The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 92d187320afadcb83808d07605b217c65979a9178d8b57a8339ef147e457cfaa. The judge read both bodies. The blind reader (medium for both) described the same actions; its input had neither the constants nor the jump table.
- 0x647EB0, the draft was wrong about the types: the byte table at 0x648BD4 is 0, 0, 1, 0, 1, 1, 1 for types 1 to 7, not 0, 1, 0, 0, 1, 1, 1. So types 1, 2 and 4 get no samples, and the samples of types 3, 5, 6 and 7 get type 0 [verified: bytes read from the exe]. It fits docs/99: type 2 is a portal entry, type 3 a portal exit.
- 0x648BE0: option 0x10000000 sets the state before the first node to 0x100; it only reaches the last argument of 0x6415F0 there [verified]. 0xC6A540 takes the higher of ground and water [verified], so its use at the last dry place is right.
- The other points of the drafter hold [verified]: stack slots, 0x13 set anew for each node, results of 0x641CC0 (last place with the old answer, first place with another one), first new node of the two steps gets its bits by assignment.
- That flag 0x40 means "without the stroller" stays [inferred].

EA bug candidates, none seen in the game:
- **0x647EB0, samples copied from the wrong node: EA bug, verified in the code; effect inferred.** The slot 0x1DC is filled only before the loop; 0x6487E3 to 0x64891B sets x, y, z and the flag, nothing else. For i = 0 only the type is wrong. For the first node after a type 1 node (docs/99: car or boat part) the level, type and leg class are those of the start. It needs a stroller route that does not begin with the stroller, has such a part, and goes on in a lot leg or in water. Player effect [inferred, rare]: when the start is on another floor, a few nodes in the first 0.5 to 2.5 units after that part have the wrong level, so the Sim may stand at a wrong height for a moment or fail the route.
- **0x647EB0, samples past the end of the segment: new, EA bug, verified in the code; effect inferred.** In the walk back before a type 2 node the loop takes up to 1.25 / step + 1 samples and stops only when the rest of the segment is not above 0.0 (0x64855B, constant at 0xF98964); it does not compare the rest with the step. So when the segment is longer than 0.5 but shorter than all samples together, the last sample lies up to one step (0.2 to 0.5) behind the node before, and the path goes forward, back and forward again. That last sample is also marked 0x40 unless it is the last planned one [verified]. It needs option 0x800, a node with leg class not 0 and no water in front of a portal entry. Lot legs normally have class 0, so this is rare [inferred]. Player effect [inferred]: a short step back just before a door or stairs on a stroller route. Whether a later pass removes it was not read.
- **0x647EB0, empty path: verified in the code, not shown to happen.** With no nodes the count is -1 and the loop runs. 0x64E380 has no test for an empty path before the call, and 0x644FD0, which runs first, has the same open question.

No confirmed bug in 0x648BE0. Open question, not a finding: it leaves out only type 0xD, so a change of water depth between a portal entry (2) and its exit (3) gives copies of both nodes, types included [verified: code]. Whether that can happen and what the later passes do with it was not read.

Not checked: other hooks, the EA exe 1.69, any effect in the game. No fix built.

## Batch 5, seventh and eighth row, notes of the drafter (2026-12-25)
Drafted and frozen; judged in the section above. `l31b5d`, sha256 of `prop0.txt`: ced201786c7f3ba8181b902741a3e512ba07d6ee5fbb711ea49a81afc54f0406. The blind input is `blindread/r15/in0.txt`, the answer goes to `blindread/r15/out0.txt`; if that file is missing, give the same input to a new blind reader. The drafter did not read the answer. Two rows and not three: the context limit was reached.

| Address | Proposed name |
|---|---|
| 0x647EB0 | RoutingNodes_SubdivideAndMarkStroller |
| 0x648BE0 | RoutingNodes_SplitAtWaterDepthChanges |

0x647EB0 is in no other lane [verified: `t/ov.py`]; that output was cut, so look at 0x648BE0 again. Neither name is in `other.csv` or on a local or fetched `fn-names` ref [verified: git grep, no new fetch].

Evidence [verified: disassembly, constants read from the exe]: the only caller of both is 0x64E380. 0x81B2A0 sets option 0x800 from bit 0x80 of the high dword of the route options, 0x1000 from 0x100 and 0x2000 from 0x200; in Route.cs these are PlanUsingStroller (line 55), ReplanUsingStroller (line 56) and BeginAsStroller (line 57). So the stroller branch of 0x647EB0 is for a route that plans with a stroller and does not begin with it. The third argument of 0x648BE0 is option bit 0x8000000, taken at 0x64E4CD in the caller.

What the judge should check first:
- 0x647EB0: the stack slots move by 0x10 after the four pushes: options 0x800 at 0x16, 0x2000 at 0x17, T at 0x40, "first node of a piece on foot" at 0x13, water at 0x14. The byte table at 0x648BD4 (types 1 to 7: 0, 1, 0, 0, 1, 1, 1) and the two jump targets 0x648B2E (no samples) and 0x6486AD (type 0).
- 0x647EB0: 0x13 is used again as the "enters" result of 0xC69790 in the water loop; it is set anew for each node.
- 0x647EB0: that flag 0x40 means "without the stroller" is [inferred], from docs/99.
- 0x648BE0: the meaning of the two results of 0x641CC0 (last place with the old answer, first place with another answer), the pushes before its two calls, and which height goes to which node. When the bits change from 0 to 0x100 the first new node gets its bits by assignment, so it loses the other flags of the node before (0x648FBF to 0x649014); in the general case they are added.
- The names behind the types 1, 2, 3 and 4 were not looked up for this part.

EA bug candidates, read once in the code, none seen in the game:
- **0x647EB0, samples copied from the wrong node.** 0x647FD0 copies the first node of the path to the stack slot 0x1DC once, before the loop. In the branch for leg class 0 or water, 0x6487E3 to 0x64891B makes the first samples, with flag 0x40, from that copy; only x, y, z and the flag are set for each sample. The branch for land in the world takes a copy of node i, and so do all later samples [verified: disassembly]. For i = 0 this is the same node, apart from the type, which stays that of node 0 and is not turned into 0. For the first node after a type 1 node it is not: the samples get the level, type and leg class of the start of the route. Player effect [inferred, rare]: a route planned with a stroller that starts on another floor and has a type 1 part in the middle gets a few nodes with the wrong level there, so the Sim could be put on the wrong height for a moment or fail that route.
- **0x647EB0, empty path.** The count is the number of nodes minus 1 and is tested only against 0 (0x647FD0 to 0x647FFA), so with no nodes the loop runs on through foreign memory and would crash [verified: code]. Whether an empty path can get here is not known; 0x644FD0 has the same open question.

No candidate in 0x648BE0.

Not checked: 0xC6A540 and 0xC60E70 beyond their names, other hooks, the EA exe 1.69.

Use [inferred]: every planned route (0x647EB0); swimming, wading and strollers. More nodes mean more work for the later passes; no crash or stutter lead beyond the candidates.

## Batch 5, sixth row, judged (2026-12-25)
Approved: 0x6462D0 (`l31b5c`), name unchanged, four places in the text made more exact (`t/judge5c.py`, not read blind). The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: c0ec8cfab75e4ca1dc026f0bbc68c5872efdfc10f4610fc94593ffab715fa3fd. The judge read the whole body. The blind reader (medium) described the same action; its name leaves out the joints between the paths. It took the result of 0xC68990 for a room; it is the lot.

The inverted test at 0x64730C was not judged again: two agents had confirmed it.

EA bug candidates, all three read again in the disassembly, none seen in the game:
- **0x647B28, node i taken out when every sample is refused: EA bug, verified in the code; effect inferred.**
  - Both refusals (0x644080 gives 0) jump to 0x647B12 and add nothing, so the last node is still node i, copied at 0x646633 to 0x646686. The byte at 0x2C is 0 then, and 0x647B2F takes that node out [verified]. For the first segment node 0 is lost and the path starts at node 1 [verified].
  - On the joint to the next path it does no harm: the node taken out is added again at 0x647B86 [verified].
  - The new segment from node i-1 to node i+1 is not tested [verified]. Player effect [inferred]: a Sim cuts that corner, possibly through an object.
  - Turning round only 0x64730C: near an obstacle the strip goes away, all samples are tested and more can be refused, so more nodes are lost there; clear segments get their strip and lose fewer [inferred, follows from the code]. Fix both together.
- **0x647B86, last node added twice when a next path exists: EA bug, verified in the code; effect inferred.**
  - The loop copies the last node when there is a next path; without one it leaves first (0x6465C0). 0x647B86 adds it always. Only the case above, all samples of the joint refused, gives it once [verified].
  - When both paths meet in that node, the only result is a segment with length 0 and direction 0 [verified].
  - A gap can occur: before 0x81C235 the last node of a sub path gets the direction and length to the first node of the next one when the byte at 0x10 of the split record is not 0, and 0x819E10 stores them [verified]. When that byte is set was not read. With a gap of the spacing or more and a kept curve, the path goes along the curve, back to the last node and then again to the next path [verified: node order]. Player effect [inferred]: a short turn back at the joint, and a path length that is too long.
- **0x646F20, tangent at a next path with one node: wrong path used, verified in the code; effect small, inferred.**
  - For the joint the test at 0x646B95 to 0x646BAB finds no node 1 in the next path, and 0x646F20 to 0x647117 asks the present path for the end facing (slots 0x140 and 0x13C) and the end point (slot 0x134), not the next path [verified].
  - Paths with one node exist: 0x762E10 (Route_InsertPortalSubPathAtIndex) builds one [verified]. Its type 0x50660D52 stops samples only for its own segments, not for the joint that leads to it [verified].
  - When the present path has no end facing and ends at the first node of the next path, the direction of the joint itself is used, which is fine. Player effect [inferred]: only the bend just before a one-node path is a little off.

Not checked: when the split record sets its byte at 0x10, which routes have such gaps in play, the EA exe 1.69, other hooks at these places, any effect in the game.

Use [inferred]: as in the notes of the drafter below. No fix built.

## Batch 5, sixth row, notes of the drafter (2026-12-25)
Drafted and frozen; judged in the section above. `l31b5c`: 0x6462D0, proposed name RoutingPathList_SmoothConnections. sha256 of `prop0.txt`: 47f9e79abc6170003a6c1443182cb9b8ca48e1165273c72135bf01a12a158860. The blind input is `blindread/r14/in0.txt`, the answer `blindread/r14/out0.txt`; if that file is missing, give the same input to a new blind reader. The drafter did not compare the answer with the draft. The address is in no other lane, and neither address nor name is on another ref [verified after a fetch: `t/ov.py`, `other.csv`].

Evidence [verified: listing, constants read from the exe]: one caller, 0x761CD9 in 0x761950 (Route_SmoothenSubPathConnections), which passes the path list at 0xE0 of the route and option mask 0. The path object is a RoutingPathImp (vtable 0x10214D8, set in 0x8204B0). Managed callers: GameObject.cs:8238 and :8427, Sim.cs:48981 and :49248, IceCreamTruck.cs:436. So it does not run for a normal planned route; that one gets 0x645310.

**EA bug, inverted strip test at 0x64730C: confirmed independently [verified: disassembly].**
- 0x6672E0 clears a byte and returns it. Only the callback 0x662D00 sets it to 1, at a cell of class 2 or more except 13, and then stops the walk. So 1 = blocked, 0 = clear.
- The only other callers are 0x63FA52 in Routing_PlanPath, where `jne` at 0x63FA59 passes over the code that takes the point, so 1 = blocked there too, and 0x645BB1 in 0x645310, which has the same wrong jump.
- 0x64730C jumps out on 0 with the width at 0x60 still 0; on 1 it stores the width and tries the next one. The other branch, two calls of 0x644080 where 1 = clear, is the right way round.
- Use of the width [verified]: at 0x6477D2 a width of 0 means no strip. Else 0x7CD750 gives the distance of the sample from the straight line, and a sample not farther than the width skips both calls of 0x644080 (0x6478D3 to 0x647999).
- The width is a half width: 0x66A760 adds it on each side of the segment [verified: code]. An obstacle within 0.125 is also within 0.25, so in practice the strip is 0 or 0.25, never 0.125; an obstacle between 0.125 and 0.25 gives no strip [inferred from the geometry]. The same holds for 0x645310.
- Player effect [inferred, not measured]: on routes with several sub paths a Sim can cut up to 0.25 into the edge of an object close to a rounded path. A clear segment costs up to two needless 0x644080 calls for each sample. Small here, because few routes use this pass; 0x645310 matters more.

**EA bug candidates, new, read once in the code, none seen to happen:**
- **An original node is taken out when all samples are refused.** 0x647B28 takes the last node out when the byte at 0x2C is 0. It is set only at 0x647C0E, when a sample after the first is added as a new node. This is meant for a straight segment with one needless sample, but when every sample was refused the last node is node i itself [verified: code]. The path then goes from node i-1 straight to node i+1 without a test, or loses its first node. 0x645310 has no such step [verified: end of its loop]. Effect [inferred]: cut corners near obstacles.
- **Consequence for a fix:** turning only the jump at 0x64730C round takes the strip away where an obstacle is near, so more samples are refused and this second fault can happen more often [inferred]. Fix both or neither at this place.
- **Last node written twice.** When a next path exists, the last node is copied in the loop, then samples towards the next path are added, then the last node is added again at 0x647B86 [verified: code]. If both paths meet in one point this only gives a segment of length 0. With a gap of the spacing or more the path would go towards the next path and back [inferred; that such a gap occurs is not shown].
- **Old lot after a skipped segment** and **original node overwritten by a later sample**: the same two faults as in 0x645310. Every skip goes to 0x647B72, past the lot update at 0x647B5C, and the test at 0x6479C2 asks only for a later sample number [verified: code].
- **Next path with one node:** the tangent at the end then uses the end facing of the present path (0x646F20), not the next node of the path after it [verified: code]; effect small [inferred].

What the judge must check first:
1. 0x64730C and the use of the width, as above.
2. The byte at 0x2C: 0x64759C, 0x647B28 to 0x647B55 and 0x647BE2 to 0x647C0E, with the hidden pushes counted.
3. The tangents, 0x646825 to 0x647117. Almost all of 0x646825 to 0x646E49 is written over at 0x646EDF or later; it counts only when the end point is the same place as node i+1. So option bits 0x2000 and 0x4000 have nearly no effect, and the only caller passes 0 anyway.
4. The loop over the paths, 0x646306 to 0x646467 and 0x647E06: slots 0x4C, 0x68 and 0xA4 are the present, next and previous list node; 0x5C and 0x30 the previous and next path.
5. 0x6413A0 gives false when both ends are on no lot, so there is no strip in open ground [verified].

Not checked: the names behind the path type hashes, 0x643E60 and the width it uses, 0x658A00, other hooks at the two jumps, the EA exe 1.69, any effect in the game.

Use [inferred]: routes put together by scripts (runs round an object, runs along path points, ice cream truck); clipping, cut corners.

## Batch 5, fifth row, judged (2026-12-25)
Approved: 0x645310 (`l31b5b`), name unchanged, two places in the text corrected (`t/judge5b.py`, not read blind). The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: dadf45c0b97b751c08ddb13f9de6d10fcdcad318cdc945b0440b3a9329d7cb7f. The judge read the whole body. The blind reader (high) described the same action; it did not know what 0x6672E0 returns.

**EA bug, new: the strip test inside one lot is the wrong way round [verified: disassembly].**
- 0x6672E0 clears its result and lets 0x662D00 set it to 1 at the first cell of class 2 or more, except 13. The walkable classes are 0, 1 and 13 (0x620CA0). So 1 means blocked. Routing_PlanPath uses it that way (0x63FA59).
- 0x645BB8 leaves the loop on 0 (clear) with the strip still 0, and on 1 (blocked) stores the width and tries the next one. The other branch, with 0x6443A0 (1 = clear), is right.
- A clear segment gets no strip, so each sample needs its own tests, up to two calls of 0x644080. A segment with an obstacle within 0.125 or 0.25 gets that width as its strip, and samples inside it are kept without a test.
- Player effect [inferred]: Sims can cut through the edge of an object by up to 0.25 where a rounded path runs close to it, and planning inside lots does extra work (part of the 1358 ms of docs/676). Not measured, not seen in the game.
- The same call and the same jump are at 0x64730C in 0x6462D0 [verified: that loop only; the use of the width at 0x60 there is not read].
- Possible fix, not built: `je` to `jne` at both places (0F 84 to 0F 85). Not checked: other hooks there, the EA exe 1.69.

The three questions:
- **Old lot after a skipped segment: EA bug, confirmed in the code [verified]; effect small [inferred].** Only the next segment that is not skipped is affected. Its spacing, level check and strip use the old lot. The loop looks the lot up again at the first sample when the old lot is not the lot of node i+1 (0x645F7F), and each kept sample outside the strip is tested without the old lot. When the old lot is the lot of node i+1, nothing puts it right for that segment.
- **An original node can be overwritten: EA bug, confirmed in the code [verified]; effect rare [inferred].** It needs a refused first sample, a later one that is kept, and node i within 0.005 of the line from the node before it. Node 0 is safe (the count must be above 1), and types 1 and 2 are safe (no samples). A type 3 node is the likely case, because the curve leaves it in the direction of arrival. The place and the type are lost, the other fields are copied from node i. No failed route or crash is known from it. Who reads type 3 later was not checked.
- **Option 0x4000 without a goal direction: the difference is there [verified], but not a bug with an effect [inferred].** The end rule (0x6458E8) tests only the option and the segment, the start rule (0x645991) also the start direction. Without a goal direction the last tangent is the segment itself, so on the last segment the angle passes 90 degrees only in special cases (type 3, or a start direction on a path of one segment). On the segment before it two sharp corners are enough, and then the curve only gets a right angle there. No invalid value is read.
- 0x2000 comes from BeginAsStroller and 0x4000 from EndAsStroller [verified: 0x81BE1D and 0x81BE37 test 0x200 and 0x400 of the high dword; Route.cs]. In the managed code Stroller.cs:328 and :337 set EndAsStroller. All six calls of 0x64E380 in Routing_PlanWorldPath pass a goal record and the mask of the job unchanged at the call [verified]; whether a stroller goal always has a direction was not traced.

Use [inferred]: routing time and Sims clipping objects.

## Batch 5, fifth row, notes of the drafter (2026-12-25)
Drafted and frozen; judged in the section above. `l31b5b`: 0x645310, proposed name RoutingNodes_SmoothWithCurves. sha256 of `prop0.txt`: bb253a684b6e8e1cbad30f1f21b50b6b618796f11545e90805554352e3ca565c. The blind input is `blindread/r13/in0.txt`, the answer goes to `blindread/r13/out0.txt`; if that file is missing, give the same input to a new blind reader. The address is in no other lane and neither address nor name is on another ref [verified after a fetch: `t/ov.py`, `other.csv`, git grep over the `fn-names` refs].

Evidence [verified: listing, constants read from the exe]: the four weights at 0x645E2D to 0x645E7B are those of a cubic Hermite curve; one caller, 0x64E40A in 0x64E380, which passes the path, the start place, the goal place and the option mask. That the direction at 0xC of both places is the wanted facing, and what the option bits are called, is [inferred]. docs/99 (pass 6, "water legs and virtual nodes") describes only a side case; the merge may correct that line.

What the judge should check first:
- The tangents (0x6455F5 to 0x645A1E): which segment counts for types 3 and 2, and the two right angle rules for options 0x2000 and 0x4000.
- The stack slots written between the pushes at 0x645A82 to 0x645AE0: corner places at 0xAC, 0xB0, 0xB4, 0xB8, strip width at 0x54, 1 / N at 0xBC.
- The scale s / (s + square of the length): there is no root at 0x645EC9, so the curve leaves the straight line by at most 0.5, or 1 for the water case [arithmetic].
- The meaning of the results: 0x6672E0 gives 1 for blocked, 0x6443A0 and 0x644080 give 1 for clear.

EA bug candidates, both read once, none seen to happen:
- **Old lot after a skipped segment:** the lot of node i (stack slot 0x28) is set to the lot of node i+1 only at 0x646223. Every skip (types 1 and 2, short segment, last segment) jumps to 0x64622B, past it [verified]. When the skipped segment crosses a lot edge, the next segment starts with the wrong lot. Effect [inferred, small]: wrong spacing, or the strip is tested in the cells of a lot in which node i does not lie, so a curve could pass close to an obstacle outside that lot.
- **An original node can be overwritten:** the test at 0x64611E asks whether this is a later sample than the first, not whether an earlier sample was kept. When the first sample is refused and a later one is kept within 0.005 of the line, it replaces node i itself, whose type is then 0 [verified]. Effect [inferred, rare]: the mark of node i, for example portal exit (3), is lost.

Not checked: who reads the bytes 0x70 and 0x71 after this pass (they are not put back), 0x6675E0, the EA exe 1.69, how often either candidate happens.

Use [inferred]: every planned route; docs/676 measured 1358 ms for this pass, most of it in the clear tests for each sample.

## Batch 5, first four rows, judged (2026-12-25)
Approved, all 4 (`l31b5a`: 0x644560, 0x644630, 0x644B00, 0x644FD0); no name changed, none rejected, three texts corrected (`t/judge5a.py`, not read blind). The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 0b1616a549151a89fdc0adfe9b93529a576fdcab54bf30aa1fb9078b96ec495b. The judge read the four bodies. The blind reader described the same actions, apart from the points below. No clash with the local and already fetched refs [verified: `t/clash31.py`, `t/ov.py`; no new fetch].
- 0x644560: the reader called the third argument unused. It is the goal, read at 0x644560 before the pushes; the first is the smoother and the second the node list [verified].
- 0x644630: the draft said "the segment before the corner". It is the line from node i-2 through i-1, made 10 times longer, against the segment i to i+1, and the same from the other side [verified: pushes of both calls of 0x7CDAA0]. The loop takes all inner nodes; the reader stopped one too early. The limit -0.3 is read from the exe [verified].
- 0x644B00: distances 1.25 and 0.5 when the test line is clear, else 0.75 and 0.25 [verified: constants]. The larger one belongs to one direction round the lot, the same on all four sides.
- 0x644FD0: 0xB7E020 means "on a road, footpath or crossing", no longer inferred: RouteManager_IsOkToIdleAtCurrentLocation returns 0x80 for its yes (0x755817), and the managed enum calls that InRoad; it searches the same kind of lists as RoadNetwork_IsPointOnFootpath (0xB7E180) [verified]. The lanes are used only there: type 0, 8 or 9 for the node and both neighbours, and a yes. New nodes lie 0.05 outside the edge, on the side of the node that is on no lot [verified: 0x642570].

**EA bug in 0x644B00, wrong conversion: confirmed in the code [verified], effect on the player inferred and small.**
- The nodes are in world coordinates [verified]: the only caller 0x644FD0 gives three neighbours of one node vector (node, 0x40 before, 0x40 behind); it looks up the lot with the raw x and z of those nodes (0xC68990, 0xC68B00) and asks the road network with them; 0x644B00 converts the node itself with 0xAB8540 (world to lot) and writes back only places that went through 0xAB2FD0 (lot to world). Nothing converts the two neighbours in between.
- 0xAB2FD0 is called for them at 0x644CB1 and 0x644CD5, where 0xAB8540 is needed. The two bodies are each other's inverse [verified: read, and worked out with numbers].
- For travel along an edge the direction comes out multiplied by cos(2 * angle of the lot). So it is right near 0 and 180 degrees, reversed for lots turned by between 45 and 135 or between 225 and 315 degrees, and near 0 at 45, 135, 225 and 315, where the sideways part of the path decides [verified: arithmetic].
- Player effect [inferred]: only on roads and footpaths, within 0.1 of a lot edge or just outside it. Beside a lot turned by about 90 or 270 degrees Sims take the lane of the other direction. Both directions are swapped, so they still have separate lanes; the visible part is a small sideways step (0.5 to 0.75) where lots with different angles meet. Beside a lot turned by about 45 degrees both directions can get the same lane, so Sims walk into each other more often. No crash, no failed route.
- How sure: certain about the code, fairly sure about the lanes, not sure that a player can see it. Not checked: how much the later passes smooth away, the EA exe 1.69, the game itself.

The remark about two lots close together stays as in the notes below [code verified, effect inferred]. Still open: whether 0x644FD0 can get an empty path; it copies the first node without a test (0x644FE9).

No fix built.

## Batch 5, first four rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged in the next section. `l31b5a`, sha256 of `prop0.txt`: d900177c12613d0cd7391c1a2cd48a2b77ad86a4e6c9a10ae57bc2cd37fdd0d0. The blind input is `blindread/r12/in0.txt`, the answer `blindread/r12/out0.txt`, copied to `l31b5a/blind/out0.txt`. The drafter saw only the names and grades of the answer, after the freeze (0x644560 medium, 0x644630 high, 0x644B00 medium, 0x644FD0 medium), and did not compare the actions.

| Address | Proposed name |
|---|---|
| 0x644560 | RoutePathLotWalker_SegmentClearTo |
| 0x644630 | RoutingNodes_CutSharpCorners |
| 0x644B00 | RoutingNode_MoveOffLotEdge |
| 0x644FD0 | RoutingNodes_AdjustAtLotEdges |

The addresses are in no other lane, and no address or name is on another ref [verified: `t/ov.py`, `other.csv`]. What each function does is [verified: disassembly]; the purposes are [inferred].

What the judge should check first:
- 0x644B00: the wrong conversion, see the bug candidate below. Also which side of an edge gives which distance: 1.25 and 0.5 when 0x658A00 says yes, 0.75 and 0.25 when it says no.
- 0x644FD0: the flag for 0x644B00 is 0 when 0xB7E020 says yes, or 1 when it says no or when the node or a neighbour is not of type 0, 8 or 9. That 0xB7E020 means "on a road or sidewalk" is [inferred]; its body was read only as a search through lists of the terrain object. When a node is no longer near the lot, the node before it gets type 10, but the flag tested there is the one of the present node (0x6452D0) [verified].
- 0x644630: follow the pushes of the two calls of 0x7CDAA0. As read: line from node i-2 through i-1 with the segment i to i+1, and line from i+2 through i+1 with the segment i to i-1. 0x644080 then tests i-1 to the crossing, or i+1 to the crossing; the other half lies on the old segment.
- 0x644560: the third argument is read before the pushes, so the order is smoother, node list, goal. The step number of a cursor is never negative in 0x6418B0 and 0x641A10, so the branch at 0x644599 that takes the node before cannot run [verified in these two bodies].

EA bug candidates:
- **0x644B00, wrong conversion: confirmed in the code, effect inferred.** For a node on or near the edge of a lot it converts the node before and the node after with 0xAB2FD0 (two calls between 0x644C90 and 0x644CD8). Those places are world coordinates (0x644B00 itself converts the node with 0xAB8540, world to lot), and 0xAB2FD0 turns lot into world coordinates; the bodies of both show that they are each other's inverse [verified]. Only the difference of the two is used, to find the direction along the edge. So the answer is right for a lot turned by 0 or 180 degrees and the wrong way round for 90 or 270 degrees; near 45 degrees it is close to 0 and hangs on small differences [inferred from the two formulas]. Effect [inferred]: along such lots Sims take the lane meant for the other direction, and near 45 degrees both directions can get the same lane. No crash.
- 0x644FD0, remark: a node that is no longer near the kept lot is not looked up for another lot (0x6452E3 only clears it) [verified]. When two lots are close together, the first node near the second lot is not moved off its edge [inferred]. May be on purpose.

**0x629140 with a node from its own buffer: safe** [verified: its whole body, 0x625E10 and 0x643D90]. Without growth it adds 0x40 to the pointer when the node lies at or behind the insert place and before the end, so it reads the moved node. With growth it copies the first part, then the new node, then the rest, and frees the old buffer only after that. 0x643D90 writes at the end without a test, but only when the insert place is the end; 0x6443E0 passes the same place as position and node, at an existing node, so that case does not arise. Not covered: a failed allocation (null block), the usual library pattern.

Not checked: 0x645310; whether 0x644FD0 can get an empty path (its loop count would go below 0); 0x658A00 and its mask values 0x59 and 0x7D.

Use [inferred]: smoothing of routes on the routing threads; 0x644560 runs for each sample in the pass 0x64DD40 (docs/676), 0x644630 costs up to two segment tests for each sharp corner. No crash, stutter or memory lead.

## Batch 4, last five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged below. `l31b4e`, sha256 of `prop0.txt`: b5d2ae2dfcea2e25fc18f33da0910974beccc0002008c89b6dfa6e0ecb770a16. The blind input is `blindread/r11/in0.txt`, the answer `blindread/r11/out0.txt`, copied to `l31b4e/blind/out0.txt`. The drafter saw only the five names and grades of the answer, after the freeze, and did not compare the actions. The reader gave 0x644080 a low grade and a name about building a segment around obstacles, so judge that row first; 0x643D90 is high, the other three medium.

| Address | Proposed name |
|---|---|
| 0x642880 | RoutingNodes_SplitSharpCorners |
| 0x642BF0 | Routing_GetNextDirLimitTurnBack |
| 0x643D90 | RoutingNodes_InsertAt |
| 0x644080 | Routing_SegmentClearAcrossLots |
| 0x6443E0 | RoutePathLotWalker_CommitShortcut |

The addresses are in no other lane, and no address or name is on another ref after a fresh fetch [verified: `t/ov.py`, `other.csv`]. What each function does is [verified: disassembly]; the purposes are [inferred] where marked.

What the judge should check first:
- 0x6443E0: ecx is the cursor of 0x6418B0 and 0x641A10 (node number at 0, x and z at 4 and 8, level at 0xC, lot at 0x10, step at 0x18, number of steps at 0x1C), but the goal is a smaller record (node number at 0, flag at 4, x at 8, z at 0xC) that 0x64DD40 builds at 0x64E1D1 and 0x64E17D. Do not read the goal as a cursor [verified]. "Shortcut" agrees with docs/676 section 11.1.
- 0x644080: the two flag bytes of 0xC69790 say "enters a lot from outside" and "leaves the lot before the end". Check which level goes to 0x643E60 in each of the four cases. docs/676 section 13.2 has the case with one lot.
- 0x642BF0: the constant is 0.1 at 0x1158348, compared with the dot product plus 1, so the limit is -0.9 and not 0.1. 0xF988F0 is -0.0, so "0xF988F0 minus x" is only a change of sign (also in 0x642880) [verified: bytes]. That the results are used as tangents in 0x6462D0 is [inferred]; that body was read only around the two calls.
- 0x642880: which copy is the first one, and the sides of the crossing test (before to first copy, second copy to after) [verified].
- 0x643D90: the older unproven name of 0x629140 in the lists is PathNodes_Insert. That one is the general case and gives no place back; the two names are easy to mix up.

EA bugs: none confirmed. Remarks:
- 0x644080, lots that touch [inferred, effect not seen]: it goes on 0.01 behind the edge of a lot. When that point is already on the next lot, the start of the next part gets the level of the start of the whole segment, not the level of the new lot (0x6441AB to 0x6441D1). 0x643E60 says no when the two levels differ (0x643E65) [verified]. So for two touching lots where 0xAB1F00 gives 0 for one and 1 for the other, the segment counts as blocked, while with a gap of more than 0.01 the level of the new lot is used for both ends. The cost would be a kept corner or an unused shortcut, not a wrong way. Not checked: whether a world has such lots.
- 0x6443E0 moves a node in x and z (the start also in level) but leaves its height at 4, its flags at 0xE and the rest as they were [verified]. Not checked: whether a later pass reads the old height, or whether the flags still fit the new segment.
- 0x642BF0 has no check for length 0 [verified]. With b on c the result is not a number; with a on b the limit is skipped. 0x643AF0 runs first in 0x6462D0 and removes needless nodes; whether it always removes doubles was not checked.
- 0x642880 stops after two splits, counted from the end of the route, so earlier sharp corners stay [verified]; taken for a limit on purpose [inferred].

Use [inferred]: smoothing of routes on the routing threads; 0x644080 is the segment test that costs the time in the pass 0x64DD40 (docs/676). No crash or memory lead.

## Batch 4, last five rows, judged (2026-12-25)
Approved, all 5 (`l31b4e`: 0x642880, 0x642BF0, 0x643D90, 0x644080, 0x6443E0); no name changed, one purpose text changed after the freeze, none rejected. The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`. The judge read the five bodies and followed the arguments of 0x644080 through the pushes (`t/sd4e.py`). The blind reader described the same actions for four rows; for 0x644080 it was wrong.

- **0x644080: the draft is right, the blind reader (low) is not** [verified: disassembly]. All six arguments are values and the only result is al, so it cannot build a segment. What the reader took for an obstacle is the lot from 0xC69790. The levels given to 0x643E60: start on the lot, level0, else the level of the lot (0xAB1F00); end on the lot, level1, else the level of the lot.
- 0x642BF0: the use as tangents is now [verified]: 0x6462D0 samples a cubic Hermite curve with them (weights at 0x647616 to 0x6476D5). This is the changed purpose text.

EA bug candidates:
- **0x644080, lots that touch: confirmed in the code.** 0xC69790 clears the "enters" flag at the start and sets it only when it has to look for a lot. When the point 0.01 behind the first lot is already on the next lot the flag stays 0, and the next part starts with level0 of the whole segment (0x6441AB). 0x643E60 says no when the levels differ (0x643E65) [verified]. 0xAB1F00 gives 1 only for type 1 with subtype 0x50, a diving lot (docs/100), else 0 [verified], so this needs a diving lot that touches another lot, or two diving lots that touch and a segment that starts outside at level 0. Player effect [inferred]: a clear shortcut is not used, so a route near such lots keeps a corner or is less smooth; 0x6443A0 passes the same answer to LotEdgePortals_FindNearest and Routing_PlanWorldPath. Not known: whether a world has such lots.
- **0x642BF0, length 0: possible at the second call, not shown to happen.**
  - b on c: both results are not numbers (NaN), the limit is skipped. The first call (0x646E94) cannot do this: 0x6462D0 skips a segment that is shorter than 0.2 or 2 (0x64670F to 0x6467F6). The second call (0x646EFE) can: its b and c are the next node and the one after it, and nothing tests their distance. At the last segment but one, c is node 0 of the next path in the list (0x646B95). The code just before it (0x646D11 to 0x646D58) does test the same two places for equality, but only for its own tangent, which the call then overwrites [verified].
  - a on b: harmless, it gives the plain direction from b to c [verified].
  - 0x643AF0 does not remove all doubles: it looks only at inner nodes of one path and keeps a node whose stored direction differs [verified]. Whether a route has such doubles, and whether the tests of the samples (0x644080) then stop the bad points, is unclear. Player effect unknown.

The question whether 0x629140 is safe when the node lies in its own buffer (0x644440) is answered: yes, see "Batch 5, first four rows".

Use [inferred]: as in the notes of the drafter above. No fix built.

## Batch 4, fourth five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged below. `l31b4d`, sha256 of `prop0.txt`: e782100db880a891df58a65fbcc5e1a0d74d6dbbb07ef3f85c41cb35cf072331. The blind input is `blindread/r10/in0.txt`, the answer `blindread/r10/out0.txt`, copied to `l31b4d/blind/out0.txt`. The drafter did not compare the answer with the draft.

| Address | Proposed name |
|---|---|
| 0x641410 | RoutingPathNode_Assign |
| 0x641450 | Routing_GetPondFlag |
| 0x641770 | RoutingNode_Swap |
| 0x641E90 | Vector3_NormalizeGetLength |
| 0x641F10 | Vector3_GetNormalized |

The addresses are in no other lane, and no address or name is on another ref after a fresh fetch [verified: `t/ov.py`, `other.csv`].

What the judge should check first:
- 0x641450: this is the only one of the five with a meaning to prove. That the function returns 0x200 or 0, and when, is [verified]. "Pond" rests on the name of 0xC60E70 and on the callers of 0xAB1900 (Lot_IsTileEdgeInPond 0xACFF00, an audio class for ponds); 0xAB1900 compares two floats of a lot grid through 0xAEC200, taken to be water above ground [inferred]. The grid holds corners, not tiles (0xACFF00 asks for the two ends of an edge), so rounding to the nearest whole number fits [inferred].
- 0x641E90 and 0x641F10: the order of the arguments is opposite, (in, out) and (out, in) [verified]. The older 0x641E40 Vector2_NormalizeTo takes (in, out) and has no check for length 0 either. That the first argument of 0x641F10 is a hidden result place is [inferred] from the callers, which read the result through eax.
- 0x641F10 gives values that are not numbers for length 0 [verified: code]. In both callers every flag that adds to the normal also raises y or sets it [verified for the parts read], and the call runs only when the flag byte is not 0. Not checked: whether the flag byte can hold only bits that add nothing.

EA bugs: none confirmed. Two remarks:
- 0x64CFEC in 0x64C7C0 calls 0x641450 and overwrites eax two instructions later without a use [verified: disassembly]. The function only looks things up; its deeper callees were not read. So this is wasted work, not a wrong result [inferred].
- On a lot 0x641450 asks only the lot grid, while 0x6415F0 and 0x6435B0 also ask the world for a pond at a place on a lot [verified]. If a world pond could reach into a lot and the lot grid did not have it, the pond flag would be missing there [inferred, no case known].

Use [inferred]: routing over frozen ponds, joining and smoothing of route nodes, roof normals; no crash, stutter or memory lead.

## Batch 4, fourth five rows, judged (2026-12-25)
Approved, all 5 (`l31b4d`: 0x641410, 0x641450, 0x641770, 0x641E90, 0x641F10); no name or text changed, none rejected. The frozen sha256 was right before the judging. The blind reader described the same actions, high for all but 0x641450 (medium). It took the 64-byte record of 0x641770 for a matrix; the caller 0x642880 passes two route nodes (0x642B84) [verified]. The judge read the five bodies without a difference.

0x641450, is it a pond: yes, on both ways [verified: disassembly and allocation tags].
- On a lot: 0xAB1900 takes the object at 0x294 of the lot, tag Lot/LotTerrain (0xAC9C63 to 0xAC9C86). 0xAEC200 says true when the float of the layer at 0xC8 is above the float of the ground layer at 8, for one grid corner. LotTerrain_SetWaterElevation (0xAECB20) writes the layer at 0xC8, and its caller 0xAEE3C0 collects the corners under the tag Lot/LotTerrain/pondVertices. 0xB66910, which numbers the ponds of a lot for Lot/PondManager, starts from the same test. So this is pond water of the lot. Pools have another test (0xB01100, Lot_FindPoolAtLevelOrBelow).
- Off a lot: the list at 0x100 of the world holds objects made with the tag Misc/Pond (0xC6AF91 to 0xC6B032); the float at 0x218 is their water level, read from the file in 0xB63340 and used as the fill height in Pond_FloodFillAndBuildGeometry (0xB62E30).
- That the flag 0x200 stands for a frozen pond stays [inferred]: the function does not look at ice. It tells only that there is pond water.
- Off a lot a place on a road or bridge does not count: the last argument 1 makes 0xB5FC40 answer no there (0xB793F0) [verified].

The two remarks:
- **On a lot only the lot grid is asked: confirmed in the code, not confirmed as a bug.** 0x6435B0 asks for a world pond at level 0 before it looks for a lot (0x64360B), and gives 0 when there is one. 0x6415F0 looks for the lot first, stops with 0 at a pool (0xB01470), and then asks for a world pond also on the lot (0x6416DC) [verified]. A world pond could reach into a lot: the flood fill of 0xB62E30 uses the ground height of the lot (fourth argument 1 of 0xC6A250) and has no test for a lot [verified]. Whether a world has such a place, and whether the lot grid then has the water too, was not checked: unclear. If so, a Sim on that ice would lose the frozen pond part of the route and could walk with the wrong path type [inferred].
- **0x641F10 without a check for length 0: confirmed in the code, no bug in its use.** The flag byte in the two callers comes from slot 0x34 of the roof, 0xBF45C0 and 0xBF47C0, which end in HippedRoof_GetHipCornerCode (0xC041C0) and MansardRoof_GetHipCornerCode (0xC03ED0). These give only 0 or a mix of the bits 1, 2, 4 and 8 (5, 6, 9, 0xA); 0xBF7F50 can add 0x10 [verified]. Each of these bits raises y by 0.7071 or 1, or sets it to 0.7071, and nothing lowers y; with 0 the call is skipped [verified: 0xBF9700 read whole up to the call, 0xBF7F50 up to 0xBF837A]. So neither caller can pass a zero vector.

Use [inferred]: as in the notes of the drafter above. No fix built.

## Batch 4, third five rows, judged (2026-12-25)
Approved, all 5 (`l31b4c`: 0x631050, 0x634930, 0x6351A0, 0x63AB60, 0x63C8E0); no name changed, none rejected, two texts corrected (`t/judge4c.py`, not read blind). The frozen sha256 was right before the judging; the frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: c4f9bf7c91f46b603a69777a2883654177a3279a4124f8c9071263ba877e7ab7. The judge read the five bodies. No other `fn-names` ref has these addresses or names after a fetch [verified: `t/clash31.py`].
- Blind reader: high for 0x631050 and 0x6351A0, medium for 0x634930 and 0x63C8E0, low for 0x63AB60. It described the same actions; its names for 0x63AB60 and 0x63C8E0 differ.
- 0x63AB60: the name holds. The branches end in the makers of portal variations (stairs 0x637EF0 with 0x637C30, pool and fountain 0x6383C0, door 0x638C20 and 0x639010, platform 0x6387B0), and the function goes on only while the variation list at 0x5C is empty [verified]. 0x639DE0 puts a lock footprint on the portal (tag Routing/TunnelFootprintLock). Missing in the draft, now added: it stops when flag 0x200 at 0x11CDDE0 is off, and 0xC97830 tests the catalog record of the object (0xC8EC50), not the object. The PlatformHelper key is made but never compared; platforms come from bit 2 of 0x58 [verified]. That 0xC97830 means "door" stays [inferred] (it tests bits of 0x98 and 0xD0).
- 0x63C8E0: every read goes through 0x4DD700 (stream read), 0x666F90 reads a quadtree and 0x7D8260 sets the position, so it is the load side [verified]. The blind name (a flag update) took the status byte at 0x14 of the load context for the purpose. 0x62CB20 makes footprints of many types, so "portal and footprint tables" is now "footprints".
- 0x634930: argument order confirmed at the call of itself. What type 9 is stays open.
- The blind line of 0x631050 has a `|` inside its text (the key formula), so it splits into five fields and the check in `addlane.py` stopped on it. `addlane.py` now splits blind lines at the first three `|` only; the answer of the reader is unchanged (same sha256 as in `blindread/r9`). Its "x<<10" is hex, a shift by 16.

EA bug in 0x631050, second independent reading: confirmed in the code [verified: raw disassembly and jump tables; effect in the game inferred].
- The key is stored at 0x63129C, before the loop; the loop goes back from 0x6315BF to 0x6312A2, behind it, and nothing else writes that place. The test of each tile is right; only the result goes to the wrong entry. So "later tiles are tested with the wrong key" is not exact: they are stored under it, and the last tile of the side wins. 0xAC8E80 empties the object list itself (0xAC8E97), so the second doubt of the blind reader is wrong.
- 0x624680 makes the lookup key with the real tile number, x for sides 1 and 4, z for sides 2 and 8 [verified], so tiles 1 to size - 2 always miss.
- 0x63A1C0 accepts a tile only on a hit with bit 0 clear (0x63A53D to 0x63A543); the flag "no free tile" starts at 1 and only that hit clears it. With its fifth argument set it therefore never moves the portal to a free tile. This also answers the open point below about the "blocked" end value [verified].
- 0x63B710 (0x63B33A to 0x63B343) and 0x628D10 (0x628D8D to 0x628D9C) treat a miss as free [verified].
- 0x82B590 calls 0x633EA0, which tests the portal point with 0x633750 in the quadtree, before it looks at the map; a miss leaves that answer [verified].
- New: the three keys are those of the corner tiles (0,0), (size x - 1, 0) and (0, size z - 1). A portal in such a corner tile would get the answer of another tile [verified: keys; that portals stand there is inferred].
- For a player [inferred]: as in the notes below: an entrance with something on it is closed and not moved beside it, so Sims take a longer way or, with few entrances left, fail the route; the lot may choose a taken tile as front entrance. No fix built. Not checked: the EA exe.

## Batch 4, third five rows, leads (2026-12-25)
Bodies read once, listings in `l31b4b/6*.txt`; not frozen, no blind reading.
- 0x631050 (lot, lot entry), ret 8, tags Routing/UpdateLotEdgeFlags: clears the hash map at 0x140 of the entry, walks the four sides, asks the quadtree of the ground level (0x6674F0) and the lot (0xAC8E80) what stands on a thin strip on each edge tile, and writes 1 or 0 to the map. Only caller 0x63CAF0. Idea: LotRouting_UpdateLotEdgeFlags.
- 0x634930, ret 0x14, tags Routing/PortalCheckCache, Routing/tempFootprint: no when slot 0x5C is true; for each polygon of the footprint collects the footprints that touch it in the quadtree (0x667560) and the walls (0x62C370); yes for a neighbour of type 9 or a stairs helper, calls itself for a neighbour of type 1 on the same level. A visited set (fourth argument; the fifth is the set of wall hits) stops loops.
- 0x6351A0 (lot, footprint, level out), ret 0xC, tag Routing/IsPotentiallySeparatingRoom: yes when 0x634930 says yes, or when at least 2 walls are hit and they are not all joined by overlaps. Idea: LotRouting_IsPotentiallySeparatingRoom.
- 0x63AB60 (lot, object info), ret 8: calls 0x639DE0, then adds the portals by the kind of object: stairs helper 0x637EF0, pool helper and fountain helper 0x6383C0 (last argument 0 or 1), pool ladder only the mask at 0x78, doors 0x638C20 and 0x639010, platforms 0x6387B0. Only caller 0x63AFD0.
- 0x63C8E0 (load context, lot id, number), ret 0x10: the load side of LotRouting_SaveLevels: pins the trees, reads a version (above 2 is refused, below 2 is skipped), then 0x6236D0, 0x62CB20 and one quadtree for each level (0x62F8A0, 0x666F90), and ends in 0x63C620. Only caller 0x82CA10. Idea: LotRouting_LoadLevels.

The EA bug candidate in 0x631050 is settled in the code, see the notes of the drafter below.

## Batch 4, third five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged above. `l31b4c`, sha256 of `prop0.txt`: ad499208d9bc20fdd269c091706b5162d0ead0a7c8f90b7d22eff19be07f9eb2. The blind input is `blindread/r9/in0.txt`, the answer `blindread/r9/out0.txt`, copied to `l31b4c/blind/out0.txt`. The drafter did not compare the answer with the draft.

| Address | Proposed name |
|---|---|
| 0x631050 | LotRouting_UpdateLotEdgeFlags |
| 0x634930 | LotRouting_FootprintMaySeparateRoom |
| 0x6351A0 | LotRouting_IsPotentiallySeparatingRoom |
| 0x63AB60 | LotRouting_AddPortalVariationsOfObject |
| 0x63C8E0 | LotRouting_LoadLevels |

No address and no name is on another ref after a fresh fetch [verified: `t/ov.py`, `other.csv`].

Weak points for the judge:
- 0x634930: the argument order (lot, footprint, level, visited set, wall hit set) comes from its call of itself at 0x634C63 and from the tags in 0x6351A0 [verified]. The word "May" is the drafter's choice. What type 9 is was not read.
- 0x63AB60: 0x639DE0, 0x637EF0 and 0xC97830 (door test, [inferred]) were not read. That the second argument is a portal rests on 0x58, 0x5C and 0x78 and on the named callees.
- 0x63C8E0: 0x565700, 0x666F90 and 0x7D8260 were not read. Version below 2: it goes to 0x63C620 with 0 as the last argument [verified]; that this means "failed" is [inferred].
- 0x631050: which footprint types count at once and which only when slot 0x1C says true is in the byte table at 0x6316B8 [verified]; the types were not given names.

### EA bug in 0x631050: confirmed in the code, effect small and inferred
- The fault [verified: raw disassembly 0x631291 to 0x6315C5 and the jump table at 0x63166C]: the key is stored once for each side before the tile loop, which runs over tiles 1 to size - 2 and only changes its own counter. The map gets three keys: 0 (sides 1 and 8 share it), (size x - 1) * 0x10000 and size z - 1. The last tile of a side wins.
- No other code fills the map [verified: every use of 0x140 to 0x14C in 0x620000 to 0x645000 and 0x826000 to 0x838000]: 0x6236D0 loads it from a save, 0x621698 looks like the save side [inferred], 0x62DE40 copies an entry.
- The readers, and what a miss means [verified]:
  - 0x63A1C0, when its last argument is set (0x63CAF0 and 0x63B710 do that), looks from the wanted place outwards along the side for a free tile. Here a miss counts as **not free**. It tries tiles 1 to size - 2 only, and their keys are never one of the three. So it always gives up, keeps the wanted place and keeps "blocked" in its own flag: the edge portal is never moved to a free tile. The second lookup in it (0x63A66F) should set the blocked bit (bit 29 of 0x4C) from the map; on a miss the bit stays as it was.
  - 0x63B710 (two places, choice of the entrance portal) and 0x628D10: a miss counts as **free**, so a taken tile is not left out.
  - 0x82B590: a miss leaves the blocked bit as 0x633EA0 decided it.
- What limits the damage [verified: code]: 0x82B590 first asks 0x633EA0, which tests the portal point itself with 0x633750 and gives -1 when that fails; then the portal is marked blocked. So a portal under an object is normally still seen as blocked. That 0x633750 sees every object that the map would show is [inferred].
- What a player would see [inferred, no game run]: when something stands on the lot edge at a place where routes enter the lot (a tree, a parked object, a hedge), that entrance is closed and not moved to the free tile beside it. Sims walk around to another entrance, and with few entrances left a route to or from the lot can fail. The lot may also pick a taken tile as its front entrance. No crash, no save damage.
- A fix would put the tile number in the key inside the loop (x for sides 1 and 4, z for sides 2 and 8). Not designed or tested. It changes routing data that is saved with the lot, so a saved lot keeps the old map until it is built again. Not checked: the EA exe, and why the free tile search ends with the "blocked" value in the cases where the portal was not blocked before.
- The entry in docs/51 is for the merge.

Use [inferred]: 0x631050 and 0x63AB60 routing in and out of lots; 0x634930 and 0x6351A0 room updates after build and buy; 0x63C8E0 load of a lot.

## Batch 4, second five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged above. `l31b4b`, sha256 of `prop0.txt`: 85969aca3021ca8a02f5ca205b41434f6ba9454f51bff0e073293f22bae8a8d4. The blind input is `blindread/r8/in0.txt`, the answer `blindread/r8/out0.txt`, copied to `l31b4b/blind/out0.txt`. The drafter did not compare the answer with the draft.

| Address | Proposed name |
|---|---|
| 0x62C670 | PathPlanner_ResetLoadSaveMaps |
| 0x62E290 | PathPlanner_FreeQuadTreeMaps |
| 0x62E550 | PolygonBoundsVector_PushBack |
| 0x62F070 | LotRouting_WorldPointToLot2D |
| 0x62FB90 | LotRouting_PinQuadTreesOfLot |

Weak points for the judge:
- 0x62C670: the four map names are allocation tags [verified]; that 0x94 and 0xA4 are the next free numbers is [inferred].
- 0x62E290: 0x24 has the tag Routing/QuadTree/FootprintKeyMap in 0x62D710 [verified]. The tag of the map at 0x3C was not read; "removes" is [inferred] from docs/81.
- 0x62F070: the order of the shuffles was followed by hand: result 0 and 1 are x and z, 2 and 3 stay. The matrix is world to lot [verified: 0x630CF0 calls 0xAB2F00 for 0xA0 and 0xAB2E30 for 0xE0, and World_LotGetWorldToLotTransformImpl calls 0xAB2F00].
- 0x62FB90: what reads the counter at 0xC8 was not followed.
- No name is in `docs/data` or `other.csv`, no address is on another ref [verified: `t/ov.py`, refs as fetched before, no new fetch]. Run `t/clash31.py` after `addlane.py`.

### EA routing bug in 0x62C370: confirmed in the code, effect inferred
- The footprint polygons are in lot places. Slot 0xDC (0x80F790) returns the stored polygon with the given index; 0x634930 asks for index 0. When a footprint goes into a quadtree, 0x665C50 calls slot 0x68 (0x80E0E0) with the matrix at 0xA0 of the lot entry (0x665DF6 to 0x665E02); on the first insert that goes on to slot 0xF0 (0x80EC30), which turns and moves every point of every stored polygon in place [verified: disassembly]. Only footprints for which slot 0x5C answers true are left out there, and 0x634930 answers no for those at once [verified].
- The matrix at 0xA0 is world to lot [verified, see 0x62F070].
- Order [verified]: 0x6376D0 inserts (0x666C50) before it calls 0x635440; 0x635700 and 0x637900 call 0x635440 before the remove (0x6675B0). 0x639DE0, 0x63A1C0 and 0x63CB90 were read only around the call. While the tree is pinned an insert is only queued, so the polygon can then still be in world places [verified: 0x666C50; how often is not known].
- The wall polygons are tile corners times the lot-to-world axes from 0x807D50, without the position [verified]. The lot angle is the float at 0x1A0 of the lot (0xAB2C50) [verified]. With angle 0 the axes do nothing and both sides agree. With any other angle the wall polygons are turned around the corner of the lot and no longer lie where the footprint is, although the walls were picked from the right tiles.
- So on a turned lot 0x62C370 misses walls that touch the footprint (or, rarely, hits a wrong one). With less than 2 walls 0x6351A0 answers no unless another branch of 0x634930 says yes, and 0x635440 neither marks the lot dirty nor refreshes the room [verified: code]. Only footprints of type 1 take this path; type 3 refreshes without the test [verified].
- What a player would see [inferred, no game run]: on a lot placed at an angle, an object that is put down or taken away so that it blocks or opens the way between two walls does not update the room. Sims may walk up to the blocked place and fail their route, or not use a way that is open again, until something else refreshes the lot (a wall change, a load). Not on lots with angle 0.
- A fix would leave out the turn (use the plain tile corners) in 0x62C370. Not designed or tested. Not checked: the EA exe.
- The entry in docs/51 is for the merge.

## Batch 4, first five rows, judged (2026-12-25)
Approved, all 5 (`l31b4a`: 0x62A200, 0x62A260, 0x62AA00, 0x62B7A0, 0x62C370); no name changed, one action text corrected, none rejected. The frozen sha256 was right before the judging. The blind reader described the same actions: high for the first four, medium for 0x62C370. The judge read the five bodies and all their calls. No other `fn-names` ref has these addresses or names after a fetch [verified: `t/clash31.py`].
- 0x62C370: the draft said that the wall polygons are in world places. Wrong: the two tile corners are only turned by the axes of the lot; 0x807D50 also gives the lot position, but the function never reads it [verified: disassembly, found by the blind reader]. The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 9f0aa01315f480558818c15444f90f56241c1a0e03899447e2c44b7061b8ea1a.
- The weak candidate in 0x62BAD0 (crossing diagonal walls count as one) is settled: no wrong "no" from it. 0x6351A0 answers yes only when the wall polygons are not all joined by overlaps. Two walls with one centre overlap each other, so they always belong to the same joined part: leaving one out cannot hide a separate part. It can only cut a link to a third wall and give a needless yes, and then 0x635440 marks the lot dirty once more [verified: disassembly of 0x62BAD0, 0x6351A0, 0x635440; that the overlap test sees the crossing is inferred]. Whether the game lets a player build such walls was not checked.
- New EA bug candidate, 0x62C370 [inferred, medium]: the tile rectangle for 0xC43270 comes straight from the bounds of the footprint polygon and is cut to 0..size of the lot, so that polygon must be in lot places. The wall polygons it is compared with are turned by the lot axes. On a lot that is turned in the world the two would not match, walls would be missed, and 0x6351A0 would answer no, so 0x635440 would not mark the lot dirty and not invalidate the room for an object that splits it. The sibling 0x80BE60 turns and adds the position, and then 0x80C200 passes the lot entry matrix at 0xA0 to slot 0xF0 [verified: disassembly]. Open: the space of the polygons from slot 0xDC (0x80F790) for index 0, and the meaning of the matrix at 0xA0 (0x630CF0 fills the entry). Check both before anyone calls it a bug. (Settled later: confirmed in the code, see "Batch 4, second five rows".)

Leads for the next rows, read once, not frozen:
- 0x62C670 (bool): frees the load and save maps of portals and footprints at 0x88, 0x8C, 0x90, 0x98, 0x9C and 0xA0; with true it makes new empty maps for all but 0x90 and 0xA0, else it sets the pointers to null; sets 0x94 and 0xA4 to 1.
- 0x62E290: teardown of the maps at 0x24, 0x30, 0x3C with their bucket arrays, and of three more pairs at 0x28 to 0x44; only caller 0x635B70.
- 0x62E550: append to the vector of 0x20-byte elements, else 0x62E0E0; only caller 0x6351A0.
- 0x62F070 (lot id, 2D point, result): gets the lot entry with 0x62EAB0 (which can insert one) and transforms the point with the matrix at 0xA0; the direction is open, see above.
- 0x62FB90 (lot id): when the lot is in the table, adds 1 to 0xC8 and pins every quadtree of the lot (0x666F70).

## Batch 4, first five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged above. `l31b4a`, sha256 of `prop0.txt`: 89da65f70d8c73c64fb87ac87ff5edb42a95278791846ad54eb362925426918d.

| Address | Proposed name |
|---|---|
| 0x62A200 | FootprintPolySet_CreateNode |
| 0x62A260 | PolygonBoundsVector_UninitCopy |
| 0x62AA00 | PolygonBoundsVector_CopyBackward |
| 0x62B7A0 | LotRouting_MakeLotEdgeRect |
| 0x62C370 | LotRouting_GetWallSegmentPolysAndBounds |

Weak points for the judge:
- 0x62A260 and 0x62AA00: the element (0x20 bytes, a vector of float pairs and four floats) is the value of `FootprintPolySet`. The name does not use `FootprintPolyVector`, because 0x62E500 has that name for elements of 0x10 bytes. That the four floats are bounds follows from 0x62C370, which fills them with 0x7CDFC0 [verified].
- 0x62B7A0: the object at which 0x63A1C0 reads the depth (0x28) and the half width (0x2C) was not identified. That the low 4 bits of byte 0x4F are the sides of the lot rests on the body and on 0x63A1C0 (0x6BE to 0x71A), which moves the point by the same bits [verified: code; the word side is inferred].
- 0x62C370: that slot 0x14 of the footprint, the fourth argument, is the level is [inferred] from 0xC43270 and from 0x634930. The width that 0x80B950 gives a wall was not worked out.
- Names are free in `other.csv` of today; run `t/clash31.py` after `addlane.py`.

Possible EA bug, weak: 0x62BAD0 orders the polygons by the centre of their bounds only, with a tolerance of 0.001, so two walls with the same centre (two diagonal walls that cross on one tile) count as one [verified: disassembly of 0x62BAD0]. 0x6351A0 answers no when it has fewer than 2 walls. That such walls can exist in a lot, and any effect on rooms and routing, is [inferred] and not checked.

Use [inferred]: which rooms a footprint can separate, and the footprints at lot edge portals; no crash, stutter or memory lead.

## Batch 3, last five rows, judged (2026-12-25)
Approved, all 5 (`l31b3e`: 0x6298B0, 0x629950, 0x6299C0, 0x629A70, 0x62A1B0); no name changed, one action text corrected, none rejected. The frozen sha256 was right before the judging. The blind reader described the same actions, high for all 5, apart from the count in 0x6299C0, where it was right. The judge read the five bodies and every call of them. No other `fn-names` ref has these addresses or names after a fetch [verified: `t/ov.py`, `t/clash31.py`].
- 0x6299C0: the draft said that a new value starts with a null pointer and the count 0. Wrong: only the pointer is set. The count at 4 of the value is copied from stack memory that the function never writes (0x6299FB, 0x629A00), like the 0x50 bytes after it [verified: disassembly, pushes counted]. So 0x54 bytes are not initialised. No bug: all three calls in 0x62CB20 copy a whole value with count 0 over it at once (0x626420) [verified]. The corrected text was not read blind. The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: b2c7771b8f627b4aa3a1b8cff8acd4a29d3327454267dca353b47038a0a32ebd.
- 0x629950: the key is the level [verified]. 0x62A3B0 takes the base at 0x50 of the lot graph node from the key and uses the rest as the index in the list of quadtrees at 0x84. 0x62F8A0 (`RoutingWorld_GetOrCreateLevelQuadTree`) does the same with its level, the same two fields, and looks that level up in the map at 0x68. The tag with mLevelDefaultsMap at 0x84 of the planner is that of the same map (0x68 + 0x1C) [verified].

No EA bug candidate in these 5.

## Batch 3, last five rows, notes of the drafter (2026-12-25)
Drafted, frozen and read blind; judged above. `l31b3e`: 0x6298B0, 0x629950, 0x6299C0, 0x629A70, 0x62A1B0. sha256 of `prop0.txt`: 72307d965ff63662ff312fa24323e8f15252efbb7f45e5bf39cf7acba0f0b658. The blind input is `blindread/r6/in0.txt`, the answer `blindread/r6/out0.txt`, copied to `l31b3e/blind/out0.txt`. The drafter did not compare the answer with the draft.

| Address | Proposed name |
|---|---|
| 0x6298B0 | RoutingFootprintPolygon_ctor |
| 0x629950 | LevelDefaultsMap_GetOrAdd |
| 0x6299C0 | FootprintLoadMap_GetOrAdd |
| 0x629A70 | PortalOpenNodesMap_GetOrAdd |
| 0x62A1B0 | LotQuadTreeAddMap_FreeNodes |

Corrections to the earlier notes for these rows [verified: disassembly]:
- 0x6298B0: the byte at 0x20 does not mean "bounds must be worked out". It means "polygon is built": 0x80E690 and 0x80E8A0 call 0x80E5B0 only when it is 0; that sets it to 1, empties the vector, zeroes the four floats and builds the polygon through slots 0xF8 and 0xFC. The four floats are the bounds: slot 0xFC, 0x80E570, fills them with 0x676EB0.
- 0x629950: the map at 0x68 of the path planner has the tag Routing/PathPlanner/mLevelDefaultsMap (stored at 0x84 in 0x62E860). 0x62F8A0 reads it for a new quadtree.

Weak points for the judge:
- 0x6298B0: other classes are called FootprintPolygon too (0x8190C0, 0x9483F0; the latter makes 0x40-byte objects with the tag Objects/FootprintPolygon), so the name starts with Routing.
- 0x629950: "cell class" and "cost" for the fields 0x2C and 0x30 of a quadtree come from docs/98 (step 8 of the cell class rules), not from the function. That the key is a level rests on the tag and on the name of 0x62F8A0 [inferred; verified by the judge, see above].
- 0x6299C0: 0x50 bytes of a new value are not initialised (the judge found 0x54, the count too, see above). All three callers copy a whole entry over it.
- 0x629A70: the values were followed through the pushes by hand. The words portal key and cost come from the judged rows 0x6274D0 and 0x626A50.
- Addresses and names are free on 81 refs after a fetch of dev [verified: `t/ov.py`; names searched in the new `other.csv`]. Run `t/clash31.py` after `addlane.py`.

No EA bug candidate in these 5.

Use [inferred]: routing data of a lot, its load and teardown, and the portal search; no crash, stutter or memory lead.

## Batch 3, third five rows, notes of the drafter (2026-12-25)
`l31b3c`: 0x6271A0, 0x6274D0, 0x628690, 0x628840, 0x628C00. sha256 of `prop0.txt`: 0bf6a557e184f05075d5e81088f0094eac8f8c05c1827553528e72a2fe49c1ce. The blind input is `blindread/r4/in0.txt`, the answer `blindread/r4/out0.txt`, copied to `l31b3c/blind/out0.txt`.

Weak points for the judge:
- 0x6271A0: a whole leaf (shape 0) is tested with bit 0 only. By I-98-19 (docs/51) the test of one bit is exact for a final cell, so this is not a bug [inferred here: that path cells are always final was not checked].
- 0x6271A0: that the low 4 bits of byte 0x32 minus 4 are the level rests on docs/94 and on the same coding in 0x669C30 [inferred].
- 0x6274D0: the third value of the points is an integer (`fild` at 0x627511) [verified]; that it is the level is [inferred]. The note above that calls it a height is too strong.
- 0x628690: only the first write is guarded against a null block; after a failed allocation the second dword would go to address 4 [verified]. This is the usual library pattern, not listed as a game bug.
- 0x628840: the word quadtree map comes from the name of its caller 0x6659D0; the class was not read.
- 0x628C00: `LotRouting` follows the names of 0x62C920 and 0x63C620, which work on the same object; the allocation tags say PathPlanner.
- Name clashes were checked against `other.csv` only, an earlier list: run `t/ov.py` after a fetch.

No new EA bug candidate.

## Check: bit 1 of 0x58 of a portal in our own source (2026-12-25)
Nothing relies on the wrong meaning [verified: search of `native/` and `mods/`]. No code calls 0x6264E0. The only code that reads the bit is `native/ts3native/connro.cpp` line 101: it skips portals with the bit set, as the game does in 0x63DCB0, and its comment (line 14) gives the bit no meaning. The test inputs `connro-test.h` line 113 and `steerro-test.cpp` lines 2891 and 2892 only set the bit. One comment is wrong: `steerro-test.cpp` line 1961 says "bit 1 enabled"; no effect on the test, correct it with docs/94 and docs/99.

## Part 31-2b, last two rows, and batch 3, first five rows, judged (2026-12-25)
Approved, all 7; one name and two purpose texts changed. Both frozen shas were right before the judging. Two fresh blind readers (`ts3-lean`, neutral brief) described the same actions: high for 0x625CC0, 0x626040 and 0x6260D0, medium for the other four. The judge read all seven bodies without a difference in the actions.
- 0x6264E0: `LotGraph_IsPortalEnabled` was wrong; it is now `LotGraph_IsLotEdgePortal`. Bit 1 of 0x58 is set at 0x637B83 (else cleared at 0x637B8A) when a portal is added, and at 0x64F9EF when one is loaded from an old file, if 0x7CFA70 says that the owner id at 8 is a tagged key of kind 2 and 0x12. 0x832890 makes such keys for the portals of the lot edge (0x832B76, `Routing_MakeTaggedKey` with 2, 0x12 and the number from the edge record). Newer files hold the flag word itself [verified: disassembly].
- The purpose text of 0x6264E0 was also the wrong way round: 0x63DF60 leaves the portals with the bit out of its result when the flag is set; it does not keep only those [verified].
- 0x626540: the purpose text now says what the bit marks. The action text is unchanged.
- The frozen text of `l31b3a` is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 9255a03d8abba4f1be612526c8020422a82a395493dffc1ca2d6a211fd8217fe.
- For the merge: docs/94 and docs/99 (line 303) call this bit "enabled". It means "lot edge portal"; those lines need the correction.
- The blind reader noted that 0x6236D0 uses the word at 0x16C without loading it. Not a bug: its caller 0x63C8E0 sets it before the call [verified].

Use [inferred]: load of the routing data of a lot, and the portal search; no crash or stutter lead. No new EA bug candidate; the two below stand, the check at 0x623AB7 was read again [verified].

## Part 31-2b, last two rows, notes of the drafter (2026-12-25)
`l31g6b`: 0x622CB0, 0x6236D0. sha256 of `prop0.txt`: c5f90520e6e1c40b01497b909514c171f84ab4a42da42a804cbc7f1250d5a3a5.

Weak points for the judge:
- The words portals, internal portals, connectivity components and portal connectivity come from the allocation tags that 0x6236D0 puts at 0x10, 0x20, 0x30 and 0x40 of the temporary node [verified].
- 0x622CB0 uses the stack place of its second argument again as a local after the portal lists [verified].
- In 0x6236D0 the matrix at 0xA0 comes from 0xAB2F00 (world to lot) and the one at 0xE0 from 0xAB2E30 (lot to world); the directions follow the names of their managed callers [inferred].
- A node that fails to load is still added; the loop then stops, the rest of the file is read, and the result is false [verified].

Suspected EA bugs, both only for old files, low value:
- 0x623AB7: for file version 1 the code reads the portal version, but its test for 0 and for more than 5 uses the file version, which is 1 there, so a portal version of 0 passes. 0x62C920 tests the portal version itself against 0 for version 2 and up [verified: disassembly; effect inferred].
- 0x621110 (portal version below 5) uses the node index at 0x16C of the lot without a check against the number of nodes; 0x6236D0 checks it only for file version 3 and lower, and then only skips its own write (0x623FC1). A file with too few nodes would give a read outside the array [verified: code; effect inferred].

## Batch 3, first five rows, notes of the drafter (2026-12-25)
`l31b3a`: 0x625CC0, 0x626040, 0x6260D0, 0x6264E0, 0x626540. sha256 of `prop0.txt`: 729c7a5db69b7ab64ae6f2a98c8b0909a9b884b9449878b82bc4eb6dd18a7fc0.

Weak points for the judge:
- 0x626040: the element is taken to be the portal variation of 0x624FA0: same size and the same float and dword fields [verified]; 0x64F590 loads a portal and calls the insert code [verified: call; body read only at the start].
- 0x6264E0 and 0x626540: "enabled" for bit 1 of 0x58 comes from docs/94 and docs/99. docs/112 and 0x621110 use the same bit to choose portals that get a place in the world routing graph, so "leads out of the lot" is possible too. Who sets the bit was not found (the judge found it, see above).
- 0x626540: with bit 1 set the side is always 1, also when the word at 0x48 is another node [verified]. Why is not known.
- 0x6264E0: ecx is not used, although callers set it [verified].
- Names searched for in `other.csv` only (lists of earlier today): all seven of both parts are free.

## Batch 2, row pick (2026-12-25)
Listings and callers are in `l31b2/w` (`ADDR.txt`, `callers.txt`), so `show.sh 2` is not needed; it would write to `l31g2`, the folder of part 31-1b.
- 31-2a, `l31g5`, 7 rows, vertex formats and buffers: 0x619FD0, 0x61A300, 0x61A380, 0x61A530, 0x61A580, 0x61A600, 0x61A820.
- 31-2b, `l31g6`, 7 rows: 0x61EDC0, 0x61EE90, 0x61F120, 0x61F1F0, 0x622200, 0x622CB0, 0x6236D0. 0x6236D0 (767 instructions) calls 0x622CB0 (376), which calls 0x622200: read them together, from the bottom up.
- 31-2c, `l31g7`, 8 rows, routing and the portal search: 0x624680, 0x624880, 0x624900, 0x624990, 0x624B20, 0x624B60, 0x624D20, 0x624FA0.
- 31-2d, `l31g8`, 3 rows, routing: 0x625480, 0x625560, 0x625600.

## Batch 5, ninth and tenth row, judged (2026-12-25)
Approved, both (`l31b5e`), one name changed: 0x649890 RoutingNodes_AddOceanPortals (as drafted) and 0x64A950 RoutingNodes_MarkPondCrossings (draft: RoutingNodes_MarkFrozenPondCrossings). The frozen sha256 was right before the judging; the draft is kept in `prop0-frozen.txt`. The texts are unchanged. The blind reader (`ts3-lean`, `blindread/r16/in0.txt` only) described the same actions for both, medium; the judge read both bodies without a difference to the drafts.
- 0x64A950: "Frozen" went out of the name. The function and 0x641450 test for pond water, not for ice; that it is about frozen ponds rests on the option and path type names [inferred].
- Constants [verified, bytes]: 0x107A538 = 1, 0xF9A5AC = 0.5, 0xF988E8 = 0.0001, 0xFECDC8 = 0.1, 0xFECD9C = 0.25, 0xF98A58 = 2, 0xFECE48 = 0.595, 0xFECE44 = 0.888.

EA bug candidates, checked again in the listing (static only, none seen in the game):
1. **0x64A950, node without a pond flag: holds in the code, the dip mostly does not.** The node is a copy of the old previous node; the flags written at 0x64B35F go to the current node [verified]. But 0x64C7C0 takes the height for nodes without flag from 0xC6A540 when its second argument is 1 and the level is 0 or more (0x64CA26), with the same fifth argument 1 as for pond nodes (0x64C909); that argument raises the height to the pond level (0xC6A90C to 0xC6A982, 0xC61400) [verified]. The argument is the last one of 0x64E380: 1 at five of its six call sites. At 0x65E61D it is 0 only when 0x6243D0 is true (0x408 = 1 and 0x40C = 0x50) and the start level is 0; only then the height comes from 0xC6A250, which has no pond level [verified]. So no visible effect on normal routes [inferred]. docs/99 (pass 16) calls 0xC6A250 the common case for the other nodes: wrong for these call sites, for the merge.
2. **0x649890, no test after the node that ends the swim-in: holds** [verified: 0x649C08 to 0x64A2C8 appends it without the test at 0x649C4A]. When that node is the last deep one, the change back to shallow gets no portals. It needs nodes far enough apart; the usual spacing was not read [inferred].
3. **0x649890, get-out pair breaks the get-in pair: holds, with an exact range.** The walk back (0x649F14 to 0x649FAD) looks only at the distance, never at the type; the erase and type 0 follow at 0x649FB4 [verified]. 0x6495E0 turns deep runs up to 1.0 into shallow ones, measured from the first deep to the first shallow node, the same two nodes that are the anchors here [verified]. With the adult distances on a straight line the exit of the first pair lies nearer than 0.888 to the second anchor when the swim is shorter than 0.595 + 0.888 = 1.483. So for swims of 1.0 to 1.48 the exit is erased and the entry becomes a plain node: the route has a get-out without a get-in (or, with candidate 2, a get-in without a get-out). Just above 1.48 the exit can become the plain node while its entry stays, when all nodes after it are within 0.888 [verified: code and arithmetic; what the Sim then does was not read, inferred: a wrong or missing animation, or a failed route].
4. **0x649890, end of the path: holds.** Reciprocal root of 0 is infinite and infinite times 0 is not a number; no test between 0x64A398 and 0x64A479, and both places are written from it [verified]. It needs the last two nodes at the same x and z; no such case is known [inferred]. The overshoot: the old last node is dropped when it is at most D1 from the anchor, and the new end is D1 + 0.25 behind the anchor, so 0.25 to 0.845 past the goal for adults, with no obstacle test in this function [verified]. A later pass that corrects it was not looked for.

Small extra: when the walk back stops at a node, the last deep node itself is not in the new vector and is left out, also when it is farther than D2 from the first shallow node; the route then cuts that corner [verified: 0x649EF0 on; effect inferred].

Use [inferred]: ocean and pond routing; failed or odd looking swims in very narrow water. No crash, stutter or memory lead. No fix built.
Not checked: the splitter with a single portal, node spacing, other hooks, the EA exe 1.69.

## Part 31-5f (`l31b5f`), notes of the drafter (2026-12-25)
Rows 0x64B430 and 0x64BBD0, both called only by 0x64E380 with option 0x8000 (boat planning) [verified].
- Constants read from the exe [verified]: 0x1183538 = 0.75 (boat depth) and 0x1183540 = 0.5 (both in writable data, no writer looked for), 0xFECDEC = 3.25, 0xF988E8 = 0.0001 (squared distance that ends the halving), 0xF9A5AC = 0.5.
- For the judge, the points that are easy to get wrong: the order of the last two arguments of 0x6435B0 (the fifth is 1 when the old state is 0, the sixth is 1 when the boat must still be tested for room); the split node takes the near side of the change except when the new state is 0x800; 0x64BBD0 starts a run only at a change to 0x800, never at the first node.
- For the merge, docs/99 pass table: 0x64B430 also reads flag 0x2000 (it skips the depth test there) and writes 0x40 (with option 0x800) next to type 0xD and kind 0xA582; 0x64BBD0 only drops and adds nodes, it writes no flag.
- 0x64BBD0 loses the last node when a run starts there, because the kept nodes are never added at the end [verified: code]. 0x64B430 puts a boat node in front of each change it finds itself, so no case is known [inferred]. Not a player bug.
- Lead, not checked: a shoal between two pieces of boat water stays in the path as a shallow piece (0x64B57F to 0x64B5F8) [verified]. With docs/99 the splitter would make a wading part of it, so a Sim could leave the boat in the middle of the water [inferred, no case known].

## Batch 5, eleventh and twelfth row, judged (2026-12-25)
Approved, both (`l31b5f`), names and texts as drafted: 0x64B430 RoutingNodes_SplitAtBoatWater and 0x64BBD0 RoutingNodes_DropFirstBoatMetres. The frozen sha256 was right before the judging. The blind reader (`ts3-lean`, `blindread/r17/in0.txt` only) described the same actions for both, medium; the judge read both bodies and 0x6435B0 without a difference to the drafts. The argument order of 0x6435B0, the side of the split node and the start of a run are as the drafter noted.

The shoal lead, checked in the code (static only, not seen in the game):
- 0x64B430 keeps a shallow piece between two pieces of boat water: the state after it equals the last one that was not shallow (0x64B578), so the waiting nodes and the split node go into the new path (0x64B57F to 0x64B5F8, 0x64B9D3) [verified]. A shallow piece between land and boat water is dropped.
- The splitter 0x81A340 ends the boat part at the first node without flag 0x800 and kind 0xA582 (0x81A950 to 0x81A97D). A next node of type 0, 6 or 0xD with flag 0x80 then opens a WadePath part (0x81AAE1 to 0x81AC0E) [verified: code; the part names and the option are from docs/99 section 11.1]. A piece with 0x1000 only (depth under 0.5) does not take that branch; by docs/99 it is a plain walking part [inferred].
- 0x64BBD0 then starts a new run behind the shoal and moves the place where the boat starts again to 3.25 further on, or drops the nodes between when the run is shorter [verified: code]. The wading part can so reach into deep water [inferred].
- Open: whether the planner gives such a route at all. The water grid and the boat options may keep boat routes off shoals; the search was not read. So this is a candidate, not a proven bug.

Small extra: with a boat run shorter than 3.25, or one that changes lot before that, 0x64BBD0 keeps only its last node; the route goes straight there without an obstacle test in this function [verified: code; effect inferred].

Use [inferred]: boat routing; no crash, stutter, memory or save lead. No fix built.
Not checked: the boat search, other hooks, the EA exe 1.69.

## Part 31-5g (`l31b5g`), notes of the drafter (2026-12-25)
Rows 0x64C170 (only caller 0x64E380 at 0x64E3F3) and 0x64FF40 (used only inside the sort 0x6545A0 and its helpers) [verified].
- Drafted, frozen (`prop0.sha`, starts a405ef72), not judged. Blind input: `blindread/r18/in0.txt`, no name of ours in it.
- The float at 0x96C of the routing world is MinimumDistanceForBoatTravel [verified: 0x74B520 writes it; the default of 0x82F910 is 40, Boat.cs:1511 sets 110]. Options 0x40000000 and 0x80000000 come from bits 8 and 0x10 of the second option word, BeginAsBoat and EndAsBoat; 0x8000 from bit 2, EnablePlanningAsBoat [verified: 0x81B2A0 with 0x81C880, Route.cs:79].
- For the judge, easy to get wrong in 0x64C170: three pushes of saved registers are hidden or late, so the slots move by 4 and then by 8; the flag byte (0x2000) is set when the limit is larger than the length, not the other way round; the first water node of a run adds no length. In 0x64FF40 the answer is 1 when the first record is nearer.
- For the merge, docs/99 pass table: pass 5 (0x64C170) writes flag 0x2000 on short water runs, which pass 10 (0x64B430) reads; docs/94 has 0x96C without a meaning.
- Lead, small: the length of a run leaves out the segments between land and the first and last water node, so water a little wider than the minimum counts as too short [verified: code]; a Sim would then swim where a boat was allowed [inferred, not seen in the game]. Not a crash, stutter or memory lead.

## Batch 5, thirteenth and fourteenth row, judged (2026-12-25)
Approved, both (`l31b5g`), names and texts as drafted: 0x64C170 RoutingNodes_BarBoatOnShortWater and 0x64FF40 ShorelinePoint_IsNearerThan. The frozen sha256 was right before the judging. The blind reader (`ts3-lean`, `blindread/r18/in0.txt` only) described the same actions: medium for 0x64C170, high for 0x64FF40. The judge read both bodies, 0x6415F0, the pass order in 0x64E380, the option bits in 0x81B2A0 and the sort in 0x65CAD0 without a difference to the drafts.
- Easy to get wrong in 0x64C170: the three pushes before 0xC61670 are the last three arguments of 0x6415F0 (0, 0, 1), because 0xC61670 takes none; so the slots after it are 0xC off [verified]. 0x6415F0 can also give 0 on a lot because of the level or the lot test 0xB01470, whatever the depth [verified].
- 0x64FF40 also gives 0 when a distance is not a number [verified].

The water length lead, checked in the code (static only, not seen in the game):
- The length of a run leaves out the segments between land and the first and last water node: 0 at the first water node (0x64C3BD), then only the distance from the node before (0x64C3CA to 0x64C3EE); the land branch and the end of the path add nothing before the compare [verified].
- So a run of one water node has length 0 and gets flag 0x2000 at any minimum above 0, unless one of the two boat options spares it. A crossing without a node in the water makes no run and never gets the flag [verified: code]. Whether real paths have such crossings is open: the passes that split at water (0x64B430, 0x648BE0) run later [verified], but the node spacing of the planner and of the earlier passes was not read.
- The error is the two shore segments, so its size depends on the node spacing; the "a little wider" of the drafter holds only for close nodes [inferred]. Player effect: water slightly wider than the minimum is swum, not boated [inferred, not seen in the game].

Use [inferred]: boat routing; no crash, stutter, memory or save lead. No fix built.
For the merge: docs/99 section 10 calls flags 0x1000 and 0x2000 the UFO leg of a car route [inferred there]; 0x64C170 writes 0x2000 for short water, so that line needs a check.
Not checked: node spacing in the water, other readers of 0x2000, other mods' hooks, the EA exe 1.69.

## Part 31-5h (`l31b5h`), notes of the drafter (2026-12-25)
Rows 0x650530 (only caller 0x6512D0 at 0x65133B), 0x650590 (only caller 0x653330 at 0x65337B) and 0x6505D0 (only caller 0x6535E0 at 0x653648) [verified: call list and disassembly].
- Drafted, frozen (`prop0.sha`, starts bdcf42e7); judged in the section below. Blind input: `blindread/r19/in0.txt`, no name of ours in it.
- For the judge: the arguments of 0x650530 are first, top, position, value pointer, less function [verified]; less gets the parent first, the value second. The three copies end with plain ret, the caller clears the stack.
- 0x650590 and 0x6505D0 are not reached in the game [verified: callers]: their inserts are called only when the vector is full (0x65AB6D in 0x659BC0, 0x6542D5 in 0x654280), and a full vector takes the branch that makes a new block.
- The word PathCorner is ours [inferred]: 0x659BC0 stores the node index, a scale at 4, a direction at 8 and 0xC and a flag byte at 0x10 [verified: code before 0x65AB6D]. 0x659BC0 was read only around that call.
- Lead, small: in 0x659BC0 the scale of a corner grows as 1 / sqrt((1 + cosine of the turn) / 2), to about 6.3 just before the test value 0.95 at 0x65AA20; past it the scale is the fixed 1.4 of 0xFED3E4 [verified: code]. A path could be pushed out too far at an almost full turn back [inferred; the use of the scale and any later limit were not read, not seen in the game].
- No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: the rest of 0x659BC0, other hooks, the EA exe 1.69.

## Batch 5, fifteenth to seventeenth row, judged (2026-12-25)
Approved, all 3 (`l31b5h`), none rejected: 0x650530 GoalOrder_HeapSiftUp, 0x650590 StreetRunPoint_CopyBackward (drafted as PathCorner_CopyBackward) and 0x6505D0 LotEdgePortals_CopyBackward. The frozen sha256 (bdcf42e7) was right before the judging. The blind reader (`ts3-lean`, `blindread/r19/in0.txt` only) described the same actions, high for all three. The frozen text is in `prop0-frozen.txt`; sha256 of the corrected `prop0.txt`: 5cbf582e8961b98031023ff8406e5a9b3e186b4333e6c418958afcbb9a4c2ff9 (`t/judge5h.py`; the changed name and purpose texts were not read blind).
- 0x650590, name and purpose changed: the elements are not only corners. 0x659BC0 adds one for each street node of a run, also for straight places and ends, and the allocator name of the runs is Routing/WorldPlanPath/StreetRun [verified: disassembly]. The word StreetRunPoint is ours.
- 0x650530, purpose completed: the heap branch 0x652810 is called only when the depth count of the sort is used up (0x653855), so the function never runs with 28 candidates or fewer [verified: 0x6542E0 and 0x653790].
- "Not reached in the game" of 0x650590 and 0x6505D0 holds: a scan of the whole image for near calls, near jumps and stored addresses gives one call for each copy, each insert and the add 0x654280, and nothing else. Both adds call the insert only at end >= capacity (0x65AB1D to 0x65AB25, 0x654280), and both inserts go to the copy only at end not equal to capacity. End above capacity would need a broken vector [verified: code, static only].

Lead at 0x65AA20, still open:
- Verified: the scale is 1 / sqrt((1 + cosine of the turn) / 2), about 6.3 just before the test value 0.95, then the fixed 1.4. The scale is multiplied by a side offset of the run and by the direction, and the product goes to the shift of the node at 0xC and 0x10 (0x65AE78 to 0x65B0B5). A cosine below 0.05 also ends the run at that node (0x65ABD6 to 0x65ABE1).
- Inferred: a path could be pushed out too far at an almost full turn back. Not seen in the game. After the shift a loop with physics rays (0x65B142 to 0x65B270) can write another shift, only when the two side offsets of the run differ; whether it brings such a node back, and what later passes do, was not read to the end.

No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: a new fetch of the other branches (clash test on local refs only), other mods' hooks, the EA exe 1.69.

## Part 31-5i (`l31b5i`), notes of the drafter (2026-12-25)
Rows 0x650630 (only caller 0x6513C0 at 0x651439), 0x650690 (only caller 0x651450 at 0x651544) and 0x6507C0 (only caller 0x651550 at 0x6515E1) [verified: call list and disassembly].
- Drafted, frozen (`prop0.sha`, starts 0072a8dc); judged in the section below. Blind input: `blindread/r20/in0.txt`, no name of ours in it.
- For the judge: the arguments are first, top, position, value pointer [verified: pushes at the three calls]; 0x6507C0 has two more, the reference x and z by value [verified]. 0x64FF40 gets the parent first, the value second [verified]. All three end with plain ret.
- All three are heaps with the largest key on top, so the sorts are ascending [verified: compares at 0x65065A, 0x6506B0 to 0x6506C7 and 0x6507E8].
- Not reached with 28 elements or fewer [verified: 0x653B70, 0x654640 and 0x653E10 use up the depth count only in the loop for more than 28; with one element the count is 0 and the heap sort runs, but it does nothing below two elements]. How often a larger list uses up the count was not measured.
- For the merge: docs/99, section 10.2 step 5 (not 4.5, which has no steps) gives the depth count as `2*floor(log2 n) - 2`; the code gives `2*floor(log2 n)` [verified: 0x6543D0 to 0x6543D9 counts floor(log2 n) + 1 halvings, then takes twice that minus 2]. 0x6564D0 and 0x6545A0 do the same.
- No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: the meaning of the keys beyond docs/99 and the csv, other hooks, the EA exe 1.69.

## Batch 5, eighteenth to twentieth row, judged (2026-12-25)
Approved, all 3 (`l31b5i`), none rejected, no text changed: 0x650630 ClosestWaypoints_HeapSiftUp, 0x650690 LotEdgePortals_HeapSiftUp and 0x6507C0 ShorelinePoints_HeapSiftUp. The frozen sha256 (0072a8dc) was right before the judging. The blind reader (`ts3-lean`, `blindread/r20/in0.txt` only) described the same actions, high for all three. Tried to refute, all held [verified: disassembly]:
- Direction: the parent moves down only when the value is strictly larger (0x65065A to 0x650662, 0x6506BE to 0x6506C7) or the parent strictly nearer (0x6507E8 to 0x6507EF; 0x64FF40 gets the parent first). Equal keys stop, and so does a float key that is not a number. The largest or farthest is on top; the heap sorts 0x652900, 0x652980 and 0x652B40 then give ascending lists.
- Element sizes: 0x20 (shift by 5, 8 dwords copied), 0x1C (index times 7 times 4; the byte at 0x1B is not copied) and 6 (index times 3 times 2, a dword and a word).
- 28 elements: the sort loops run only above 28 (0x653B87, 0x654667, 0x653E34), and only they lower the depth count. A list of 2 to 28 starts with a count of 2 or more, so the heap sort is not called; a list of one has the count 0, but both heap steps leave at once below two elements. The limit is on the whole list: in a longer list the heap sort can get a part of 28 or fewer.
- The second sort of the waypoints takes at most 6: 0xFED3D0 holds 6 (0x659918 to 0x659922, 0x659A48 to 0x659A52).
- Callers: a scan of the code section for near calls and near jumps and of the whole image for stored addresses gives one call for each of the three rows, and nothing else.

Merge note on the sort depth, checked again and kept: 0x6543D0 to 0x6543D7 halves the count until it is 0, floor(log2 n) + 1 times, and 0x6543D9 takes twice that minus 2, so the depth is `2*floor(log2 n)` [verified]. The line to correct is docs/99, section 10.2 step 5; section 4.5 has no steps.

No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: how often a long list uses up the depth count, a new fetch of the other branches (clash test on local refs only), other mods' hooks, the EA exe 1.69.

## Part 31-5j (`l31b5j`), notes of the drafter (2026-12-25)
Rows 0x650830 (callers: 0x653A50 at 0x653AF6 and 0x653B54), 0x6508A0 (callers: 0x74E110 at 0x74E181, 0x755AB0 at 0x755CAC, 0x7596E0 at 0x7598A5) and 0x651640 (only caller 0x6522F0 at 0x652319) [verified: scan of the code section for near calls and jumps and of the image for stored addresses, and disassembly].
- Drafted, frozen (`prop0.sha`, starts 51632e8e); judged in the section below. Blind input: `blindread/r21/in0.txt`, no name of ours in it.
- 0x650830: arguments first, last, destination [verified: 0x650830 to 0x650839 with the hidden push of esi]. Not reached [verified: 0x6578F0 goes to its grow path at 0x6578FC when the vector is full, and both its calls in 0x659BC0 come after an end-not-below-capacity test (jumps at 0x65A609 and 0x65AC31); 0x653A50 and 0x654720 have no other callers].
- 0x6508A0: the word RoutePoint is ours. The same record holds start points and goal points: 0x74E110 passes it as the start of 0x82E340, 0x7596E0 appends it to the goal list with 0x654350 [verified: disassembly]. Field meanings come from docs/93, docs/94 (I-94-101) and docs/98, not from this function; only the default values are read here. The default priority 1.0 is the float at 0x107A538 [verified].
- 0x651640: arguments first, last [verified: 0x651643 and 0x65168A with the stack lowered by 0x1C]. The largest score goes to the end, as the heap has the largest on top (0x650690, judged).
- No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: the dword at 0x30 of the point record, who else builds that record without this constructor (0x759560 does it in line), other mods' hooks, the EA exe 1.69.

## Batch 5, twenty-first to twenty-third row (`l31b5j`), judged, held back (2026-12-25)
0x650830 StreetRunPoint_Copy, 0x6508A0 RoutePoint_ctor and 0x651640 LotEdgePortals_PopHeap: the text holds, but the rows are **not in the csv**, because other branches already name the three addresses (see the overlap below). The frozen sha256 (51632e8e) was right before the judging. The blind reader (`ts3-lean`, `blindread/r21/in0.txt` only) described the same actions: high, medium, high. Tried to refute, all held [verified: disassembly]:
- 0x650830 is not reached. A scan of the code section (near calls, near jumps, near conditional jumps, also into the middle of the body) and of the whole image for stored addresses gives only 0x653AF6 and 0x653B54, both in 0x653A50. That is called only from 0x654747 (in 0x654720) and 0x657932 (in 0x6578F0), and 0x654720 only from 0x657927 (in 0x6578F0): all in the branch for a vector with room. The two calls of 0x6578F0 (0x65A658, 0x65AC91) are entered only by the jumps at 0x65A609 and 0x65AC31, taken when the end is not below the capacity of the same vector; no other jump in 0x659BC0 lands in those two blocks. The grow path uses 0x653FE0 and 0x653A00, which call 0x652530, not 0x653A50. Not covered: an address computed at run time.
- 0x6508A0: the float at 0x107A538 is 1.0. The fields are seen where the callers fill the record: 0x7596E0 writes position 0, direction 0x10, priority 0x20, level 0x24, slot hash 0x28 and tag 0x2C; 0x755AB0 writes priority, level and slot hash. In 0x74E110 the record is the third stack argument of 0x82E340 (0x74E252; stack counted with the returns of 0xC6A250, 0x939560 and 0x81CB60) and holds the first x and z of the call, so it is the start point.
- 0x651640: argument order for 0x651450 is first, top 0, count less one, position 0, value. 0x6522F0 calls it only while more than one element is left. 0x6564D0 gives a depth of 2 or more for 2 to 28 elements, so the heap sort is not called for such a list; for one element the depth is 0, but then this function is not called. In a longer list the heap sort can get a part of 28 or fewer.

**Overlap, an earlier claim was wrong** [verified: git, local refs]. `t/ov.py` and `t/clash31.py` read only `docs/data`. The branches `feature/fn-names-lots-1224`, `-map-1224` and `-resource-1224` (local and on dev, not on master; commits c27dce2b92 and 3456934aaa) name functions in `tools/ghidra/symbols/ts3w-1.67.*.csv`. There 195 of the 300 rows of this lane have a name: 80 of our 120 csv rows (one with the same name) and 115 of the 180 others; 133 of the 195 are marked unverified there. The three rows here are Rec14_CopyRange (verified), GoalPointQuery_ctor (unverified) and Heap_Pop_Rec1C (verified). Other lanes overlap too: `python game-copy/names2/l31b5j/j/dup.py` from the worktree root prints the counts for each lane.
- For the merge: one name for each address has to be chosen. 0x650630 is called a minimum heap there; the largest key is on top [verified: 0x65065A to 0x650662, judged in `l31b5i`].
- To add the three rows if ours are wanted: put the addresses in `l31b5j/approved.txt`, then `python addlane.py 31 l31b5j`.

No EA bug found in the three rows. Use [inferred]: routing; no crash, stutter, memory, save or clouding lead. No fix built.
Not checked: a new fetch, branches without `fn-names` in the name (except master), the dword at 0x30 of the point record, other mods' hooks, the EA exe 1.69.

## Part 31-5j added (2026-12-25)
The three held rows are in the csv; the overlap is settled by the rule in the lane handoff. The `conflict` field now holds the old name for every row of ours that has a different one. Of the rows added before, only 0x62F070 was read again: world to lot is right, the old name Lot_LocalToWorldE4 has the direction wrong [verified: disassembly of 0x62F070; the matrix comes from the evidence in its csv row]. Still to read again, the old names seem to mean something else: 0x625480, 0x62C670 and 0x644560; the other pairs were only compared by name.

## Part 31-5k (`l31b5k`), notes of the drafter (2026-12-25)
Eight rows, drafted and frozen, not judged: 6517C0 652980 653790 653E10 664DD0 668DF0 688C50 688D50. Callers are in the rows [verified: `ix.py c`, disassembly].
- 0x688C50 and 0x688D50: the class is the one built by 0x688B70 (table 0xFF0594), not the roof solver 0x6895E0; "wall" comes from the tag Renderer/AOWallSolver/WallTexelPool in 0x689400.
- 0x688C50: check the meaning of index 2 in 0x6AAFC0; the key 0 is what 0x5BFB90 returns in this exe.
- 0x6517C0: not read to the end: 0xC47730 (which wall places the key byte 0xF stands for) and the meaning of the node types 0xC, 0xD and 0x17.
- 0x668DF0 returns the first entry instead of the end after it removes the last of two entries. The only caller does not use the answer, so a player sees nothing [verified: 0x668F20].
- EA bug lead at 0x688D50, **not proven**: the byte at 0x54 is set after the first fill, and 0x689400 does not clear it when it replaces the texture by a higher one. The new texture would then not be filled with white, so walls could show wrong shading until the solver has written them. Not checked: other writes to that byte, whether all texels are written before use, whether the texture ever grows on one object.
Not checked: other mods' hooks, the EA exe 1.69.

## Part 31-5k (`l31b5k`), judged and added (2026-12-25)
Approved, all 8; no name changed, none rejected, no double, two texts corrected after the blind reading (`t/judge5k.py`). The frozen sha256 (eedd6c91) was right before the judging; the frozen text is in `prop0-frozen.txt`; the corrected `prop0.txt` starts e81b2d93. Two fresh blind readers with 4 rows each described the same actions: high for 0x652980, 0x653790, 0x653E10 and 0x664DD0, medium for 0x6517C0, 0x668DF0 and 0x688D50, low for 0x688C50 (steps agree, the meaning cannot be seen in the input).
- 0x664DD0, draft wrong: the table is the one at 0x3C, not 0x30, of the object at 0x20 of the tree [verified: 0x666EBF to 0x666F3A]. The one at 0x30 holds the waiting adds: 0x666A40 passes the entries of 0x3C to 0x666750 and those of 0x30 to 0x665C50 [verified].
- 0x688D50: the byte at 0x54 means "filled and not written since": 0x68B810 clears it at 0x68B912 before it writes [verified].
- 0x688C50: the float at 0x1020A7C is 1.5 [verified].

**EA bug lead at 0x688D50: refuted as written, a narrow rest is open.** The solve step 0x68B810 (slot 0x1C of the table 0xFF0594) clears the byte at 0x54 each time before it writes, so a texture that replaces a written one is filled [verified]. Rest: when 0x689400 replaces the texture by a higher one before any solve step wrote to it, the byte is still 1 and the new one is not filled [verified in 0x688D50 and 0x689400]. A first step with the dword at 0x14 not 1 goes over all walls of the room record at once [verified: loop at 0x68B923]. Not checked: whether this order happens in a game, whether the texture is drawn before that step, whether every texel that is read gets written.

**Old names read again** [verified: disassembly]; ours are right, no row changed:
- 0x625480: returns only the side mask, not a distance; the distances only choose between two sides. Old name Lot_DistanceOutside is wrong.
- 0x62C670: the bool decides whether new load and save maps are made. The load functions 0x62C920 and 0x62CB20 pass 1 (pushes at 0x62C925 and 0x62CB2B), 0x63C620 and 0x635B70 pass 0, so it is no save mode. Old name PathPlanner_SetSaveMode is wrong.
- 0x644560: returns yes or no and changes no node, so nothing is merged. Old name PathPull_MergeCollinearAnchor is wrong.

No new EA bug found in the 8 rows. Not checked: the bytes for each texel of texture format 0x10 (the fill 0x7D2D40 takes the width as a count of bytes), a new fetch of the other branches, other mods' hooks, the EA exe 1.69.

## Part 31-5l (`l31b5l`), judged and added (2026-12-25)
Approved, all 10; no name changed, none rejected, no double, two texts corrected (`t/judge5l.py`). The frozen sha256 (3bc4970b) was right before the judging; the frozen text is in `prop0-frozen.txt`. Two fresh blind readers with 5 rows each described the same actions; confidence low for 0x688A20 (steps agree, the meaning cannot be seen in the input), medium for 0x688AA0, 0x688AF0, 0x688B90 and 0x689230, high for the rest.
- 0x688A20: the field names are right; 0x6883A0 reads them into 0xC, 0x10, 0x14 and 0x18, and 0x6886C0 sets 8, 19, 7 and 5 there [verified].
- 0x689230: top angle less bottom angle, times 2 divided by pi [verified]. That the three floats are bottom, top and distance stays [inferred]: the virtual call in 0x689EA0 that fills them was not followed.
- 0x651A50: node type value 0x15 and the score with the factor 100 are right [verified]; what builds nodes of type 0x15 was not looked up.
- 0x688B90 also sets the root table 0xFB2CBC at the end [verified]; added to the text.

**EA bug lead at 0x651A50: the fault is proven in the code, whether it happens in a game is open.**
- The outputs are not filled before the calls: 0x656A70 writes nothing to its four slots before 0x656DCD and 0x656E09, so they hold old stack values, or the points of the lot before [verified: listing from 0x656A70 to 0x656E10].
- The two points are the centres of 4 by 4 cells of the water grid (0x66D7E0). They are equal only when the water path has one cell. 0x671930 gives such a path when start and goal cell are the same (0x620560, at 0x6205B3) [verified].
- The first call of 0x656A70 (0x6611A1) leaves this case out: it compares the two cells before [verified]. The second (0x661308, a world path of one node of type 0x14) does not compare them [verified].
- Then, when the cell is water and lies in a lot with a usable edge waypoint, both calls answer 1 without a position, and 0x656A70 plans through the lot with undefined points [verified in the code]. Effect for a player [inferred]: a boat or swim route that fails or takes a wrong way.
- A waypoint exactly at A alone is harmless as long as another waypoint is usable; the other one is taken [verified].
- Not checked: whether a start and a goal in one cell can reach 0x661308 in a game, for example through an earlier test in 0x65E0D0.

No other new EA bug found in the 10 rows. Not checked: other mods' hooks, the EA exe 1.69.

## l31b5m (2026-12-25): 689310 689B90 68A180 68A1E0 68A270 68A2C0 68A330 68A400 68AD30 68B010
10 accepted, none renamed, rejected or duplicate; two blind readers agree on the action of all ten. One text changed after the freeze: 0x68A400 now names 0xADC0D0 (slot 7 of the table 0x1068110) and 0xBEC160 as the way the roof heights reach 0x688F10. `t/clash31.py`: no name clash. Use: wall and roof ambient occlusion.

Possible EA bug at 0x68A400: the code fault is proven, the reach in a game is open.
- No guard for a height range of 0 [verified: 0x68A400, 0x688F10, 0x689D70]: the factor becomes infinite, 0 times infinite is not a number, the clamp in 0x689D70 lets it through and the stored byte is 0, for every roof texel.
- A lot without roof texels is safe [verified]: the heights stay -1000 and 0x689D70 skips the factor for them.
- Reach: 0xBEC160 samples each roof at texel centres. The settings default to 2 texels and 0.5 m per texel (0x6886C0; AO.ini can change them, not read). 0xADACB7, in the code of the lot LOD maker, sets the flag that halves the texels and 0xADA533 clears it. Then a small symmetric roof, for example a gable two tiles wide as the only roof, could give one height [inferred]. Not read: the bounds with eaves, the lowest slope the game allows, whether the solver runs with the flag set.
- Effect [inferred]: that roof is too dark, perhaps only in the lot LOD picture.

## l31b5n (2026-12-25): 68B2B0 68B9B0 68BA00 68BA30 68BA60 68BAC0 68BAF0 68BB50 68BBB0 68BC20
10 accepted, no name or text changed, none rejected or duplicate. `t/clash31.py`: no name clash. Use: wall ambient occlusion (0x68B2B0) and box helpers.

- One reading, not two: the judge wrote `blind/out0.txt` from the bodies before the draft was opened, no separate blind reader ran. The csv still says "blind second namer" for these rows. For 0x68B2B0 the judge had seen the names of callees and callers and the "to test" line of the handoff, so that row is less independent; its arithmetic was worked out again from the listing. The nine others are short and follow from their own code.
- Tested in 0x68B2B0 [verified]: row 0 is at the ceiling; the settings at 0x28 and 0x2C belong to the roof, 0x30 and 0x34 to the ground (labels in 0x6883A0); a height below the row counts with -2 times the difference; the last row skips the factor. 0x68BA60 answers 0 and writes nothing without overlap. 0x68BBB0 sets negative half sizes to 0, 0x68BC20 does not.
- `t/old31.py w` had emptied the hand-written `conflict` of 68A330, 68A400 and 68B010 ("branch auto"). They are restored and the script now keeps such notes.

Possible EA bug at 0x68B2B0, for a wall of more than 3 from floor to ceiling:
- The rows stand for two different heights [verified: disassembly]. The roof distance and the sampled occlusion spread them over the full height, the ground value only over the upper 3.
- Effect [inferred]: on such a wall the soft shading near the ground or near the roof sits at the wrong height. Looks only, no crash or save effect.
- Not read: how the wall mesh maps the texture, so which of the two is right, and which walls in a game are higher than 3.

## l31b5o (2026-12-25): 68BCA0 68C050 68C110 68E8B0 68E940 68EAE0 68EC60 68F020
8 accepted, none rejected. The judge wrote `blind/out0.txt` from the bodies before the draft was opened (sha checked); no separate blind reader ran, and the judge saw the names of callers and callees. The csv still says "blind second namer". The meanings agreed on all 8. The frozen draft is `prop0-frozen.txt`; `prop0.txt` has two changes, so `prop0.sha` fits the frozen file only:
- 0x68E8B0: name now ShaderRenderDataArray_SetVectorArray, like ShaderRenderDataArray_BeginStamp (0x799D10) on the same table.
- 0x68EAE0: "vertex buffer" is now verified: 0x68F660 passes number, buffer and offset to Device_SetStreamSource (0x60F020).

Possible EA bug at 0x68EC60: the code fault is proven, the reach in a game is not.
- When it replaces a material, it releases the dependency of the new material instead of the old one [verified: 0x68EC9B pushes the new one; 0x690F20 and 0x68FC20 push the old one]. The new material is then not tracked and the entry of the old one stays.
- Reach: no replacing path found. 0x6DA240 has two calls, one or the other for each drawable [verified]. 0xBA0470 builds a new model with 0x6D4C80 before it calls 0xB9E5D0 [verified], so the field at 0x30 should still be 0 there [inferred: that 0xB9E5D0 gets the drawables of that new model was not traced to the end].
- Effect if it were reached [inferred]: the model follows the loading state of the wrong material. The entry is also linked into the notifier of the old material, and the notifier part of the material destructor 0x6CA0F0 is an empty function (0xC0FD60) [verified], so a later unlink could write to freed memory. Not read: 0x6C9A30 and 0x731CF0, which that destructor also calls. No crash is claimed.
- No bug at 0x68C050: the fourth lane is not 1, but 0x68D5D0, 0x97FE00 and 0xB18610 use only x, y and z in the code after the call [verified; the last two bodies were not read whole]. The uses in 0x6F24A0 and 0xB199A0 were not read.

## l31b5p, judged 2026-12-25
12 rows, all added. The judge read the bodies and wrote its own answers before it opened the draft; it was one agent, so the blind reader and the judge are the same.
- Changed 0x691030: Drawable_CreateMaterialVariant became Drawable_SetMaterialFromSet. No copy is made: slot 10 (0x6D8B40) finds the entry for a key and slot 5 (0x6D7FF0) returns the default entry, both with a new reference [verified]. 0x6D93C0 makes the object behind the interface and stores the string Renderer/MaterialSetList in it [verified].
- Changed 0x694160: BlitData_SetSizeAndOffset became BlitData_SetSizes. The caller 0x6943C0 passes 256.0 four times, the size of its tiles, and writes the offsets to 0x1158970 and 0x1158974 itself [verified].
- Meaning still unproven, the action is proven: the vector of 0x68F9C0, the 16-byte key of 0x6930C0 (0x941FC0 gives it to 0x54C010), the first vector of 0x696C30.

Possible EA bugs (code faults verified, reach in a game unproven):
- 0x696910: the answer of the index buffer lock is not tested. 0x616BB0 returns 0 when there is no buffer or the lock fails; with a triangle count above 0 the next read is near address 0 or at the index offset: crash. A player would need a failed lock while 0x696D90 builds instancing buffers.
- 0x696910 with count 0: lowest is 0xFFFF and highest 0, so 0x696D90 stores a vertex count of 0xFFFF0002. Whether a part without triangles gets there was not read.
- 0x696AE0: the material at 0x2C of the drawable goes to 0x6C9440 without a null test, and that reads 0x64 of it at once: crash for a drawable without a material. 0x6974F0, 0x6973B0 and 0x696D90, which build the part, do not test the material either [verified]; a test before 0x6F9FF2 was not looked for.

## l31b5q, judged 2026-12-25
12 rows, all added, no name changed, none rejected: 696C60 6970B0 697100 697190 697240 697840 697D90 697E10 69D460 69D7E0 69D880 69D910. The judge read the bodies and wrote `blind/out0.txt` after the sha check and before it opened the draft; no separate blind reader ran, and the judge saw the names of callers and callees. The csv still says "blind second namer". The frozen draft is `prop0-frozen.txt`.
- Text changed at 0x69D880, 0x69D7E0 and 0x69D910: the entries of 0x40 bytes are groups of occluders, not cells. 0x69E310 makes one entry for each group, with the bounding sphere of its occluders, the squared radius at 0x10 and the square of radius plus 0.8 at 0x20 [verified]. 0x69E070 makes the lists with the larger one, 0x69D910 tests the smaller one.
- Text changed at 0x697840: 0xC6B500 calls it for two objects, at 0x90 and 0x94 [verified].
- Text changed at 0x697100: the call in 0x697480 cannot run in practice, that code starts only when 0x11D0114 is null [verified].
- Still unproven: the meaning of the vector of 0x696C60, that the vector of 0x697D90 is a colour, and that the start in 0x69D910 is the light.

Possible EA bugs:
- 0x697240 calls 0x6971C0 with the pointer at 0x11D0114 without a null test. 0x697190 sets that pointer to 0 at the shutdown of the render system (0x6E3770) and frees all batchers without a look at their use counts [verified]. A model with instancing data that is freed later would write to freed memory and then read near address 0: crash. Reach unproven: only while the game closes, and no model that outlives the render system was found or looked for.
- 0x69D910 with 0x69D7E0: the kept occluder can never speed anything up. The only caller 0x69FCE0 releases it and clears 0x68 just before each call, so 0x69D7E0 never runs from there [verified]. Effect: lost time in the light computation, no wrong picture; the time was not measured. If somebody keeps the occluder as a fix: 0x69D7E0 multiplies its light in and the walk multiplies it in again, so the shade of an occluder that lets light through would count twice [verified arithmetic].
- Not a bug on what was read: an occluder would count twice only if it is in two groups. No such case was seen; 0x6C7010 adds one group for each entry of its list, and what makes the groups was not read.

## Part l31b5r (2026-12-25)
12 of 12 rows accepted: 69DFF0 69E6D0 69E710 69E770 69E860 69E8A0 69E950 69EB00 69EB70 69EBA0 69EC40 69ED20. The judge read the bodies first and wrote `blind/out0.txt` before opening the draft and the sealed notes. The action agreed in all 12, no name was changed. Text corrected in 5 rows after the freeze (frozen copy: `prop0-frozen.txt`): 69DFF0 (the start is the mean position of the batch of samples, 0x69F1E0), 69E6D0 (relation 0 also holds for an outside room on a lower level), 69E710 and 69E770 (viewed level and active lot marked inferred), 69E950 (callers 0x69EB50 and 0x6A17F0 added).

Use: light computation of rooms (stutter: 69E8A0 is the time limit of the computation, 69E770 the order of the rooms).

Possible EA bugs:
- 69EC40 [verified: disassembly]: at a mean of 0.01 the factor jumps from 1 to about 0.5, so a sample just below the limit comes out twice as bright as one just above it. The player can hardly see it: at most 0.005 of brightness [inferred].
- 69E950 [verified: disassembly]: the answers of both texture copies (0x6A8FD0) are ignored, and 0x6A0E00 goes on as if the result was stored. A failed copy would leave old light in the room until the next change; that a copy fails in play is not proven.
- 69DFF0 with 0x6A30B0: walls are sorted out once for a batch of 4 or more samples, from their mean position. Samples off the mean could miss a wall and get light through it [inferred; the users of the list were not read to the end].

Not checked: who writes 0x29C of the lot renderer (source of the level at 0x284), and the unit of the time in 69E8A0.

## Part l31b5s (2026-12-25)
12 of 12 rows accepted: 69EDD0 69EE30 69EE90 69EF70 69F0D0 69F540 69F5F0 69F650 69FC40 69FD60 6A00A0 6A0230. The judge wrote `blind/out0.txt` from the listing before opening the draft and the sealed notes. One blind answer was wrong and was settled in the disassembly: at 0x69F615 the two proxy calls run when the quality in work is the best one, not when it differs. Corrected after the freeze (frozen copy: `prop0-frozen.txt`): 69EDD0 is `LightingRoomEntry_ctor` (spelling of the other rows); text of 69F0D0 (an empty list gives -99), 69F650 (last row in the unused mode) and 6A00A0 (below 0.0005, not "not above").

Use: light computation of rooms (stutter), thumbnails (69F540).

Possible EA bugs:
- 6A00A0 [verified: disassembly]: the lowest colour is added times the difference of the sums and the difference is not divided by the sum of the lowest colour. So the result can stay below the lowest colour when that sum is under 1, with a jump at 0.0005. Effect: very dim rooms darker than fully dark ones [inferred; the values of the settings were not read].
- 6A0230 [verified: disassembly]: when all lights give 0 in slot 12 and the samples are 0, it stores 1.0 / 0 = infinity in 0x160. In 0x6A0F50 0 times infinity is not a number, 0x6A00A0 passes that through (the test just before 0x6A0160 does not catch it), and the limit after it makes 0 of it. Effect: a black room instead of the lowest ambient colour [inferred]. That a room gets there in play is not proven.
- 69F540 with 0x6A5BF0 (it wants quality 2, but the best quality is 1 when the byte at 0x11D0C5D is set) [comparison verified]: 0x6A5BF0 would never answer 1 and the thumbnail job in 0xD59C10 would not go on. Not shown to happen: the only two absolute references to that byte are reads.
- 69F650 [verified: disassembly]: in the mode of the byte 0x11D02E4 the loop at 0x69F7F0 never moves its pointer, so the last row is not smoothed. No effect for players: the byte is 0 and its only absolute reference is a read.
- 69F0D0 with an empty tile list gives the size -99, which the unsigned tests in 0x69EF70 and 0x6A0F50 let through. The caller 0x6A7CF0 gets or makes a room just before it adds a tile to it, so no empty room was found there; other makers of rooms were not read [inferred].

Not checked: 0x6C6AB0 (adds lights), the values of the settings at 0x11D0A70 to 0x11D0C50.

## Part l31b5t (2026-12-25)
8 of 8 rows accepted: 69EED0 69F160 69F1E0 69FA40 69FCE0 6A03C0 6A0640 6A0680. The judge wrote and hashed its own answer (`own.txt`, `own.sha`) before opening the draft and the sealed notes. It had read the callers and the csv rows of the neighbours by then, so it was not a reader of the blind input alone. `blind/out0.txt` is that answer in four fields; the confidence words were added after the notes were open. The actions agree on all rows. Two names differed because the judge did not know the meaning of the byte at 0x19; settled in 0xAEA680: the list with the label fogOfExplorationRooms goes to 0xAE93B0, then 0xADC8C0, 0x6A5E00 and 0x69F160 [verified: disassembly and string]. Corrected after the freeze (frozen copy: `prop0-frozen.txt`): 6A0640, 0x6AC880 does its work only when the dword at 0x11D0D10 is not 0. Bottom is 0x11D0D68 and Top 0x11D0D80 [verified: the registration at 0x6B5464 to 0x6B5487].

Use: light computation of rooms (stutter: 69EED0 and 69F160 throw work away and start again), fog of exploration.

Possible EA bugs:
- 69FA40 with 69E950 [verified: control flow and references]: the last loaded set (0x11D0504) stays when a computation is thrown away (69E950 with 0), so the next lock for the same room and quality skips the copy and starts on half written work textures. Its only writers are 0x6A4650, called only from 69FA40, and the start code at 0xF819D1. Effect not proven: the later steps may write every texel again. That a new texture set at the address of a freed one is taken as loaded is [inferred].
- 69FA40 [verified: control flow]: when the first copy works and the copy of the set at 8 fails, or the first copy fails after some of its four textures, the work textures hold the new room but 0x11D0504 still names the old set, whose next lock skips its copy. That a copy fails in play is not proven.
- 69FA40 with 0x6A3C90 [verified: control flow]: when it answers 0 the computation goes to step 8, where 0x6A0E00 ends in 0x69EA70, which notes the quality as finished (0x100). So a failed copy or lock counts as computed light, and the room keeps old or empty light until it is computed again. That a lock fails in play is not proven.
- 69F1E0 has no test for an empty list (0 / 0); its only caller needs 4 or more samples, so it cannot happen [verified].

Not checked: the value and name of the setting at 0x11D0C50 (0 in the file, no other absolute reference than the four reads); the other caller of 0xAE93B0 (0xAE9B55 in 0xAE97C0); whether the later steps write every texel.

## Part l31b5u (2026-12-25)
8 of 8 rows accepted: 6A06F0 6A0780 6A0800 6A0E00 6A0F00 6A0F50 6A1660 6A17F0. The judge wrote and hashed its own answer (`blind/out0.txt`, `judge/out0.sha`, 75700b3f) before opening the draft and the sealed notes. It had read callers, callees and csv names of the neighbours by then, so it was not a reader of the blind input alone. The actions agree on all rows; the names differed only in wording and the frozen draft names were kept.

Use: ambient light of rooms, effect particles (6A0780, 6A0800), end of a light computation (6A0E00).

Possible EA bugs, each read again in the disassembly by the judge:
- 6A0780 and 6A16C0 [verified: disassembly]: 0x6A5880 turns the point into grid coordinates to find the tile, but 0x6AA740 gets the raw x and z, whose fractions pick the part of the tile. 0x6A1510 uses the turned point for both. Effect: on a lot that is rotated or not on whole coordinates, effect particles can test the wrong part of a split tile, and the 0.1875 floor height can be missed or added wrongly [inferred].
- 6A0F50 [verified: control flow]: only tiles with an even offset in x and z from the corner of the room are sampled. A room without such a tile (a plus of 5 tiles) gets sum 0, so the lowest ambient colour although it has lights. With an empty wall list also 0 / 0, which the limits turn into 0 (black). Effect: small rooms of odd shape too dark [inferred].
- 6A0F50 [verified: disassembly]: with lights and the byte at 0x19 set, 0x130 and 0x140 are multiplied by the fog setting without being computed first, so every computation scales them again until 0x6A0F00 runs. New in the judging: 0x110 and 0x120 get the factor twice, once inside 0x160 (end of 0x6A0230) and once at the end of 0x6A0F50; a room without lights gets it once. Effect: rooms in the fog of exploration too dark or uneven [inferred; the value at 0x11D0C50 was not read, 1.0 would hide it].
- 6A0F50 with lights does not call 0x69FF20 [verified: its two callers are 6A0F24 and 6A0FB8], so the probe colours keep the value from the old 0x120, or 0 after the constructor 0x6A20D0, until a floor colour changes. Writers of 0x130 and 0x140 were searched in 69D000 to 6AE000 and 6C5000 to 6C8000 only. Effect: light on objects lags behind the room [inferred].
- 6A0F00 [verified: disassembly]: the answer of 0x6A42F0 is used without a test for 0; the other five callers (69EED0 69F160 6A0E00 6A17F0 6A2740) test it. With 0 the game would crash in 0x6C5400. That it can be 0 there is not proven.

Not checked: the value and name of the setting at 0x11D0C50; A9EB00 and A9EAB0 (source of the bytes 0x89 and 0x88); when 0x6A61A0 runs compared with the first computation of a room; nothing was seen in play.

## Part l31b5v (2026-12-25)
8 of 8 rows accepted: 6A18B0 6A23A0 6A2490 6A2740 6A2E20 6A3500 6A37F0 6A3A30. The judge wrote and hashed its own answer (`blind/out0.txt`, `blind/out0.sha`, fb98f09f) before opening the draft and the sealed notes. It had read callers, callees and csv names of the neighbours by then, so it was not a reader of the blind input alone. The actions agree on all rows; the draft names were kept. Three phrases of the draft were corrected in `prop0.txt` (the frozen text is `prop0-frozen.txt`): the first texture flag of 6A18B0 needs dword 0x88 of the solver to be 0; 0x63C is a light scale (3/255 times 2, 2 or 1 by format, read by 0x69FD60), not a texture scale; 0x6A2800 never answers 0.

The callees the drafter had not read in full: 6A0430, 6A2800, 6A31D0 and 6AABE0 were read by the judge and carry the claims. 6A09F0 was not read; no accepted row rests on what it does.

Use: steps 0 and 2 of a room light computation, floor and ceiling light, room walls, light probe of a room.

Possible EA bugs, checked by the judge:
- 6A18B0 [verified: control flow]: the byte 0x629 is only ever set (0x6AA120), never cleared, when the solver byte 0x288 goes back to 0 (0x6A5EF0 writes it and restarts all rooms). The only uses of 0x629 by room offset in 69C000 to 6CA000 are the tests in 69E950 and 69FA40. So a room that was once computed with the byte set goes on locking the four shared 64 by 64 textures and computing step 7 with old settings. Effect: wasted time in light computations of lots that became inactive [inferred].
- 6A2E20 [verified: disassembly]: when 0x69EE30 could not make the proxy (no renderer or light manager) 0x154 stays 0 and the position is written to 0x20 of it: a crash. That this happens in play is not proven; at most during start or shutdown [inferred].
- 6A2E20 with 6A2800 [verified: disassembly]: both ends of 6A2800 answer 1, so the branch that removes the proxy is dead code. No effect known.
- 6A37F0 [verified: disassembly]: only a place without a tile takes off the texel offsets at 0x24 and 0x28 of the record. 6A18B0 sets no offsets for 0x180 and 0x270, so no effect was found [inferred].
- Refuted: the pointer at 8 of the room given to 0x6A93E0 without a test. The constructor 6A20D0 stores the fifth argument there, and its caller 6A65B0 passes the address of solver + 0x220, never 0 [verified: disassembly].

Not checked: the writers of 0x629 through another base than the room; whether the mode 2 pass (record 0x450) is ever active (no use of 0x539 by room offset in 69C000 to 6CA000); nothing was seen in play.

## Part l31b5w (2026-12-25)
8 of 8 rows accepted: 6A3B80 6A3EC0 6A3FA0 6A4180 6A45E0 6A4E10 6A4FA0 6A50F0. The judge wrote and hashed its own answer (`blind/out0.txt`, `blind/out0.sha`, ec19a3f6) before opening the draft and the sealed notes. It read the blind input in two passes, but one agent did both, and it had read callers, callees and csv names of the area first. Four names were the same; the other four differ in words only.

Read by the judge beyond the draft: 0x6895C0 (clears the wall map once, sets the state at 0x14 to 0) and 0x688920 (runs slot 7 when the state is not 2 and the owner is ready) confirm "restart, then step" in 6A4180. 0x69D4C0 and 0x6A09F0 were read to the end. For 6A4FA0 the bits 0x10 and 0x40 fit the parts that 0x6AA480 moves to their own texels, so the missing test of y + 1 is no bug [inferred: the side of each part].

Use: light computed in one go for the lot imposter job (0xADAE50, 0xAD9E30, 0xAEB3F0, 0xADBAD0), ceiling light maps, room building, distance to room walls.

Possible EA bugs, checked by the judge:
- 6A3EC0 [verified: control flow]: endless loop when the D3D device is lost. 0x6A3C90 returns at once when the byte 0x8D of the object at [0x11CECC8] is set, the state stays 3 and the loop has no other exit. 0x61173F sets the byte after 0x88760868 and 0x610B44 after 0x88760869; 0x610D6F clears it. A freeze during the lot imposter job is [inferred]: which thread clears the byte was not read.
- 6A3EC0 [verified: comparison]: goes on only when the finished quality at 0x100 is 0. The constructor 0x6A20D0 sets 4 (nothing finished), so a room never computed is skipped by 0x6A80E0. That imposters get unlit rooms from this is [inferred].
- 6A3EC0 [verified: both code paths]: a room in state 3 is skipped; 0x6C54E0 restarts the current room of the tracker first, so an effect needs a second room in state 3 [inferred].
- 6A4E10 [verified: disassembly]: no test of the quality. 0xA50000 passes the number at 0x100 of the room without a test (0xA50164); with 4 the set is at 0x260 and the grid depth at 0x268 is the index in 0xFF36A0 and 0xFF36AC, so the scale is garbage. 0x6A45E0 falls back to the stand-in texture for the same number, so little may be seen [inferred].
- 6A3FA0 [verified: disassembly]: no lower clamp, a negative float (product -1 or lower) becomes 255. The only caller gives sums of positive parts: no effect there.

Not checked: whether the device can be lost inside the imposter job; world against lot coordinates of 6A50F0; nothing was seen in play.

## Part l31b5x (2026-12-25)
6 of 6 rows accepted: 6A5370 6A5600 6A5880 6A5A50 6A5B50 6A5BF0. All six names of the draft hold; the text of two rows was corrected. The judge wrote and hashed its own answer (`blind/out0.txt`, `out0.sha`, cd5d61b0) before opening the draft, the sealed notes, `sq.txt`, `callees.txt`, `c2.txt` or `callers.txt`. One agent did both, and it read csv names, callers and callees of the area from the exe first. One name was the same, the other five differ in words only.

Corrected after the comparison (frozen draft: `prop0-frozen.txt`):
- 6A5B50 and 6A5BF0: the draft said "1 at once when the byte at 0x81 is set". It is the other way round: 1 at once when the byte is 0 [verified: disassembly at 0x6A5B53 and 0x6A5BF3]. The constructor sets it to 0 (0x6A85A2); the function at 0x6A4300 that gives a tile and makes a missing one sets it to 1 (0x6A438A, 0x6A439E).

Mistakes of the judge, the draft was right:
- 6A5B50 and 6A5BF0: a level below 0 skips only the two ambient occlusion states, the rooms are still tested.
- 6A5600: outputs 1 and 3 get the first u for the layers 2, 5 and those outside 1 to 6, the second u for 1, 3, 4 and 6 (table 0x6A5878 = 0, 1, 0, 0, 1, 0).

Read beyond the draft: 0x1158C84 is the index of LightMapXform (0x6B716E, 0x6B717E) [verified]; 0xADB260 stores the inverse of the matrix at 0xA0 at 0xE0 [verified].

Use: ceiling meshes, light maps of straight and curved walls, sun squares, light on objects, the test that a lot is ready for the view or for a thumbnail.

Possible EA bugs, checked by the judge:
- 6A5BF0 wants quality 2, but the best quality is 1 when the byte at 0x11D0C5D is set: known, see 69F540 in this file. Not shown to happen.
- Refuted: "a level that is being filled counts as ready because byte 0x81 is set". A set byte leads to the full test. Only a solver without any tile request counts as ready.
- 6A5600 [verified: selection]: quality 3 or more (4 = nothing finished) uses the allocation of quality 0, so a wall could show texels that were never computed [inferred]. It looks like a planned fallback; not counted as a bug.

Not checked: whether 0x120 is world to lot in all cases (0xAE1B10 has two paths), what the shader does with the scale of quality 2 in 6A5370, nothing was seen in play.

## Part l31b5y (2026-12-25)
1 of 1 row accepted: 659BC0 Routing_AnalyzeStreets. The judge named it PathPlan_AnalyzeStreets: the same function, other prefix. Its answer (`blind/out0.txt`, `out0.sha`, f559f985) was written and hashed before `prop0.txt`, `notes-sealed.txt` and `nm.txt` were opened. It did see csv names of callers and callees, which `sq.py` and `ix.py` print.

Corrected after the comparison (frozen draft: `prop0-frozen.txt`):
- "at least 0.707 of the segment is left" was unclear: it is a length of about 0.707 units (squared length against 0.5, 0x659F43 to 0x659F52), not a share. Added: the direction needs a cosine of at least 0.75 with the old one.
- With option 0x80 only the run at node 1 needs 2 points; later runs have no length limit at all [verified: 0x65A433 to 0x65A45A].

Mistake of the judge, the draft was right: the search for a free place does not go in even steps, see the first bug below.

Use: routing of street paths (car lane, sidewalk, horse lane) for every world path with streets.

Possible EA bugs, checked by the judge:
- 0x65B142 to 0x65B270 [verified: disassembly]: the step j * 0.125 is added to the running sum, so the places tried are 5.25, 5.375, 5.625, 6.0 and then the limit 6 stops it. Even steps look intended and free places in between are missed [inferred].
- Same loop [verified: disassembly]: an offset over 6 after the corner scale ends the loop before the first test, so that point is never tested.
- 0x65AA20 [verified: listing]: the corner scale has no useful limit just under the 0.95 test: sqrt(1 / 0.025) is about 6.3, so the shift can be about 33 units for kind 9 at a very sharp turn. Not seen in play; later passes were not read.
- 0x65B054 to 0x65B064 [verified: listing]: the old offset without the corner scale is compared with the new one with it, so flag 0x20 can be set at a corner without a change of side; the effect is [inferred].
- 0x65A784 to 0x65A7DC [verified: listing]: a doubled end point looks only for a neighbour of kind 8 or 9. With option 0x10000 the kind is 0x12, so the doubled last point gets no direction and no shift; a path that goes back to the middle of the road there is [inferred].

Not checked: the later node passes, who sets option 0x10000, the meaning of byte 0x51 of the routing world; nothing was seen in play.

## Library rows (2026-12-25)
Rule: library functions do not count. 46 rows of the csv are template instances of the EASTL kind and are taken out of the count, 256 - 46 = 210; the rows stay in the csv. Picked by reading the listing of each [verified: disassembly]:
- hash tables (find, insert, make or free a node, erase a range, get or add): 61A530 61A580 61A600 61A820 626760 626C80 628840 629640 629830 629950 6299C0 629A70 62A1B0 62A200 664DD0.
- vectors (constructors, capacity, copy to new storage, insert, erase, push, resize): 61EDC0 61F120 622200 628690 629090 62E550 643D90 68B010.
- copy, fill and swap of a range or an element: 61F1F0 625CC0 626040 6260D0 6267B0 62A260 62AA00 641770 650590 6505D0 650830 68A180 68A1E0 68A270.
- heap and sort steps: 624D20 650530 650630 650690 6507C0 651640 652980 653790 653E10.

Kept in the count, no template: 641410 (assignment of one game record), 624900 and 624B60 (sorted list of the portal search), 64FF40 (the compare itself), 668DF0 (EA's own small list of the quadtree leaf; the closest case).

Part `l31b5z` (8 rows, 651710 to 652780) is left out: each body is generic code of one kind only [verified: disassembly]: element swap 651710; make a heap 652140, 652230, 652350; sort a heap 6521B0, 6522F0, 6523C0; partition with the compare of the caller 652780. No game logic in any. Also left out while drafting: 653FE0 (copy to new storage), 654280 (vector push), 6545A0 (sort), 664330 (assignment of a counted pointer).

## Part l31b5aa (2026-12-25)
8 of 8 rows accepted: 653A00 654200 6674F0 667960 667A30 667A90 667AF0 668780. The judge wrote and hashed its own answer (`blind/out0.txt`, `out0.sha`, 31d2bccf) before opening the draft, the sealed notes or `nm.txt`; it saw the csv names of callers and callees, which `sq.py` and `ix.py` print. Two names were the same, six differ in words only; the names of the draft stay. None of the rows is library code: 218 of 300.

Corrected after the comparison (frozen draft: `prop0-frozen.txt`): 654200. The flag is 1 = world, 0 = lot coordinates, for both sources of the position in 0x653020: a key of the lot's own table gives a lot position, turned into world with the flag set; any other key gives a world position, turned into lot with the flag clear [verified: disassembly at 0x6530AB and 0x653194].

Old names on unmerged branches differ in words only, except 6674F0 `LotQuadTree_QueryPinnedB`: the body walks a rectangle [verified: disassembly].

Use: routing. World paths over lot edges, footprints under a rectangle, quadtree walks, memory pools of the path planner.

Possible EA bugs, checked by the judge:
- 0x653020 [verified: disassembly at 0x653136 to 0x6531B1]: for a key outside the lot's table the position is made without the world origin; 0x656550 adds it (0xB4 and 0xB8, at 0x656652 and 0x65669A). Wrong only in a world with an origin that is not 0; it was 0 in the two worlds read in docs/108, see I-99-19.
- 0x667920 and 0x667990 [verified: disassembly]: they read the pool at 0x11CF42C or 0x11CF430 without a null test, but 0x667A30 and 0x667A90 store 0 when the allocation fails. 0x627470 and 0x628B70 also read byte 7 of a null node when the pool cannot grow (0x6274C5 goes back to 0x62748F). A crash only when memory has run out; not seen in play.

Not checked: the meaning of the 0 or 1 that 662DB0 and 662DD0 pass on; nothing was seen in play.

## Part l31b5ab (2026-12-25)
8 of 8 rows accepted: 668B70 668BC0 668DB0 669E50 669EC0 66BB90 66BEE0 688DB0. The judge wrote and hashed its own answer (`blind/out0.txt`, `out0.sha`, c503af67) before opening the draft, the sealed notes or `nm.txt`; it saw the csv names of callers and callees, which `sq.py` and `ix.py` print. All eight agree on the action and differ in words only; the names and texts of the draft stay. None is library code: 226 of 300.

Sealed points, checked by the judge:
- Argument order of 668BC0 (index, child) and 66BB90 (pointer, x1, y1, x2, y2) holds [verified: disassembly].
- 688DB0: the part at 0x290 of the lighting solver is the wall AO solver [verified: 0x6A7FF0 calls 0x688B90 AOWallSolver_dtor on it at 0x6A800A].
- 668BC0 with the child that is already there would clear its parent at 8. No EA bug seen: the callers pass null or a node they have just made [verified: code around the 9 call sites].

669EC0: whether the rectangle is in world or lot coordinates was not read. 669E50 gives 0 for an inner node, also when a leaf below it has a blocker [verified: disassembly]; its only caller 0x663260 was read in part.

Use: routing (quadtree, edge cost), and wall light for 688DB0. Nothing was seen in play.

## Part l31b5ac (2026-12-25), last part of the lane
11 of 11 rows accepted: 694340 694380 696980 696D90 6972B0 6973B0 6974F0 697740 697E70 69D390 69E310. The judge wrote and hashed its own answer (`blind/out0.txt`, `out0.sha`, 053a576d) before opening the draft, the sealed notes or `nm.txt`; its reading script `t/nn31.py` prints no names. None is library code: 237 of 300. Eight rows are unchanged, three were corrected (first version in `prop0-frozen.txt`, new sha256 of `prop0.txt` 221bb353):
- 694340 and 694380: the draft names FrameBlit_StopRepeat and FrameBlit_StartRepeat were wrong. 0x6940A0 fills the block at 0x1158948: material GammaBlit at 0x1158950, parameter GammaEnable at 0x115894C, parameter BlitData at 0x1158954 [verified: disassembly]. So the byte 0x1158988 switches the closing gamma pass 0x6945C0, not a kept picture. New names: GammaBlit_SuspendForImposter and GammaBlit_ResumeAfterImposter. The byte at 0x2A8 of the object from 0x58E3F0 is set by 0x58E110 when the Transgaming layer reports MacOSX [verified: disassembly].
- 697740: without the object at 0x2A0 the draft said the buffer is deleted. It is not: 0x69778D jumps to 0x6977DB, past the clearing at 0x6977D1 [verified: disassembly]. The judge's own answer had the return value of this path wrong (1, it is 0).

For the merge: 0x694240 and 0x6942C0 (script names Profiler_RecordMarker_UnitX and UnitY) point GammaEnable at (1, 0, 0, 0) and (0, 1, 0, 0); 0x694140 and 0x694150 (LoadState_SetFlag1158988 and ClearFlag1158988) turn the gamma pass on and off [verified: disassembly].

Possible EA bugs, none seen in play:
- 0x696D90: the copied vertices start at the lowest used index (0x696910), but the copied indices are not lowered by it (loop at 0x697060) and 0x696980 draws with the base vertex of the mesh. A mesh whose lowest index is not 0 would draw wrong vertices [verified: arithmetic; whether such a mesh exists: not read].
- 0x696D90: indices are 16 bit and a copy of 0x2000 bytes or more always gives 8 copies (0x696EE4), so a mesh with more than 8192 vertices wraps [verified: arithmetic; effect inferred]. Just under 0x2000 bytes it is 2 copies, from there 8: odd, perhaps meant.
- 0x697740: without the object at 0x2A0 it gives 0 but leaves the empty buffer object at 0x218, so a second call gives 1 without a device buffer [verified: disassembly]. Its only caller 0x697E70 is called once, after the constructor; whether 0x2A0 can be null there was not read.
- 0x6972B0 does not set the total at 0 and 0x6973B0 adds to it; 0x6971C0 counts it again at each last release. A statistic as far as read.
- 0x6974F0 drops an older array when the key changes. At its only call site the key is a fixed address of the owner (0x6F9FEB), so this is not reached [verified: that call site].

Use: gamma and lot imposters (694340, 694380), instanced drawing (696980 to 6974F0), Sim and interior shadows (697740, 697E70), 3D light occluders (69D390, 69E310).
