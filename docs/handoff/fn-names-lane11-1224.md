# Function names, lane 11: handoff (2026-12-24)

Branch `feature/fn-names-lane11-1224`, base 2f6ed37968. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 11 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane11.csv`. Local work files are in `game-copy/names2/b11-1`, `b11-2` and so on (ignored).

## Status
The lane is done: 60 of 60 rows proven, 0 unproven. See "Lane summary". Local helpers: `run11.sh` runs a script of `names2` with the right python, `clash11.sh bN-G` checks the proposed names against all `dev` branches (fetch first), `q11.sh ADDR..` prints known names. `game-copy/names2/b11-6/raw.py` (local) prints floats (`fADDR`) and raw disassembly with the pushes (`ADDR:BYTES`); run it from `game-copy/names2` with `$RUN`, BYTES is decimal. The judge task is in `game-copy/names2/judge11.md` (local), the blind input goes to `C:/ts3wt/_blind11/bG`. `game-copy/names2/mkrow11.py bN-G [ADDR..]` (local) appends the judged rows of a batch to the CSV; name the addresses there whose second namer was right but not sure. The listing (`ix.py d`) and the blind input (`b44/bl.py`) work here and open files of this worktree only [verified: file audit].

## Before anything goes public
Squash-merge this lane. The commits up to 3cfe43d78 still hold a longer text for 0x9957A0 than we want to publish; the current files do not. For functions about copy protection or keys: a neutral name and one neutral line, no analysis of the method.

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| 1 (groups 1 to 4) | 0x61A690, 0x99BAA0, 0x74F8E0, 0x74FCC0, 0x70CE90 | 5 | 0 |
| 2 (groups 4 to 7) | 0x70CA60, 0x70D020, 0xC88330, 0x6A0D20, 0x57FDE0 | 5 | 0 |
| 3 (groups 8 to 11) | 0x6C66F0, 0x79A5B0, 0xAABCA0, 0xAABC50, 0xC50200 | 5 | 0 |
| 4 (groups 12 to 14) | 0xC85B80, 0x6263F0, 0x6266C0, 0x626380, 0xC1F810 | 5 | 0 |
| 5 (groups 15 to 18) | 0x849770, 0xAA42B0, 0xC30400, 0xD4AC40 | 4 | 0 |
| 6 (groups 19 to 23) | 0x9957A0, 0xC04900, 0x624C60, 0x662AD0, 0x741470 | 5 | 0 |
| 7 (groups 24 and 25) | 0x837E70, 0x83BBB0, 0x83BD70, 0x83BCF0, 0x83BDC0 | 5 | 0 |
| 8 (groups 26 to 30) | 0xB904C0, 0xCE95C0, 0xBEB5D0, 0xB74720, 0x6943C0 | 5 | 0 |
| 9 (groups 31 to 33) | 0x6A59A0, 0x6E4CD0, 0x6E4EF0, 0xA4FAC0, 0xA4F790 | 5 | 0 |
| 10 (groups 34 to 37) | 0xAFFC40, 0xB7CDE0, 0xC21A20, 0xC21810, 0x692480 | 5 | 0 |
| 11 (groups 38 to 42) | 0x4ED480, 0x7F7260, 0xC67EA0, 0xAC23E0, 0x5832E0 | 5 | 0 |
| 12 (groups 43 to 46) | 0x6B40B0, 0x77F5A0, 0x77F7B0, 0x98E3E0, 0x98E4B0, 0x6D0230 | 6 | 0 |

Batch 1: frozen checksum right, blind second namer and a fresh judge agree on all five actions, no corrections. No code in `native/` or `mods/` uses the five addresses. The second namer was wrong on two details: the vector of 0x99BAA0 holds whole 16-byte keys, and 0x74F8E0 replaces a sum of exactly -1, not 0 [verified: disassembly].

Batch 2: same checks, all five agree, no action corrected. No code in `native/` or `mods/` uses the five addresses; docs/360 already describes 0xC88330 and fits the body. The judge corrected one working note: 0x6AA440 (called by 0x6A0D20) does not remove the key from the cell, it clears those of the 8 dwords at cell +0x58 whose test (0x6A9890) matches the key [verified: disassembly].

Batch 3: same checks, all five agree. The judge corrected the action of 0x79A5B0 (elements are emptied and freed only when the array pointer is not null). No code in `native/` or `mods/` uses the five addresses. The first argument of 0xAABCA0 and 0xAABC50 is 1 before and 0 after a load or save [verified: call sites].

Batch 4: same checks, all five agree. The judge corrected the action of 0xC1F810: 0xC1E9E0 can append two records for a point (kind 0 the point, kind 1 a snapped replacement), and the tolerance is 0.001. So 0xC1EED0 removes the points of kind 0 and adds a stilt for kind 1. No code in `native/` or `mods/` uses the five addresses; docs/150 and docs/51 call 0x6263F0 a list clear, which fits, but the head is not reset [verified: disassembly].

Batch 5: frozen checksum right; the blind second namer and a fresh judge agree on four actions, no corrections. The second namer was only medium sure of 0x849770, because the words path and next path are not in the body; its action is the same. No code in `native/` or `mods/` uses the five addresses; docs/51 row I-84-7-3 names 0x849770 and fits.

0x9957A0 was rejected and got no CSV row in this batch: the proposal misread a detail that the second namer read correctly. It was redone in batch 6.

Batch 6: frozen checksum right; a new blind second namer and a fresh judge agree on all five actions, no action corrected. 0x9957A0 passed after the correction. For 0xC04900 the blind namer did not have the value of the constant at 0xFAA210 and guessed 1.0; it is -1.0, so the minus signs in the row are right [verified: exe data]. The judge corrected one working note: the triangle setup 0xA45C00 uses 0.5, not 1.0, for its corners. No code in `native/` or `mods/` uses the five addresses.

Batch 7: frozen checksum right; the blind second namer (high on all five) and a fresh judge agree on all five actions, no corrections. No code in `native/` or `mods/` uses the five addresses. The swap in 0x83BBB0 leaves out the dword at +0x1C; the swap in 0x83BC30 does the same, so it is probably padding [inferred]. No possible EA bug found in this batch.

Batch 8: frozen checksum right; the blind second namer (high on all five) and a fresh judge agree on all five actions. The judge corrected two: 0xB74720 reads four 2D points of 8 bytes, not 16-byte vectors, and the caller 0x6945C0 gives 0x6943C0 left, top, right, bottom, where 0x6943C0 uses the last two as width and height. No code in `native/` or `mods/` uses the five addresses.

Batch 9: frozen checksum right; the blind second namer (high on all five) and a fresh judge agree on all five actions, no action corrected. The only caller of 0xA4F790 is virtual function 0xA508C0. No code in `native/` or `mods/` uses the five addresses.

Batch 10: frozen checksum right; the blind second namer (high on all five) and a fresh judge agree on all five actions. The judge corrected two: 0xAFFC40 tests the signed low bytes of the tile key, not the full floor values, and the flag of 0xC21A20 is a dword, not a byte. 0xC21A20 also got a narrower name after the judgement (ReadMagicAndVersion, frozen as ReadHeader), because it reads only the first dword. No code in `native/` or `mods/` uses the five addresses; docs/107 and docs/320 (0xC21A20) and docs/44 (0x692480) fit the bodies.

Batch 11: frozen checksum right; the blind second namer (high on all five) and a fresh judge agree on all five actions. The judge corrected one: the helper 0x5657A0 of 0x5832E0 writes the dword 1 for every node, also for a null object. No code in `native/` or `mods/` uses the five addresses (0x5832E0 is only in the EA address map); docs/38 calls 0xC67EA0 the save log, which fits.

Batch 12: frozen checksum right; the blind second namer (high on all six) and a fresh judge agree on all six actions. The judge corrected two: 0x98E4B0 also takes the .tmp way when a test allocation of 0xC000000 bytes fails, and the release in 0x6D0230 is at vtable offset +4, not index 4. No code in `native/` or `mods/` uses the six addresses. `clash11.sh` found no clash with the `dev` branches; the wider check `b11-tools-uniq.py 12` (all of `docs/data` on the naming branches) timed out once at 280 s and had no result when this was written.

## Inferred words (for docs/51)
- 0x61A690 "Fixed", 0x99BAA0 "string table", 0x74F8E0 "RouteDest", 0x74FCC0 "Start", "radial" and "slot array": from callers, type ids and older names, not from the bodies.
- 0x70CA60 "Paraboloid" and "SolidAngle" (from the formula), 0x70D020 "Id", 0xC88330 "TerrainOptimizer" and "Heights" (docs/360), 0x6A0D20 "GridRegion" and "Items", 0x57FDE0 "ClipEvent_Effect" (allocation tag of the constructor).
- 0x79A5B0 "Shader" and "Technique" (its reader 0x79A690 calls 0x7A0BE0 per element), 0xAABCA0 and 0xAABC50 "SaveListeners" and "Object" (same list as 0xAABB80), 0xC50200 "WallRenderManager" and "Level" (callers).
- 0xC85B80 "WorldTerrainChunk" (tag in 0xC85AC0 and the caller 0xC845C0), 0x626380 "RoutingSearchPath" (constructor 0x64E5C0), 0xC1F810 "StiltedFoundation" and "Stilts" (allocation tags).
- 0x849770 "RoutingPath" and "next path" (caller 0x849810 and older names; slot 0x8C), 0xAA42B0 "FloorRenderManager" (allocation tag), 0xC30400 "TerrainMesh" (buffer tag), 0xD4AC40 "ThumbnailManager" and "Generate" (caller 0xD58510, config value generateThumbnails).
- 0x9957A0 "DownloadContent" (from its caller), 0x624C60 "Routing" (only the neighbourhood of the address), 0x662AD0 "PersistentLotRoutingData" (allocation tag in 0x82C490, called by 0x82CA10). That the values weighted near 0xA473BE with 0xC04900 are terrain heights was not confirmed.
- Batch 7 has no inferred area words: the names say only element size, key and copy direction. What the elements are in the routing code is not known.
- 0xB904C0 "Roof", "Lod" (allocation tag in the caller 0xB94EF0) and "normal index" (the stream at +0x58), 0xBEB5D0 "Level" and "Keys" (the first dword of a hash node), 0xB74720 "RoadSpline" (allocation tag), 0x6943C0 "Blit" (device slot 0x88 with these arguments is StretchRect).
- 0x6A59A0 "Cell" (that the value is a height is not proven), 0x6E4CD0 and 0x6E4EF0 "SceneGroup" (callers in the scene code), 0xA4FAC0 and 0xA4F790 "CeilingRenderManager" (the destructor 0xA4FA00 next to them, same vector) and "Models". Which key of 0xA4F790 is the level is not known.
- 0xB7CDE0 "RoadNetwork" (its caller 0xB72450 is a virtual function of RoadSpline), 0xC21A20 "TerrainBlend" (docs/107, docs/320), 0xC21810 "StiltedFoundationManager" (neighbours 0xC1F810 and 0xC208D0). That the quad number in the vertices of 0x692480 is an instance index is not proven.
- 0xC67EA0 "WorldManager" and "LoadSaveEvent" (allocation tags in the body), 0xAC23E0 "Lot" (size fields and callee 0xAB73A0), 0x4ED480 (what the modes mean is not known), 0x5832E0 (what the objects are is not known; the dword 1 as a version is a guess).
- 0x6B40B0 "LightProbe" (only an older unverified name of the constructor 0x6B4050; the body shows nothing of it, and the vtable 0xFF3DB0 of another derived class uses the function too), 0x98E3E0 and 0x98E4B0 "ContentManager" and "Cache" (allocation tags), 0x6D0230 "Model", "LODs" and "CustomBBoxes" (allocation tags in 0x6D04F0 and 0x6D8360); that its call at vtable offset +4 is the release is inferred from the copy function 0x6D05D0, which calls offset 0. What the elements of 0x77F7B0 are is not known.

## Possible EA bugs
- 0xC04900 has no check for a zero divisor (a triangle without area). The missing check is verified; that the game passes such a triangle is not known.
- 0xD4AC40: "product" is searched in the whole rest of the string, not only in the word, so a word of more than 7 characters before a product word is lost (`basegame.product2` gives 0x2F, not 0x3F). The product number has no upper limit, so the shift wraps (`product29` sets bit 0). Verified by disassembly; it only matters for the developer option generateThumbnails.
- 0xAA42B0: when the allocation of the FloorRenderer fails it still calls 0xAA1710 with a null object. The missing check is verified; that the allocation fails in the game is inferred.
- 0xC30400: the old pointer at +0x28 is overwritten without a release. That is verified; 0xC311A0 releases it before the call, 0xC30970 does not, so a leak needs a second load through 0xC30970 (inferred, not checked).
- 0xAFEAB0 (edge test of the diagonal rectangle, called by 0xC1F810) never reads the second float of the point: it compares the sides with 0 and 2x where the inside test 0xAFE990 uses both coordinates. "On edge" is then wrong for most points on a diagonal border. The code is verified by disassembly; the effect in the game was not tested.
- 0x6CAC30: when 0x6CAB20 fails, the new material is released but its pointer stays at +0x38 of the source, so a later call would use the released object. The missing clear is verified; that it is freed there and that the failure happens in the game are inferred.
- 0xC85AC0 ignores a failed material creation and then calls 0x6CAA60 with a null object. Inferred, not seen in the game.
- 0x61A690 clears the bucket buffer at +0x30 before it moves the nodes. A second rehash while the table already uses that buffer would lose every node. That the code does this is verified; whether a second rehash can happen (load factor of the table) was not checked, so the bug itself is inferred.
- 0xC88330 has no guard for a source size of 0 (it copies from row -1) or above the grid side (it writes past the rows). The missing guards are verified; that the game ever passes such a size is not known.
- 0xB904C0 with an empty first row: the count minus 1 wraps and the loop runs far out of range, which would crash; the caller 0xB94EF0 has no check either. Read in the code; that a real roof gives an empty row is inferred.
- 0xB74720: a failed allocation gives a null object that is used at once, and a byte of 255 in a road file below version 4 never ends the skip loop. Read in the code; whether they happen is not known.
- 0x6943C0 always copies from 0, 0: a rectangle with another left or top would draw the wrong part. Read in the code; whether such a rectangle occurs was not checked.
- 0xA4F790: the result of 0xADBCC0 can be null and is used without a check, and 0x6A4E10 does not check the light map index (0x6A45E0 does: below 3), so a larger one reads out of range. Read in the code; whether the game sends such a record is not known.
- 0x692480: without the dword at +0x260 it returns false but keeps the empty buffer object, so a later call returns true; a failed lock also returns true with an unfilled buffer, and later calls do not fill it. Read in the code; whether it happens is not known.
- 0xAFFC40: a position 256 or more tiles away wraps in the byte key and can pass the bounds test, which gives the tile of another place. The byte test is verified; that such a position reaches it is inferred.
- 0xC21810: the first and third message use the data pointer without a null check, the second has one. Read in the code; that null can arrive is not known.
- `Lot_Load` (exit at 0xACF72E), `Lot_Save` (exit at 0xACB927) and 0xAA95C0 (after 0xAA91D0 fails) leave without the closing call (first argument 0) to the save listeners after they made the opening call. The missing call is verified; that it has any effect is inferred, the listeners were not read.
- 0xC67EA0 formats the message of a load or save event and then drops it: the record keeps only kind, code and file name. Read in the code; probably a leftover of a removed log output (inferred), harmless.
- 0x98D040 (helper of 0x98E4B0): when the read returns fewer bytes than the file size, the file buffer is not freed and the database object is not released; other failure exits also miss that release, which 0x98CDE0 does. Read in the code; that memory leaks is inferred.
- 0x98CDE0 and 0x98D040 use a null file stream when its allocation fails. Read in the code; that the allocation fails in the game is not known.
- 0x98E3E0 and 0x98E4B0 stop at the first number that is missing or fails, so files with a higher number are not opened. Read in the code; it may be intended.

## Lane summary
- Names: 60 of 60 rows proven, 0 unproven, all in `docs/data/fn-names-new-lane11.csv`.
- EA bugs: only possible ones, listed above; none was seen in the game.
- Ready for the Alienware; squash-merge only, older commits hold a longer 0x9957A0 text.
