# Function names, lane 32: handoff (2026-12-24)

Details of finished parts are in `docs/handoff/fn-names-new-lane32-archive.md`: grep it by address, do not read it whole.

Branch `feature/fn-names-lane32-1224`, worktree `.claude/worktrees/fn-names-lane32-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 32 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: renderer 297, objects 3. Names go only to `docs/data/fn-names-new-lane32.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## Checks of the list
- No address is in another lane of the shared list, lane 31 included, or in a name list on master or any local or fetched `fn-names` branch [verified by script, `l32g1/w/ovall.py`, 78 refs, 57 files, after a fetch on 2026-12-25].
- All 300 are function starts in the function index, and none is inside another function [verified by script, `l32g1/w/start.py`]. 0x6C9A00 has no padding before it; the bytes there look like a jump back that ends the function before [inferred]. The index entry 0x6079F0 has a false end (0x6CE01C) and is left out of this test.

## Working folder
`game-copy/names2` is a real copy from lane 28 without its batch folders (20 MB, no junctions or links); the script paths point to this worktree. The exe and `facts2.tsv` in the main checkout are shared, read only. Never delete the worktree: the frozen proposals exist only there. `l32g1/w/all.csv` holds the list in batch order. `bash l32g1/w/show.sh N` writes the listings and callers of batch N.

## State
286/300 names accepted: batches 32-1 to 32-9, batch 32-10 without its library row and back rows, batch 32-11 without its 3 library rows and batch 32-12 without 4 library rows are done (one row of the first 200 is at the back of the lane). See "Next step". 12 batches of 25, order group, then address. The listings of batch 32-1 are made (`l32g1/w`).

