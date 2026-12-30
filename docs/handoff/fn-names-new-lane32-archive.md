# Function names, lane 32: finished parts (archive)

Moved verbatim from `fn-names-new-lane32.md`: logs and details of batches 32-1 to 32-5 and part `l32g6a`, with the EA bug sections. Grep by address; do not read it whole. "Below" and "here" refer to this file.

Batch 32-1, part 1 (folder `l32g1`): judged 2026-12-25, 6 of 6 accepted. The blind reader and the draft agree on the action in all 6 rows. The frozen draft (sha 4a9497fb5dab) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6A5EF0 | renamed to `LightingSolver_SetActiveState`: both callers give the active state (lane 17 names one `LotLightingManager_ApplyActiveState`), 0x69F590 answers -1000 when the byte 0x288 is 0 [verified: listing]; the word active is [inferred] |
| 0x6A6320 | renamed to `LightingSolver_IsRoomSunny`: slot 0x28 of the object at 0x3B8 is 0xADC270 (table 0x1068110 of the lot lighting manager), a look-up in the set tagged mSunnyRoomIDs [verified: listing] |
| 0x6A6500 | renamed to `LightingSolver_GetRoomTextureSetIndex`: "map" could be read as the hash map |
| 0x6A6670, 0x6A7A60, 0x6A7B10 | names kept |

Class word LightingSolver: holds. The functions 0x6A7CF0 and 0x6A83A0 use the same object and give the allocator tags `Lighting/LightingSolver/...` [verified: listing]; lanes 12, 13, 14, 16 and 17 use the same word for the neighbours (0x6A5F60, 0x6A69E0, 0x6A7FF0, 0x6A80E0, 0x6A8190, 0x6A8620). Lane 16 has `LightTextureSet` for the 0x40 byte blocks, lane 18 `LotLighting_AssignRoomsToTiles` for 0xADB2E0.

Possible EA bug, small: the last-room shortcut of the solver never works for a real room. The room number at 0x3D0 gets only 0xFFFFFFFF (0x6A7DB4, 0x6A851B), while the object at 0x3D4 is kept up to date (0x6A7AF8); 0x6A6550, 0x6A7A60 and 0x6A88B0 compare with it [verified: direct accesses in all indexed functions, `l32g1/w/acc.py 3d0 3d4`; a store through another base or a block copy is not excluded]. Effect: one hash look-up more for each call; a call with room 0xFFFFFFFF would get the last made room in place of none, no such call was found or searched for.

Use: stutter (light work of a level restarts on an active change). No link to save, load or crash.

Batch 32-1, part 2 (folder `l32g1b`): judged 2026-12-25, 6 of 6 accepted, no name changed. The blind reader and the draft agree on the action in all 6 rows. The frozen draft (sha 05caf42fedd6) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6A5D10 | wording only: the object at 0x3B8 is called only when a room object got a new value |
| 0x6A61A0 | open point closed [verified: listing]. First byte (part 0x89): 0xA9C680, 0 when the pattern key is one of two fixed keys. Second byte (part 0x88): bit 7 of byte 0xAA of the floor pattern record; 0x6A16C0 adds 0.1875 to the height for it. The set at 0x14 holds rooms with a changed floor colour: 0x6A88B0 calls 0x6A0F00 for each and empties it. 0xA893A0 passes colour 0 and both bytes 0. That the first byte means "a floor is there" is [inferred] |
| 0x6A7CA0 | height is now [verified: listing] by its use (0x6A16C0, 0xADC040, 0x6AD210); that it is the floor stays [inferred] |
| 0x6A8D60 | the two tables are named in the row; the meaning of the byte (one texture for the largest lot) stays [inferred] |
| 0x6A8C40, 0x6A9180 | row kept as it was |

Use: 0x6A61A0 is stutter only (each floor edit marks a room for new light). No link to save, load or crash.

EA bug, two places: see "EA bug: part number and part bit" below.

Open, not a finding yet: for a sunny room 0x6A86F0 and 0x6A63D0 give 0x6A9500 the value 0 with all flags 1, so the bits 0x600 are not cleared there. No other code clears them; see "Room bits 0x600" below.

Batch 32-1, part 3 (folder `l32g1c`): judged 2026-12-25, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader also saw, without a hint, that 0x6A86F0 uses its bit byte as a number. The frozen draft (sha 56959e1719ba) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6A86F0 | old room must not be 0 (added); both callers (0xADB2E0, 0xADBD30 with the message of 0xC068D0) give one bit for each call; the wrong calls also reset the bytes 0x88 and 0x89 [verified: listing] |
| 0x6A8E70 | purpose weakened: 0x6AA480 takes a place for the extra parts of a tile with bit 0x10 or 0x40 in its first word; that this is a diagonal wall is [inferred] |
| 0x6A6770, 0x6A82F0, 0x6A8DE0 | row kept as it was |

Pool full (0x6A8E70): with the limits of 0x6A8F30 and the tables, kind 2 (4 texels) has 441 places on a level of 20 by 20 tiles, 882 on 40 by 30 and 1764 on 64 by 64 [verified: computed from the table bytes]. More split tiles than that would share places. Not a practical problem [inferred].

Use: 0x6A86F0 is stutter only (each room change marks light work). No link to save, load or crash.

Batch 32-1, part 4 (folder `l32g1d`): judged 2026-12-25, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows. The reader was not sure of the class word in 0x6A8F30 and 0x6A94D0; the draft takes it from the allocator tag of 0x6A90E0 and from the caller 0x6A2490. The frozen draft (sha c0b368f69baf) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below.

| Address | Change after the blind reading |
|---|---|
| 0x6A92C0 | open point closed: last argument 0 gives texture flag 2 (managed pool), any other value flag 0x100 (system memory pool) [verified: bytes at 0x6A9205, flags read by 0x618D50]. The shared work textures (0x6A83A0) are in system memory, the room textures (0x6A9440) are managed. The second argument is not read [verified: listing] |
| 0x6A8FD0 | row kept; direction checked again: 0x6191D0 locks this object and copies into it [verified: listing] |
| 0x6A8F30, 0x6A93E0, 0x6A94D0 | row kept as it was |

Use: none of the 5 has a link to save, load or crash; 0x6A8FD0 is stutter only (copies the light textures of a room before and after the light work).

Batch 32-1, part 5 (folder `l32g1e`): judged 2026-12-25, 3 of 3 accepted, 1 renamed. The blind reader and the draft agree on the action in all 3 rows; the reader gave neutral class words (OwnedPtr, TileAtlas). The frozen draft (sha b68cc0055f5b) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6A9410 | renamed to `WallTexelPoolPtr_Destroy`, the word Shared had no support: 0x6A9160 passes 0x1C of the set to 0x6A90E0, which makes the 0x40 byte object with the tag `Lighting/WallTexelPool` and stores it there [verified: listing] |
| 0x6A8870 | purpose corrected, the draft had the test the wrong way round: 0xC4F3C0 (0xC4F3F6) calls it at once when the setup number is not the one of the request and the byte of the request is 0; else it updates the walls first [verified: listing]. Commit stays [inferred]: it copies 0x100 to 0x104 and saves the record of the room in the map entry |
| 0x6A6D10 | row kept; order of the 7 arguments, the three corners and the division checked again [verified: listing] |

Use: 0x6A8870 and 0x6A6D10 are stutter only (end of the light work of a room, floor geometry); 0x6A9410 is teardown. No link to save, load or crash.

Batch 32-2, part 1 (folder `l32g2a`): judged 2026-12-25, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave other class words (it guessed that the 7 words are days of a week), which the callers do not support. The frozen draft (sha df1168547417) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below.

| Address | Change after the blind reading |
|---|---|
| 0x6A96A0 | purpose corrected: 0x6A37F0 asks only for kind 10, not for the kind of each request; 0x6A3500 does ask for each kind [verified: listing] |
| 0x6A9500, 0x6A95B0, 0x6A9630, 0x6A96F0 | row kept as it was |

Use: stutter only (light work of a tile). No link to save, load or crash.