### Batch 32-6 rows (25, list order)
Done (`l32g6a`, judged 2026-12-25, 3 of 3): 0x6B6590, 0x6B6640, 0x6B7070.
Done (`l32g6b`, judged 2026-12-25, 3 of 3): 0x6B7490, 0x6B74D0, 0x6B7750. The 25 rows were compared with the batch command: right.
Done (`l32g6c`, judged 2026-12-25, 4 of 4, one renamed: 0x6B83B0): 0x6B7E30, 0x6B7E70, 0x6B83B0, 0x6B83E0.
Done (`l32g6d`, judged 2026-12-25, 10 of 10, one renamed: 0x6B96C0 to `LightRig_UpdateSamplePoint`, because the point is where the rig looks up its room and light, not the place of a light; one limit corrected: 0x6B85C0 gives zero below 0.01, not at 0.01; frozen text in `prop0-frozen.txt`): 0x6B8490, 0x6B85C0, 0x6B8680, 0x6B86F0, 0x6B8A10, 0x6B8AC0, 0x6B9170, 0x6B9230, 0x6B92A0, 0x6B96C0.
Done (`l32g6e`, judged 2026-12-25, 12 of 12, two renamed; frozen text in `prop0-frozen.txt`): 0x6B8B30, 0x6B97E0, 0x6B9980, 0x6BA340, and the first 8 of batch 32-7: 0x6BA5C0, 0x6BA8E0, 0x6BA9D0, 0x6BAA70, 0x6BAFD0, 0x6BB080, 0x6BB190, 0x6BB2F0. The blind reader agrees on the action of all 12.
- 0x6BB080 is now `LightSmoothingMap_ctor`: it builds only the map; the float at 0x404 of the block is set by the caller 0x6BB8F0. So 0x6BA5C0 is `LightSmoothingMap_HashtableCtor`. Its text was wrong: node memory and bucket array both come from the last argument.
- 0x6BB2F0, text only: the field at 0x70 is set to 1.0, not to 0.
- 0x6BA9D0, 0x6BAA70: the reader said static and moving. Outdoor and indoor hold: 0x6C7CF0 calls the first without a room number and the second with one.
- Values in the column `conflict` (Apex, without proof) and the corrected text of 0x6BAFD0 are set by scripts: a new run of `addlane.py` empties the column, run `l32g6e/conf.py` and then `l32g7a/conf.py` after it.
Done (`l32g7a`, judged 2026-12-25, 11 of 11, none renamed; frozen text in `prop0-frozen.txt`): 0x6BB600, 0x6BBA50, 0x6BBBA0, 0x6BBD10, 0x6BBFE0, 0x6BC050, 0x6BC170, 0x6BC3E0, 0x6BC430, 0x6BDC00, 0x6BDC40. The blind reader agrees on the action of all 11. Text only: 0x6BC050 points to the senders in the row of 0x6B0940; 0x6BBD10 can give the bucket array back to its pool.
- 0x6BAFD0, text corrected in the csv: number 2 at 0x2C is a fill light (0x6BB58A), number 1 a light that fades out (0x6BB87A), which is kept in the map [verified: listing].
Done (`l32g7b`, judged 2026-12-25, 17 of 17, none renamed; frozen text in `prop0-frozen.txt`): the last 6 of batch 32-7 (0x6BDBA0, 0x6BDCA0, 0x6BDD10, 0x6BE440, 0x6C4830, 0x6C4890) and the first 11 of batch 32-8 (0x6C4910, 0x6C4980, 0x6C49E0, 0x6C4A50, 0x6C4B40, 0x6C4C90, 0x6C50C0, 0x6C5490, 0x6C54E0, 0x6C5560, 0x6C55B0). The blind reader agrees on the action; for 0x6C54E0 it said "add an item", but 0x6C7010 empties the light list and fills it again [verified: listing].
- 0x6BE440, text: 0x11D0AE8 is the share of the colour that stays, not the step to grey. The word sky stays [inferred] (the reader guessed it too): the colour at 0x1E0 comes from the object at 0x74 of the world manager with number 2 or 3 (0x6BE900) [verified: listing]; what these numbers are was not read.
- 0x6C54E0: sunny now rests on 0x69E630, which writes the byte at 0x18 from the list of 0x6A5D10.
- 0x6C4C90, 0x6C5560: the words object and rigs stay [inferred]. Slot 0xC is 0x6C7E40 for both entry tables, 0xFF595C (rig at 0x24, 0x6C7CF0) and 0xFF5984 (light at 0x24, 0x6C7BA0); its body and which entries go into the map at 0x4C were not read. The rig itself (table 0xFF4218) is not the entry.
- Duplicate check of all 25 rows of batch 32-8 (`l32g8/w/dup.py`, 97 refs): only `Parent__hN` placeholders and class lists, no real name [verified by script].
- No new EA bug proved in these 17 bodies; one open candidate (0x6C4C90, level 7).
Done (`l32g8a`, judged 2026-12-25, 14 of 14, three renamed; frozen text, sha256 0ef1729c, in `prop0-frozen.txt`): the last 14 rows of batch 32-8: 0x6C5920, 0x6C5A60, 0x6C5AB0, 0x6C6370, 0x6C6410, 0x6C6470, 0x6C64D0, 0x6C65E0, 0x6C6650, 0x6C6890, 0x6C6E20, 0x6C6E50, 0x6C6EA0, 0x6C6F00. The blind reader agrees on the action of all 14.
- 0x6C6890 is now `LightTreeLevel_GetRigLightInRoom`: the 16 bytes at 0x200 of a rig are the scaled sum of its four light colours (0x6BBDE0 lets 0x6B85C0 write them); 0x6BBBA0 (outdoors) sets them to zero [verified: listing].
- 0x6C6E50 is now `LightUpdateTreeLot_DrawDebug`: slot 4 of a rig node is 0x6B9980, of a light node slot 0x40 of the light; for the rectangle window light that is 0x6BCCB0, and both add lines with 0x6C8680. Scene object and occluder nodes: empty [verified: listing].
- 0x6C6EA0 is now `LightUpdateTreeLot_QueueWindowLights`, the draft text was wrong: slot 0x18 of a light does not mean on, it is a fixed answer of the class, yes for the tables 0xFF43A8 and 0xFF4408, no for the seven other light tables [verified: tables]. That 0xFF4408 is a window light is [inferred].
- 0x6C7E40 (slot 0xC) puts the node into the waiting set at 0x24 of its owner map (0x18 of the node); without an owner it does nothing [verified: listing].
- Maps of a level record: 0x4C light rigs (kind 1), 0x90 lights (2), 0x118 scene objects (3), 0xD4 occluders (4), 0x15C all. The text of 0x6C5560 is corrected for this by `l32g8a/conf.py`: after a new run of `addlane.py` run `l32g6e/conf.py`, `l32g7a/conf.py` and `l32g8a/conf.py`, in this order.
Done (`l32g9a`, judged 2026-12-25, 14 of 14, one renamed; frozen text, sha256 7166efbb, in `prop0-frozen.txt`): the first 14 rows of batch 32-9: 0x6C7010, 0x6C7250, 0x6C7610, 0x6C7690, 0x6C7790, 0x6C7820, 0x6C7950, 0x6C7A70, 0x6C7AB0, 0x6C7B20, 0x6C7ED0, 0x6C8080, 0x6C8240, 0x6C8280. The judge wrote the second reading itself, before it opened the draft (no separate reader; it had read this file, so it knew the class words). It agrees on the action of all 14.
- 0x6C7010 is now `LightTreeLevel_RefreshRoom`: it also queues the rigs of the room and runs 0x6A2E20, like its caller 0x6C54E0 `LightUpdateTree_RefreshRoom`.
- 0x6C7250, text: 0x6C6F60 gives the set at 8 the tag mDirtyRooms and the set at 0x28 the tag mRoomsPendingRestart [verified: listing].
- 0x6C7790, text: al is a clear answer (1 when the colour changed), but its only caller 0x6C7BA0 ignores it.
- 0x6C7950, text: the value at 0x14 of the place has its own setter 0x6FB330; that it is the height stays [inferred] (it could be the turn). The first reading said turned.
- 0x6C7A70: TwoRigs holds: 0x6F7880 tests the same byte (0x6F78BB) before it makes the rigs [verified: listing].
- 0x6CABF0 stores the partner at 0x28; 0x6C6090 links lights with and without bit value 8 of 0x100, both from 0x6C5E70, so the partner is a light node [verified: listing].
- Still [inferred]: window for slot 0x18, window or door for the two rig model, occluders on for bit value 1 of 0x90, line list for kind 1.
- After a new run of `addlane.py` run `l32g6e/conf.py`, `l32g7a/conf.py`, `l32g8a/conf.py` and `l32g9a/conf.py`, in this order.
Done (`l32g9b`, judged 2026-12-25, 11 of 11, two renamed; frozen text, sha256 285fb844, in `prop0-frozen.txt`): the last 11 rows of batch 32-9: 0x6C87F0, 0x6C8900, 0x6C8C20, 0x6C9020, 0x6C9160, 0x6C9320, 0x6C9520, 0x6C95D0, 0x6C9620, 0x6C9760, 0x6C9840. The judge wrote the second reading itself before it opened the draft (no separate reader; it had read this file). It agrees on the action of all 11. No old names, `conflict` is empty, so this batch has no `conf.py`.
- 0x6C9520 is now `Material_RegisterShaderParams`: it adds the parameters to the global table and keeps their numbers; it binds no value.
- 0x6C9760 is now `Material_OnTextureLoadDone`: it is also called with 0 when a load has failed (0x6CEEAB, 0x6CF1D1) [verified: listing].
- 0x6C9320, text: the five stock textures have tags in 0x6E2760: 0x12C opaque white, 0x130 opaque grey, 0x138 opaque black, 0x13C transparent black, 0x140 flat normal map [verified: listing].
- Class words: Material and its texture entry come from allocator tags (0x6C9F70, 0x6CEF60). DebugLineList_ as in 0x6C8280; LineSet_ (0x6C8320) and DebugDraw_ (0x740210) are used elsewhere: choose one at the merge.
- Still [inferred]: that 0x6CEC30 cancels a request, that the stock texture is drawn while the real one is missing, the kinds in 0x6C9520.
Done (`l32g10a`, judged 2026-12-25, 12 of 12, none renamed; frozen text, sha256 c5471d85, in `prop0-frozen.txt`): the first 12 rows of batch 32-10: 0x6C9970, 0x6C9A00, 0x6C9A30, 0x6C9BA0, 0x6C9FF0, 0x6CA2E0, 0x6CA400, 0x6CA4C0, 0x6CA9A0, 0x6CAE10, 0x6CAE90, 0x6CAF20. The judge wrote the second reading itself before it opened the draft (no separate reader; it had read this file). It agrees on the action of all 12; its one difference, the order of the arguments of 0x6CA4C0 and 0x6CA9A0, was settled for the draft from the pushes at 0x6CA9DB and 0x6CA9F8.
- 0x6C9970 has an old name from a read body on the render branch, `Material_SetTextureParamEntry`; ours is kept and the old one is in `conflict`, set by `l32g10a/conf.py`.
- 0x6C9A00: Finish is supported by 0x6CE970: when the composed texture is not there yet, it takes the job out of the queue and calls 0x6CD960 on it at once [verified: listing]. That 0x6CD960 builds the texture, and that slot 0x40 of the resource manager waits, stay [inferred].
- 0x5C9C40 is named ResourceCache_HasResource in the main thread list, but it calls slot 0x34 of the resource manager like 0x6C97A0 and 0x6C97F0, with a handle cell, a callback and a priority [verified: listing]: a request, not only a question. Look at that name at the merge.
- After a new run of `addlane.py` run the `conf.py` of `l32g6e`, `l32g7a`, `l32g8a`, `l32g9a` and `l32g10a`, in this order.
Done (`l32g10b`, judged 2026-12-25, 10 of 10, none renamed; frozen text, sha256 8b7d84d2, in `prop0-frozen.txt`): the last 7 rows of batch 32-10 (0x6CEA10, 0x6CF0E0, 0x6CF170, 0x6CF270, 0x6CF3E0, 0x6CF5A0, 0x6CF920) and the first 3 of batch 32-11 (0x6CFDD0, 0x6CFE40, 0x6CFF40). The judge wrote the second reading itself before it opened the draft (no separate reader; it had read this file). It agrees on the action of all 10.
- 0x6CAFF0 is library: an EASTL template instance (fill insert of a byte vector). Out of scope, not judged, not in the csv; it stays in the lane list, so the lane can reach 299 names at most.
- 0x6CF170, text corrected: 0x115B890 is the address of a fixed resource key (16 bytes, type 0xB2D882 at 8), not a type; the second argument, 8 of the entry, is the listener whose slot 0 is 0x6CF270 [verified: listing of 0x5C9C40, 0x6C9BA0 and 0x6CEF60].
- 0x6CFF40, text: the 7 values are the time at 0x11CDDA8 and six numbers from the list that the caller of 0x6FF190 gives [verified: listing].
- 0x6CF920: the matrix space on the stack holds 60 matrices of three rows and 0x6CFCA0 sets the limit at 0x34 to 60 (0x3C), and gives 60 as the upper limit of the setting [inferred for the setting]: no overflow. `conflict` has InstanceFlush (Apex, unverified), set by `l32g10b/conf.py`.
- Class words: MaterialTextureEntry_ (tag Renderer/Material/TextureEntry, and 0x6CED00 on the render branch), MeshPool_ (0x6CF470, 0x6CF860, 0x6CFCA0 there). DrawPrimitiveInfo_ is our own word. 0x6CCB80 is `CAS_CompositedTextureMediator_ctor` in another lane, our destructor has no CAS_: choose one at the merge.
- Still [inferred]: that slot 0x40 of the resource manager waits and slot 0x3C cancels, the camera place at 0x60 in 0x6CF920, kinds 6 and 7 in 0x6CFDD0. Not read in full: 0x70E5E0, the draw helper 0x7A0A70.
- Name search over all refs with name or symbol in their name: no double name, only placeholders and script labels for the addresses [verified by script].
- After a new run of `addlane.py` run the `conf.py` of `l32g6e`, `l32g7a`, `l32g8a`, `l32g9a`, `l32g10a` and `l32g10b`, in this order.
Done (`l32g11a`, judged 2026-12-25, 12 of 12, none renamed; frozen text, sha256 ae25567d, in `prop0-frozen.txt`): the next 12 rows of batch 32-11: 0x6D02A0, 0x6D0360, 0x6D0410, 0x6D0570, 0x6D05D0, 0x6D0810, 0x6D0870, 0x6D0A10, 0x6D0A40, 0x6D0B10, 0x6D1790, 0x6D1870. The judge wrote the second reading itself before it opened the draft (`judge0.txt`, copied to `blind/out0.txt`; no separate reader; it had read this file). It agrees on the action of all 12. No old names, so no `conf.py` for this batch.
- 0x6D0B10: the judge first said position count. Normal is right: 0x6D6770 checks the indices at 0x58 against the element 0x14 of the vertex format with the message about normal indices (0xFF6538), and writes the list at 0x194 to that same element (0x6D6C07 to 0x6D6CBA) [verified: listing].
- 0x6D0360, text: the argument is a skeleton. 0x6F5CA0 gives it to 0x6DB880 and looks up the bone transformBone (0xFF989C) in the same object at 0x28 [verified: listing].
- 0x6D0A40, text: 0x6DBDE0 picks a level when its value is not under the first limit and is under the second (0x6DBECE, 0x6DBED9) [verified: listing]; that the value is a distance stays [inferred].
- 0x6D1790: 0x6D6770 writes its own box to 0x20 of the entry first (0x6D7535), and 0x68F8F0 stores the box at 0x80 and 0x90 of the drawable [verified: listing].
- 0x6D0810: the byte table fits the D3D9 declaration types 0 to 16 one by one [verified: table].
- 0x6D05D0, text: it does not copy 0x31, 0x34, 0x38 and the list at 0x40, see the open candidates.
- Name search (`l32g11a/names.py`, 101 refs, 275 csv files): no double name [verified by script].
Done (`l32g11b`, judged 2026-12-25, 7 of 7, two renamed; frozen text, sha256 a58735c1, in `prop0-frozen.txt`): the last 7 rows of batch 32-11: 0x6D37B0, 0x6D4090, 0x6D5630, 0x6D5700, 0x6D5860, 0x6D5980, 0x6D5A10. The judge wrote the second reading itself before it opened the draft (`judge0.txt`; no separate reader; it had read this file). It agrees on the action of all 7. No `conf.py` for this batch.
- 0x6D36A0, 0x6D4450 and 0x6D5520 are left out as library template instances; the judge did not read them again, except that 0x6D4450 is called as a backward copy in the insert 0x6D5AD0.
- 0x6D4090 is now `Renderer_ModelBuilder_dtor`: `ModelBuilder_Dtor` is already the name of 0x5DC450 (CAS, table 0xFE3DC8), another class [verified by script, `l32g11b/names.py`, 101 refs, 275 csv files]. For the merge: `ModelBuilder_` stands for two classes, the CAS one (0x5D7C20, 0x5DC450, 0x5DE360) and the renderer one (all rows of this lane).
- 0x6D5A10 is now `ModelBuilder_AddRawPosition`: the body copies the data as it is for every type; packed is only what its one caller 0xB79BA0 gives (0xB78730 packs like 0x7CF610) [verified: listing].
- 0x6D5700: WithW holds, the body stores the fourth float for types 3 and 5; 0xC5E4B0 fills it from 0x1184310 [verified: listing].
- 0x6D4090, text: the pointer at 4 of a material record is a block with the material data that 0x6D4750 makes, so 0x4E5920 is the right free [verified: listing].
Done (`l32g12`, judged 2026-12-25, 11 of 11, six renamed; frozen text, sha256 c168734b, in `prop0-frozen.txt`): the first 12 rows of batch 32-12 without 0x6D6410 (library template, not judged): 0x6D5CD0, 0x6D5DB0, 0x6D5E10, 0x6D76E0, 0x6D78F0, 0x6D7B70, 0x6D7D30, 0x6D7F90, 0x6D8080, 0x6D8280, 0x6D82D0. The judge wrote the second reading itself before it opened the draft (`judge0.txt`; no separate reader; it had read this file). It agrees on the action of all 11, except one argument of 0x6D76E0.
- 0x6D5CD0, 0x6D5DB0, 0x6D5E10 and 0x6D76E0 now start with `Renderer_ModelBuilder_`, like the destructor 0x6D4090, so that nobody reads them as the CAS class. The older rows of this lane still start with `ModelBuilder_`: give them the same prefix at the merge.
- 0x6D76E0, text: the primitive kind is the first argument (0x40 of the entry), not the last one: 0x6D4C80 gives 0x40 with the index count to 0x6D0870 (0x6D50D2). The last argument goes to 0 of the entry; its meaning was not found [verified: listing].
- 0x6D7F90 is now `MaterialSetRefResource_Load`: 0x6D9800 makes the table 0xFF69F0 under the tag Renderer/ModelMaterialSetRefFactory [verified: listing].
- 0x6D78F0 is now `VertexBufferData_Parse`: the data is one resource in a stream, not a file; 0x6D88F0 (copy in main memory) uses it too [verified: listing].
- 0x6D82D0, text: 0x68BBB0 gives half the diagonal of the box at 0x50 of a level [verified: listing].
- Name search (`l32g12/names.py`, 101 refs, 275 csv files): no double name; no other list has a name for these addresses [verified by script].
Done (`l32g12b`, judged 2026-12-25, 10 of 10, no name changed, texts of 0x6DAEB0, 0x6DAF20, 0x6DB940 corrected): 0x6D9EA0, 0x6DA240, 0x6DAC50, 0x6DAEB0, 0x6DAF20, 0x6DAF60, 0x6DAFE0, 0x6DB0F0, 0x6DB190, 0x6DB940 [verified: listing]. The verdicts (`judge0.txt`, 55e42a53d783) were written before `prop0.txt` was opened; `prop0-frozen.txt` is the draft, `prop0.txt` the final text.
- 0x6DAEB0 sets the byte at 0x70 only in load state 2 or 3; the draft said in every case.
- 0x6DAF20 and 0x6DB940: the first argument of 0x6909A0 means "only when the count changed". 0 binds always (0x6909B6). The draft called it a force byte, the reverse.
- 0x6DAC50 is Draw: 0x68FD80 sets the shader parameters and stencil state and runs the material with the callback 0x68F580 or 0x68F660; 0x68F580 sets the vertex and index buffers and passes the primitive range on.
- Conflict: 0x6D9EA0 `MaterialSet_ReadResource` agrees; 0x6DA240 `ModelFactory_BuildModelLOD` has the same action, but `this` is the level of detail object. Ours are kept, the old names are in `conflict` (`l32g12b/conf.py`, run it last, after the older `conf.py` scripts).
- 0x6DB220 (erase of a red-black tree), 0x6DC400 (remove_copy on a list), 0x6DC480 (swap of two pairs) are library templates [verified: listing] and stay out. With the 5 older such rows the lane can reach 292 names.
Back of the lane (rule below): 0x6B8760, `TerrainLightMap_InitMapping` in `ts3w-1.67.render.csv` on the render branch, from a read body.
Also at the back, same reason: 0x6CBD00, 0x6CED00, 0x6CF380, 0x6CF860, 0x6CFCA0 (batch 32-10).

### Overlap rule (coordinator, 2026-12-25)
- Script labels, inferred-only labels and `Parent__hN` placeholders on the lots, map and resource branches of 1224 count as unnamed: do not skip them.
- Only rows whose old name came from an agent that read the function body go to the back of the lane (about 12 unfinished rows; count `render.csv` of the render branch too).
- When you name a row that has an old name, keep ours and put the old one in the column `conflict`; read the disassembly again when the meanings differ. `addlane.py` leaves `conflict` empty: fill it by hand.
- `python l32g6/w/dup.py` (about 1 minute) checks the batch addresses in the csv files of `docs/data` and `tools/ghidra` on master and all refs with name or symbol in their name; change the list `A` for the next batch.

## EA bugs and open candidates
All look only, no fix built, no crash or effect tested in the game. Details in the archive (grep the address).

EA bugs:
- 0x6A7DB4, 0x6A851B (possible, small): the solver's room number at 0x3D0 only gets 0xFFFFFFFF, so the last-room shortcut never works.
- 0x6A99B0 (possible, small, not a row of this lane): limit test one past the last texel, so lines of the last tile row can be refused (thin seam at the lot edge).
- 0x6A62EF, 0x6A884C, 0x6A885F: a bit byte or number confused (part number and part bit), wrong room or part colour reset on diagonal tiles. Do not correct only the index: every part would then lose its floor colour.
- 0x6A63D0, 0x6A86F0: room bits 0x600 stay set when a room turns sunny; light is not blocked, small extra work. May be on purpose; do not correct by a plain clear.
- 0x6ADD60, 0x6ADE40: outside lamps get the raw factor, not 1 or 0, so they stay near 80% or 20%.
- 0x6AF880 (possible): a dropped light probe stays in the update queue.
- 0x6B0D40, 0xA7EB80: CRASH, more than 8 lights or 16 occluders in a light resource (or 5 to 8 window records) writes through address 0. Fix idea: stop at 8 and 16 in 0x6B0EF0 and 0x6B1190, limit the reserves in 0x6B1430.
- 0x6AC480, 0x6A7CF0 (possible, small): the wall texel pool fills over rebuilds; a short wall can show another wall's light.
- 0x6ABF10: border test lacks the plus 1 for wall kinds 1 and 2, light can pass an inner corner. Diagonal walls not checked.
- 0x6B0EF0, 0x6B0C20, 0x6B0CB0, 0x6B0AB0, 0x6B0B50: no null test on 0x6E97B0; a crash in the game is not shown.
- 0x6B1430 (partly): entry stays in the map after 0x6B1190 returns 0; effect unclear.
- 0x6B3AF0 (call 0x6B3D21, not a row): one cube edge averaged one pixel off.
- 0x6B1D70: no test of the texture lock; would crash, when a lock fails is not checked.
- 0x6B2140: cube corners lose one of three faces, the two smallest specular levels are too dark.
- 0x6B4B10 (possible): a smaller cube level is written over its own source.
- 0x6B31D0 (small): draws without testing its target; also 0x6B5550 goes on with the old picture when begin scene fails.
- 0x6B55C0: brightness in the probe alpha is one pass late.
- 0x6B4870 (rare): crash when a probe vertex buffer cannot be locked.
- 0x6B4B10 level 6 (too small to see): leans to the last face.
- 0x6B5550 (rare): crash when the paraboloid picture cannot be locked.
- 0x6BBF90, 0x6BB600 (small, inferred): a rig going outside keeps old light values and fades them out; may be wanted.
- 0x6C6D40 (called at 0x6C71E0; mechanism proven, effect in the game inferred): it looks for the partner rooms of window lights in the map at 0xD4 (0x6C6D70 reads 0xDC) and takes only nodes of kind 2, but that map only gets occluder nodes, kind 4 (0x6C6309); lights are in the map at 0x90. So 0x6C8080 never runs and a changed room does not mark the rooms behind its windows.
  The path by 0x6C7CF0 and 0x6C6070 does not hide it: its callback 0x6C5E50 queues only window lights whose room number is 0, so it repairs only the outdoor side [verified: listing]. For a window or door between two rooms the light in the second room can stay old until something else marks that room [inferred]. Fix idea, not built or tested: read the map at 0x98 and 0x9C in 0x6C6D40; more rooms are then solved again after each change, so measure stutter.