Batch 32-2, part 2 (folder `l32g2b`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (side, buffer). The frozen draft (sha 7580a34b792f) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6A9790 | purpose corrected: 0x6A0F50 looks only at every second tile in both directions (both counters go up by 2), and the divisor also gets a share for each entry of the list at 0xD8 [verified: listing] |
| 0x6A9DE0 | direction of all 4 passes checked by argument count through 0x6A9A50 and 0x6A99B0: 0 and 3 from the own place to the tile, 1 from the tile to the own place, 2 from the own place to the place of the neighbour [verified: listing]. Added: pass 2 needs a neighbour x above the start of the extra area, not equal. That is no bug, 0x6AA480 adds 1 to each place [verified: listing]. Smooth filtering stays [inferred] |
| 0x6A9810 | row kept. The byte written by 0x6A97D0 is 0x18 of the room object, which 0x69E630 sets from the sunny list of 0x6A5D10 [verified: listing]; the word sunny stays [inferred] |
| 0x6AA340 | row kept: the value is a colour, not a pointer: 0x69FF20 gives it to 0x69ED20, which splits it into 3 bytes and makes floats [verified: listing] |
| 0x6AA080 | row kept |

Use: stutter only (light work of a room); 0x6AA080 is teardown. No link to save, load or crash.

Possible small EA bug, in 0x6A99B0 (not a row of this lane): the limit test uses start plus step times count, one past the last texel, and refuses the whole line when that equals the width or height [verified: listing]. Only the kind with 4 texels for each tile has the extra area, and 0x6A8C40 rounds the height up to a power of two from 16 [verified: listing, tables 0xFF36A0 and 0xFF36AC]. So the vertical lines of the last tile row are refused when a level is 4, 8, 16, 32 or 64 tiles deep, not only at 64 [inferred, not tested; needs a split tile in the last row]. The effect would be a thin light seam at the lot edge; no link to save, load or crash.

### EA bug: part number and part bit
Checked again from the bytes on 2026-12-25, apart from the earlier reading.
- 0x6A9630 takes a part number: it refuses 4 and more (unsigned) and uses the number times 0x14. 0x6A9730 takes a bit byte: `and 0xF`, then the table 0xFF34AC = 0, 0, 1, 1, 2, 2, 2, 2, 3 (8 times), the number of the highest bit [verified: listing and table bytes].
- 0x6A61A0 gives one value to both. It is a number: 0xA89DD0 uses the same value as an index in 0xA84D40. So 0x6A9630 is right and the call 0x6A62EF is wrong: parts 0, 1, 2, 3 mark the room of part 0, 0, 1, 1 [verified: listing].
- 0x6A86F0 gives one bit to 0x6A9730 (right) and to 0x6A9630 (calls 0x6A884C and 0x6A885F, wrong): bit 1 resets part 1, bit 2 part 2, bits 4 and 8 nothing [verified: listing].

What reads the values [verified: listing]: 0x69FF20 averages the floor colour of a room, always from part 0 of each tile (0x6AA340 with bit byte 1); 0x6A1510 takes the floor colour of the part below a point (0x6AA390 picks one of 4 triangles) and 0x6BBDE0 uses it for the light of one object. The marked rooms only get the average made again (0x6A88B0, 0x6A0F00).

What a player could see [all inferred, not tested]:
- 0x6A61A0: next to nothing. A tile with one room gives the right room. On a tile split by a diagonal wall the wrong room can be marked, but the average reads part 0 only, so a change of part 2 or 3 would not alter it anyway.
- 0x6A86F0: this is the place that can show. After a new wall gives tiles another room, two of the four triangles of each such tile lose their floor colour (white bounce), also on tiles without a diagonal, and the other two keep the old one. A Sim or object there gets a slightly different tint from below, depending on where in the tile it stands. It ends when the floor colour is set again (floor painted, perhaps a reload; whether the floor is sent again was checked later, see the next list).
- How to look: one room with a strong red floor and a bright lamp, a white object in it; split the room with a wall, move the object to the four sides of one tile, compare screenshots, then save and load and compare again.

Is the floor colour sent again after a room change? Yes, but the floor message goes out just before the reset, not after it (2026-12-25):
- 0x6A86F0 has two callers. 0xADBD30 handles message 0x421BF28, which only 0xC068D0 sends. For each changed tile part 0xC068D0 first posts 0x431BFC9 (0xC06B77), then 0x421BF28 (0xC06BEA) [verified: listing]. The queue keeps the order for equal priority (0x44CEE0, 0x44CBD0) [verified: listing].
- The floor manager answers 0x431BFC9 with 0xAA5270, 0xAA3950, 0xAA0780 or 0xAA0580, then 0x6A61A0 for the parts in the bit byte of the message [verified: calls in the listing; not every early exit on the way was read].
- The list of changed parts is sorted by level, part, y, x (0xC094E0, 0xAFAE90) [verified: listing]. So all parts 0 come first, then all parts 1, and so on.
- Result for a tile where all 4 parts change: part 0 resets the colour of part 1 and part 1 the one of part 2, but the floor messages of parts 1 and 2 come later and set them again. Nothing is lost [inferred from the order above, not tested].
- What can be lost: part 1 when part 0 changes without part 1, and part 2 when part 1 changes without part 2. That needs a tile split by a diagonal wall, with one side changed [inferred]. While the floor manager holds its messages back (counter 0x80 above 0) the floor comes after all resets and nothing is lost [inferred].
- Do not correct only the index: with the right part number each reset would hit the part whose floor colour was set just before, so the colour would be lost for every part [inferred from the same order]. A fix would have to leave out the reset of the floor colour or change the order.
- The other caller, 0xADB2E0, runs from 0xADB5A0 when a solver is set up for a level. Whether a room number is already there at that time was not checked.
- The reset of the second value (id 0xA, offset 0x84) was not followed: no writer of it other than the reset was looked for.

So the text above on "each such tile" is too strong: the effect is limited to diagonal tiles, and small.

### Room bits 0x600: the bits do stay set, but light is not blocked
Settled 2026-12-25. Bits 9 and 10 of a tile stay set when its room becomes sunny: confirmed. "Light stays blocked until the level is set up again": refuted, both halves.
- 0x69E630 runs 0x6A63D0 only when the sunny byte of a room changed. 0x6A63D0 and 0x6A86F0 give 0x6A9500 the mask 0x600 for a room that is not sunny and 0 for a sunny one, with all 7 flags 1. Mask 0 changes nothing [verified: listing].
- Nothing else clears them. The only users of the array at 4 of the solver found are 0x6A9500 (from 0x6A48D0, 0x6A63D0, 0x6A86F0), the resize in 0x6A8620, and the readers 0x6A4910, 0x6A4FA0 and 0x6A7CF0. 0x6A4910 gives only bits 0 to 7 [verified: scan of all indexed functions for the times 14 address pattern, and of 0x69E000 to 0x6B0000, 0xAD8000 to 0xAE0000 and 0xC50000 to 0xC60000 for users of the tile counts, `l32g2a/scan.py` and `scan2.py`; a write in another form is not excluded].
- The copy at 0x48 of the tile is written only by 0x6A4910, 0x6A7CF0 and the constructor 0x6AA200. 0x6A7CF0 copies the array again after a sunny change (0x6A5D10 sets 0x280 to 0), so the old bits come back [verified: listing].
- A new set up does not help: 0x6A6320 answers "not sunny" for a room without a record, and records are made only later, by 0x6A7A60 (from 0x6A7CF0) and 0x6A79E0 (from 0x6A86F0, on a room change) [verified: listing]. So on a new level the tiles of each room other than 0 get 0x600, also of a sunny room [inferred from that order: that the map of a new solver is empty was not read].
- What reads the bits [verified: listing]: bit 9 by 0x6A3500 only, which 0x6A3B80 runs for rooms that are not sunny, so an old bit 9 alone does no harm there. Bit 10 by 0x6A3500, by 0x6A37F0 (rooms marked sunny) and by 0x6A0800. In all three the bit chooses the tiles that are worked on; it does not block light.
- Effect [inferred, not tested]: (1) extra light work for kind 10 in a sunny room, on tiles that would be left out with the bit clear; (2) 0x6A0800 answers yes for the tile. Its only caller is 0x927DB0, a method of a `Swarm/Surface` object (table 0x1040E78, made in 0x916B70), so an effect could still hit a ceiling that is gone. Small: a little stutter and look, no link to save, load or crash.
- It may be on purpose: a tile split by a diagonal has one set of words for both rooms, and clearing for the sunny one would take the bits from the other [inferred]. Do not correct it by a plain clear.

Batch 32-2, part 3 (folder `l32g2c`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (cell side, slot, 48 byte element). The frozen draft (sha 5c6aa36b9387) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below.

| Address | Change after the blind reading |
|---|---|
| 0x6AA5E0 | element meaning closed: the words at 0x20 and 0x22 are the place (x, y) of a texel in the light texture. 0x6AABE0 fills them with the place of the tile plus the column and the row, and 0x6A31D0 writes the texel at the second word times the row size plus the first times 4 (0x6A330F to 0x6A3321) [verified: listing]. The vector at 0 is the point, the one at 0x10 a direction taken from the light (0x6AABE0) or from 0x150 of the wall object (0x6ABDD0) [verified: listing]; for a wall it is the normal: 0x6AB280 makes 0x150 as a cross product with the wall direction [verified: listing]; for the light it is [inferred] |
| 0x6AA390 | row kept; order on the FPU stack followed again: 1 or 3 only when x is further from 0.5, a tie goes to y [verified: listing] |
| 0x6AA410, 0x6AA440, 0x6AA6D0 | row kept; order of the arguments checked at both ends [verified: listing] |

Use: stutter only (light work of a room, light of one object). No link to save, load or crash.

Batch 32-2, part 4 (folder `l32g2d`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (quadrant, grid cell). The frozen draft (sha 38869ae67448) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6AA960 | purpose corrected, "a tile that has one room" was wrong: 0x6A3500 and 0x6A37F0 choose this way when the texture kind has no extra area for split tiles (0x6A8CA0, byte table 0xFF36A0), 0x6A3500 also when the dword at 4 of the request is 1. Else they call 0x6AA9D0, read in full now: one element for each different place that the parts of the asked room have. So Whole in the name holds [verified: listing] |
| 0x6AB130 | the bytes at 0x11: 0x6AC480 sets them to 0 when it gives a record its place, so 1 marks a record that is gone [inferred]. No reader found [verified: scan for that access form in 0x688000 to 0x690000 and 0x69C000 to 0x6AE000 only] |
| 0x6ABDD0 | row kept. Order of the arguments checked at the caller 0x6AC070: the third is the outer loop (texels along the wall), the fourth the inner loop (one of 3 pieces in height) [verified: listing] |
| 0x6AA740, 0x6AA790 | row kept |

Looked at and not a finding: the texel pool keeps pointers to the records of walls (list at 0x20, filled by 0x6AC3E0), also after 0x6A0D20 has freed the wall. The pool functions read here (0x6AC300, 0x6AC350, 0x6AC3C0, 0x6AC3E0, 0x6AC480, 0x6AC4F0) only add to, empty or free the list and never follow these pointers [verified: listing]; other users were not searched for.

Use: stutter only (light work of a room); 0x6AB130 is teardown. No link to save, load or crash.

Batch 32-2, part 5 (folder `l32g2e`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 2 renamed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (segment, sprite, atlas). The frozen draft (sha da8ac27c01a5) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6ABF10 | renamed to `LightingWall_AddEdgeAndTestNewInner`: the answer is 1 only when the edge is new and also not on the border; "TestInner" left out the first half [verified: listing] |
| 0x6AC000 | renamed to `LightingWall_AllocateTexelsAndMakeOccluder`: "Prepare" said nothing; the three steps are two kinds of texture places (0x6AB0E0, 0x69E690, both end in 0x6AC480) and the occluder (0x6ABD10) [verified: listing]. Purpose corrected: 0x6AB0E0 takes one place for each of the 3 texture kinds, not for 3 pieces of the wall (0x69E660 uses the counter times 0x40 to pick the pool); 0x69E690 does nothing when the byte at 0x18 of the room is 0 [verified: listing] |
| 0x6AC200 | row kept; the constants are 0.5, 1.0, 2.0 and 3.0 [verified: bytes] |
| 0x6AC330 | row kept, ctor holds: the only calls are 0x6AB2AA (three times, 0x58, 0x78, 0x98) and 0x6AB2BD (0xB8), at the start of the wall constructor and before any of these fields is used [verified: listing]. The code pointer the index shows in 0x692480 is not on an instruction border |
| 0x6AC350 | row kept |

Use: stutter only (light work of a room); 0x6ABF10 has the wrong border test described in "EA bug: wall at the first line of a room box" below. No link to save, load or crash.

Batch 32-3, part 1 (folder `l32g3a`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral class words (ShelfPacker, Object). The frozen draft (sha 47802d454927) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6AC480 | added: the pool of a level is not emptied when the rooms are built again; see "Full wall texel pool" below |
| 0x6AC980 | EASTL has more support now: the sort 0x6AF2B0 stops at 0x70 bytes (28 dwords) and calls a partial sort when its depth counter is 0, and the order of the compares is the same [verified: listing]; that it is EASTL stays [inferred] |
| 0x6ACB50 | purpose corrected: not the camera position but its interest point; the script function Camera_GetLODInterestPosition (0x73D4F0) returns the value of the same 0x961400 [verified: listing]. Probe holds: 0x6AEAD0 stores the point in the object at 0x64 and queues that object with 0x6AE990 [verified: listing] |
| 0x6ACBC0 | states closed [verified: listing]: 1 start a pass now, the old queue is worked off first (0x6AEB40); 2 start a pass for the hour that was made ahead; 3 passes queued (0x6AEAD0); 4 finished ahead, waits for the hour at 0xB8 (0x6AE580). Constants 24, 6, 18 and 1/3600 checked |
| 0x6AC3E0 | row kept |

Use: stutter only (light work of a level, light probe passes). No link to save, load or crash.

Batch 32-3, part 2 (folder `l32g3b`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral class words (Registry, ShaderParams, Config, ObjectList). The frozen draft (sha c9da3e2f2579) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6ACD80 | the list of the map entry holds lights: 0x6B8250 leaves out those of kind 7 and 8, and 0x6C6090 makes a light node for each [verified: listing]; that they belong to this object stays [inferred] |
| 0x6ACDF0 | the first vector is a direction: 0xC14860 scales it to length 1 before it stores it at 0x7F0 of the sky object [verified: listing]. Constants 0.2, 0.2, 0.4, 0.2 checked. 0x6ACA00 makes the two shader parameters 2 and 3 vectors long, which fits 0x130 and 0x150 [verified: listing] |
| 0x6ACFC0, 0x6AD100 | class word holds: 0x6AFC70 opens CustomLightRigging.ini and gives 0x6AF9B0 as the reader [verified: listing]. Formats and the order of the three floats checked |
| 0x6AD190 | return path read: 0x6AD1D7 only restores the 4 saved registers and returns, eax still holds the found object [verified: bytes]. The listing hides those pops, so the blind reader missed it. The list tag is set in 0x6AFDC0 [verified: listing] |

Use: 0x6ACD80 and 0x6ACDF0 run while drawing (light of an object, sun or moon light); 0x6ACFC0 and 0x6AD100 only when the ini file is read; 0x6AD190 when the light tree of a lot gets its levels. No link to save, load or crash.

Looked at and not a finding: a direction of 0, 0, 0 written in the ini file would give a value that is not a number in 0x6ACFC0 (no test before the scaling) [inferred]. A missing key is safe, it is not scaled.

Batch 32-3, part 3 (folder `l32g3c`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 1 renamed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral class words and was not sure of 0x6AD300, because its input did not show what the two callees do. The frozen draft (sha e64dda6bd361) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6AD210 | the object is a Swarm surface: 0x916B70 gives the tables 0x1040E44 and 0x1040E78 to objects with the tag Swarm/Surface, and the callers are slot 0x20 of these [verified: listing]. Name kept, it also sets the level. The byte 0x11D08C0 is set to 1 only by the exit function 0xF81D50 [verified: direct accesses] |
| 0x6AD300 | the word probe holds: 0x6B2F30 sets the parameters DiffuseLightProbe, SpecularLightProbe, SharpSpecularLightProbe, SpecularProbeMultiplierBottom (first vector) and SpecularProbeMultiplierTop (second), made in the code around 0x6B53BF [verified: strings]. 0x6A0640 and 0x6A0680 also use the way without a probe when the room has no size or its byte 0x19 is set [verified: listing] |
| 0x6AD5F0 | row kept; the order of the four arrays checked against the keys read by 0x6AF9B0 [verified: listing] |
| 0x6ADA60 | row kept; lane 3 names the element destructor 0x6B5A80 with the same class word |
| 0x6ADB80 | renamed to `eastl_deque_CopyBackward_RefPtrFloat`: it adds a reference for the target and leaves the source as it is, so it copies. The queue is the probe queue: 0x6AF880 (0x38 of the light manager), 0x6AF480 (erase of a range), 0x6AF240; 0x6AE120 names an EASTL source file for the blocks of the same queue [verified: listing] |

Use: 0x6AD300 runs while drawing (light of a room), 0x6AD210 when a Swarm effect surface moves and when a level is built again, 0x6ADB80 when a probe is dropped; 0x6AD5F0 only when the ini file is read. No link to save, load or crash. No EA bug found.

Batch 32-3, part 4 (folder `l32g3d`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 2 renamed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (heap, category, level) and saw, without a hint, that the lights get the raw argument. The frozen draft (sha d8702ecbe2d2) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6ADD60 | renamed to `LightManager_SetOffLotLightFactor`. The group number is settled: slot 0x1C of all light tables is 0x6C1DD0, and number 3 is true when the lot id at 0xC0 and 0xC4 of the light is 0 [verified: listing]. The value comes from 0xC130B0, which moves the first float at 0x780 of the sky by a step, up or down by the time of day, between 0 and 1 [verified: listing]. That these are street lamps is [inferred] |
| 0x6ADE40 | renamed to `LightManager_SetLotOutsideRoomLightFactor`. Number 2 is true when the light has a lot id and 0x6C1D90 finds the word at 8 of the light in the set at 0x98 of the lot object [verified: listing]. That the set holds the outside rooms is [inferred]: for a room in it 0xB684F0 takes the shader technique PoolWaterOutside, and 0xD669D0 (precipitation) asks the same |
| 0x6ADC30, 0x6ADFE0, 0x6AE120 | names kept; the size test, the growth by 1 and the block of 0x100 bytes (32 elements of 8) read again [verified: listing] |

The other numbers of 0x6C1DD0 [verified: listing]: 1 is true for a light without a lot or in an outside room, any other number for a light of a lot whose room is not in the set.

Use: light of lamps outside, in play. No link to save, load or crash.

### EA bug: outside lamps stop short of full or no light
In 0x6ADD60 and 0x6ADE40, look only, no fix made, not tested in the game.
- When the new factor passes 0.8 upward or 0.2 downward, the manager stores 1 or 0, but the lights get the raw argument [verified: listing, 0x6ADDD7 and 0x6ADDE4; also seen by the blind reader]. A later change is compared with 1 or 0 and must be more than 0.2 [verified: listing].
- The sky moves the value in steps and calls both functions each time (0xC15D80, 0xC130B0, 0xC11AD0) [verified: listing]. With small steps the lights get about 0.8 and never 1, and on the way down just under 0.2 and never 0 [inferred; the size of a step was not measured].
- 0x6BC370 stores the factor at 0x20 of the light, and 0x6C02A0 multiplies the light colour by it [verified: listing].
- A light that gets its lot later takes the stored 1 or 0 through 0x6BC430 [verified: listing]. So a lamp set up at night would be a little brighter than the lamps that were there at dusk [inferred].
- What a player could see [inferred]: outside lamps at about 80% at night, and a rest of up to 20% by day. Compare a lamp that was there at dusk with the same lamp after a load at night. No link to save, load or crash.

Batch 32-3, part 5 (folder `l32g3e`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave the same EASTL names for four, and a neutral one for 0x6AE6D0 (Class::EraseByKey, medium). The frozen draft (sha 32dbd5d0b577) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6AE2A0 | the vector at 0x78 holds objects with a light probe at 8, not the probes [verified: listing of 0x6AF880 and 0x6B02D0] |
| 0x6AE6D0 | the open points are settled: 0x6AF050 adds the object to the same set at 0x10C, then calls 0x6AD210; the tables 0x1040E44 and 0x1040E78 with 0x927390 at slot 0x24 are set in 0x916B70, which makes its objects with the tag Swarm/Surface [verified: listing] |
| 0x6AE720 | byte 0x2C94 means in use: 0x6B02D0 sets it to 1 when it gives a probe to an object and to 0 when it takes the probe back, and 0x6AF390 gives out a probe whose byte is 0 [verified: listing] |
| 0x6AE500, 0x6AE920 | rows kept; argument order of 0x6AE440 checked at each call [verified: listing] |

Use: 0x6AE2A0 and 0x6AE720 when a room drops its light probe, 0x6AE6D0 when a Swarm effect surface goes away, the heap rows in a partial sort. No link to save, load or crash.

### Possible EA bug: a dropped light probe stays in the update queue
In 0x6AF880, look only, no fix made, not tested in the game.
- It removes the queued probes whose byte 0x2C94 is 0 (call 0x6AF8E1), and only after that sets the byte of the probe it drops to 0 (0x6AF939) [verified: listing]. So if that probe is in the queue, it stays there until a later drop. 0x6B02D0 sets the byte to 0 (0x6B03CB) without touching the queue [verified: listing].
- The queue holds its own reference, so the probe is not freed too early [verified: listing]. 0x6AE580 does not test the byte, so it can spend work on a probe that nobody uses [verified: listing for the missing test; the wasted work is inferred and not measured].
- That the order is a mistake and not meant is [inferred]. Small.

Batch 32-4, part 1 (folder `l32g4a`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 1 renamed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral class words (Manager, object). The frozen draft (sha 3c57392fc8e2) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6AEAD0 | renamed to `LightManager_QueueExteriorProbe`, "main" was a guess: 0x6AFDC0 makes the object at 0x64 with the tag Lighting/ExteriorProbe [verified: listing] |
| 0x6AEEF0 | the object at 0xD4 is the light tree: 0x6AFDC0 makes it with the tag Lighting/LightTree. 0x6C6F00 clears the solver in the 12 places of an entry [verified: listing] |
| 0x6AEF60 | the object at 0x64 named as the outside probe; it waits for hour 1.0 afterwards (0x6AE580), debug only |
| 0x6AF050, 0x6AF2B0 | rows kept |

The hour -1 [verified: listing and constant 0xFAA210]: 0x6AE990 does not queue an object again with a negative hour when it is in the queue already; 0x6AE580 gives -1 to slot 0 of the object at 0xD0 when the current hour is above 0, and does not change the state for it. What the object at 0xD0 does with -1 is open: its setter was not found.

Use: light probe passes, a lighting solver that goes away, Swarm surfaces. No link to save, load or crash. No EA bug found.

Batch 32-4, part 2 (folder `l32g4b`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 1 renamed. The blind reader and the draft agree on the action in all 5 rows. The blind input was made again as a plain full listing (`mkin.py`). The frozen draft (sha d68f3b63d035) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6B0710 | none of the three callers uses the count [verified: listing] |
| 0x6B08A0 | renamed to `LightObjectManager_RestartLightTreeCounter`: 0x6B5DA0 lowers the dword at 0x3C to 0, 0x6B5750 with argument 1 answers true only at 0. Of the 9 light tables with 0x6BC0E0 only 0xFF42F8 (kind 0xB, made by 0x6C04F0) answers true at slot 0x20 [verified: listing and table bytes]; that the world waits for the light to settle is [inferred] |
| 0x6B0940 | name kept, bit 0x40: a light goes into the light tree only with it (0x6BC0E0); two senders give the renderer as value, 0x95B820 gives 0 [verified: listing]; in a scene or not is [inferred] |
| 0x6AF6E0, 0x6B0810 | rows kept |

Use: none for save, load or stutter; see the crash below.

### EA bug: an object with too many lights crashes the game
Checked 2026-12-25; it takes the place of the question whether 0x6B0810 leaks. There is no leak: the vectors never get heap memory. [verified: listing] for each step, the crash itself is not tested in the game.
- The entry made by 0x6B0DB0 has room for 8 lights and 16 occluders in itself. When more is needed, 0x6B0D40 (reserve) and 0xA7EB80 (insert when full) use the address 0 as the new memory: both push 0 as the target of 0x4F22E0 and write 0 to the start of the vector. It looks like a fixed vector with its overflow turned off [inferred].
- 0x4F22E0 and the inline push skip the store only for a target of 0. The second element goes to address 4: a write fault.
- Reserve case, more than 8 lights or more than 16 occluders in the light resource (type 0x3B48113): the first push is skipped, the second faults at 0x6B107E or 0x6B10EE (lights), 0x6B1279 or 0x6B1310 (occluders).
- Insert case: light kinds 7 and 8 (rectangle and circle window) make two lights for each record, so 5 to 8 window records pass the reserve and the ninth light faults in 0x4F230A, called from 0xA7EC1D.
- The reader 0x69D0B0 takes both counts as one byte (0 to 255) and has no limit.
- Who can hit it: custom objects with such a light resource, when the object is placed or its lot loads [inferred]. The game's own light resources were not counted. No crash report with these addresses was found in the docs.
- Fix idea, not built: stop at 8 lights and 16 occluders in 0x6B0EF0 and 0x6B1190, and limit the two reserve calls in 0x6B1430.

### Full wall texel pool
Checked 2026-12-25.
- One level has one pool for each of the 3 texture kinds, shared by all rooms. Rows and texels in each row: 32 of 256, 36 of 512, 39 of 1024; row heights 4, 7 and 13 [verified: tables 0xFF36DC, 0xFF36E8, 0xFF36AC, 0x6A90E0]. A wall piece takes tiles times 1, 2 or 4 texels, plus 1; a diagonal one takes 1 texel more for each tile [verified: end of 0x6AB280].
- One room cannot fill a pool in practice: that needs about 4000 pieces one tile long, or about 8000 tiles of long walls (kind 0) [inferred, computed].
- But the pool fills over time. 0x6A7CF0 builds all rooms again and gives each wall a new place; it resets only the place counter for split tiles (0x6A8EE0), not the wall pool. Places are never given back one by one. The only code found that empties the pool is 0x6AC350 (when the pool is made) and 0x6AC480 (when it is full) [verified: callers, and a scan of 0x69E000 to 0x6AE000 for the inline form; another form is not excluded].
- So a level restarts its pool after some rebuilds, in the middle of one. The rooms before the restart have their places mostly in the last rows, the rooms after it start at row 0, so most places do not overlap. The search takes the first row with room, so a short wall built before the restart can sit in the gap at the end of an early row, and a wall built after it can get the same texels [inferred from the order, not tested].
- Possible small EA bug, look only: a short wall shows the light of another wall until the next rebuild. No link to save, load or crash.
- The pool of the AOSolver is safe: 0x689400 resets it for each use, only for room 0, and 0x688C50 makes it 1.5 times as large as the walls need, up to 512 lines [verified: listing].

### EA bug: wall at the first line of a room box
Confirmed in the code 2026-12-25 [verified: listing, each step below]; the effect in the game is [inferred], not tested. Small, look only. No fix made.
- The box is the one of the room: 0x69F0D0 takes the smallest and largest x and y of its tiles, 0xC0 and 0xC4 are the size in tiles, and the wall keeps its place relative to the smallest (0x6A2490, 0x6AB280). The room whose id equals the answer of 0x5BFB90 uses the whole level (0x6A2740).
- 0x6AB280 puts a kind 1 wall at y plus 0.95 and a kind 2 wall at x plus 0.95 (kinds 0 and 3: plus 0.05; jump table 0x6ABCE8). So kinds 1 and 2 lie on the far side of their tile, and 0x6AB1B0 adds 1 for them. The border test in 0x6ABF10 does not: a kind 1 wall in the first row or a kind 2 wall in the first column counts as border, although it is one tile inside.
- 0x6AC000 gives that to 0x6ABD10, and 0x69ACE0 stores it as the lowest bit (mask 1) of the byte at 0xEC of the occluder. 0x69D4C0 skips an occluder with that bit when its fifth argument is not 0 (0x69D539 to 0x69D54D).
- Fifth argument at the callers: 0x69FC40 passes 1 (call 0x69FC9E; used by 0x69FD60 for the light of texels, from 0x6A0F50 and 0x6A31D0), 0x6BB2F0 passes 1 (call 0x6BB3AC; from 0x6BBDE0, light of one object), 0x6A50F0 (0x6A5192) and 0x9278B0 (0x927CDD) pass 0.
- The room collects only its own walls (0x6A1DE0), and the far side of such a wall belongs to another room, so no second wall blocks the light in its place.
- What a player could see [inferred]: in an L-shaped room with arms one tile wide along the first row and the first column of the box, light and object light go through the inner corner from one arm to the other. Not at the two far sides, and not with wider arms. A free wall inside one room is safe: 0x6A26C0 makes kind 0 before 1 and kind 3 before 2, and the near side is tested right.
- Diagonal walls (kinds 4 to 7) were not checked for this.

Batch 32-4, part 3 (folder `l32g4c`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, 2 renamed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral class words (LightGroupMap, RefPtrVector) and left the meaning of the bit and the dword open. The frozen draft (sha 37c3559942c3) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Change after the blind reading |
|---|---|
| 0x6B09C0 | renamed to `LightObjectManager_SetTransformLotAndLevel`. 0x9497C0 takes the id and the dword from 8 and 0x18 of the component 0x11ECF08, the fields that Objects_GetLotId (0x745190) and Objects_GetLevel (0x745110) return. So "Lot" is right, and the open dword at 0xD0 of a light is the level [verified: listing]. Its reader was still not found |
| 0x6B0C20 | renamed to `LightObjectManager_SetLightsVisible`, "On" was wrong: 0x960650 sends bit 0 of the state of the visual component (0x11E92A8), and World_ObjectSetHiddenFlags (0x78D360) clears that bit for the flags Model (1) and Darklot (4) [verified: listing and HiddenFlags.cs] |
| 0x6B0D40 | name kept, the action is [verified: listing]. EASTL fixed vector stays [inferred]: header of 4 dwords and then the places in the node, 0xA7EB80 has the form of the EASTL insert and uses the same address 0, no allocation in either |
| 0x6B0DB0, 0x6B0EF0 | rows kept; that the three floats are the colour stays [inferred] |

For the merge: lanes use both LightObjectMap (0x6B0710, 0x6B0DB0) and LightObjectManagerMap (0x6B0650) for the same map. Choose one word.

Use: none for save, load or stutter; the crash above and the null test below.

EA bugs seen in this part, look only:
- The crash in "EA bug: an object with too many lights crashes the game" was read again in 0x6B0D40, 0xA7EB80 and 0x4F22E0 and holds: address 0 is the new memory in both, and only a target of 0 is skipped [verified: listing]. The room is 8 and 16 places in the node [verified: 0x6B0DB0]. The crash itself is not tested.
- Before a fix: docs/254 lists 0x6B09C0 and 0x6B1430 among the addresses that Apex 3.0.0 names. Check for a hook there first; it was not looked at here.
- Missing null test, small: confirmed in the code. 0x6B0EF0 (through 0x6AC590, which reads 0x104 of it), 0x6B0C20 and 0x6B0CB0 use the answer of 0x6E97B0 without a test, and so do 0x6B0AB0 (0x6B0B22) and 0x6B0B50 (0x6B0BEA); 0x6B09C0, 0x6B1190 and 0x6B08A0 test it [verified: listing]. The pointer (0x1C0 of the object at 0x11D1860) is null after 0x6E97F0 (Renderer_Shutdown, 0x6E9A51) until 0x6F40B0 (Renderer_Init, 0x6F4471) sets it again [verified: listing]. Whether a light message can arrive in that time was not checked, so a crash in the game is not shown.

Batch 32-4, part 4 (folder `l32g4d`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words for 0x6B1430 and 0x6B1C40. The frozen draft (sha 1bc13b06ab4c) is kept in `prop0-frozen.txt`; `prop0.txt` has the one change below.

| Address | Name | Checked again |
|---|---|---|
| 0x6B1430 | `LightObjectManager_CreateEntry` | purpose text corrected: only 0x6B1190 can return 0, 0x6B0EF0 always returns 1 [verified: listing]. That bit 1 of the byte at 0x90 is the bit for visible lights rests on 0x6B0C20 |
| 0x6B1C40 | `LightProbe_SetDefaultExteriorTextures` | the pairs are right: 0x11D0DA0 = ExteriorSpecularLightProbe with 0x11D0DA8 = DefaultSpecProbe, 0x11D0DA4 = ExteriorDiffuseLightProbe with 0x11D0DC0 = CASDiffuseProbe [verified: listing of 0x6B4F70, 0x6B53FE to 0x6B5542] |
| 0x6B1D70 | `CubeTexture_BlendFaceLevel` | order out, face, level, flags for 0x618FB0; target face in ecx, level in eax [verified: listing, also of 0x6B1EA0] |
| 0x6B1EA0 | `CubeTexture_BlendTextures` | nothing to change |
| 0x6B1F10 | `CubeFaces_AverageEdge` | edx goes with the first start and step, ecx with the second [verified: listing] |

Use: none for save, load or stutter.

### EA bug: one cube edge is averaged one pixel off
Confirmed in the code 2026-12-25 by the judge, in 0x6B3AF0 (not a row of this lane). No fix made, not tested in the game.
- 0x6B3AF0 calls 0x6B1F10 for the 12 edges of a cube. With n pixels for each side and m = n - 1, the call 0x6B3D21 pairs face 3 from (m, 0) going down with face 0 from (1, m) going right, m pixels [verified: listing].
- `l32g4d/edge.py` replays the pushes and puts each pixel on a cube in the Direct3D face order (+X, -X, +Y, -Y, +Z, -Z). In 11 calls every pair is two pixels that touch over the edge; in 0x6B3D21 every pair is one pixel off, and with 0 in place of the 1 it is right too [verified by script, n = 8]. The 1 is pushed at 0x6B3D16. That it is a slip and not meant is [inferred], but no edge layout makes both this call and the other 11 right.
- It runs for levels 1 to 4 of the cube of 64 pixels (32 to 4 pixels); level 5 goes through 0x6B3DB0 instead [verified: listing of 0x6B4B10].
- Effect [inferred]: a faint seam or smear in blurred reflections along the edge between +X and -Y, most on the smallest levels. No access outside the face, no link to save, load or crash.

### EA bug: locks without a test in the cube blend
Confirmed in the code, an effect in the game is not shown. 0x6B1D70 does not test the lock. 0x618FB0 sets the address to 0 and leaves it so when the texture is not of kind 1 or the lock fails, and leaves the width unset; the loop then reads or writes at address 0 [verified: listing]. That would be a crash [inferred]; when a lock fails in practice was not checked. Also, 255 is the full weight but the sum is divided by 256, so each byte loses up to 1 [verified: listing]; not visible [inferred].

### Entry that stays after a failure in 0x6B1430
Partly right.
- Confirmed: when 0x6B1190 returns 0, the entry stays in the map and the message handler 0x6B1850 ignores the result. A second message with the same key then does nothing until 0x6B1610 (message 0x5361C4C5) removes the entry [verified: listing].
- 0x6B1190 returns 0 only when 0x6E97B0 gives no light manager. A single occluder that cannot be made is skipped and the answer is still 1 [verified: listing].
- Wrong for the lights: 0x6B0EF0 has one exit and it returns 1. Without a light manager it does not fail but reads through the null pointer (see "Missing null test" above) [verified: listing].
- Effect: unclear. An object would stay without lights and occluders until it is removed and added again [inferred]; whether a message can arrive without a light manager was not checked.

Batch 32-4, part 5 (folder `l32g4e`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; for 0x6B1FE0 the reader was right about the return (see below). The frozen draft (sha 5014cd20dc8a) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. None of the 5 is in another lane or in a name list on another branch [verified by script, `ovall.py`, 82 refs, 59 files, after a fetch of dev that worked].

| Address | Name | Checked again |
|---|---|---|
| 0x6B1FE0 | `CubeCorner_AverageBlocks` | text corrected: plain ret, not ret 4, and eax holds the sum, not the place of the result [verified: listing] |
| 0x6B2140 | `CubeCorner_ReadBlocks` | nothing to change: the third block goes to 0x10 [verified: listing and emulator] |
| 0x6B26D0 | `LightProbe_Init` | 0x6B4240 passes kind, float and byte on in this order; 0x6B0082 gives kind 1, 900 and 1 for the outside probe, 0x6AF408 gives 0, 180 and 0 [verified: listing] |
| 0x6B2C90 | `LightProbe_RenderNextFace` | the 10 arguments fit their use in 0x6EEF40: camera, texture, surface, depth, rectangle, face, clear flag, clear colour, mask, kind is 0 [verified: listing]; the clear flag only adds the colour, 0x6EEF40 always passes the bits 6 [verified: listing], that these are depth and stencil is [inferred] |
| 0x6B3160 | `LightProbe_SetBlendWeight` | 255 is all new: the weight goes with the first texture through 0x6B1EA0 and 0x6B1D70, and that is 0x2C60 or 0x2C64, tagged NewDiffuseProbe and NewSpecularProbe [verified: listing] |

Use: none for save, load or stutter.

### EA bug: cube corners lose one of three faces and get too dark
Found 2026-12-25 in 0x6B2140, confirmed in the code the same day by the judge. No fix made, not tested in the game.
- 0x6B2140 copies 2 by 2 pixels of three faces for a buffer of three blocks. The second and the third face both go to 0x10; 0x20 is never written, and the caller 0x6B3DB0 has set it to 0 [verified: listing, and run in an emulator, `l32g4e/corner.py`].
- 0x6B1FE0 then takes 89/256 of each of the three blocks and adds them. So the second face is lost and the third part of the sum is 0: a cube that is 0xFF everywhere gives 0xB0, about 69 percent, when source and target are apart [verified: emulator]. That it is a slip and not meant is [inferred].
- The judge ran the level part of 0x6B4B10 with its real shared buffer (`l32g4e/judge.py`), all pixels 0xFF: levels 0 to 4 stay 0xFF, level 5 gets 15 pixels 0xB0, 6 pixels 0xAA and 3 pixels 0xA4, level 6 gets 0xAE. The values under 0xB0 come from the overlap below. With the four writes moved to 0x20 to 0x2C every level is 0xFF, which speaks for a slip [verified: emulator].
- The positions are right: in all 8 calls the three blocks and the three written pixels belong to the same corner in the Direct3D face order, and the 8 calls write all 24 pixels of the level [verified: emulator]. The slip looked for from `l32g4d` is not there.
- Where: 0x6B4B10 uses it for level 5 (2 pixels for each side) of the specular light probe, and makes level 6 (1 pixel) from level 5 [verified: listing]. So the two smallest levels are too dark. The diffuse probe is made another way (0x6B5550) [inferred, not read to the end].
- Effect [inferred]: the most blurred reflections are about a third too dark, with a step to level 4. Whether a shader reads levels 5 and 6 was not checked. No access outside a buffer, no link to save, load or crash.

### Possible EA bug: a smaller cube level is written over its own source
Found 2026-12-25 by the judge in 0x6B4B10. Confirmed in the code, no fix made, not tested in the game.
- 0x6B4B10 puts each smaller level half a source width to the right of the level before, in the same rows (0x6B4D9A) [verified: listing]. So the target lies inside the source square. 0x6B3AF0 goes from left to right and reads pixels of the first row that it has already overwritten: the right half of row 0 on levels 1 to 4. 0x6B3DB0 does the same with 5 pixels on level 5 [verified: emulator, `l32g4e/judge.py`]. Each level is uploaded before the next one is made, so the level before is not harmed [verified: listing].
- That it is not meant is [inferred]. Effect [inferred]: slightly wrong pixels at one edge of each face in blurred reflections, hard to see. No access outside the buffer, no link to save, load or crash.

Small, no bug: 0x6B1FE0 sets the constant 0x8F8F8F8F at 0x11D0CA4, which nothing reads [verified: only one reference in the image]. The release part of 0x6B26D0 never has a texture to release, its only caller sets them to 0 first [verified: listing].

Batch 32-5, part 1 (folder `l32g5a`): judged 2026-12-25 by an agent that did not draft it, 5 of 5 accepted, no name changed. The blind reader and the draft agree on the action in all 5 rows; the reader gave neutral words (Effect, SHLighting, CubeMap, CubeCapture). The frozen draft (sha 271412bc711c) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below.

| Address | Name | Checked again |
|---|---|---|
| 0x6B31D0 | `LightProbe_RenderCubeToParaboloid` | 5 zeros and 0x11D0D38 go into 0x610660 (ret 0x18); 0x11D0D54 is paraboloidLookupTexture and gets 0x11D0D28, 0x11D0D58 is cubeMapTexture and gets the argument [verified: listing] |
| 0x6B32F0 | `LightProbe_RenderDiffuseCubeStrip` | the 16 floats are 1, 3, 5 and 7 times the value for 0, 1, 2 and 3, places followed through the pushes; target 0x20 by 0xC0 (0x6E1DB2) [verified: listing]. Text corrected: technique 0 does not read these floats (see below) |
| 0x6B3DB0 | `CubeFaces_AverageCorners` | edi target, stack argument source; 96 pixels read, 24 written, each once [verified: emulator, run again] |
| 0x6B4050 | `CubeMapRenderer_Construct` | 6 cameras (counter 5 down to 0), values and the 3 pure slots of 0xFF3CBC (0xF7E8AC) [verified: listing and table bytes]; the class word is ours |
| 0x6B4100 | `CubeMapRenderer_RenderAllFaces` | the 10 arguments have the order of 0x6B2C90; 0xAFA6A0 gives the object at 0x2F0 black, clear flag 1 and the mask 0x14000 [verified: listing] |

Use: none for save, load or stutter seen; 0x6B4100 draws the scene 6 times in one call for the lot water, how often was not checked.

### Not a bug for the player: band weights of the diffuse probe (0x70C500)
Settled 2026-12-25. The values do not fit, but nothing reads them.
- 0x70C500 gives 1, 2.0944, 0.7854, 0.4712 for band 0 to 3 [verified: emulator]. The known weights for diffuse light are pi, 2 pi / 3, pi / 4 and 0. The harmonics of 0x70CE90 have the normal scale (sum of squares of a band times 4 pi / (2l + 1) is 1 in all 4 bands) [verified: emulator, `l32g5a/judge.py`], and 0x6B4F70 and 0x6B2280 add only the solid angle of a pixel [verified: listing]. So nothing corrects bands 0 and 3 before the shader.
- The only caller, 0x6B32F0, gives them to convolveWeights and draws with technique 0 of the shader lightprobe. In the shader package that technique lists diffuseProbeWeights and AmbientDomeExterior but not convolveWeights. Its vertex shader adds the 16 colours times the 16 harmonics with no weight at all; the pixel shader only passes the colour on [verified: parameter records and disassembled shaders, `l32g5a/shad.py` and `shdis.py`, copy of the package in `game-copy/bin`]. The shader index in a record counts from 1.
- Technique 3 does use convolveWeights (c16 to c19). It is drawn by 0x6B3510 for the specular way, with its own fixed weights 0.3, 0.4, 0.6, 1.2 [verified: listing and shader].
- So the wrong scale in 0x70C500 is real but dead. Player effect: none, only a few wasted instructions. Do not fix it.
- Left open: the diffuse cube is therefore not smoothed by the cosine weights, only by the cut at 4 bands. If that is meant is unknown; the look was tuned with it [inferred].

### Small EA bug: 0x6B31D0 draws without its target
- With no target under the key 0x58730D63 it calls 0x60EF20 with 0, which passes a null surface to the device (slot 0x94) for target 0, and goes on: no test, draw, then copy of target 0 to 0x11D0D38 [verified: listing]. 0x6B32F0 tests its own target and returns 0 [verified: listing], so the missing test looks like a slip [inferred].
- Direct3D 9 refuses a null target 0, so the target before stays bound [inferred, from the API rules, not tested]. The pass then draws over whatever picture was bound, and the probe is made from a wrong or old picture.
- Player effect [inferred]: none in normal play. The target is made by 0x6E1D70 together with the other render targets; it is missing only when that failed (video memory full, device lost). Then one wrong light tint, perhaps a damaged picture for one frame. No crash path seen, no link to save or load.
- Same kind, small: when begin scene fails, 0x6B31D0 returns without a result and 0x6B5550 goes on with the old picture in 0x11D0D38 [verified: listing]; effect none or one old probe [inferred].

The lost cube face in 0x6B2140 (see "EA bug: cube corners lose one of three faces and get too dark") was not run again; it stands as it is.

Batch 32-5, part 2 (folder `l32g5b`): judged 2026-12-25 by an agent that did not draft it, 4 of 4 accepted, 1 renamed. The blind reader (one, listings only) and the draft agree on the action in all 4 rows. The frozen draft (sha 84e27232dbf7) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below.

| Address | Name | Result |
|---|---|---|
| 0x6B4240 | `LightProbe_Construct` | kept; argument order (unused, kind, float, byte) checked through the pushes [verified: listing] |
| 0x6B42C0 | `LightProbe_BindShaderParams` | kept; the 5 pairs of index and parameter name in 0x6B4F70 are right [verified: listing and strings]; text: the strength stands in all 4 places of the vector, it is not multiplied by 4 (0x107A538 is 1.0) |
| 0x6B4460 | `LightProbe_RenderLuminanceToCubeAlpha` | renamed from `LightProbe_RenderHarmonicsToCube`: technique 3 writes only alpha (state 0xA8 = 8), a brightness with 0.21, 0.67, 0.12 for red, green, blue [verified: technique record and shaders 0x2D6F, 0x2D6A] |
| 0x6B4870 | `LightProbe_FillCubeVertexBuffer` | kept; places 0, 0x40, 0x42, 0x44 fit the 6 vertex elements in 0x6B4F70 [verified: listing] |

Use: none for save, load, stutter or routing.

### EA bug, small: the brightness in the light probe is one pass late
- Order [verified: listing]: 0x6B55C0 calls 0x6B4460 (reads the harmonics at 0x2B50) before 0x6B5550, whose 0x6B2280 sets them to 0 and fills them from the new picture. 0x6B26D0, called only by the constructor, sets them to 0 at the start. So alpha holds the brightness of the pass before, 0 on the first pass. The skip byte 0x2C96 is never set.
- Shaders do read that alpha [verified: shader package, `l32g5b/pr.py`]: of 393 pairs of pixel shader and sampler with SpecularLightProbe, 139 look like alpha readers, of 2641 with ExteriorSpecularLightProbe 253 (counted by a simple script; 18138 passes could not be parsed, so there may be more). Read by hand: shader 0x1A67 adds alpha times a mask to the light of the surface; 0x1A6A, 0x1A7F, 0x18B6 and 0x18C3 have the same kind of line. SharpSpecularLightProbe: no reader found.
- A second pass does come: 0x6AEA60 queues a room probe in use again when its time value has moved by 180 or more (0x6B3100, 0x2C70), and 0x6AEAD0 queues the outside probe two times in a row in state 1 [verified: listing]. The unit of 180 was not checked.
- That the order is a slip is [inferred]. Player effect [inferred]: on the surfaces with such a shader the grey part of the reflection is missing in a new room probe until its second pass, and later follows changes of the light one pass late. Only looks, no crash. Not tested in the game.

### EA bug, rare: crash when a light probe vertex buffer cannot be locked
- 0x6B4870 does not test the result of 0x619E80, which is 0 when the lock fails, when there is no buffer or when the range is too large. It then writes to address 0x44 first [verified: listing]. 0x6B49F0 skips the call when the buffer could not be made, so only a failed lock is left [verified: listing].
- Player effect [inferred]: a crash when the light probes are set up, only when memory is short or the device is broken. No report known.

Batch 32-5, part 3 (folder `l32g5c`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (CubeMap, Irradiance, medium for two rows). The frozen draft (sha 789f59fd2a33) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B4B10 | `LightProbe_BuildSpecularCubeLevels` | kept; after the swap the new picture goes to 0x2C64 and the one before stays at 0x2C54 [verified: listing]. Text: "more blurred reflection" taken out, the smaller levels are plain mip levels (see below); weights of level 6 added |
| 0x6B5550 | `LightProbe_BuildDiffuseCube` | kept, no change |
| 0x6B55C0 | `LightProbe_AdvancePass` | kept; 8 calls for a pass, the first one too, because the constructor sets the step to 7 (0x6B274E) [verified: listing]. Text: the step does not go up when slot 0x18 gives no texture; the byte 0x8D means a lost device, 0x610660 sets it after the driver answer 0x88760868 [verified: listing] |

Use: none for save, load or routing. Stutter: the end call does all the reading back and the sums on the processor in one go [verified: listing], its time was not measured.

Looked at and not a finding: two probes do not mix their faces in the shared cube. 0x6AE990 puts a probe at the end of the queue, also with -1, and 0x6AE580 works only on the first one until its pass is over [verified: listing]. If slot 0x18 of the first probe gave no texture, its pass would never end and the queue would stand still [inferred from the listing]; when that can happen was not checked.

### EA bug, too small to see: the smallest specular level leans to the last face
- Level 6 (one pixel, the same for all faces) is a running average: the last face counts 1/2, the ones before 1/4, 1/8 and 1/16, the first two 1/32 each [verified: listing, 0x6B4ED0 to 0x6B4F3C; the blind reader got the same]. That it is not meant is [inferred].
- Who reads it: all 393 pairs of pixel shader and sampler with SpecularLightProbe, 2641 with ExteriorSpecularLightProbe and 389 with SharpSpecularLightProbe use a plain texld, none sets a level or a bias [verified: shader package, `l32g5c/lod.py`; 18138 passes could not be parsed]. So the graphics card picks the level, and level 6 comes in only where the direction of the reflection changes by more than about half a cube face from one screen pixel to the next [inferred; the mip state of the sampler was not read]. Player effect [inferred]: at most a slightly wrong tint on tiny or far shiny things.
- When the copy (GetRenderTargetData) fails after the swap, 0x6B4B10 returns 0 and the two textures stay swapped [verified: listing]; effect at most one wrong soft change [inferred].
- A failed lock of 0x11D0D2C is safe: 0x618DF0 gives height 0 then, the old buffer is used [verified: listing].

### EA bug, rare: crash when the paraboloid picture cannot be locked
- 0x6B5550 does not test the lock of 0x11D0D38 (0x6B5575). 0x618DF0 sets the data pointer to 0 first and leaves it so when the lock fails, and 0x6B2280 reads from that pointer at once (0x6B22C1): address 0 [verified: listing; the blind reader got the same]. 0x6B4720 does test the same pointer after its own lock [verified: listing].
- Player effect [inferred]: a crash in the light probe pass. The picture lies in system memory (0x6B4F70), so a lock should fail only when memory is short or the device is broken. No report known, not tested.

Batch 32-5, part 4 (folder `l32g5d`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (StagedTask, GridCell, SpatialGrid). The frozen draft (sha 4b39a0d2d8f5) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B56E0 | `LightProbe_AdvanceOrRunFullPass` | kept. Text: with the byte 0x11D0D04 set the answer is 1 also when the device is lost and no step ran [verified: listing]; no effect in the game, because the byte stays 0 [inferred] |
| 0x6B5780 | `LightCellInfo_DrawLightMarkers` | kept; order of the two points and of the two colours checked by argument count [verified: listing] |
| 0x6B5990 | `LightGrid_GetCellAtPoint` | kept. Text: the grid object (0x44 bytes, at 0x104 of the light manager) is made in 0x6AFDC0 with the tag `Renderer/LightProximityManager` [verified: listing]; the word LightGrid is ours |

- Correction of the older note here: 0x11D0D10 is not a shader object but the number of users of the shared probe buffers. 0x6B4F70 adds 1 and makes them for the first user, 0x6B2B80 takes 1 off and frees them for the last [verified: listing].
- Three global bytes are 0 at the start and no code writes them by direct address: 0x11D0D04 (whole probe pass in one call), 0x11D0C5B (light markers, 0x6B0500) and 0x11D0C58 [verified: pointer index of the exe]. That they are leftover test switches is [inferred]; a write through a base address is not excluded.
- Looked at and not a finding: 0x6B5990 would give -1 for a grid of size 0, but 0x6B6EC0 makes a size of 0 into 1 [verified: listing]. The test there is unsigned, so a negative size would pass; its callers give 1 by 1 (0x6B6FE0) and a size from 0xC622D0, which was not traced. Points outside the world get the cell at the edge.
- For the merge: the class word of EA for this object is LightProximityManager (allocator tag); other lanes use `LightGrid_` (0x6B58F0, 0x6B5C40) and `LightUpdateGrid_` (0x6B66B0) for the same object; the draft uses `LightGrid_`.
- No EA bug found in these 3 rows. Use: none for save, load, crash or routing.

Batch 32-5, part 5 (folder `l32g5e`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (SpatialGrid, Object, Watcher). The frozen draft (sha d27a2f78b67c) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B6090 | `LightGrid_RemoveLight` | kept. Text: 0x6B5C40 marks only the light rigs whose area overlaps the light (test in 0x6B9230) [verified: listing]; the word LightGrid is ours |
| 0x6B60F0 | `LightGrid_RemoveLightRig` | kept. Text: bit value in place of bit number |
| 0x6B6160 | `LightCellInfo_CopyRange` | kept; order of the 3 arguments checked by argument count [verified: listing] |

- Which list is which, checked again by the judge, the draft was right [verified: listing]: 0x6B6C20 builds an empty cell on the stack and sets the tag `Lighting/LightCellInfo/LightRigs` at 0xC of it (allocator of the vector at 0) and `Lighting/LightCellInfo/Lights` at 0x1C (vector at 0x10); 0x6B6FE0 sets `Lighting/mDirtyRigs` at 0x2C of the grid (set at 0x10).
- Second proof without the cell tags [verified: listing]: things from the vector at 0 have flags at 0x224 and 0x225, and 0x6B7070 puts such a thing in the set mDirtyRigs. Their constructor 0x6BB8F0 is called from 0x6F7880 and 0x70E410, which allocate with the tags `Lighting/LightRig`, `Lighting/SecondaryLightRig` and `SpeedTree/LightRig`. Things from the vector at 0x10 have the vtables 0xFF42A0 to 0xFF4570 (slots 0x34 and 0x48 are 0x6BC0C0 and 0x6BC0E0).
- For the merge: names of other lanes use the wrong word for these lists. 0x6B5F40 `LightGridCell_RemoveLight` takes out a light rig, 0x6B5EC0 `LightGridCell_RemoveObject` a light (confirmed by the judge); 0x6B58F0, 0x6B5C40 and 0x6BA270 say light where the thing is a light rig. 0x6B66B0 was not checked again.
- Looked at and not a finding [verified: listing]: 0x6BBD10 and 0x6BAA70 leave a rig in its cell when bit 0x10 of the byte at 0x224 is clear. Of the code found by direct access that clears this bit, 0x6B7480 is called only by the destructor of the cell (0x6B5A80), so then the cell is gone too; the constructor (0x6BB8F0) was not read in full. 0x6B60F0 leaves the waiting bit 8 set, but 0x6C7CF0 (only caller of 0x6BAA70) calls 0x6BBF90 right after, which clears it.
- Open question, not a finding: 0x6B5A80 clears bit value 1 at 0x100 of a light when its cell ends, but 0x6BC0C0 tests only bit value 2 before it calls 0x6B6090; 0x6BC0E0 tests both, and the light rigs are tested for the cleared bit too [verified: listing]. A light that outlives its cells would then be looked up with its old cell number in a new or freed grid. 0x6B6EC0 makes the cells new when a world is set up (0xC622D0), but no light alive at that moment was shown; 0x6B1610 calls slot 0x34 for each light of an object before it lets go of it.
- No EA bug proved in these 3 rows. Use: none for save, load or routing; 0x6B60F0 keeps freed rigs out of the lists, so mind it in a crash in 0x6B5DA0 or 0x6B58F0.

Batch 32-5, part 6 (folder `l32g5f`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (Record36, Cell, first and second list). The frozen draft (sha 51f4d202e06e) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B6210 | `LightCellInfo_CopyBackward` | kept; order of the 3 arguments checked by argument count at 0x6B6A8A [verified: listing]. Text: used only when the spare room is enough |
| 0x6B6260 | `LightCellInfo_AddLight` | kept. Text: "new light" is now a light that is not in the grid: 0x6BC0E0 also puts one back that was taken out [verified: listing] |
| 0x6B62C0 | `LightCellInfo_AddLightRig` | kept. Text: the same for the rig, 0x6BA9D0 tests bit value 1 at 0x225 [verified: listing] |

- The cell number at 0x20 is column times the size at 0x34, plus row (0x6B6FB0 to 0x6B6FBD), which fits the division by the size at 0x34 in the remove and move functions [verified: listing].
- 0x6B6210 copies from the end to the front; the third argument is the END of the target and the result is the start of the written range [verified: listing]. The only direct caller of its caller (0x6B6C20 to 0x6B6A00) always inserts at the end, so the branch with 0x6B6210 is not reached that way [verified: listing]; that it never runs in the game is [inferred].
- Same pattern in the two add functions: 0x6B6260 uses the vector at 0x10 and writes the cell number to 0xB8 of the light, 0x6B62C0 the vector at 0 and 0x1E8 of the light rig [verified: listing]. This agrees with the lists of part 5.
- Looked at and not a finding [verified: listing]: neither add function tests for a double entry, but the callers guard it: 0x6BC0E0 with bit value 2 at 0x100 of the light, 0x6BA9D0 with bit value 1 at 0x225 of the rig; 0x6B6590 and 0x6B6640 take the pointer out of the old cell first and leave the lists alone when the cell is the same (0x6B6590 still marks the rigs around the light then).
- The names of 0x6B5EC0 and 0x6B5F40 in another lane start with `LightGridCell_`, the draft uses `LightCellInfo_` (allocator tag): choose one word at the merge.
- Noted by the blind reader, not a finding: 0x6B5EC0 and 0x6B5F40 would leave an old entry at the end of the list if a pointer stood in it twice; they take only one entry off the length [verified: listing]. The callers above prevent double entries.
- Open question, not a finding: when a light moves, 0x6B6590 marks only the light rigs around the new place: 0x6B5C40 asks the light for its place, and 0x6B9230 for its area, after the move [verified: listing]. Whether the rigs around the old place are marked somewhere else (caller of slot 0x44) was not looked up; if not, things there would keep the light of a lamp that moved away until their next update [inferred].
- No EA bug proved in these 3 rows. Use: none for save, load, crash or routing.

Batch 32-5, part 7 (folder `l32g5g`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (GridCell, object). The frozen draft (sha 18ddfac6cd87) is kept in `prop0-frozen.txt`; `prop0.txt` has the changes below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B6320 | `LightCellInfo_CollectWorldLights` | kept. New proof for the word: the vector that 0x6C6AB0 hands in (0x11D1230) has the allocator tag `Lighting/LightUpdateTree/worldLights` [verified: listing and string] |
| 0x6B6430 | `LightCellInfo_FillRange` | kept, text not changed; both branches of 0x6B6A00 checked by argument count [verified: listing] |
| 0x6B64B0 | `LightGrid_AddLight` | kept. Text: "switched on or added" was more than the code shows, now the tests of 0x6BC0E0; the tag `Lighting/LightProfileReporter/mLightRigUpdatesBy` belongs to a member of the counter object [verified: listing] |

- 0x6B6320 takes only lights with lot id 0 at 0xC0 that answer true in slot 0x20 [verified: listing]; of the 9 light tables looked at that is only 0xFF42F8 [verified: table bytes], the street lamp class in docs/260 [inferred]. `docs/data/apex-hooks.csv` has `AddWorldLights` for 0x6C6AB0, the only caller of its caller 0x6B66B0, which fits.
- For the merge, 0x6B66B0 checked now: it does not update anything, it collects these lights from the cell of a point and up to 2 cells to each side [verified: listing]. The name `LightUpdateGrid_` of another lane fits badly there.
- 0x6B6430 gets an empty range on the only direct call chain (0x6B6C20 to 0x6B6A00, always at the end), same as 0x6B6210 in part 6 [verified: listing].
- 0x6B64B0 is the reverse of 0x6B6090: counter plus 1, add to the cell, mark the light rigs, start the count of 50 at 0x38; the add takes the cell from the place of the light, the remove from the stored number at 0xB8 [verified: listing].
- Looked at and not a finding: 0x6B66B0 finds world lamps only 2 to 3 cells (64 to 96 units) away from the middle of the room object in each direction [verified: listing]. A lot of 64 by 64 reaches 32 units from its middle, so at least 32 units around it are covered [inferred].
- No EA bug found in these 3 rows. Use: none for save, load, crash or routing.

Batch 32-5, part 8 (folder `l32g5h`): judged 2026-12-25 by an agent that did not draft it, 1 of 1 accepted, no name changed. This closes batch 32-5. The blind reader (one, listing only) and the draft agree on the action; the reader gave neutral words (Grid, object). The frozen draft (sha f0ed0f8bf474) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below. The list check was not run again with a new fetch.

| Address | Name | Result |
|---|---|---|
| 0x6B6540 | `LightGrid_AddLightRig` | kept; order of the 3 arguments of 0x6B5990 checked by argument count [verified: listing]. Text: 0x6BA9D0 has 5 direct callers, the draft named only two of the cases |

- It only puts the rig in the cell of its place; it does not mark the rig for an update and does not test for a double entry. Its only direct caller 0x6BA9D0 tests bit value 1 at 0x225 first and sets it afterwards [verified: listing].
- 0x6BA9D0 clears the waiting bit 8 at 0x224 before the call. A rig outside the grid waits in another list (0x6C4C90) than a rig in the grid (0x6B5E40, chosen in 0x6B7070) [verified: listing], so the cleared bit lets the next mark reach the list of the grid [inferred].
- Looked at and not a finding: after an add 0x6BA9D0 does not mark the rig itself. 0x6C78C0 and 0x6C7E70 mark it right after, 0x6C7CF0 updates it at once (0x6BBF90) [verified: listing]. A new rig (0x6BADE0) is added with the point 0; 0x6BA270 marks it and moves it to its cell once its place changes by more than a small limit [verified: listing].
- Looked at and not a finding: the constructor 0x6BB8F0 calls 0x6B7070 (0x6BB9F2) before 0x6BADE0 clears bit value 1 at 0x225 and before the numbers at 0x1D8 and 0x1DC are written [verified: listing]. So with old memory content the rig could go in the waiting list of the grid too early. 0x6BBD10 takes a rig out of that list in both of its branches (0x6B60F0, 0x6B5E30) [verified: listing], so no freed rig stays in it that way. Whether the memory is zeroed first was not checked.
- Noted by the blind reader, not a finding: 0x6BA9D0 clears the waiting bit 8 but does not take the rig out of the other waiting list (0x6C4C90), so a rig can wait in both [inferred]; a rig in both would at most be updated twice [inferred, the walk of that list was not read].

### Old light values stay when a rig goes outside
Open question of the draft, settled: yes, the table at 0xC is used outside too, and the old values are in it.
- Outside means state 2 at 0x1D4. 0x6BBF90 then calls 0x6BBBA0, and that calls 0x6BBA50, the same function the room update 0x6BBDE0 calls. 0x6BBA50 gives the table to 0x6BB600 before it is filled again by 0x6BAFD0; the only switch is the byte 0x1158D74, which is 1 in the exe and has no other direct reference [verified: listing and bytes].
- 0x6BB600 looks up each new light in the table by the key at 0x24. A light that is found starts from its old value, one that is not found starts from 0; both move to the new value at 5.0 (0x1158D70) times the time since the last update of this rig. Old entries without a new light are summed in 8 groups, move to 0 at 10.0 (0x1158D68) and are added as extra lights [verified: listing and bytes]. So lamps of the room fade out outside and do not stop at once.
- The code that empties the table in 0x6BA9D0 is not reached on this way: 0x6B7490 sets state 2 just before in 0x6C7CF0, 0x6C78C0 and 0x6C7E70, 0x6BADE0 sets it itself, and 0x6BA9D0 also sets it before its own test when it adds the rig. Only the call from 0x6BBDE0 (room object not found) for a rig that is not added can reach it [verified: listing]. The other way, 0x6BAA70 empties the table when the state changes [verified: listing].
- Only rigs whose object has the flag 0x200000 at 0x44 have the table (0x6BB8F0). The bit for the grid is on in the constructor 0x6F5B40 (0x10 at 0x29C), so both can be set for one rig [verified: listing]. That these objects are Sims is [inferred].
- EA bug, small [inferred]: that the table was meant to be emptied here is a reading of the test in 0x6BA9D0; a wanted soft change is possible. The effect is a short fade, about 0.2 s for a colour step of 1.0 if the time is in seconds [inferred], and none when the last update was longer ago. Not seen in the game. Not checked: whether a rig that stands still is marked again until the fade ends. No fix proposed.

No EA bug in 0x6B6540 itself. Use: none for save, load, crash or routing.

Batch 32-6, part 1 (folder `l32g6a`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral words (SpatialGrid, TriggerVolume) and guessed that 0x6B7070 fires an event, which its callees do not support: they put the rig in update lists. The frozen draft (sha 2dbc11b95be7) is kept in `prop0-frozen.txt`; `prop0.txt` has the change below. The list check was run again without a new fetch: no address is in another lane or name list [verified by script, `ovall.py`, 83 refs, 62 files].

| Address | Name | Result |
|---|---|---|
| 0x6B6590 | `LightGrid_UpdateLight` | kept, no change; the only direct caller is 0x6BC090 [verified: listing] |
| 0x6B6640 | `LightGrid_MoveLightRig` | kept, no change; the limit in 0x6BA270 is 0.0000153 (0xFF40D0) [verified: bytes] |
| 0x6B7070 | `LightRig_MarkForUpdate` | kept; 14 direct calls counted again. Text: the test for 7 is signed, and there is one more case where nothing is queued: the level has no list for the two numbers (0x6C5FE0) [verified: listing] |

- The open question of part 6 of batch 32-5 (0x6B6590 marks only the rigs around the new place) is settled: no EA bug for a normal move. The matrix setters 0x6BC6F0 and 0x6BCE90 call slot 0x44 once before the change (0x6BC701, 0x6BCEA1) and once after it (0x6BC779, 0x6BCEDE); 0x6B6590 marks also when the cell is the same, so the first call marks the rigs around the old place [verified: listing]. 0x6BC850, 0x6BCFC0 and 0x6BD530 also start with that call; the rest of those, and 0x6BD690 and 0x6BD940, were not read in full.
- The marking is off while the byte at 0x40 of the grid is 0. 0x6ADD60 clears it for its walk over all lights; it and 0x6ADE40 mark all rigs with 0x6B58F0 (0x6ADE29, 0x6ADF09) [verified: listing, and the row of 0x6ADD60].
- Possible EA bug, not proved: rigs outside may keep the light of a lamp whose room number changes from 0 to a room.
  - Code fact [verified: listing]: 0x6BDC00 stores the new room at 8 of the light (0x6BDC1C) before it calls slot 0x48 (0x6BDC26). 0x6BC0E0 then takes the light out of the grid, and 0x6B9230 marks only rigs with the same room number (8 of the light, 0x1E0 of the rig, 0x6B9246), so it compares with the new room. The later call of slot 0x44 (0x6BDC36) does nothing then, the light is out of the grid.
  - Does 0x6C7820 run for such a lamp? The code allows it [verified: listing]: 0x6C7B20 looks up the room at the place of the lamp and stores it at 0x1C of the light node; 0x6C6AB0 goes over the nodes of its level for a room, and 0x6C7820 works only on nodes with the number of that room. More conditions: bit value 2 at 0x90 of the object at 0x20 of the node, bit value 0x20 at 0x100 of the light, a colour that is not nearly black (0x6BC520), a kind below 3 or kind 0xB (other kinds only without bit value 4 at 0x90), and the argument 1, which only the first of the two calls in 0x6C6AB0 gives. So a lamp that is off is skipped until it is on.
  - Not checked: when 0x6C7B20 runs after a room is built (its callers were not read), and whether something else marks the rigs outside at that time (0x6B58F0 marks all rigs). Player effect [inferred]: things outside could keep the light of the lamp until their next update.
- Can a rig stay stuck when 0x6B7070 sets the waiting bit 8 but nothing is queued? Not for a rig that goes into the grid; open for the others.
  - Fact [verified: listing]: the bit is set also when 0x6C4C90 queues nothing (64 bit number 0, number at 0x1C0 of 7 or more, no entry in the map at 0x54, no list for the two numbers). Later marks do nothing while it is set.
  - 0x6BA9D0 clears the bit when it adds the rig to the grid (needs bit value 0x10 at 0x224 and the pointer at 0x1B4), and the next mark goes to the set of the grid, which needs no lot or level. 0x6C78C0 and 0x6C7E70 mark right after that call [verified: listing].
  - 0x6C7CF0 (update of the rig node) calls 0x6BBF90 without a test of the bit, so it clears it for every rig [verified: listing].
  - Left over: a rig without bit value 0x10, or one in a room, is freed only when its node is updated for another reason. 0x6B7580 stores a new lot and level, but its mark (0x6B769C) does nothing when the bit is set already [verified: listing]. A new node is probably updated once by itself [inferred; the code that runs 0x6C7CF0 has no direct call and was not read]. No stuck rig was shown, so this is no finding.
- Noted by the blind reader, not a finding: 0x6B7070 uses the pointer at 0x1B4 without a test, while 0x6BA270 (after its own call of 0x6B7070) and 0x6BA9D0 test it [verified: listing]. Whether it can be 0 was not checked.
- Not checked: the thread these functions run on.
- Use: stutter only (light rig updates). No link to save, load, crash or routing found.

Batch 32-6, part 2 (folder `l32g6b`): judged 2026-12-25 by an agent that did not draft it, 3 of 3 accepted, no name changed. The blind reader (one, listings only) and the draft agree on the action in all 3 rows; the reader gave neutral class words (EffectInstance, Math, EffectLighting) and called them guesses. Bodies, direct callers and constants (1.0, 0.1, 0.5, 0.3, 0.4) were read again [verified: listing and bytes]. Two texts now say that there is no test for zero (0x6B74D0, 0x6B7750). The frozen draft (sha256 0eefd6723c16) is kept in `prop0-frozen.txt`.

Draft notes: The row list of batch 32-6 in the main file was compared with the batch command: all 25 rows and their order are right [verified by script]. No other local or fetched `fn-names` branch has a row for the three addresses in `docs/data/fn-names*.csv` [verified by script, no new fetch].

| Address | Draft name | Evidence |
|---|---|---|
| 0x6B7490 | `LightRig_SetRoom` | body read [verified: listing]; the pointer at 0x1B0 is the object 0x6BBDE0 searches for a room by number (0x6BBE20 calls 0x6A6550) [verified: listing] |
| 0x6B74D0 | `Color_GetCapScale` | body read, address in EAX, cap on the stack; caller 0x6B9431 [verified: listing] |
| 0x6B7750 | `LightRig_BuildMinspecLightData` | body read; the word Minspec is EA's: 0x6B70E0 looks up `MinspecLightData` (0xFF4130), 0x6B8B30 gives it 0x110 of the rig (0x6B8B80) [verified: listing and bytes] |

- Zero length check, 2026-12-25: there is no normalise helper. 0x6B7750 does it in its own code (rsqrtps at 0x6B78EB, two correction steps to 0x6B792A), without a zero test before, inside or after it, up to the store at 0x120 (0x6B7B92) [verified: listing]. So a zero sum gives a direction that is not a number [verified: listing; arithmetic by hand]. That a zero sum happens in the game, and what a player sees, stay [inferred].
- Possible EA bug, not proved in the game, minspec shaders only: 0x6B7750 makes the summed light direction length 1 without a test for zero (0x6B78EB). When the sum is exactly zero (two equal lights from opposite sides), rsqrtps gives infinity and the direction at 0x120 becomes not a number [verified: listing; the arithmetic is by hand]. The sign test at 0x6B7997 then makes every light count 0 [inferred, sign of the default NaN]. Effect [inferred]: such an object gets only the ambient light. Very rare.
- Looked at and not a bug: with no light 0x6B7750 leaves 0x110 and 0x120 as they are, but both ways to it clear 0x110 to 0x13F first (0x6BBBFA, and 0x6BBE77 with 0x6B73E1) [verified: listing].
- Open: the floats at 0x11D0B00, 0x11D0B08, 0x11D0B10 and 0x11D0BA8 are 0 in the exe and each has only the one reading reference [verified by script, direct addresses only]. Who fills them was not found. If the first three stay 0, minspec objects get no main light and a flat ambient light. The first one that is read at run time settles it (see I-505-3 for 0x11D0BA8).
- When the minspec way is used: 0x6B70E0 sets the byte at 0x1158D30 only when the number at 0x40 of the object at 0x11D753C is 2 (0x6B71FE) [verified: listing]; 0x79B870 stores the shader level there (0x79B8A8) [verified: listing; the word level from docs/53]. A normal modern PC should not use 0x6B7750 [inferred].
- 0x6B7D20 (not a row of this part) sums the light of a rig for one direction, 0x6B81E0 scales its light colours [verified: listing].
- Use: picture only, light rig updates. No link to save, load, crash or routing found. Thread not checked.

Batch 32-6, part 3 (folder `l32g6c`): judged 2026-12-25 by an agent that did not draft it, 4 of 4 accepted, one renamed. The blind reader (one, listings only) and the draft agree on the action in all 4 rows. Bodies, direct callers, constants and the shader parameter names were read again [verified: listing and bytes]. The frozen draft (sha256 1ac845085b5a2488dd329eb2df2afdb9c5f34b23f556c5ca5f87d901badd23bd) is kept in `prop0-frozen.txt`.

- 0x6B83B0: `LightRig_SetUseLampColor` became `LightRig_SetHasOwnLights`. The value 0 clears only the bit; 0x6B8B30 fills `LampColor` from 0x210 (0x6B8CAC) by testing 0x1E4 (0x6B8C81), not the bit [verified: listing], so the bit does not switch the lamp colour. The only direct caller 0x6ACD80 sets it when the object has lights. The blind reader guessed room lighting (medium); 0x6B8250 looks up the lights by the object id at 0x1D8, not by a room.
- 0x6B7E30: the reader said second light colours; `VertexLightTotal` and `VertexLightColors` are EA's words. 0x6B83E0: the reader said blend weight; `HDLightFade` is EA's word.
- 0x6B7E70: the reader said back fill light; the Apex address map in `docs/data` also says fill light for its colour. Same action, name kept.
- Duplicates: 84 local and fetched `fn-names` and master refs have no real name for the four rows in `docs/data` or `tools/ghidra/symbols`, only placeholders [verified by script, no new fetch].

Draft table (names as drafted):

| Address | Draft name | Evidence |
|---|---|---|
| 0x6B7E30 | `LightRig_GetVertexLightTotal` | body read; EA's words: `VertexLightTotal` (looked up in 0x71B060, 0x71B0DF, kept at 0xB8, filled at 0x71D2CB) and `VertexLightColors` (0x6B7138) [verified: listing and bytes] |
| 0x6B7E70 | `LightRig_InsertOpposingLight` | body read; `LightDirections`, `LightColors`, `VertexLightDirections` and `VertexLightColors` (0x6B70E0) name the four tables [verified: listing and bytes]; the purpose (light from behind) is [inferred] |
| 0x6B83B0 | `LightRig_SetUseLampColor` | body and 0x6B8250 read; `LampColor` (0x6B7177) [verified: listing and bytes]; that the colour at 0x210 is what `LampColor` gets was only read in part [inferred] |
| 0x6B83E0 | `LightRig_SetHDLightFade` | body read; `HDLightFade` (0x6B71BD) gets 0x100 of the object at 8 (0x6B90CF) [verified: listing and bytes] |

- Existing names: `tools/ghidra/symbols/ts3w-1.67.mainthread.csv` on `feature/fn-names-lots-1224`, `feature/fn-names-map-1224` and `feature/fn-names-resource-1224` has only placeholders for these rows, marked `[unverified: placeholder]`: 0x6B7E30 `Renderer_DrawMainRenderSets__h43`, 0x6B7E70 `LightManager_TickUpdateTree__h31`, 0x6B83B0 `Lighting_LightRig__h11`, 0x6B83E0 `Renderer_WaitFrameJobsAndDraw__h9`. No real name, so nothing was skipped. The open rows of batch 32-6 have placeholders there or no row [verified by git grep, local refs, no fetch].
- Possible EA bug at 0x6BA386 (row 0x6BA340, drafted later). Code fact [verified: listing]: the count for the vertex lights is the smaller one of 4 and the number of lights minus 4, but the first table takes only 3 when the caller says so (0x6BBCCB and 0x6BBEBF give first slot 1 and 3 lights). With 4 to 7 lights in the list one light is then left out, the last of the list. Effect [inferred]: a thing outside misses its weakest lamp; that the list is sorted by strength (0x6BB1F0) was not read in full.
- Possible EA bug at 0x6F556F. Code fact [verified: listing]: only the first rig of the list at 0x1F8 gets the fade. 0x6F7880 goes over the whole list when it makes the HD light data (0x6F7A21, loop test at 0x6F7A70) [verified: listing]. 0x6F7880 can make two rigs (0x6F7905, 0x6F795C). Effect [inferred]: the HD lights on the second part of such an object stay at full strength and jump at the change of detail level. Which objects have two rigs was not checked.
- 0x6B7E70, small: it runs after the cap 0x6B92A0, so the added light is not under the cap (0x6BA564, 0x6BA587) [verified: listing]. May be on purpose.
- Not checked: the floats at 0x11D0BC0, 0x11D0BC8, 0x11D0BD0 and 0x11D0BD8 are 0 in the exe, each with one direct reference [verified by script]; who fills them was not found. If they stay 0, 0x6B7E70 adds nothing. Thread not checked.
- Use: picture and light rig updates. No link to save, load, crash or routing found.

### Batch 32-6 part 4 (`l32g6d`), drafted 2026-12-25, not judged

| Address | Draft name |
|---|---|
| 0x6B8490 | `LightRig_ApplyCustomLightRig` |
| 0x6B85C0 | `LightRig_GetScaledLightTotal` |
| 0x6B8680 | `HDLightData_ctor` |
| 0x6B86F0 | `DirectionBins_FindClosest` |
| 0x6B8A10 | `LightEntry_HeapPush` |
| 0x6B8AC0 | `LightRig_SetCustomLightRigKey` |
| 0x6B9170 | `LightRig_GetGroundBounds` |
| 0x6B9230 | `LightRig_MarkIfLightOverlaps` |
| 0x6B92A0 | `LightRig_CapBrightness` |
| 0x6B96C0 | `LightRig_UpdateLightPosition` |

- The key at 0x1EC of a rig comes from 0x1F0 of a scene model (0x6F7A3D) or of a tree cluster (0x70EA69) [verified: listing]. That the script call `ObjectSetCustomLightRig` ends there is inferred from the name.
- The heap code 0x6B8A10 and 0x6BA100 works on entries of 0x30 bytes with the smallest float at 0x28 on top [verified: listing]. That this float is a strength is inferred.
- Not read: what the total at 0x200 (0x6B85C0) is used for after 0x6C7AB0, and who fills the factors 0x11D0AE0 and 0x11D0BA8 (0 in the exe).
- 0x6B8B30 was looked at only: it writes the light values of a rig to the shader parameters.