- 0x6C9E20 (not a row; endless loop, mechanism proven, reach in the game UNPROVEN): the loop over the parameters of a material. When a parameter has type 4 (texture key) and the value at 8 of the key is 0xFFFFFFFF, the jump at 0x6C9EBD goes to 0x6C9F2F, past the step to the next entry at 0x6C9F2C. The same entry is tested again for ever: the thread that loads the material hangs [verified: listing and jump bytes]. The value at 8 is the resource type [inferred, 0x6C9BA0 compares it with type numbers]. A player could hit it only with a material that holds such a key, for example broken custom content; none was looked for. Fix idea, not built: jump to 0x6C9F2C (byte at 0x6C9EBE from 0x70 to 0x6D).
- 0x6C8C20 (harmless, debug drawing only, no player effect): both angles run 360 degrees, so almost each line is added twice.
- 0x6CAE90 (double release, code path proven, no caller found that reaches it): with an old block at 0x30 and a new size that differs, 0x6CAD50 runs on the same block at 0x6CAE9B and again at 0x6CAEBA, so each texture in it loses two references for the one that 0x6CACE0 added [verified: listing]. All direct callers in the list `l32g10/w/callers.txt` make a new definition first (0x6CAF80, by 0x5C9CB0, or in place), without an old block [verified: script and listing of the code before the calls; for 0x71F362, 0xC28BCF and 0xD4DC62 only that a new one is made earlier in the function]. So a player does not hit it as far as known. Only a hook or new code that calls it twice on one definition would. Fix idea, not built: leave out the call at 0x6CAEBA.
- 0x6CF0E0 (crash, mechanism proven, reach in the game UNPROVEN): with bit value 1 of 0x42 set (composed texture) and the handle at 0x2C still 0 or with its low bits set, it passes 0 to 0x6CE970 (0x6CF148); 0x6CCA90 calls 0x605CE0 with it and 0x605CE3 reads address 0x48. One way in the code: 0x6C9BA0 sets the bit (0x6C9CBE) before it asks for the texture and does not test the answer of 0x6C97A0 (0x6C9D1A), so after a refused request the handle stays 0 (0x6CEF60 made it 0) and the next 0x6C9A00 on that material crashes [verified: listing]. When the resource manager refuses, for example for a missing composed texture in custom content, was not checked. After a failure that was handled by 0x6CF170 the bit is clear, so that way is safe. Fix idea, not built: skip the call when the pointer is 0.
- 0x6C9BA0 (same missing test, not a row of this part): after a refused request the count at 0x48 was already raised (0x6C9CBA) and no answer comes, so the material never becomes ready [verified: listing]; reach unproven.
- Settled, not a player bug, do not fix: 0x70C500 band weights are wrong but not read.

Open candidates, not proved:
- 0x6D82D0, level of detail that cannot be loaded: 0x726690 answers 0 for a bad reference or a failed load, 0x6D0410 takes the 0, then 0x5042A0 makes 0x50 of it and 0x68BBB0 reads at 0x60: crash. The key form (top 4 bits 3) does not come there [verified: listing]. Reach: a broken model in custom content [inferred]; no player case.
- 0x6D82D0, size test: from version 0x100 on 0x6D8349 to 0x6D835C ask for 0x24 + 7 * count bytes, the loop reads 0x24 + 20 * count; the fields of versions 0x101 and 0x102 are not tested. The box count (0x6D8398) has no limit and the answer of the allocator is not tested [verified: listing]. Reach: cut or broken models only [inferred]. Fix idea, not built: 20 in place of 7 and test the rest.
- 0x6D7C00 (not a row): tests for 0xC bytes, but versions above 1 have a 0x10 byte header; with 0xC to 0xF bytes the size wraps at 0x6D7C74 [verified: listing]. Broken file only.
- 0x6D78F0, form with bit value 4: offsets are not compared with the size of the data (0x6D7AC1 to 0x6D7B33), the other form does compare (0x6D7A2D) [verified: listing]. Only with the swap byte set; whether that is ever on was not checked.
- 0x6D5700 does not add to the full normals at 0x2C4, 0x6D5630 does [verified: listing]. Only the builder of 0xB9E3A0 is made with that option on (12 constructor calls read; the value at 0xADE228, 0xAE34E4, 0xAE430B, 0xAE51AE and 0xB885CF comes from a register and was not traced). No mix shown.
- 0x6D5630 type 3, 0x6D5860 types 4 and 5, 0x6D5980 types other than 2 and 7 store nothing without a message; 0x6D5980 still closes the vertex, with the old position [verified: listing]. No such format shown.
- 0x6D5860 type 6: a coordinate outside -1 to 1 wraps when it is cut to 16 bits (0x6D591C, 0x6D593A) [verified: listing]. Which formats use type 6 was not checked. The set number (0 to 7) is not tested.
- 0x6D66A0 (not a row, small leak): it empties the material records at 0x278 without freeing the blocks at 4 (0x6D66DD), and does not empty the list at 0x2C4 [verified: listing]. Only a second use of the same builder would show it; for the road builders (0xB88560, 0xB88B80) each builder is reset once after it is made [verified: listing], the other callers were not checked.
- 0x6D05D0 (and the other clone 0x6D0650): the copy leaves out 0x31, 0x34, 0x38, 0x3C and the list of own bounding boxes at 0x40 and 0x44 (tag Renderer/Model/CustomBBoxes, filled by the loader 0x6D82D0), so a cloned model has none [verified: listing]. Who reads them was not checked, so no effect is shown.
- 0x6D0B10, 0x6D0AD0, 0x6D0B50: with the byte 0x13 clear and an empty vector at 0x128 they divide by 0 (0x6D0B47), a crash [verified: listing]; no caller that does so is shown.
- 0x6D0870: a count under the need of kinds 2, 4 and 5 gives a huge number, like 0x6CFDD0 [verified: listing]; 0x6D1870 drops only empty meshes. No such mesh shown.
- 0x6D1870 without an open mesh and with an empty list would write near address 0 [verified: listing]; no such caller shown.
- 0x6D4C80 (not a row, only when memory has run out): when the block for the model fails (0x6D4F42) it calls 0x6D04F0 with 0, a crash [verified: listing].
- 0x6CF270 (lost answer, code path proven, reach not shown): when slot 0x10 of the job manager gives no job it returns (0x6CF2BD) before it changes the state. The entry stays in state 1 and 0x6C9760 is not called, so the material never becomes ready. When the job manager refuses was not checked.
- 0x6CFDD0: a count under the need of kinds 2, 4 and 5 gives a huge number (0 minus 1 or 2) [verified: listing]; no caller with such a count shown.
- 0x6C9760 (missing guard proven, reach not shown): when no parameter has the name, eax is 0 and 0x6C9781 writes to address 0x14, a crash. The normal path is guarded: the name comes from an entry of the same material (0x6C9BA0), 0x6C9A30 and 0x6C9840 set the material pointer at 0x34 to 0, and the callbacks test it first. The thread of the callbacks was not checked.
- 0x6CA2E0 (only when memory has run out): when there is no memory for the copy it answers 0 with the old block freed, while the list at 0x64 and the pointer at 0x58 still point into it [verified: listing]. Material_Init passes the 0 on and its caller 0x6CAC30 then releases the material (0x6CAC82) [verified: listing]; no use of the stale pointers was found.
- 0x6CAE10 with block 0: the new memory is not cleared here; a definition destroyed before the caller fills it would send 0x6CAD50 through garbage. No such path shown.
- 0x926C67 ignores the answer of 0x6CAE90 when memory has run out; effect not checked.
- 0x6C9520, type 2 (0x6C956B): the count is divided by 4 without the remainder test of type 1, so 1 to 3 becomes 0 [verified: listing]. Whether a shader has such a parameter was not checked; no player effect shown.
- 0x6C95D0: no test of number, type or count, so an entry with fewer than 4 floats would be written past its end [verified: listing]. The callers were not checked for this; no player effect shown.
- 0x6C7250, 0x69EED0 (possible): each new mark sets the count at 0x168 back to 5, and 0x69EB00 counts down once for each run, so a room marked on every run never gets new light [verified: listing]. 0x6C7BA0 marks the room on each update of a lit light, 0x6C78E0 on each update of an occluder; whether anything does so on every run was not checked.
- 0x6C7250 (small): a number in the set at 0x28 whose room the solver no longer has (0x6C74E5) is never taken out by this loop, only looked up again on each run [verified: listing]; no visible effect is known.
- 0x6BB600 (possible, effect in the game OPEN): each run moves the colours only one step (5 times the time since the last run, 10 times for lights that go), and nothing found asks for another run.
  Verified in the listing: 0x6B5DA0 (each frame) runs 0x6BBF90 once for each waiting rig and then empties the set; 0x6BBF90 clears the waiting bit first; 0x6C7250 empties the waiting lists of the tree; 0x6BB600 and 0x6BBA50 do not call 0x6B7070; 0x6B7580 and 0x6BA270 call 0x6B7070 only when the place has changed (0x6B7580: more than 0.01 on an axis, or another lot or level).
  So the step depends on the time since the last run: after a long pause the colour reaches its goal in one run, and only a rig that was updated moments before (a thing that moved and then stops) can keep a part of the way. Only rigs with bit value 0x20 of 0x224 have this data (0x6BB8F0: bit 21 of the value of 0x6C93D0), and the byte 0x1158D74 is 1 in the exe.
  Not checked: which models have that bit, every caller of 0x6B7070 (0x6B8490, 0x6BADE0 and 0x6B9630 were not read for this), the unit of the time at 0x11CDD98, and the task lists in full (0x6C6780).
- 0x6BBF90, 0x6BBFE0 (possible): a rig with a custom light rig (key at 0x1EC) and HD light data (8). The first text here was wrong: 0x6BBA50 does not call 0x6BA340 for such a rig, it returns after 0x6B7BC0 (0x6BBB3E) [verified: listing]. What does happen [verified: listing]: 0x6BBDE0 (by 0x6B73A0) and 0x6BBBA0 set the custom directions and colours (0x10 to 0x10F) to zero, 0x6BBBA0 then puts only a first direction and colour back; 0x6B8AC0 does not copy the custom light again while the key is the same; 0x6B8B30 still gives the cleared blocks to the shader. When the HD data goes away later (0x6B9630 with 0), 0x6BBF90 does nothing, so the values stay cleared until the key changes. A thing could then be too dark.
  Can both occur: the code has no exclusion. 0x6F7880 sets both for each rig in one pass, HD data from the byte at 0x71 of the answer of 0x6DB810 (0x6DA803 sets it from a flag bit in the loaded model data), the key from 0x1F0 of the scene model (slot 0x6C: 0x6F5000, 0x6FB410; 0x6FAD10, 0x6E6660 and 0x6E6710 use fixed keys). The game script sets the custom light "CAS" on a Sim in an elevator (ElevatorDoors.cs:1626, off at 1631) and turns custom light on in CASLogic.cs:8058. OPEN: whether a model with that flag ever gets a key, and what the HD shader reads.
- Mechanism for 0x6BBF90 above [verified: listing]: 0x6BA9D0 sets state 2 in its first part, so its second part, which empties the smoothing data and marks the rig, is skipped for a rig that goes from a room into the grid. 0x6BAA70 (the way back) does empty them. Effect in the game not shown.
- 0x6B8B30 (OPEN, minspec shaders only): in the minspec case a rig that is not in state 0 (outside or a sunny room) or has no room solver returns without setting LightMapXform (0x6B8BC1, 0x6B8BCB to 0x6B8C1C); the normal case sets it to 0 or the right value. Nothing else sets it between two scene models [verified: script and listing]: the only users of its index 0x1158C84 are 0x6B70E0 (start), 0x6B7210 (sets all to 0) and 0x6B8B30, and 0x6B7210 is only called at the end of a particle draw (0x71D367), not by 0x6F6250. So the pointer to 0x11D0EC0 of an earlier thing does stay. Not known: whether a minspec shader reads it for such a thing; that needs the shader files.
- 0x6C5920, 0x6C5AB0 (possible, effect in the game OPEN): the node is looked up only under the lot the model is on now. The lot setter 0x6FB280 only writes the new id and a flag. So when a model goes from lot A to lot B that has a record, the node on A is not found, a new node is made and the old one stays on A; the branch for "other lot" (0x6C5AF7) is then hardly ever reached [verified: listing]. The old rig nodes still point to the same rig, so an update of A could give the rig light values of the wrong place. Rigs and light resources take their nodes out of all lots when they are deleted (0x6BBD10, 0x6B1610 by 0x6C4F50), so no use after free by that way. Judged: the mechanism is right. The code is written for a living model that changes lots: 0x6FB280 changes the lot of an existing model and sets bit value 1 at 0x208, 0x6F7880 keeps the rigs that are there, updates the tree and clears that bit [verified: listing]; that it happens in the game is [inferred], no run. Also from a lot to no lot (id 0) the old node stays. Not checked: every caller of slot 0x4C, and the old scene object node, whose model pointer at 0x38 is read again by 0x6C76E0.
- 0x6C59E0 (possible, small leak): no code was found that takes a node without a lot out of the table at 0 when its model is deleted; only 0x6C5AB0 (0x6C5B06 on) and the emptying of the whole tree (0x6C4FC0) do. Only direct calls were searched. Judged: 0x6C4F50, used when a rig (0x6BBD10) or light resource (0x6B1610) is deleted, walks only the lots in the table at 0x54, never the table at 0 [verified: listing]. So the node of 0x40 bytes stays until the tree is emptied or a model with the same number gets a lot; no use of its old model pointer was found, so only a small leak [inferred].
- 0x6BA386: with 4 to 7 lights a rig outside loses the last light of its list. The count error is verified in the listing (4 minus 4 lights left while only 3 were placed); the effect in the game is not shown.
- 0x6F556F (possible): only the first rig of a scene model gets the HD light fade, while 0x6F7880 makes HD light data for all rigs (loop to 0x6F7A70, verified in the listing). 0x6F7880 makes two rigs (kinds 1 and 2 at 0x1D0) when the byte at 0x30 of the answer of 0x6DB800 is set [verified: listing]; which models set it was not checked.
- 0x6BDC00: rigs outside may keep the light of a lamp whose room number goes from 0 to a room; when 0x6C7B20 runs was not checked.
- 0x6B7070: waiting bit 8 set with nothing queued could leave a rig outside the grid stuck; none shown. Pointer at 0x1B4 used without a test; thread not checked.
- 0x6C4C90 (possible): refuses level 7, although the level records go up to 7. A rig on level 7 outside the light grid gets its waiting bit in 0x6B7070 with nothing queued, so its light could stay old [verified: listing]. Whether a thing is ever on level 7 was not checked.
- 0x6B5A80: bit value 1 at 0x100 of a light is cleared but 0x6BC0C0 does not test it; a light that outlives its cells was not shown.
- 0x6BB8F0: calls 0x6B7070 before fields are written; whether the memory is zeroed was not checked.
- 0x6BA9D0: a rig can wait in both waiting lists (0x6C4C90); at most updated twice.
- 0x6AE580: slot 0 of the object at 0xD0 gets hour -1; its setter was not found. A probe whose slot 0x18 gives no texture would stall the queue.
- 0x6B7750 (minspec shaders only, very rare): no test for a zero light direction sum, gives a direction that is not a number. There is no helper that could catch it, the code is inline [verified: listing]; that it happens in the game is not shown.
- 0x11D0B00, 0x11D0B08, 0x11D0B10, 0x11D0BA8 (light factors and a cap): 0 in the exe, who fills them was not found.
- 0x6B09C0: the reader of the level at 0xD0 of a light was not found.
- 0x6A86F0: whether 0xADB2E0 already has a room number, and writers of the second value (id 0xA, offset 0x84), not checked.

From `l32g12b` (all [verified: listing] as code; no player case shown, whether a file in the game reaches them is [inferred]):
- 0x6DA240: the answers of 0x726690 for vertex and index data are read at 0x24 without a test (0x6DA3B5, 0x6DA3DE, 0x6DA5E9, 0x6DA616). 0x726690 gives 0 for a bad reference. Effect: crash while a broken model loads.
- 0x6DA240: only 0xC bytes are asked for. Below version 0x200 no record is tested against the data size; from 0x200 on only the size that the record gives itself, not its counts. Effect: read past the end, broken file only.
- 0x6D9EA0: 4 * count (8 * count) in the size test at 0x6D9F04 can wrap. Effect: read past the end, broken file only.
- 0x6DAC50 does not test the range of the context against the count at 0x44. The callers were not checked: open.

## Next step
1. `l32g12` and `l32g12b` are judged. The front of the lane is used up. Only the 6 rows at the back are left; each was left because an agent on the render branch already named it from a read body (overlap rule), so they give a second proof, not a new name: 0x6B8760, 0x6CBD00, 0x6CED00, 0x6CF380, 0x6CF860, 0x6CFCA0. 0x6D8280 goes on in 0x6DAF60 (slot 0x18 of the table 0xFF6E84, the base class of the level of detail resource); 0x6DA1C0 loads the material set and calls 0x6D9EA0, 0x6DABE0 loads the level of detail resource and calls 0x6DA240 [verified: listing]. Listings and callers of `l32g9b` are in that folder (`0x*.txt`, `callers.txt`). After `addlane.py` run the six `conf.py` scripts and then `l32g12b/conf.py`, in the order given in "State". `python l32g7b/nm.py WIDTH ADDR..` prints known names from the csv files of this worktree, `python l32g7b/pr.py ADDR..` a plain listing, also of addresses outside the index. Before each draft, check the rows with git grep in `tools/ghidra/symbols` on the lots, map and resource branches of 1224; rows marked placeholder there are not names. To judge: one ts3-lean reader answers `blind/in0.txt` of the part, copied alone to an empty folder; no `|` in its commands. Listings and callers of batch 32-6 are in `l32g6/w`; `python l32g5b/pl.py ADDR..` prints a plain full listing (one long line for each function: `cut` it); `python l32g6a/s44.py HEXSLOT` finds virtual calls by slot; `python l32g7a/dx.py HEXADDR..` finds direct uses of a data address. Send the output of `l32g1/w/acc.py` to a file: it searches the whole exe.
2. docs/254 lists 0x6B09C0 and 0x6B1430 as addresses that Apex names: mind that before any hook there.
3. Give the blind reader the targets as a plain full listing (`l32g5d/mkin.py`), the short listing of `bl.py` hides the pops at the end.

Kinds: 0x6A43B0 turns a wall kind into 0 to 7. 0x6A9890 tests one part for kinds 0 to 3 and two parts for kinds 4 to 7, which fits 4 straight edges and the two sides of 2 diagonals [inferred].

Looked at and not a finding: 0x6A4480 keeps its values as long as the room object at 0x3CC is the same, also when the texture kind of the room changes. 0x6A4470 sets 0x3CC to 0; whether it runs before each floor build was not checked.

## For the later merge
Rows in docs/51 and the line in `docs/index.md` are not written yet.
Notes so far:
- One map, two words: LightObjectMap (0x6B0710, 0x6B0DB0) and LightObjectManagerMap (0x6B0650). Choose one.
- EA's class word for the grid object is LightProximityManager (allocator tag); lanes use `LightGrid_` (0x6B58F0, 0x6B5C40; the draft too) and `LightUpdateGrid_` (0x6B66B0) for the same object.
- Other lanes say light where the thing is a light rig: 0x6B5F40 `LightGridCell_RemoveLight` takes out a rig, 0x6B5EC0 `LightGridCell_RemoveObject` a light; 0x6B58F0, 0x6B5C40, 0x6BA270 too. 0x6B66B0 only collects world lamps, `LightUpdateGrid_` fits badly.
- `LightGridCell_` (other lane, 0x6B5EC0, 0x6B5F40) against `LightCellInfo_` (draft, allocator tag): choose one.

- 0x6BA840 is `LightSmoothing_SortPartition` in lane 17, 0x6BA100 `LightEntry_AdjustHeap` in lane 25: both work on the same light entries; our rows use `LightEntry_`.
- `LightUpdateTracker_` (0x6C5760, 0x6C57B0, 0x6C5FE0 in another lane) and `LightUpdateTree_` (0x6C5C20 there, our draft): 0x6C5760 and 0x6C57B0 work on the same object as 0x6C5C20 [verified: both use 0x6C5400 or the table at 0x54]; 0x6C5FE0 works on a level record. Choose one.
- 0x6BADE0 is `LightRigState_Init` in lane 28, 0x6BB270 `LightRig_TryAddLight` in lane 18: same object, choose `LightRig_`.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane32-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.
- Class word LightingSolver holds (tags `Lighting/LightingSolver/...`; lanes 12, 13, 14, 16, 17 use it). Lane 16 has `LightTextureSet`, lane 18 `LotLighting_AssignRoomsToTiles` (0xADB2E0).
- The word LightGrid is ours; `LightCellInfo` comes from allocator tags.

## Make the worktree (done 2026-12-25, kept for reference)
In the main checkout, Git Bash. Needs the branch `feature/fn-names-lanes23-38-1224` (local, or fetched from dev) and only reads the lane 23 worktree.
```
N=32; W=.claude/worktrees/fn-names-lane$N-1224
timeout 300 git worktree add -b feature/fn-names-lane$N-1224 $W feature/fn-names-lanes23-38-1224
mkdir -p $W/game-copy/names2
(cd .claude/worktrees/fn-names-lane23-1224/game-copy/names2 && tar -cf - --exclude='l23g*' --exclude=__pycache__ .) | tar -xf - -C $W/game-copy/names2
sed -i "s/fn-names-lane23-1224/fn-names-lane$N-1224/g" $W/game-copy/names2/*.py
```

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==32' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 32-1, folder `l32g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l32g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l32g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l32g1/prop0.txt > l32g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l32g1/prop0.txt l32g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l32g1/blind/out0.txt`.
7. Check `sha256sum -c l32g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l32g1/approved.txt`, one per line, then run `python addlane.py 32 l32g1`. Run it twice: the second run must change nothing.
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
