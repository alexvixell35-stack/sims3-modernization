# Function names, lane 30: handoff (2026-12-24)

Branch `feature/fn-names-lane30-1224`, worktree `.claude/worktrees/fn-names-lane30-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 30 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: animation 222, resource loading 42, base 22, script boundary 9. Names go only to `docs/data/fn-names-new-lane30.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## State
**Lane done: 299 names in the csv.** The last of the 300 rows, 0x4AE8BA, is not a function start. Batches 30-1 to 30-23 are closed (2026-12-25); `addlane.py` ran twice with the same result for each.

**Next step:** only the merge, see "List for the merge" right below. Nothing is left to name in this lane.

Open rows (not in the csv):
- 0x4AE8BA is not a function start: it is the rest of 0x4AE870, which jumps to it at 0x4AE8A9; no caller and no pointer [verified: disassembly]. Leave it without a name.

- No overlap [verified, 2026-12-25]: none of the 300 addresses is in another lane of `fn-lanes-new.csv`, or in a name list on master or on any local or fetched `fn-names` branch (56 file versions on 76 refs, plus the lists in the other worktrees). `python t/ov.py` checks it again and writes `other.csv`.
- The worktree exists. `game-copy/names2` is a copy of lane 28's, without its batches. Here `ix.py` also loads `other.csv` (13959 names of all lanes), so listings show more names. The blind input takes them out.
- Tools in `t`: `bash t/show.sh N` puts the listings and callers of batch N in `l30gN/w`; `rd.py START-END` (raw instructions with every push), `off.py LOW HIGH 0xOFFSET..` (uses of a field), `fnv.py HASH..`, `imm.py HEX..` (needs `PYTHONPATH=.`). `cx.py CALLSITE..` prints the code around a call.
- To save context: cut callees at 300 characters and read them only for the rows that need them. They cost far more here than the 25 listings.
- To wait for the reader: `node tools/harness/waitfor.ts file PATH --timeout 9m --label X` in the background.

## List for the merge
Not done here, because it belongs to the merge (see "Do not run"):
1. The names: `docs/data/fn-names-new-lane30.csv`, 299 rows. No address has another name and no name stands at another address, in 55 versions of the name lists on master and all local or fetched `fn-names` branches and in `other.csv` [verified, 2026-12-25: `python t/clash30.py`]. Run it again when other lanes have grown.
2. `docs/index.md`: one line for this handoff. `tools/ghidra/names/count.py` and the counts in the docs.
3. `docs/51`, entries to add (ids at the merge):
   - Lane 30, 299 names: each action read in the disassembly and described the same by a blind reader; the purposes are inferred from callers and strings.
   - 0x4AE8BA is the rest of 0x4AE870, not a function [verified].
   - Class names chosen by us, no text in the exe names them [inferred]: IkTarget, IkTargetSet, IkTargetSetList, the class of 0x4AF170 and 0x4AF2E0, the class of 0x4A4930, World in 0x594650.
   - The EA bugs of the table below, each with its marker.
4. Names of other lanes that fit badly (addresses are not ours, so nothing was changed):
   - 0x55E340 LocomotionController_GetPointAtDistance: ConformToRouteEvalNode fits better [inferred].
   - 0x566CB0 AnimationController_PlayOrQueueClip: SequenceController fits better [inferred].
   - 0x56A7D0 OrientEvalNode_ReadHeader: it is the load, slot 0x38, of RotateController [verified].
   - 0x56CE20 AnimController_1FD8_WriteBody: it is the save, slot 0x34, of RandomClipController [verified].
   - 0x573E80 RenderState_ReleaseTwoRefs: it empties the two pose entries [verified].
   - 0x574500 AnimationPose_ComputeModelTransforms and 0x574F10 PooledRefObject_FC2D4C_DeletingDtor: both belong to RigPose [verified].
   - 0x581D80 AnimSceneObjectHandle_DestroyObject: SceneEntity fits better [verified: same table].
5. EA bugs with a possible player effect. The code is [verified: disassembly], the effect is [inferred], none was seen in a game run. Details are in the batch notes and in "Possible EA bugs"; what is not in this table has no known effect there.

| Address | What goes wrong for a player |
|---|---|
| 0x580DE0 | A Sim who walks to an object in another room does not look at it after entering the room (a stopped look-at cannot be enabled again) |
| 0x582A36 | A prop jumps to near the corner of the world when its table is deleted while the Sim holds it; which clips reach this is open |
| 0x5829F7, 0x582A24, 0x5829C3 | A prop stays in the hand of the Sim when its old slot is taken or gone; reach open |
| 0x581750 | Very rare, after a second save and load: an animation stops or a prop stays behind, because clip ids start from 1 again after a restart |
| 0x7776C0, 0x574800 | Memory grows by some 12 KB for each CAS thumbnail and again for each clear of the Sim builder |
| 0x4A9150 with 0x4AE510 | A package could lose records when its compaction fails, for example on a full disk; the last step, that the emptied index is written, is not proven |
| 0x99C9C0 (from 0x5790A0) | Crash when a custom or damaged clip with a text of 96 or more characters is loaded |
| 0x943260 | Crash while a full script error dump is written, when an animation description has 256 or more characters; only on request of a full dump |
| 0x5790A0 | Crash or damaged memory with a custom clip that has 61 or more namespaces |
| 0x569840, 0x578200 | Crash with a clip that has 11 or more IK targets in one chain |
| 0x5752D0 | Crash when 17 or more clips with IK on the same chain are blended on one Sim; very unlikely |
| 0x579870 | A custom clip whose name has a prefix of 3 to 5 letters is now and then not found, so its animation does not play |
| 0x5835C0 | An effect is not seen at the Sim or object when the target or joint is missing; weak |
| 0x580800, 0x580BA0 | Head turns of a look-at start or end at the wrong time; hardly visible |

## Batch 30-1, result
The blind reader (`ts3-lean`, input file only) described the same action for all 25; it gave 0x471160, 0x4A1500 and 0x4A39E0 low confidence because it could not know the class. No disagreement on the action. The weak spots of the drafts:
- Now [verified: disassembly]: 0x4A6050 inserts only a new key (0x4A5410 read in full); 0x4ADE60 has the file start at 0x5C, the position at 0x60 and the size at 0x64 (0x4AD7B0 reads from start plus position).
- Still [inferred]: 0x4A12F0 also serves a conditional block; the class name of 0x4A4930; the purposes in general, which come from callers and strings.

## Batch 30-2, result
The blind reader (`ts3-lean`, input file only) described the same action for 23 rows (medium confidence for 0x4AE2E0 and 0x4AEF70, the rest high). For 0x4AE510 it said that the source record is deleted unless the flag is set, the draft said when it is set. The disassembly shows each is right for one path only.
- 0x4DC4A0: file error 0x13 is the GetLastError value kept by the stream (0x4DB4C0 stores it at 0x224, 0x4DB650 returns it) [verified]; 19 is ERROR_WRITE_PROTECT in Windows, so it stops on a write protected disk.
- 0x4AE2E0: the flag not 0 means the buffer is used as it is, 0 means it is copied (0x4DEC90) [verified]. That the block is "finished" and "will be written" stays [inferred].
- 0x4AE870: "attached to another file such as an exe" stays [inferred].
- 0x4AF200 stores type and group also when it returns false; only the instance waits for success [verified].
- 0x4DDB80 does the same as 0x4DDAD0, hence _B. 0x4AF170 and 0x4AF2E0: the class has no name in the exe, so the class part is ours [inferred].

## Batch 30-3, result
The blind reader (`ts3-lean`, input file only) described the same action for all 26 rows; low confidence for 0x4DEBA0, 0x4EDA50, 0x55DA30 and 0x55E4B0. The judge read the class evidence again. The frozen file `l30g3/prop0.txt` is not changed (sha 05f818d02ae6); the corrected rows are in `l30g3c/prop0.txt` (sha starts 9f24d10a8cfd, written by `t/fix303.py`), and `addlane.py` ran on `l30g3c`. The new class names were not read blind.
- 0x55E090 was drafted as a walk over clips. It walks over route paths [verified: disassembly and the script enum PathType]: the type ids it tests are VehiclePath 0xF00E2192, BoatPath 0x8D43950A, PortalPath 0x50660D52, PortalTraversalPath 0x443F45CE and kStrollerPath 0xE15CAFC5. Now RoutingPath_GetPointAtDistance.
- 0x54D060, 0x554980, 0x55C0D0 (table 0xFC1448), 0x55DED0 and 0x55E4B0 belong to nodes, not controllers [verified: same type query 0x73DEB8C8 as the node whose ctor 0x55BC90 carries the text Animation/OrientEvalNode]. The first parts of these names are ours [inferred]; no text or hash for them was found in the exe.
- 0x55DED0 and 0x55E4B0, node type 0x73BB514: the ConformToRouteController asks for this type in 0x56EEA0, slot 0xC of its table 0xFC2068 [verified; the text Animation/ConformToRouteController stands at the two places in 0x84B590 that make it]. Hence ConformToRouteEvalNode [inferred].
- 0x554980, node type 0x93DFFDC3: apart from its own code only the track manager uses it (0x5833C0) [verified: search for the constant], hence TrackBlendEvalNode [inferred]. The draft did not say that the loop stops after a child whose pose has no bone mask (0x554CA3) [verified].
- 0x565760, 0x565780, 0x5657A0: no text names the class; SaveContext stays [inferred]. The read function also serves lots, script components and CAS, not only animation [verified: callers].
- 0x55DA30: 0x10000 is not in CASAgeGenderFlags [verified]; its meaning is open.

For the merge: 0x55E340 is called LocomotionController_GetPointAtDistance in another lane. It is a method of the same node as 0x55E4B0, so ConformToRouteEvalNode fits better there too [inferred]. It is not our function, so it is not changed here.
Helpers: `t/strs.py LOW HIGH REGEX` lists texts with their users (run with `PYTHONPATH=.`), `t/imm.py` finds the users of a type id. For animation functions first look at the type id, the maker of the table and the allocation text.

## Batch 30-3, notes of the draft
The 25 listings were read again for the draft; it does not rest on the first notes. Corrections to those notes: 0x4EC690 also cuts a colon; 0x565A30 marks the list as being walked; 0x5657A0 always writes the constant 1 first, also for null; 0x4EDA50 uses the file name result of 0x4EC8D0; 0x554980 gives each child only the weight that is still left.
Points for the judge (answered above where it differs):
- 0x55DA30 [verified: values in the decompiled script enum CASAgeGenderFlags]: 0x100 human, 0x900 and 0xA00 Sim walking a dog or small dog, 0xB00 Sim leading a horse. 0x10000 is not in the enum.
- Class or purpose [inferred]: 0x54D060, 0x554980, 0x55C0D0, 0x55DED0, 0x55E090, 0x565A30, and "SaveContext" for 0x565760, 0x565780, 0x5657A0. For 0x54D060, 0x554980 and 0x55C0D0 the small callees were read only in part.
- Use [inferred]: load and save 0x565760, 0x565780, 0x5657A0; routing 0x55DED0, 0x55E090, 0x55E4B0; memory 0x4DEBA0, 0x4E0510.

## Batch 30-4, result
The blind reader (`ts3-lean`, input file only) described the same action for all 25 rows, none with low confidence. The frozen file `l30g4/prop0.txt` is not changed (sha 88736e62a1a5); the corrected rows are in `l30g4c/prop0.txt` (sha starts 94bc8f0de93d, written by `t/fix304.py`), and `addlane.py` ran on `l30g4c`. The new name and the changed texts were not read blind.
- 0x566040, was SequenceController_AnyControllerSlot30: now SequenceController_BindsOtherObjects. For a clip slot 0x30 returns the byte 0x5FC (0x5681D0); 0x569160 sets it when an entry of the clip names an object that is not the owner or is not found; the other seven controller tables looked at return a constant there; 0x940430 passes the result to 0x935820, which sets bit 0x800000 at 0x28 of the owner [verified: disassembly]. What that bit does was not read.
- 0x566960, the float at 0x64: the elapsed time. Slots 0x14 and 0x18 of the SequenceController return it; for a clip they return 0x5E0 (time played in all) and 0x5DC (position in the clip), which 0x568E10 moves on by the time step, and slot 0x1C takes slot 0x14 from the length [verified: disassembly]. In 0x565A00 to 0x568200 only 0 is stored there, apart from loading [verified]; so the saved value should always be 0 [inferred].
- 0x565B70: the makers are registered per type id by small static objects through 0x565D30; slot 0 of the one for 0xB489FC2C allocates and builds a ClipController (0x570DD0) [verified]. So it is a factory in role; the word is ours [inferred].
- 0x566170, 0x566590: the blind reader said DelegateList, from the tag Animation/DelegateRegistration. ListenerList stays, because other lanes use it for the same class (0x5659D0, 0x565990). The second value is not shown to be a mask: 0x565A30, 0x568620 and 0x568710 only hand it to the listener [verified]. The draft said mask; corrected here.
- 0x565EA0: no text names the class; SaveContext stays [inferred], as in batch 30-3.
- 0x566E20: the waiting list is searched also when the previous or current entry matched; the draft said "or" [verified]. Corrected.
- 0x565ED0: the reader said SetPriority. 10000 is kAPNormal of the managed AnimationPriority, so the track number may also be a priority [inferred]; SetTrack stays.
- "SequenceController" in the blind input came from an allocation tag, so a match on that word is no proof; the proof is the ctor 0x567480 (tables and tags) [verified].

## Batch 30-4, notes of the draft
Judged, see the section above. All 25 listings and their callers were read; the callees only where a row needed them. 20 of the 25 work on the same class or its entries.
- SequenceController [verified: the ctor 0x567480 sets the tables 0xFC1AB8 and 0xFC1AA0 and allocates with the tag Animation/SequenceController/NodeList]. Entry of 0x14 bytes: controller, id, flags, blend in time, blend out time. Previous entry at 0x3C, current at 0x50, waiting list at 0x30, transition at 0x2C (tag Animation/TransitionController) [verified: disassembly].
- Type 0x7A11BA8 in 0x5668F0 is the held pose: 0x57C9A0 prints HeldPose( for it [verified].
- Flags [verified: disassembly]: 1 and 8 come from byte arguments, 2 and 4 are set together by mode 1, 4 blocks the start of a waiting entry, 8 makes 0x567A50 wrap an ended controller in a HoldPoseController, 0x10 is the default from the ctor.
- Mode 1 as "start together with the same id elsewhere" is [inferred]. The managed enum AnimationNodeFlags has TimingMaster and TimingSlave, but no link from it to this mode was read.
- 0x565ED0: 10000 is kAPNormal in the managed enum AnimationPriority, and managed code passes 10000 as track (Sim.cs:55041) [verified]. That the global 0x11E90FC is the bit of the Sim component is [inferred].
- Slot 0x1C is the remaining time [verified: 0x567A50 ends a controller when it is 0 or less]; slot 0x20 as the length is [inferred].
- 0x565B70: the value is a creator object [verified: 0x565C80 calls its first slot with the type id]; "AnimControllerFactory" is our word [inferred]. 0x54C370 does the same on the other map, 0x11CD120.
- 0x566170 and 0x566590 fit ListenerList, the name another lane gave the dtor 0x5659D0 [inferred].
- 0x565EA0: the callee 0x4DDFF0 is called Stream_WriteOneUInt32, but here the argument is stored by a float instruction [verified]. SaveContext is our word, as in batch 30-3.
- For the merge: 0x566CB0 is called AnimationController_PlayOrQueueClip in another lane; it works on the same object, so SequenceController fits better [inferred]. Not changed here.
- Use [inferred]: save 0x565EA0, 0x566960; load 0x565B70, 0x566290, 0x566420, 0x566A80. Possible EA bug: 0x5670A0, see below.

## Batch 30-5, result
The blind reader (`ts3-lean`, input file only) described the same action for all 25 rows, none with low confidence. The frozen file `l30g5/prop0.txt` is not changed (sha a3fb2384be85); three corrected texts are in `l30g5c/prop0.txt` (written by `t/fix305.py`), and `addlane.py` ran on `l30g5c`. No name changed. The corrected texts were not read blind.
- 0x5694F0: the reader was right. Only the resolving of the targets depends on the item count; the entry bindings are always built again [verified: jump at 0x569577]. In 0x578650 the first two values are bounds-checked indexes (elements of 0xAB8 and 0x110 bytes), the hashes go to 0x104 and 0x108 [verified]. The first hash also looks up the object by name, so it is the namespace hash [verified]; "slot" for the second stays [inferred].
- 0x569420: the draft said "pending event data". The block at 0x18 starts with a 64 bit object id that 0x581910 looks up [verified]; what else it holds was not read. Corrected.
- 0x568670: the test uses slot 0x24 of the clip (0x568190), length less position, against the integer at 0x44 of the object in 0x11D8D40 divided by 30 [verified]. So it is the time left in this pass; "near the end" as the purpose stays [inferred].
- Still [inferred]: "mask" in 0x568370, "speed" and "radius" in 0x56A920 and 0x56B2E0, OrientController as a class name.

## Batch 30-5, notes of the draft
Judged, see the section above. All 25 listings and callers were read; the callees only in part.
- Classes [verified: disassembly]: ClipController table 0xFC1B48 (ctor 0x568820). PhaseMatchedBlendController table 0xFC1BB0, type 0x34F49F94 (0x83E380 allocates with that text and calls the ctor 0x56A350). RotateController table 0xFC1CB0, type 0x60CAEEF (0x8558F0 allocates with that text and calls the ctor 0x56ABB0). TransformController table 0xFC1D18 (0x73A300, ctor 0x56B950).
- Table 0xFC1C00, type 0x60D99B1, is the base class of RotateController [verified: its dtor 0x56AC70 falls back to that table]. No text names it; OrientController is ours [inferred], after its node 0x60D998E, whose ctor 0x55BC90 has the text OrientEvalNode.
- `callers.txt` shows 0x56A860 and 0x56A890 under a table 0xFC1C24. That is not a table start: they are slots 0x4C and 0x48 of 0xFC1C00 [verified: same slots as 0x56A960 and 0x56A990 in 0xFC1CB0].
- ClipIkInfo for 0x569B90 comes from the texts in 0x578AB0; other lanes call the object at 0x4F0 of the clip ClipTargetMap. Same object [verified: 0x568820 builds it with 0x578AB0].
- Weak spots for the judge: 0x568670 ("near the end"; the lead time is the integer at 0x44 of the object in 0x11D8D40 divided by 30), 0x568370 (mask), 0x5694F0 (what the two hashes mean; 0x578650 was read only in part), 0x56A920 and 0x56B2E0 (speed and radius), 0x569420 (the two flags and the pending data of an entry), 0x5690B0 (what the element is).
- 0x569D90, version 1: the value stored at 0x5E4 (0x56A089) is overwritten at once by 0x568210 [verified]. No effect known.
- For the merge: 0x56A7D0 is called OrientEvalNode_ReadHeader in another lane, but it is slot 0x38 (load) of RotateController [verified: table 0xFC1CB0]. Not changed here.

## Batch 30-6, result
The blind reader (`ts3-lean`, input file only) described the same action for all 25 rows, none with low confidence; 9 have medium confidence. The frozen file `l30g6/prop0.txt` is not changed (sha 38ee5102bb82); the corrected rows are in `l30g6c/prop0.txt` (sha starts 832b0de0960b, written by `t/fix306.py`), and `addlane.py` ran on `l30g6c`. One name changed (0x5740B0). The new name and the corrected texts were not read blind.
- Words where the reader guessed something else: "stamp" for the frame number (0x573DA0, 0x573E20), "time" for the distance (0x56E1E0, 0x56E8E0), "duration" for the time scale (0x56F830). The drafts stay, see the evidence below and in the notes.
- "TransformController", "TimeController", "RandomClipController", "Clips", "Keys", "Weights" and "Repeats" stand in allocation texts in the blind input, so a match on those words is no proof.

Weak rows, read again:
- 0x5740B0, was AnimationRenderState_SetSource24: now AnimationRenderState_SetBoneDeltas. 0x5E0B20 makes the object with the text CAS/SimBuilder/BoneDeltas and the ctor 0x574750 (table 0xFC2D30, array with the text Animation/BoneDeltas) and hands it through 0x941FC0 to 0x5740B0 [verified]. 0x574020 compares its count at 8 with the bone count of the rig [verified].
- 0x573DA0 and 0x573E20: "frame" holds. The number comes through 0x9420E0 and 0x6934C0 from 0x693780, which reads it as the first value of the older published sim frame; 0x76C8A0 writes it there [verified]. So it is the number of a sim frame, not of a drawn frame. That it goes up by 1 per sim frame is [inferred].
- 0x56E8E0: "curvature" holds. 0x7D2460 was read to its end: the first and second derivative of the curve (factors 3 and 6), their cross product in x and z, divided by the squared speed to the power 1.5 [verified: constants 3.0, 6.0, 1.5].
- 0x56DC40, 0x56DCF0, 0x56D3A0: the manager at 0x11D3C84 is the AsyncLoader of the resource system. 0x738670 makes it with 0x728880 (ctor 0x728690, table 0xFFD388) and stores it with 0x727290 [verified]. Slot 0x34 is 0x729E10 (request), 0x38 is 0x728C30, 0x3C is 0x728DB0, called AsyncLoader_ReleaseHandleLocked in another lane [verified: table]. That the low two bits of an entry mean "not loaded yet" stays [inferred]; a marked entry is never used as a pointer [verified].
- 0x573ED0: the function has only one caller, 0x574020 [verified]; the general name stays, because the code holds nothing of the class.

## Batch 30-6, notes of the draft
All 25 listings were read; the callees only in part. The argument order was checked at a caller for each row that names arguments, also for the hidden register pushes.
- Classes [verified: allocation text before the ctor call]: TransformController 0x56B950, TimeController 0x56C650, RootMotionController 0x56CAA0, RandomClipController 0x56D560, TimeScaleController 0x56F830 (0x73A883), TransitionController 0x56BDA0 (0x566763).
- 0x56D7A0 and 0x56DD70 are slots 8 and 0x38 of the RandomClipController table 0xFC1FD8 [verified].
- 0x56E1E0 and 0x56E8E0: 0x56EEA0, slot 0xC of 0xFC2068 (ConformToRouteController), calls 0x56ED30 with its own this, and that calls 0x56E8E0 [verified].
- Errors fixed while drafting: 0x56D230 finds the first element that is not less than the value (lower bound, not upper bound) [verified: jbe at 0x56D258]; the vector in 0x56C720 is the axis (0, 0, 1), not a quaternion without rotation [verified: stack slots, and 0x56C3A0 uses it with sine and cosine].
- The repeat value at 0x7C is used as a chance: 0x56D470 plays the same clip again when a random number is below it [verified].
- Weak spots for the judge: 0x5740B0 (the object at 0x24 was not read; its callers hand in outfit data), 0x573DA0 and 0x573E20 ("frame"), 0x56E8E0 ("curvature": 0x7D2460 was read only in part, it ends with a division by a power of 1.5), 0x56DC40 and 0x56DCF0 (what slots 0x34, 0x38 and 0x3C of the manager at 0x11D3C84 do), 0x56D3A0 (the pending mark), 0x573ED0 (general name).
- For the merge: 0x56CE20 is called AnimController_1FD8_WriteBody in another lane; it is the save of RandomClipController (slot 0x34 of 0xFC1FD8) [verified]. 0x573E80 there is called RenderState_ReleaseTwoRefs; it empties the two pose entries [verified]. Not changed here.

## Batch 30-7, result (18 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 18 rows, none with low confidence; 5 have medium (0x5741B0, 0x5745E0, 0x5749B0, 0x574E20, 0x575120). The frozen file `l30g7/prop0.txt` is not changed (sha d07eac64a91d); five corrected texts are in `l30g7c/prop0.txt` (sha starts 88934144ac16, written by `t/fix307.py`), and `addlane.py` ran on `l30g7c`. No name changed, no row rejected. The corrected texts were not read blind.
- 0x5743A0: "bind pose" holds. The rig load 0x57C180 fills 0x8C from the joint records and 0x9C by joining each bone with its parent [verified: 0x57C1EA to 0x57C2AA].
- 0x5741B0: the callers pass one float, 0 or 1 (0x54CF04, 0x54D1EC, 0x54ECE7, 0x54F11B, 0x5549A2, 0x55BADB, 0x55D1B1) [verified]. The extra float at 0x7590 is the weight of the vertex animation values in the track blend, not of the root as drafted [verified: 0x554AE3 to 0x554B2D, 0x57CD20].
- 0x575120: the owner of 0x3850 keeps bone transforms at 0x10 and copies both into a pose (0x55CF10, 0x55CF50) [verified]. That it is a snapshot for a held or frozen pose is [inferred].
- 0x5746F0 and 0x574E70 copy only the first 0x34 bytes of each record of 0x40 [verified]. Both callers are in 0x574B30, order first, last, destination [verified].

## Batch 30-7, notes of the draft (judged, see above)
All 18 listings and their callers were read; the callees and callers only in part. No draft name is in the blind input [verified: search]. The text Animation/BoneDeltas stands there, so a match on that word is no proof.
- Class RigPose, table 0xFC2D4C, 0x19B30 bytes [verified: 0x54D7D0 allocates that size with the text Animation/RigPose and calls the ctor 0x574F50].
- Fields of a pose [verified: disassembly]: rig 0x30, local transforms 0x34, model transforms 0x38, bone mask 0x3C, weight sums 0x40, IK lists 0x44, vertex animation weights 0x4C, flags 0x50 (bit 1: model transforms valid), bone count 0x52. 0x57CD80 divides by the sums at 0x40 [verified: 0x57CE4F to 0x57CEB9].
- IK record of 0x300 bytes [verified: 0x575200, 0x54E630]: vector with room for 11 entries of 0x40 bytes, rotation 0x2D0, position 0x2E0, total weight 0x2F0, weight 0x2F4, bone index 0x2F8. Entry: rotation 0, position 0x10, object id 0x20, bone index 0x2C, weight 0x30. IkTarget and IkTargetSet are our words [inferred]; no text names them.
- Argument order checked at a caller: 0x5746F0 (0x574B8D), 0x574D90 (0x54DB05), 0x574E20 (0x585F24), 0x574F50 (0x54CAD4, the caller hands in its own reference), 0x575120 (0x55CF44), 0x574460 (0x5733A0).
- Weak spots for the judge: 0x5743A0 ("rest pose": what fills 0x8C and 0x9C of the rig was not read), 0x5741B0 (use of the extra float at 0x7590), 0x575120 ("saved pose": the owner of 0x3850 was not read), 0x5746F0 (0x574690 is the same copy from back to front).
- For the merge: 0x574500 is called AnimationPose_ComputeModelTransforms in another lane, and 0x574F10 PooledRefObject_FC2D4C_DeletingDtor; both belong to RigPose [verified: same object and table]. Not changed here.

## Batch 30-7b, result (7 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 7 rows, all with high confidence. The frozen file `l30g7b/prop0.txt` is not changed (sha 8637bc2d58be); one corrected text is in `l30g7bc/prop0.txt` (written by `t/fix307b.py`), and `addlane.py` ran on `l30g7bc`. No name changed, no row rejected. The corrected text was not read blind.
- 0x5753C0: the track blend 0x550600 skips a chain whose sum at 0x3010 is not above 0 (0x551190), makes 1 / sum (0x5511CC) and multiplies the weight 0x2F4 of a record with it (0x553216) [verified: disassembly]. IkTargetSetList stays our word [inferred].
- 0x575600: the value written is 1.0 (0x107A538). 0x20 is a scale: 0x577160 multiplies the matrix rows with it, and 0x577260 stores the lengths of the first three matrix rows there [verified: disassembly].
- 0x575720: the writes at 0x10 to 0x60 are as drafted [verified]. The word SkeletonJoint rests on the allocator text, which the reader also saw, so the match on the name proves nothing.

## Batch 30-8a, result (8 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 8 rows, none with low confidence; medium for 0x576CB0, 0x5775E0, 0x577660. The frozen file `l30g8a/prop0.txt` is not changed (sha 001682bc4b85); two corrected texts are in `l30g8ac/prop0.txt` (sha starts 687a24467b73, written by `t/fix308a.py`), and `addlane.py` ran on `l30g8ac`. No name changed, no row rejected. The corrected texts were not read blind.
- 0x576030: the flag values hold; they were worked out again from the listing [verified: 0x576474 to 0x5764F8]. The draft left out that no opposite index or flag is set at all when the two maps differ in size (compare at 0x576350); the reader saw it [verified]. Added.
- 0x576030, meaning of the bits at 0x60: still open. The ctor sets 0x20 (0x575762), the copies 0x5758D0 and 0x5759F0 carry the field over [verified]. A search for reads of it (`t/jf.py`, functions with a 0x70 step from 0x540000 to 0x9C0000, and `t/off.py`) found no code that tests the bits; a read through another pointer form can be missed [inferred: not used].
- 0x576030, argument: the caller 0x57C61A compares begin and end of the list at 0xAC of the rig [verified].
- 0x575E30: the imported function is tolower [verified: 0xF956BC]. Corrected.
- 0x576CB0: byte 0x18 makes 0x576FB0 call 0x576B30, which calls slot 0 of each listener with its id [verified]. "Start together" stays [inferred].
- 0x5775E0: the reader said delegate, from the same offsets in 0x566170. The draft holds: 0x578650 stores the result at 0xE0 of an IK target, where 0x577A80 keeps the object id that 0x935830 looks up [verified].
- 0x577660: 0x5790A0 fills the list at 0xA0 with the first text of each target, whose hash goes to 0x104, the value that 0x578650 compares as namespace hash [verified]. That the word is namespace also fits the text UI/ThumbnailManager/NamespaceToObjectIdxMap in the caller 0xD59C10 [verified: text].

## Batch 30-23, result (5 rows, the last part)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 5 rows: high for 0x58ADD0, 0x58B040 and 0x5941C0, medium for 0x5944C0 and 0x594650. No name changed, no row rejected. The frozen file `l30g23/prop0.txt` is not changed (sha cc53d9a2fffe); two corrected texts are in `l30g23c/prop0.txt` (written by `t/fix323.py`) and were not read blind. `addlane.py` ran twice on `l30g23c` with the same result.
- 0x5941C0: all five callers were read in full [verified: disassembly]. Each writes the number itself when the place is in the current block and calls 0x5941C0 only otherwise. 0x93DE70 stores a distance; 0x76C500 the number its write function hands back; 0x76C650 and 0x76C6E0 the position their object kept from the time before (fields 8 and 0x14), not a length as drafted; 0x76C4C0 the number it is given. The three functions 0x76C500, 0x76C650 and 0x76C6E0 call 0x594140 on the same stream, and 0x594140 takes its blocks from 0x593400 with the text Services/FrameDatabase/Block [verified]. For 0x76C4C0 and 0x93DE70 it follows from their callers 0x76C8A0 and 0x93F920, which also call 0x594140 [inferred]. When no block can be added, or the next one is too small, nothing is written and nobody is told [verified].
- 0x5944C0: 0x6C is the game speed level [verified]: 0x594390 writes it for the script call SetGameTimeSpeedLevel (0xEC0F30), and 1 is Normal in the enum GameSpeed (SimIFace Gameflow.cs:7). It has one caller, 0xECBBF7 in the program start, on the static object 0x11CDD48, and hands nothing back, so Init and not a constructor [verified].
- 0x594650: the caller 0xAABEE0 asks for both world names, at 0x40 and 0x50 of the save data; an empty name at 0x50 counts as fine, a null one as not valid [verified]. Which world the second name means stays open. The class word World is ours [inferred].
- 0x58ADD0 and 0x58B040: polarity and order of the four numbers read again, the drafts hold [verified].
- No EA bug candidate found in these 5.

## Batch 30-23, notes of the draft (judged, see above)
0x58ADD0, 0x58B040, 0x5941C0, 0x5944C0, 0x594650. All 5 listings were read. Frozen `l30g23/prop0.txt`, sha starts cc53d9a2fffe. Blind input `l30g23/blind/in0.txt` (helpers 0xAABA40 and 0x594140 added), no draft name in it [verified: `bl.py` and a search].
- 0x58ADD0 [verified: stack slots followed for all four numbers in both branches]: arguments output, section, key, value. The value is changed in place and copied to the output; 0x58B040 ignores that copy. The limits are zero in the file and are filled in by 0xF813F0; its order of the four numbers was counted from the stack slots.
- 0x58B040 [verified: pushes counted]: the first number of the text goes to the first float; swscanf must give exactly 4.
- 0x5941C0 [verified]: the position is value at 0 plus value at 0x14 plus 1, from 0x594090, which sets value at 0 to position less end less 1 (so below 0 = room left). Block: next at 0, start at 4, end at 8, position of its start at 0xC (0x593400, 0x594140).
- 0x5944C0 [verified]: 0xFD7C80 = 1/6, 0x107A538 = 1. Meaning of the fields from GameClock_Advance (0x594230), GameClock_FrameTick (0x5943F0) and `docs/85-editpath-freeze.md`.
- 0x594650 [verified]: 0x4EDD00, 0x4EDD20 and 0x4EDD40 set name, extension and folder of a path; 0x4DBBA0 is true for a file, not for a folder.
- Weak spots for the judge: 0x5941C0 (the case where the four bytes go to the next block, and that the stream is the frame stream for all 5 callers: only 0x76C4C0, 0x76C500 and 0x93DE70 were looked at, and only around the call), 0x5944C0 ("Init" or the constructor; what the number at 0x6C means), 0x594650 (class word; which worlds the texts at 0x40 and 0x50 name), 0x58ADD0 ("clamp" is one-sided).
- No EA bug candidate found in these 5.

## Batch 30-22, result (6 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 6 rows (action high for all; name low for 0x58A970, 0x58A9A0 and 0x58AA10, medium for the others). No name changed, no row rejected, three purposes made more exact. The frozen file `l30g22/prop0.txt` is not changed (sha 6bd869178617); the corrected rows are in `l30g22c/prop0.txt` (sha starts 6fbc5e66e9df, written by `t/fix322.py`), and `addlane.py` ran twice on `l30g22c` with the same result. The corrected texts were not read blind.
- 0x58A9A0, "override" holds [verified]: Config_GetBool puts the byte of the record in place of its own answer (0x58AB76), while 0x58AA80 uses the record as a highest or lowest value. So one search serves both uses.
- 0x58AA10 [verified]: its only caller 0x58ADD0 uses the record only as a highest or lowest value for each number, never as a replacement. The name stays the same as the one of its twin; the text says it.
- 0x58A970, the paths are asked for later [verified]: 0x595720 adds a number to the key (`%d`), looks for the first one that is free with 0x58A930 and stores there; ResourceSystem_ReadConfigPaths (0x738200) reads CfgFullPath with the numbers 0, 1 and so on back (0x73850x).
- 0x58AD80, the seed [verified]: 0xD77600 gives it to two generators inside the script host object, MersenneTwister_Seed at 0xC30 and JobRng_Seed at 0x15F8 (offsets from the start of the object). 0xD70EE0 (slot 0x28 of the table at 0x108B818) gives the next number between 0 and 1 of the first one. Who calls that slot was not read.

## Batch 30-22, notes of the draft (judged, see above)
0x58A970, 0x58A9A0, 0x58AA10, 0x58AC30, 0x58ACC0, 0x58AD80. All 6 listings were read with every push. Frozen `l30g22/prop0.txt`, sha starts 6bd869178617. Blind input `l30g22/blind/in0.txt` (helper 0x58AA80 added), no draft name in it [verified: `bl.py` and a search].
- Argument order [verified: raw instructions of function and caller]: 0x58A970 key, text (0x59581B); 0x58A9A0 and 0x58AA10 table, count, section, key (0x58AA91, 0x58AB76, 0x58ADE8); 0x58AC30 and 0x58ACC0 section, key, output (0x6E3053, 0x9E2DE1, 0x58B18B); 0x58AD80 key, default (0xD7766D); the registry takes section, key, output or text.
- Byte 0x2A8 of the device config means Mac [verified]: DeviceConfig_IsMac (0x740E80) returns it; it starts as 0 (0x590CA6) and 0x58E110 sets it from TGGetOS compared with MacOSX. Polarity: byte 0 = null result (je at 0x58A9C4 and 0x58AA34).
- Section test [verified]: both searches compare the section pointer with the value at 0x114FAB0, not the text (0x58A9A5, 0x58AA15).
- Tables [verified: data]: 0x114FAB4 has 1 record (HighRezTranslucency, 0), 0x114FAC0 has 13 (key, value, kind). In 0x58AA80 kind 1 gives the lower one of setting and value, any other kind the higher one (2 in the data: DropTexMipsOnLoad, MinSimLOD, WaterReflectionAreaThreshold).
- Order of the floats [verified: stack slots counted]: 0x58AC30 writes first, second, first, first; 0x58ACC0 first, second, third, first.
- 0x58C9D0 with an entry that exists replaces the text (0x58CD10) [verified].
- Weak spots for the judge: 0x58A9A0 and 0x58AA10 ("override" covers a limit and, for yes or no, a replaced value), 0x58A970 (that the paths are asked for later is [inferred]), 0x58AD80 (that the seed is only used by the simulator was not read).
- No EA bug candidate found in these 6.

## Batch 30-21, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows (action high for 6, medium for 0x5855F0 and 0x585990 because the jump tables were not in the input; name low only for 0x58A930). No name changed, no row rejected, five texts corrected. The frozen file `l30g21/prop0.txt` is not changed (sha 144c6ccf9a30); the corrected rows are in `l30g21c/prop0.txt` (sha starts 13de18f74f4f, written by `t/fix321.py`), and `addlane.py` ran twice on `l30g21c` with the same result. The corrected texts were not read blind.
- 0x585D80 and 0x586300, position and scale hold [verified]: 0x577160 makes a matrix from the same record of 0x30 bytes: 0 goes to the translation row, 0x10 is the rotation, 0x20 multiplies the three rows. 0x5743A0 copies such records of the rig into the pose, and 0x5734E0 hands the rig array 0x9C to 0x577160.
- 0x5855F0 and 0x585990 [verified: instructions compared by script]: all ten key readers were compared, not only three. They are the same code; only the key size (6, 8, 10 or 12 bytes), the search and the decoder differ. The types 1 to 8, 18 to 20 call them as drafted.
- 0x5843F0, 0x585D80, 0x586300, the value at 8 is a version [verified in the data, the word is ours]: it follows the 8 byte mark `_pilC3S_` in the clip data. A script read the copies of `ep3-1218/FullBuild_p06.package` (924 clips) and `ep9-1218/FullBuild_p18.package` (2116 clips): the value is 2 in all 3040, and the frame time at 0x10 is 1/30 in all. So the paths for value 1 (0x5841C0, 0x5855F0, 0x585D80) are not used by these clips; base game and custom clips were not counted. This corrects the open point of batch 30-20 (the mark is in the data, not in the exe).
- Track kinds in these clips [verified, same script]: 1 with types 3, 11 and 18; 2 with 12, 17 and 20; 7 with 5 and 9 (EP9 only). Kind 3 (scale) does not occur, so 0x5842A0 (used by types 18 and 19) is the main decoder of positions.
- 0x58A820, 4 and 0xE [verified]: 0x8935E0 takes module, group and text in the order of the script call OnlineFeaturesHost_LogTelemetryEvent (0x745B92). 4 is TelemetryModuleId.kModule_Gameplay, 0xE is TelemetryGroupId.kGroup_Cheat. So each known console command is reported as a cheat, with its full text.
- 0x58A820, the object at 0x44 [verified]: the head of a chain of executors. 0x589710 puts one in front, 0x589670 adds one at the end, 0x589770 removes one; slot 0xC sets the next, slot 0x10 gives it. The service adds its own (0x589893), the script service and 0x73F000 add more (0x76B789, 0x73F093). Slot 8 of the service's own one (0x589450) sends the command as message 0xBB20C346. 0x589DE0 does not read the answer, so true only means "handed on".
- 0x58A930: the section text is "Config" [verified: 0x114FAB0 points to it]. "Command line switch" stays [inferred].
- 0x5842A0: the reader agrees on every branch.

Use: animation (per clip and frame, so stutter), console commands, settings. No link to save, routing or clouding was shown. No EA bug found in these 8.

## Batch 30-21, notes of the draft (judged, see above)
0x5842A0, 0x5843F0, 0x5855F0, 0x585990, 0x585D80, 0x586300, 0x58A820, 0x58A930. All 8 listings were read; 0x586300 was compared with 0x585D80 instruction by instruction: only the record size, the kind byte and the reader differ [verified]. Frozen `l30g21/prop0.txt`, sha starts 144c6ccf9a30. Blind input `l30g21/blind/in0.txt`, no draft name in it [verified: `bl.py` and a search].
- Reader arguments [verified: listing with stack offsets counted]: 0x5855F0 and 0x585990 take clip data, track, frame, next frame, output 1, output 2, float table. The readers (0x585470 read in full, 0x584E70 and 0x585530 are built the same) take the last key at or before the frame for output 1; output 2 gets the next key only when its frame is not after the second frame and its flag 0x80 is clear, else a copy of output 1. So 0x80 means no blend into this key [inferred].
- Type tables [verified: 0x585934 and 0x585D2C, 20 entries, type less 1]: 1 to 8 are 0x584E70 to 0x5853B0 in order, 9 to 12 zeros, 13 to 16 ones, 17 is (0, 0, 0, 1), 18 and 19 are 0x585470, 20 is 0x585530.
- Constants [verified: `t/dat.py`]: 0xFCBB30 = 1/1023, 0x107A538 = 1, 0xFAA210 = -1, 0xFCBAE8 = 0.000015.
- Polarity [verified]: 0x5842A0 flag bit set = negative (je skips the change); 0x585D80 dot product above 0 = plain blend, else the second quaternion is taken negative; map argument null = search by hash (je at 0x585F33); 0x58A820 true only for result 1 of 0x589DE0 (jne at 0x58A8A1).
- 0x5843F0 passes this, argument 1, 2, 3 in this order in both paths [verified: every push]. 0x58A930 passes section, key, address of the result [verified].
- Weak spots for the judge: 0x585D80 and 0x586300 (position and scale rest on the layout of a joint, 0 / 0x10 / 0x20; the clamp of the blend factor was read in the listing only), 0x58A820 (what 0x589DE0 hands to the object at 0x44, and the telemetry numbers 4 and 0xE), 0x58A930 (main section), 0x585990 (only the shared part was compared by eye with 0x5855F0), 0x5842A0 (two of the readers were not opened to their decoder).
- No EA bug candidate found in these 8.

## Batch 30-20, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same instructions for all 8 rows (action high for 0x5833A0, low for 0x583050 and 0x583120, medium for the rest). For those two it guessed another purpose (attach an effect, highlight), because the listing does not show what the components are; the evidence is below. No name changed, no row rejected, three texts corrected. The frozen file `l30g20/prop0.txt` is not changed (sha 2218891414b4); the corrected rows are in `l30g20c/prop0.txt` (sha starts cb7761ecf654, written by `t/fix320.py`), and `addlane.py` ran twice on `l30g20c` with the same result. The corrected texts were not read blind.
- 0x583120, bit 31 at 0x2C is the script parameter animationRunsInRealtime [verified]: 0x941D90 sets it when the object parameters hold the key 0xF084B899, the FNV-1 hash of that name; bit 0x400 is enableSimPoseProcessing (0x23A15647). Managed code sets both for CAS Sims and mannequins (CASLogic.cs:12107, SimDescription.cs:4828, Mannequin.cs:89). The prop node 0x7FA220 hands it on from the actor to a new prop (0x7FA393, 0x7FA411). The class text of the component is Objects/AnimationComponentIOContext (0x93DED0).
- Message 0x4878BC4 goes to the renderer, which sets the object flags with mask and value (0x703D64 to 0x703D84, 0x6FFBC0) [verified]. So "visible" holds for this path; that 0x91 are the drawing flags is [inferred].
- 0x583050, "sound" holds [verified]: the component of the mask 0x11E8E70 is the one that Audio_StartObjectSoundImpl (0x8644E0) asks for, and 0x9442D0 tests the text for the prefix "vo_". What the object at 0x14 of the track manager is stays open; it only answers the same slot 0x24 as the other owner objects.
- 0x5834D0, the 3 is the group of the key [verified]: the script call Swarm_CreateVisualEffect (0x776D63) and 0x84C439 use group 1 with the same type. 0x944E10, 0x944F00 and 0x944F90 leave groups 1 and 3 alone where they start or stop other effect objects; 0x9450B0 tests group 3 by itself when it writes the component; 0x945200 can veto only groups 0 and 1. "Clip effects" for group 3 is [inferred], from its only maker found here.
- 0x5835C0: the owned flag is mask 1 (0x583688), not mask 2; the draft said "bit 1". The draft and the reader agree on the rest.
- 0x5841C0 and 0x584230: the value at 8 as a format version stays [inferred]. No file mark for clips was found in the exe as text.
- 0x583EB0: "position" stays [inferred] from its use in 0x584010.

Use: animation events of clips (sound, visibility, effects), blending, clip loading. No link to save, routing or clouding was shown.

EA bug candidate 0x5835C0, read again [verified: disassembly]: with no target object (0x583754) or no joint (0x583758) it jumps past the attach to 0x58377A and still stops and starts the effect; the result of 0x95B4E0 at 0x583775 is overwritten. For a player [inferred, not run]: the effect is not seen at the Sim or object, and may play where the new effect object was made. The start position was not read, so it stays weak.
Open question, not a bug yet [inferred]: 0x945200 (event 0x27, stream and save, see docs/1000) never vetoes group 3, so effect objects of clips may be written to a save. Not checked if they are.

## Batch 30-20, notes of the draft (judged, see above)
0x583050, 0x583120, 0x5833A0, 0x5834D0, 0x5835C0, 0x583EB0, 0x5841C0, 0x584230. All 8 listings were read; of the callees 0x9442D0 and 0x93A1E0 only in part. Frozen `l30g20/prop0.txt`, sha starts 2218891414b4. Blind input `l30g20/blind/in0.txt`, no draft name in it [verified: `bl.py` and a search].
- Event types [verified: jump table 0x583BCC, index bytes 0x583BE0]: 0x583AB0 sends 0xC1E40001 and 2 to 0x582930, 3 to 0x583050, 5 and 0xA to 0x5835C0, 6 to 0x583120; 4, 7, 8 and 9 do nothing there. The words sound, visibility and effect come from the allocation tags Animation/ClipEvent/Sound, Visibility, Effect and StopEffect; that these tags belong to types 3, 6, 5 and 0xA was not read at their constructors [inferred, fits the callees].
- Arguments [verified: raw instructions with every push]: context first, event second for the three event functions, two floats after them are not read; 0x9442D0 gets text, 0, surface, 0 (0x583103 to 0x583108); 0x95F520 gets color, 0.0, 0, 0; 0x583EB0 source, destination, flag; 0x5841C0 and 0x584230 clip data, rig, output array, and a fourth that is not read (0x5841EC, 0x5841FD).
- Polarity read twice [verified]: 0x583120 above 0.000015 = visible (jbe at 0x58329D goes to 0); 0x95FCB0 with 1 = visible, because 0x78D360 passes 1 when the hidden bits 5 are clear; debug byte 0 = the normal path (je at 0x58323A). 0x583EB0 flag 0 = (-1, 1, 1, -1) (jne at 0x583F33 keeps the other constant); 0x584010 has the flag 0 for species 0x100 and for no value (0x584052 to 0x58406A: and 0xCF00, je, cmp 0x100, jne).
- 0x583EB0: the reason for "position" is that 0x584010 uses it on offset 0 of a joint and 0x583F50 on offset 0x10, and the signs of both fit a mirror over the same axis (rotation -x, y, z, -w is the same as x, -y, -z, w) [verified: constants; meaning inferred].
- 0x8CDB555B is the FNV-1 hash of effectName [verified: `t/fnv.py`].
- Weak spots for the judge: 0x583120 (bit 31 at 0x2C of the animation component: 0x941DFD sets it, not read; the component of the mask 0x11E90FC), 0x583050 (the object at 0x14 of the track manager), 0x5834D0 (the value 3 in the key), 0x5841C0 and 0x584230 (the value at 8 as a format version is [inferred]).

EA bug candidate, weak: 0x5835C0 starts the effect also when the target object or joint is missing, and it does not use the result of the attach (0x583775) [verified]. A new effect object would then play where it was made, probably at the corner of the world, so a player would only miss the effect [inferred, not run; the place was not read].

## Batch 30-19, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows (action high for 5, medium for 0x5823D0 and 0x582430, medium to high for 0x582930; names mostly low). No row rejected, three names and six texts corrected. The frozen file `l30g19/prop0.txt` is not changed (sha c90610135ed2); the corrected rows are in `l30g19c/prop0.txt` (sha starts 0b9abba6ea53, written by `t/fix319.py`), and `addlane.py` ran twice on `l30g19c` with the same result. The new names and corrected texts were not read blind.
- 0x5825E0 and 0x582610, the flag is connectToBone [verified: disassembly and script]: 0x957910 gives the flag of the child entry to 0x76F8D0, which returns it as the ref parameter connectToBone of the script call Slots_GetParentSlotImpl. The bone attach 0x95B4E0 passes 1, the slot attach 0x95B460 passes 0, and the load 0x95ABA0 looks the slot up as a bone (0x951F10) when the saved flag is 1. Were Transform_AttachToSlotFlag0 and Flag1, now Transform_AttachConnectToSlot and Transform_AttachConnectToBone.
- The draft had the test of slot flag 2 WRONG [verified: je at 0x95A688]: with connectToBone 0 a slot whose flag 2 is SET is refused (code 4). 0x953170 sets that flag on slots it makes for a bare bone. Corrected in the text.
- The codes of 0x95A360 are the script enum TransformParentingReturnCode [verified]: 4 ParentSlotUndefined, 5 ParentSlotNotContainment, 6 ContainmentViolation, 7 ParentChildCycle, 0x7D1 to 0x7D3 no parent, no slot, slot not on the parent. Argument 5 is occupySlot, so bit 6 of the event means "occupy the slot" [verified for the code path].
- 0x582660, "owner" holds [verified]: 0x568900 fills the context: 0 the clip controller, 4 its namespace map, 8 the object at 0x1C of the controller, 0xC the target map (0x4F0), 0x15 the mirrored byte 0x5F9. 0x569160 compares slot 0x24 of the same object with the targets to tell the owner from other objects.
- 0x5828E0 [verified]: its constructor 0x93B020 names the two arrays Objects/SpecificationFields and Objects/SpecificationStorage.
- 0x5826D0: "rig" and "mirrored" hold (the pair index at 0x54 is written by 0x576030 and used by 0x577EA0) [verified]. RigObject was our word, so now Object_GetMirroredJointHash. If joints with -1 stay after 0x576030 is still open.
- 0x582930, mirror math [verified as instructions, meaning inferred]: 0x582F0A to 0x582FEB turns the matrix into a quaternion, changes the sign of two of its parts and of the x of the position, and builds the matrix again; a mirror over the x axis. The blind reader read the same.

What sets bit 5 (put back) [verified: disassembly]:
- The flags at 0x1C come from the clip resource, 32 bits at 0x14 of each event (0x57F88E). For event versions below 0x102 they are added to the default of the constructor instead (0x57F896): 0x46 for a parent event (0x57F330, no bit 5) and 0x26 for an unparent event (0x57F420, WITH bit 5).
- So with a version below 0x102 every unparent event asks for put back, but the parent event makes a record only when its own data has bit 5. Without it 0x582930 finds no record and does nothing: the prop is not even detached. This is the candidate at 0x5829C3, and here it needs no fault in the clip, only an old version.
- Not answered: if EA clips use bit 5, and if any EA clip has an event version below 0x102. No clip was read. Copies to count in: `game-copy/packages/ep3-1218/FullBuild_p06.package` and `ep9-1218/FullBuild_p18.package` of the main checkout (clip type 0x6B20C4F3; the event list is at 0x18 of the clip data: version at 4, count at 8). The base game packages have no copy, so a count of zero there says nothing about old base game clips.

Count over the installed EA clips (given by the main session on 2026-12-25, not repeated here): of all 37152 clips only 3 unparent events exist, all with bit 5, and all event lists have version 0x103: a2o_bathtub_ducky_unparent, c2o_bathtub_ducky_unparent, a2o_hammer_pickUpFromToilet_hammer. So in normal play the bugs in 0x582930 can only hit the bathtub ducky and the toilet hammer, and the old version route to 0x5829C3 cannot happen with EA clips. Script code and custom clips were not checked. This closes the "Not answered" point above.

EA bug candidates in 0x582930, verdict (code verified, not run; reach open until the clips are counted):
- 0x582A36: the record resolves the old parent by its id (0x5815D0) and gets null both for "had no parent" and "parent is gone"; the second case then uses the relative matrix as a world transform (0x959D30, the function the script call Objects_SetTransform uses) [verified]. For a player [inferred]: the prop jumps to near the corner of the world when its table is deleted while the Sim holds it.
- 0x5829F7, 0x582A24: result ignored [verified]; every refusal of 0x95A360 before 0x95A75C leaves the object on its present parent [verified]. For a player [inferred]: the prop stays in the hand when its old slot is taken or gone.
- 0x5829C3: see above. For a player [inferred]: the prop stays in the hand after the clip.

## Batch 30-19, notes of the draft (judged, see above; the polarity of slot flag 2 below is WRONG)
0x5823D0, 0x582430, 0x5825E0, 0x582610, 0x582660, 0x5826D0, 0x5828E0, 0x582930. All 8 listings were read; of 0x582930 the vector math that mirrors the matrix (0x582C9A to 0x582FF8) was only skimmed. Frozen `l30g19/prop0.txt`, sha starts c90610135ed2. Blind input `l30g19/blind/in0.txt`, no draft name in it [verified: `bl.py` and a search]. The allocation text Animation/ParentEvent/SceneEntityParentRecord stands there, so a match on "parent event" is no proof.
- Arguments [verified: raw instructions]: 0x5826D0 object, name hash, status (0x582AE1); 0x5825E0 and 0x582610 parent, slot, matrix, 1, byte 0x50 of the record (0x5829DC to 0x5829F2, 0x582A09 to 0x582A1F); 0x582930 context first, event second (0x583B78), the two floats after them are not read. The last two arguments of 0x95A360 are the flag at 0x1C and 0 at 0x20.
- Polarity read twice [verified]: 0x5826D0 status 0 = found (neg, sbb, and, add at 0x582728); 0x582430 result true = mode 2 without waiting (je at 0x5824A3 goes to the waiting path); 0x582930 bit 5 not set = only detach (je at 0x5829B2); a mirrored joint hash of 0 stops the attach (0x582B1D).
- 0x95A360 [verified: disassembly]: argument 4 not 0 checks that the slot is in the list of the parent (0x951EA0, code 0x7D3); 5 not 0 needs an empty containment slot (type query 3, codes 5 and 6); 6 equal to 0 needs bit 2 at 8 of the slot (code 4), and 0x953090 keeps it in the child entry, from where 0x952560 copies it to byte 0x51 of the record. The bone attach 0x95B4E0 passes 1, the slot attach 0x95B460 passes 0.
- Weak spots for the judge: 0x5825E0 and 0x582610 (what flag 6 means, hence only Flag0 and Flag1 in the names), 0x582660 ("owner": what the objects at 8 and 0xC of the context are), 0x5828E0 (class word from the name ~Objects_SpecificationFields for 0x93B020, which was not read), 0x5826D0 ("rig": the component at 0x11DC484 was not read), 0x582930 (bit 6, "containment").

EA bug candidates in 0x582930 (not run; which clips set bit 5 was not read):
- Old parent deleted while the Sim holds the object: the record of an object that had a parent holds its matrix relative to the parent (0x9576B0 reads 0x10 and 0x20 of the transform); only without a parent it holds the world matrix (0x959060). When the parent is not found any more, 0x582A36 detaches the object and sets that matrix with 0x959D30 without a test for the parent id [verified: disassembly]. For a player [inferred]: a prop taken from a table or counter that is sold or removed during the animation would jump to near the corner of the world (0, 0, 0). Needs a parent deleted between the two events, so rare. Not read: 0x959D30 to its end.
- The result of the attach to the old slot is not used (0x5829F7, 0x582A24) [verified]. When the old containment slot is taken by then (code 6) or gone (0x7D2, 0x7D3), the object is not detached, and the record is freed. For a player [inferred]: the prop stays in the hand of the Sim until something else moves it.
- Bit 5 set but no record: nothing is done, also no detach (0x5829C3) [verified]. Needs a clip whose parent event has no bit 5 but whose unparent event has it [inferred: a fault in the clip data], or a second unparent.
- 0x5826D0: a joint without an opposite gives -1 (0x5756D0), and 0x575690 then reads 0x14 bytes before the joint array without a test [verified]. If the rig load 0x576030 leaves joints with -1 was not read, so reach is open.

## Batch 30-18, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows (low confidence for 0x581F40, medium for 0x581AD0 and 0x581CE0, else high for the action). For 0x581F40 it swapped the two halves of the id; the raw instructions show the first argument goes to 0x10 [verified]. The answer in `out0.txt` is shortened by the judge. The frozen file `l30g18/prop0.txt` is not changed (sha c49aceb2fed5); three corrected texts are in `l30g18c/prop0.txt` (sha starts 3293564e0e4b, written by `t/fix318.py`), and `addlane.py` ran twice on `l30g18c` with the same result. No name changed, no row rejected. The corrected texts were not read blind.
- NamespaceMap and SceneEntity stood in the blind input, so a match on those words proves nothing. The proof is the allocation texts [verified].
- 0x582270, the values: both players hand them to slot 0x14 of the object at 0x1C of the controller. For the animation component that is 0x940180 (table 0x10433EC): track number, controller, mode, blend in, blend out, flag, controller to wait for, wait flag, flag. Mode 1 calls 0x567830 (replace the queue), 2 calls 0x5679A0 (play now), else 0x566CB0 (play or queue); the last flag becomes bit 8 of the entry, which makes an ended clip hold its pose [verified: disassembly]. That the slot is this one for every controller is [inferred]. "ControllerGroup" stays our word [inferred].
- 0x582320, "master": 0x582430 starts the controller at 0x10 first, with itself as the one to wait for. When that returns true, the list is started with mode 2; when false, the list is queued to wait for the first one [verified: 0x58248A to 0x5824D5]. So the role is shown; the word stays ours.
- 0x582320, the dropped last flag: a second controller that comes in through 0x582320 loses the hold pose flag, while the direct calls of 0x582270 at 0x7F9E0F and 0x7F6F11 also pass 0 or keep it as the caller wants [verified]. If two controllers of one group can both be sent to 0x582320 was not read; weak bug candidate, no player effect known [inferred].
- 0x581F00: it is the base destructor of the actor entity of a state machine. 0x803FB0 allocates 0x28 bytes with the text SACS/StateMachineDriver/Walker/ActorInst and sets table 0x101FFFC, whose deleting destructor 0x800A40 calls 0x581F00 [verified].
- 0x581F40, the "owns" bit: at the four calls in 0x849BF0 and 0x849D40 the entity is new, with flags 0x40000001 and no id, so bit 2 is clear. At 0x8033C8 the bit is set from the save by 0x800790 just before, on purpose for the id that follows [verified]. So no caller hands ownership to a wrong object, as long as the entity in 0x803320 is still new there [inferred].

EA bug candidate 0x581750, verdict: it CAN happen, very rarely [each code step verified, the whole chain inferred, not run].
- The clip id comes from a counter at 0x114F590 that starts at 1 in the exe and goes up by 1 in 0x565A80 for every controller. Only 0x565AC0 and 0x565ACB name that address [verified: byte search of the image]. So it is not saved, not reset in the running game, and not moved past the ids that a load brings back; 0x5658C0 writes the saved id straight to 0x20 [verified].
- After a restart of the game new controllers count from 1 again and later pass the ids of clips that came from the save. A loaded clip that still plays can then share its id with a new clip [inferred from the above]. Loading in the same run is safe for ids of that run, because the counter goes on.
- 0x5828B0 and 0x566240 return the first controller with the id over all tracks of the Sim and test nothing else [verified]. So after the next save and load both entries of the state machine find the same clip, and the second merge gets old = new: 0x569420 calls 0x581750 with the entity that is already in the map, which clears its object id (0x5817F6 to 0x5817FD) [verified].
- That entity is also the actor of the state machine (0x8040B0, entity at 8) [verified]. For a player [inferred]: after the second load the state machine has lost its Sim or prop, so the animation stops or a prop stays behind.
- Needs all of: a restart, a loaded clip still playing when the counter reaches its id, the new clip with that id on the same Sim and in the same state machine, and a save while both play. No case was seen. Also the first wrong step alone (two clips with one id) makes the second entry follow the wrong clip.
- Not read: the code that writes the entries to the save (0x800CB0 was read only to 0x800F1D), so that both entries are written is [inferred].
- Possible fix, not built: skip 0x581750 when old = new, or move the counter past every loaded id in 0x5658C0. Hook safety was not checked.

## Batch 30-18, notes of the draft (judged, see above)
0x581AD0, 0x581CE0, 0x581F00, 0x581F40, 0x582010, 0x582090, 0x582270, 0x582320. All 8 listings were read, and the code around the direct callers except some of 0x582010 and 0x582090. Frozen `l30g18/prop0.txt`, sha starts c49aceb2fed5. Blind input `l30g18/blind/in0.txt`, no draft name in it [verified: `bl.py` and a search]. The allocation texts NamespaceMap/SceneEntityRecord and SceneEntity/SceneEntityParentRecord stand there, so a match on NamespaceMap or SceneEntity is no proof.
- Arguments [verified: disassembly]: 0x581AD0 and 0x581CE0 save context first (0x58220D, 0x568516), the second one is not read by the entity code; 0x582090 name hash, entity (0x5694BD); 0x581F40 the 64 bit id, low half first (0x849DBB); 0x582270 and 0x582320 controller, two 32 bit values, two floats, two bytes (0x7F9DF2 to 0x7F9E1C).
- Polarity read twice [verified]: 0x582090 true = added, false = hash 0, no entity or hash already there; 0x582320 stores the master when 0x10 is null, else adds to the list; 0x581F40 does nothing for the same id; 0x581AD0 changes old flags only when bit 0x40000000 is not set (0 to 1, 1 to 3, 2 to 7).
- Groups [verified: allocation texts]: 0x7F36F0 makes the SynchronizationGroup (ctor 0x582570, table 0xFCB894, list text Animation/SynchronizedControllerGroup/mSlaves); 0x7F3740 makes the SequencedControllerGroup (ctor 0x582520, list text mControllers). 0x582270 is called on both. 0x582430 plays the synchronized one, 0x5823D0 the sequenced one, both through slot 0x14 of the object at 0x1C of the controller; the only caller is 0x7F4300.
- Weak spots for the judge: 0x582270 (class word ControllerGroup, the meaning of the values), 0x582320 ("master"; the last byte is dropped for a second master, reason unknown), 0x581F00 (why a second destructor), 0x581F40 (it does not clear bit 2 "owns", so a new id would take over the ownership; no caller was checked for that).

EA bug candidate 0x581750, the two open questions (not run):
- 0x7F9500 can not cause it by itself [verified: disassembly]. It asks 0x93EBE0 for the clip, which allocates a new ClipController each time, makes a new map for it (0x7F972D), and adds one entry (0x7F9F01) with byte 0xC = 1, "already merged" (argument 4 of 0x7F6BC0, pushed at 0x7F9EDD). So 0x806010 skips entries made in play.
- Only entries read by 0x806290 start with byte 0xC = 0, so a merge happens only after loading, once per entry [verified].
- An entry finds its clip by the object id and the clip id at 0x20 (0x93DF70, 0x5828B0) [verified]. So two unmerged entries for one clip need two live clips of one actor with the same id in the save [inferred]. The clip id is saved and loaded as it is (0x565830, 0x5658C0) [verified].
- Open: where the id at 0x20 comes from (ctor 0x565A80) and if that counter goes on after the highest loaded id. If it starts again after a load, a new clip can get the id of a clip that still runs from the save, and the next save could hold such a pair. The save code 0x801650 was read only in part. Until then: reach not shown, likely not reached [inferred].

## Batch 30-17, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for 7 of 8 rows (low confidence for 0x581700, else medium or high). For 0x581910 it said the opposite of the draft, and the reader was right. The frozen file `l30g17/prop0.txt` is not changed (sha 3e0d66a532ff); two corrected rows are in `l30g17c/prop0.txt` (written by `t/fix317.py`), and `addlane.py` ran twice on `l30g17c` with the same result. No name changed, no row rejected. The corrected texts were not read blind.
- 0x581910, bit 4, the draft was wrong: the jump at 0x58193F skips the set when the parent is NOT found. So the bit is set when there is no record, the parent id is 0, or the parent is found [verified: raw instructions]. It seems to mean "the old place is known" [inferred].
  - Readers: `t/bit4.py` searched all functions of the exe for a test of bit 4 at offset 0xC. Of the functions that call the SceneEntity or NamespaceMap code only 0x581910 itself tests it [verified: search]. 19 other functions do so on other classes, by their address [inferred, not read]. The load 0x581AD0 turns the old format value 2 into 7, so it sets the bit too (0x581B5B) [verified].
- 0x581510, bit 2: 0x5818E0, 0x581EA0 and 0x581D80 act on the object only with this bit, and 0x5835C0 and 0x7FA220 set it just before they store an object they made (0x583693, 0x7FA295) [verified]. So it means "owns the object" [inferred, strong]. The name stays.
- 0x581750, reset of the old entity: the release runs the destructor 0x581FC0, which calls 0x581D80; without an object id that does nothing [verified]. So the object that the new entity uses is not deleted.
- 0x5818E0, callee 0x5815F0: it puts the id into the queue of the animation manager (0x572450) when bit 8 at 0x28 of the manager is set, and deletes the object at once when it is not set or there is no manager (0x581664 to 0x5816F2) [verified]. What sets bit 8 and who empties the queue was not read.

EA bug candidate 0x581750, after this check [code verified, reach inferred, not run]:
- Two maps can share an entity [verified]. The load of a state machine 0x806290 makes a map for each clip entry and fills it with the entity at 8 of the actor handles of the state machine (0x8040B0, call at 0x8064D2). So all entries of one state machine that name the same actor hold the same entity.
- The map of a clip comes from its own load (0x582120) with new entities, so the first merge is safe. After it the clip map holds the entities of the state machine [verified: 0x581791 stores the new one].
- Reach: a second merge into the same clip with an entry that names the same actor would hit old = new. An entry is marked as done after its merge (byte 0xC, 0x806010), so this needs two entries with the same object id and clip id [inferred]. Whether a save can hold such a pair was not read.
- For a player [inferred]: a prop that the animation made would stay in the world after loading, or the Sim would animate without the prop. Next check: 0x7F9500 near its call of 0x806240 (0x7F9F01), can it add two entries for one clip; and the writer of the entries.

## Batch 30-17, notes of the draft (judged, see above; the polarity of 0x581910 below is WRONG)
0x581510, 0x5815A0, 0x581700, 0x581750, 0x581890, 0x5818E0, 0x581910, 0x581960. All 8 listings and their direct callers were read, 0x582930 only at the calls. Frozen `l30g17/prop0.txt`, sha starts 3e0d66a532ff. Blind input `l30g17/blind/in0.txt`, no draft name in it [verified: `bl.py`].
- Class SceneEntity, 0x20 bytes, table 0xFCB7EC [verified: allocation texts at 0x582120 and 0x5835C0]. Fields: count 4, flags 0xC, object id 0x10, parent record 0x18 (0x60 bytes: parent id 0, slot hash 8, matrix 0x10, bytes 0x50 and 0x51) [verified].
- Arguments [verified: disassembly]: 0x581750 name hash, entity (0x5694AE); 0x581960 save context first (0x581D5E pushes it last), the second one is not read; 0x581910 is 1 at both callers; 0x5815A0 the record (0x569475, 0x582C48).
- Polarity read twice [verified]: 0x581510 with an object id: true = the bit equals the argument; 0x581750 clears the old entity when both objects are the same (jne at 0x5817ED skips the clearing); 0x581910 sets bit 4 when the parent is NOT found.
- Weak spots for the judge: 0x581510 ("owns" is [inferred], hence only Flag2 in the name), 0x581910 (bit 4: no other reader was found in 0x581000 to 0x584000, the rest was not searched), 0x581750 (reason for the reset), 0x5818E0 (0x5815F0 deletes at once or by the queue 0x572450).
- 0x581810 and 0x5815F0 have no name in `other.csv`; they are not ours.

EA bug candidate, code [verified: disassembly; not run], no player effect known:
- 0x581750 does not test whether the old and the new entity are the same one. Then it would clear the object id of the entity that stays in the map, and an owned prop would be neither found nor deleted. Reach: 0x569420 skips the merge when both maps are the same, and its caller 0x806010 merges the map of a state machine into the map of a clip and marks the entry as done (byte 0xC) [verified]. So it needs two maps that share an entity; none was found, but the makers of the map at 0x10 of that entry were not read [inferred: not reached].

## Batch 30-16, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows: high for 0x5813C0, medium for the rest. The frozen file `l30g16/prop0.txt` is not changed (sha e04ef71ab91b); one corrected row is in `l30g16c/prop0.txt` (written by `t/fix316.py`), and `addlane.py` ran twice on `l30g16c` with the same result. One name changed (0x5814D0), no row rejected. The new name was not read blind.
- 0x5814D0, was ClipTargetEntry_SetOrMatchFlag1: now SceneEntity_SetOrMatchFlag1. The namespace map load 0x582120 allocates the entry with the text Animation/NamespaceMap/SceneEntity, sets table 0xFCB7EC, flags 0x40000001 at 0xC and the object id at 0x10 [verified]. Bit 1: 0x7FA220 (SACS_CreatePropNode) goes on only when it is set (0x7FA276), and 0x581510 refuses to set bit 2 without it [verified]. So bit 1 seems to mark a prop that the animation makes itself, and bit 2 that it owns the object [inferred].
- For the merge: 0x581D80 is called AnimSceneObjectHandle_DestroyObject in another lane; slot 0 of the same table 0xFCB7EC, 0x581FC0, calls it [verified], so SceneEntity fits better. Not changed here.
- 0x580D20: the reader guessed that a new object is made. 0x951750 is a search by hash over the slots and makes nothing [verified]. That the found slot has the table near 0x10440CC stays [inferred].
- 0x581090, "node": the caller 0x93F920 gets the object by a query for type 0x87EB0331 (0x93FC81). Table 0xFC138C answers with that type in slots 0 and 4, and its slot 8 is the look-at evaluation 0x558FD0 [verified: table and code]. So the argument is the look-at node.
- 0x581270: the jump table 0x5813AC gives states 1 to 4 in the order of the code [verified: data].

EA bug candidates after that (nothing was seen in the game):
- 0x580DE0, a stopped look-at cannot be enabled again: NOT refuted, real in the code [verified: disassembly and decompiled code]. 0x58116C sets bit 2 (or eax, 2 at 0x581165); it clears nothing. All uses of offset 0x24 from 0x57F000 to 0x581600 were listed: no write to a task clears bit 1 or bit 2. So after a hard stop the enable returns true at 0x580DE7, and the manager drops the task (0x5813C0).
  - Reach [verified: code]: SimRoutingComponent.DoRoute sets the routing look-at once at the start of a route to an object (SimRoutingComponent.cs:1577) and clears it at the end (1662). SimUpdate.cs:229 calls ProcessEnvironmentLookAts again and again during the route. With the target in another room that stops the task hard (LookAtManager.cs:325 to 327), and the EnableIt at line 331, once the Sim is in the room, does nothing.
  - What a player would see [inferred]: a Sim who walks to an object in another room does not look at it after entering the room; the Sim looks at something else or straight ahead until the route ends. When the route starts in the same room the look-at works. The interaction look-at (lines 308 to 314) has the same fault, but is mostly set after the route, so it is hit less often [inferred].
  - A fix would make a new task instead of enabling the old one. Not built, not asked for.
- 0x580BF0 and 0x580DEC, joint filter tested with OR: real in the code [verified: or at 0x580C7A, 0x580CAD, 0x580CE0, 0x580DE9]. "Wrong target" is refuted as far as the code was read: the list is sorted by priority, all tasks pass the first test, and 0x93F920 takes the first one, so the Sim looks at the target with the highest priority. With AND a torso task of lower priority would come before a head task of higher priority. What is left: torso, head and eyes can not follow different targets, but the only user hands one target to the node anyway [verified: one call at 0x93FCBF]. A task with filter 0 could be enabled, but the choice skips it (0x580C29) [verified].

## Batch 30-16, notes of the draft (judged, see above; 0x58116C is read there)
0x580D20, 0x580DE0, 0x580E50, 0x580E90, 0x581090, 0x581270, 0x5813C0, 0x5814D0. All 8 listings were read and the code around most direct callers; 0x5810C3 and 0x58128E inside the rows themselves. Frozen `l30g16/prop0.txt`, sha starts e04ef71ab91b. No draft name is in the blind input [verified: `bl.py` and a search for look-at words].
- Arguments [verified: disassembly]: 0x580E90, 0x581270 the clock of the manager (0x5814A6); 0x5813C0 the time step (0x94119A); 0x580E50 hardStop (0x743C2A, LookAtTask.cs:328); 0x581090 the node (0x93FCBE); 0x5814D0 bit 1 of the source entry (0x56948C).
- Polarity read twice [verified]: 0x580DE0 true = already enabled or inserted; 0x5814D0 with an object id: true = the bit equals the argument.
- The slot tables of the slot component are near 0x10440CC. Slot 0xC there is 0x951330, which returns this for type 1 or 3, else 0 [verified]. That 0x580D20 gets a slot of these tables is [inferred].
- Weak spots for the judge: 0x5814D0 (class and bit have no known meaning), 0x580D20 (the type query, what slot 0x10 says about the slot), 0x581090 ("node" comes from the caller only).

EA bug candidates, code [verified: disassembly and decompiled code]; no visible effect was seen in the game:
- 0x580DE0, a stopped look-at cannot be enabled again: a stop sets bit 2 and state 5 (0x580E50), and the enable returns true without a change because bit 1 is still set. The manager then drops the task (0x5813C0). No write that clears bit 1 was found in 0x580000 to 0x581510; the write at 0x58116C was not read [so inferred]. Managed LookAtManager.ProcessEnvironmentLookAts (LookAtManager.cs:295 to 333) stops the interaction and routing look-ats hard when the Sim and the target are in different rooms and enables the same task again when the rooms match. A player would see a Sim who walked in from another room not look at the target of the interaction or route any more, until a new look-at is made [inferred]. Next check: 0x58116C, and how often the look-at is set before the rooms match.
- 0x580C7A, 0x580CAD, 0x580CE0 in 0x580BF0 (named in another lane) and 0x580DEC: the joint filter is tested with OR instead of AND, so the test never fails. The active tasks are not grouped into torso, head and eyes, but stay in the order of priority. 0x93F920 uses only the first one, so a Sim could look at another target than meant when two look-ats run at once [inferred], hardly visible.

## Batch 30-15, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows: high for 0x580A90 and 0x580AF0, medium for the rest. No name changed, no row rejected. The frozen file `l30g15/prop0.txt` is not changed (sha d3a9aa771d6b); the purpose text of 0x580800 is corrected in `l30g15c/prop0.txt` (written by `t/fix315.py`) and was not read blind. `addlane.py` ran twice on `l30g15c` with the same result.
- 0x57EE40, 0x57EEF0: the jump table gives type 4 and type 7 [verified: data at 0x57EFD0]. What kind of node they were stays open; the names claim only the number. 0x57E7D0 reads three 32 bit and one 64 bit number, then lists of records with three 32 bit and one 64 bit number [verified].
- 0x580800: the third axis is the row at 0x20 of the matrix from 0x959060, the same matrix that Objects_GetTransform (0x744A80) returns [verified]. That it is the forward axis is [inferred].
- 0x580AF0: among equal priorities the new task goes before the older ones [verified]. A task that is in the list with another priority is not noticed [verified].
- 0x580BA0: the reason for the reset stays [inferred].

Use of the look-at state, read to judge the two EA bug candidates:
- 0x581090 does not read the state, the duration or the progress. It copies only the target object id (0x40, 0x44) and the joint of the target slot (0x48) into the look-at node [verified].
- Its only caller 0x93F920 takes the first active task that is not in state 5 (0x580250), so a task in state 4 still hands in its target [verified].
- The look-at node evaluates in 0x558FD0. With a target its weight goes up, without one down, by time / 0.5, held between 0 and 1; the 0.5 at 0x114F2B0 has the label "Ramp In/Out Time" (0x5729A1) [verified]. That the weight written at 0xF0 is the one read at 0x70 in the next frame is [inferred].

EA bug candidates after that:
- 0x580800, duration 0 in state 2: real in the code [verified: disassembly, also seen by the blind reader]. The head jump is refuted as far as the code was read: the fade does not use the duration. What is left: the Sim starts to turn the head back at once and not after the look away time [inferred], hardly visible.
- 0x580BA0, a task in state 4 counts as not started after the reset: real in the code [verified: 0x581328, the blind reader also saw that no special value is left out]. Turning back twice is refuted as far as the code was read: the target is still set in state 4. What is left: the Sim looks at the target for up to one look away time longer, once after a save or each 3600 of the clock, and event 2 is sent twice [inferred]. Hardly visible.
- Neither was seen in the game. Both are too small for a fix.

## Batch 30-15, notes of the draft (judged, see above; the visible effects named here are refuted)
0x57EE40, 0x57EEF0, 0x57EF30, 0x580800, 0x5809D0, 0x580A90, 0x580AF0, 0x580BA0. All 8 listings and their direct callers were read. No draft name is in the blind input [verified: `bl.py` and a search]; the last line of `bl.py` shows only the runtime function CIacos.
- Arguments [verified: disassembly]: 0x57EF30 save context, version, type (it reads its number into the slot of the first argument and drops it); 0x57EE40 and 0x57EEF0 save context, version (0x57EF90, 0x57EFAA); 0x5809D0 the event number (3 at 0x580E70, 5 at 0x581217, 4 at 0x581256); 0x580AF0 the task (0x580E26). The others take only the object.
- Polarity read twice [verified]: 0x580AF0 false = already in the list, true = inserted; 0x580800 goes to "finished" when the distance is 0 (jnp at the test of 0x44); 0x57EF30 true for a type above 9.
- Task fields [verified]: next 8, previous 0xC, owner id 0x10, priority 0x18, joint filter 0x1C, target 0x20, flags 0x24 (1 enabled, 2 finished), state 0x28, duration 0x2C, start 0x30, progress 0x34, handler 0x3C. States: 1 enabled, 2 turning, 3 hold, 4 turning away, 5 done. The list links point to 8 of a task. Slot 0x10 of the target is its field 0x30, which the script sets as the look away speed (0x744100, 0x5800B0); the events are the values of LookAtEvent.cs:6 to 14.
- Weak spots for the judge: 0x57EE40 and 0x57EEF0 (type 4 and 7 have no known meaning, 0x57E7D0 was read only for its shape), 0x580800 (third axis as "forward" is not shown), 0x580AF0 (order among equal priorities), 0x580BA0 (reason for the reset is [inferred]).
- EA bug candidates, code [verified: disassembly; not run], visible effect NOT verified, because the code that uses progress and state (0x581090, called at 0x93FCBF) was not read:
  - 0x580800: in state 2 the progress is set to 0 before the duration is multiplied by it, so the duration is always 0 and the next updates end the task at once (0x581270). Reached from StopLookAtTask, the queue flush and the outside-view case. A player would see the head jump back when a look-at is stopped while the Sim is still turning to the target [inferred].
  - 0x580BA0: a task in state 4 whose start time falls below 0 looks like "not started" to 0x581270, so the turn back begins again and event 2 is sent twice. Reached once per 3600 of the clock and at each save. A player would see the head turn back twice right after a save [inferred]. The event itself does no harm: the only handler found that tests events is a debug one that looks at event 1 (LookAtEventHandler.cs:14) [verified: text search].

## Batch 30-14, result (1 row)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for 0x57D670 with high confidence. The frozen file `l30g14/prop0.txt` is not changed; the corrected text is in `l30g14c/prop0.txt` and was not read blind. The name did not change.
- Caller 0x550600 [verified: disassembly]: 0x70 to 0x7C are the joint list of one chain of the rig (list at 0xAC, 0x4C bytes each) and its length (0x5511EC to 0x551216); 0x40 is the model position of the joint at 0x3C of the chain, the pole point (0x55333D), or 0 when that is -1, which the caller allows only for chains of at most 1 joint (0x553347 to 0x553352); 0x50 and 0x60 are the blended target position and unit rotation; 0x80 is the number at 0x48 of the chain; 0x84 is always 0, 0x88 always 0.001, 0x8C always 0.01 (0x550B59 to 0x550B73); 0x9C is the skeleton at 0x28 of the rig.
- Correction to the notes below: 0x9C is used, for 1 bone, to find the parent.
- Neither the caller nor the rig load 0x57C180 checks the chain length for 2 [verified]. The copies in `game-copy` hold no Sim rig in the readable format (`t/rigs.py`: 159 object rigs of EP9 without chains, 127 Granny files of EP3), so the lengths and the parents of the real Sim chains are open.
- `t/emu14.py` runs the function in Unicorn. It works for 1 and 2 bones, once the mask at 0x11AF670 is set by hand (that the game fills it so is [inferred]). The runs with 3 bones stopped with a memory error, cause not looked at. So the side of the bend and the order of the products for 3 bones rest on the listing and the reader only.

EA bug candidates in 0x57D670:
- 2 bones, rotation from unwritten stack memory: confirmed in the code [verified: disassembly and emulation, the end rotation follows the stack content]. A player would see a hand or foot twisted at random, or a broken mesh when the value is not a number. Reach needs a rig chain of 2 joints; none was found [not verified].
- Angle at 0x84 with an axis not of length 1: real in the code [verified: disassembly], but refuted for the player: the only caller always hands in 0.
- 1 bone without a parent: the read before the start of the array is real [verified: no check of -1 at 0x57D6AD]. Reach needs a chain whose only joint is the root of the rig [not verified].
- New, seen by the blind reader: 1 bone, the target is not turned by the inverse parent rotation (0x57D83B to 0x57D995 multiply in the wrong order) [verified: disassembly and emulation: parent at (5,0,0) turned by 90 degrees, target (6,2,1), the bone lands at (-2,6,1)]. A player would see the body of a Sim pulled to a wrong place, if the parent of that joint is turned. That the one-joint chain is the fifth, the body, and that its parent is ever turned is [inferred], not proven.

## Batch 30-14, notes of the draft (judged, see above)
0x57D670 was read in full. Of the caller 0x550600 only the call and a list of the writes to the record were read, not the values. The record lies at esp+0x700 there; raw code in `l30g13/w/raw550600.txt`, writes at 0x550AF4 to 0x550B73, 0x5511EC, 0x55333D to 0x5536AD.
- Constants [verified: data]: 0xFC123C is 1e-12, 0xF98A58 is 2.0, 0xF9A5AC is 0.5, 0xF98964 is 0.0. The field at 0x9C is read and not used [verified].
- The number at 0x7C also picks the end rotation from a local array (0x57E3E0): entry 1 is filled for 1 bone, entries 1 to 3 for 3 bones [verified].
- Weak spots for the judge: the bone numbers the caller really hands in (0x5511EC), the meaning of 0x40 (pole point), 0x84, 0x88 and 0x8C, the side of the bend, "Ik" (from the lists of 0x44 of the pose), and the order of the quaternion products.
- Possible EA bugs, all [verified for the code of 0x57D670, reach in the caller NOT checked, so no player effect is claimed]:
  - 2 bones: the code skips both solvers and uses entry 2 of that array, which nothing wrote. The end bone would get a random rotation.
  - Angle at 0x84 not 0: the axis is the vector from the first joint to the target without being brought to length 1 (0x57DB74 to 0x57DBF6), so the turn would be wrong unless that distance is 1.
  - 1 bone without a parent (index -1): the transform before the start of the array would be read.

## Batch 30-13, result (5 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 5 rows; high confidence for 0x57CF60, medium for the rest. `blind/out0.txt` is its answer shortened by the judge. The frozen file `l30g13/prop0.txt` is not changed (sha ce0feee9a44d); three purpose texts are corrected in `l30g13c/prop0.txt` (sha starts 0b8e4c44cd39, written by `t/fix313.py`), and `addlane.py` ran twice on `l30g13c` with the same result. No name changed, no row rejected. The corrected texts were not read blind.
- 0x57CF60, "root motion" is now better proven: the node of the RootMotionController (table 0xFC15A4, made in 0x56CB40) evaluates its child and then puts its own position and rotation at 0x10 and 0x20 of the pose (0x55D983 to 0x55D992) [verified: disassembly; 0x57C9A0 has the text RootMotion( for controllers]. The two constants are 1.0 and 0.5 [verified: data].
- 0x57E500: the rotation becomes all zero, not identity [verified; the reader says the same]. That is a start value for a sum: 0x57CF60 sets identity when nothing was added.
- 0x57ECC0, "clip": the load of a namespace map, 0x582120, has two callers only, this function and ClipController_LoadBody 0x569D90 [verified: caller search], and both read two resource keys before it. The old type 3 as a clip stays [inferred], because no text names the old types.
- 0x57E9D0: PhaseMatchedBlendController_LoadBody 0x56A520 also loads two children [verified], and a TransitionController holds two controllers; which of them type 1 was is open. The name says only two children. The reader left out the two 32 bit numbers after the header; they are there (0x57E9F2 to 0x57EA2B) [verified].
- 0x57E9D0, 0x57ECC0: the reader took the second argument for a target object; it is the version [verified: 0x57EF69 to 0x57EFBD, compared with 5 in 0x57ECC0].
- No EA bug found.

## Batch 30-13, notes of the draft (judged, see above)
0x57CF60, 0x57E500, 0x57E970, 0x57E9D0, 0x57ECC0. All 5 listings and the code around the callers were read. No draft name is in the blind input [verified: `bl.py` and a search].
- Arguments [verified]: 0x57CF60 pose and a second value that the code never reads (0 at 0x54D1BF and 0x554CB7, 1 at 0x550837); 0x57E500 only the pose. The three skippers take save context, version: 0x57EF30 pushes them (0x57EF69 to 0x57EFBD), 0x941E10 hands the version to 0x57F000 (0x941EAC).
- Old trees [verified: disassembly]: 0x941E10 calls 0x57F000 for the versions 3 to 6 of its data; version 7 uses 0x583810 instead. All values read go to locals. Jump table 0x57EFD0: types 0, 6, 8, 9 give 0x57E970, 1 gives 0x57E9D0, 2 gives 0x57EB30, 3 gives 0x57ECC0, 4 gives 0x57EE40, 5 gives 0x57EE70, 7 gives 0x57EEF0.
- 0x57EB30 has the name AnimTree_SkipLeafNode in another lane; the first part of our three names follows it.
- Weak spots for the judge: 0x57ECC0 ("clip" rests on the likeness to 0x569D90), 0x57E9D0 (blend is only an example), 0x57E500 (the rotation becomes all zero, not identity; 0x3010 is the sum of the values at 0x2F4 that 0x5753C0 adds), 0x57CF60 ("root motion", as for 0x57CD80).
- No EA bug found.

## Batch 30-12, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for all 8 rows; medium confidence for 0x57CC90, 0x57CCD0 and 0x57CD20, high for the rest. The frozen file `l30g12/prop0.txt` is not changed (sha f0cd3cb0fc22); the corrected rows are in `l30g12c/prop0.txt` (sha starts 17703f35676c, written by `t/fix312.py`), and `addlane.py` ran twice on `l30g12c` with the same result. One name changed (0x57CCD0), no row rejected. The corrected texts were not read blind.
- 0x57CCD0, was RigPose_ClearForBlend: now RigPose_ZeroBonesAndWeights, which says what the code does; the blend stays in the purpose.
- 0x57CD20: the reader took the order source, weight, target, because the listing leaves out the saved registers. The raw code gives source, target, weight [verified: 0x57CD20 to 0x57CD45, and the pushes at 0x554B13 to 0x554B18]. The draft holds. "Face shapes" was only an example and is removed.
- 0x57CD80, sign: when the dot product is below 0 the result is the old sum less rotation times weight (0x57CE0B) [verified]. The reader says the same. "Root motion" stays [inferred].
- 0x57C180: 0xCAB067B8 is the known first number of a Granny file [inferred, from general knowledge of the format; the exe has no text Granny]. So a rig that starts with it is in that older format, and type 0xC244B35 with the same instance would be its converted copy [inferred]. `tools/cc-gen.ts` notes that game files refer to that type at the instance of a rig.
- 0x57BCE0: the new elements are copies of a local that was never written; 0x57B9E0 is an insert of N copies at a place [verified]. The class of the list is ours, the action is not in doubt.
- 0x57CC90: the reader took the first argument for a text; 0x57C9A0 describes a controller (it prints HeldPose), so the draft holds [verified in batch 30-4].

## Batch 30-12, notes of the draft (judged, see above)
0x57B980, 0x57BCE0, 0x57C180, 0x57CC90, 0x57CCD0, 0x57CD20, 0x57CD80, 0x57CE30. All 8 listings and the code around every direct caller were read; callees only in part. No draft name is in the blind input [verified: `bl.py` and a search]. The text NULL and the ten rig names stand there, so a match on Rig is no proof.
- Arguments checked at a caller [verified]: 0x57CC90 controller, string (0x943310); 0x57CD20 source pose, target pose, weight (0x554B19); 0x57CD80 target pose, source values, weight (0x57E5BA); 0x57BCE0 count (0x57C1F1). 0x57CCD0 and 0x57CE30 take only the pose, 0x57C180 only the stream.
- Polarity read twice as raw code [verified]: 0x57C180 returns false for no joints and for an unknown first number (both at 0x57C712), else the byte at 0x14 of the stream. When 0x5769D0 returns false because the skeleton version is above 2, that byte can still be true, so an empty rig counts as loaded.
- 0x57C180: the ten instance ids are the FNV-1 64 bit hashes of the ten names in lower case [verified: computed]. The string at 0x7C is field 0x54 of the skeleton, read only from skeleton version 2 on [verified: 0x5769D0]. The type 0xC244B35 occurs only here in the exe [verified: search]; that it is a converted copy is [inferred].
- 0x57CD80: 0x586880 stores the position at 0x10 and the rotation at 0x20 of the pose (0x587794, 0x587798) [verified]; "root motion" comes from its name in another lane. When the weight sum is 0 the position is still added to the old value, only the rotation is replaced [verified].
- 0x57CE30: the limit at 0xFC149C is 0.005 [verified: data]. Transform of 0x30 bytes: position 0, rotation 0x10, scale 0x20 [verified: 0x57C21A to 0x57C237].
- Weak spots for the judge: 0x57C180 (long), 0x57CD80 (root motion as the meaning, and the rotation sign), 0x57CCD0 (ClearForBlend is a purpose word), 0x57CD20 (face shapes is only an example), 0x57BCE0 (the new elements are copies of unset stack bytes; harmless, because its only caller fills them all).
- Correction to the notes of batch 30-7: the division by the sums at 0x40 (0x57CE4F to 0x57CEB9) is in 0x57CE30, not in 0x57CD80 [verified].
- No new EA bug with a player effect found.

## Batch 30-11, result (8 rows)
The blind reader (`ts3-lean`, input file only, neutral brief) described the same action for 7 rows. For 0x57B360 it said the opposite, see below. Confidence: low for 0x57B4A0, medium for 0x57B4F0, high for the rest. The frozen file `l30g11/prop0.txt` is not changed (sha f7e583f1e71d); the corrected rows are in `l30g11c/prop0.txt` (sha starts 83cdafc0941b, written by `t/fix311.py`), and `addlane.py` ran twice on `l30g11c` with the same result. One name changed (0x57B7B0), no row rejected. The corrected texts were not read blind. `out0.txt` is a shortened version of the answer in the four fields.
- 0x57B360, disagreement: the reader said 1 when any index is below 0. Read again as raw instructions: each compare with 0 is followed by jge to 0x57B3A2, which returns 1; only when all seven are below 0 it falls through to the 0 at 0x57B39F [verified: disassembly]. The draft holds and the row was added on that, not on agreement; `evidence_2` in the csv keeps the name of the reader, which says the opposite.
- 0x57B4F0, order of the ids: the table 0x57B580 holds 0x57B55F, 0x57B557, 0x57B54F, 0x57B54A, so 0x54E55FB3 gives 3, B4 gives 2, B5 gives 1, B6 gives 0 [verified: data]. The reader could not see the table and guessed the rising order. The sorted list: 0x6D8BD0 is a binary search for the first entry not below the id [verified].
- 0x57B4A0: 0x5EC9E0 looks the key up in the object that 0x5EC820 fills from the resources with the text Species Definitions, after changing seven fixed instance ids to three others, and returns the first number of the record, 0 when there is none (0x5F3A00) [verified]. 0x584010 masks that number with 0xCF00 and compares it with 0x100, the human bit of CASAgeGenderFlags [verified: 0x584052]. So not 0 means a rig with a species definition; Sims and pets as the meaning is [inferred].
- 0x57B7B0, was RigIkChain_ctor: now JointIndexCollection_ctor. Other lanes call the copy ctor 0x57BC30 and the fill 0x57BE50 of the same 0x4C byte object JointIndexCollection [verified: they copy 0x10 to 0x48 too, and 0x57C0F0 hands the object on to 0x57BF10]. The text belongs to the list at 0, so the word for the whole object stays [inferred]. The reader saw the text too, so its match is no proof.
- 0x57B7B0, the fields: the blend 0x550600 takes the list at 0 as the joints of the chain, its first entry as the start and 0x48 as the length of the bone range (0x5508E3 to 0x55090D), and 0x3C as an index into 0x30 byte bone transforms, -1 for none (0x553324) [verified]. The eleven numbers at 0x10, and 0x40 and 0x44, were not traced.
- 0x57B4F0 tells the two cases apart only by the number 4: a CAS list of exactly three entries would be taken for a rig without one [verified for the code]. The length of the list was not read, so no player effect is claimed.

## Batch 30-11, notes of the draft (judged, see above)
0x57B360, 0x57B3B0, 0x57B4A0, 0x57B4F0, 0x57B6B0, 0x57B6F0, 0x57B730, 0x57B7B0. All 8 listings were read, and the callers 0x93F510, 0x574E20, 0x57B9E0 (in part), 0x57BCE0, 0x57C0F0 and 0x57C180. No draft name is in the blind input [verified: `bl.py` and a search]; the allocation text Animation/JointIndexCollection and the bone names stand there, so a match on those words is no proof.
- Class [verified: disassembly]: the ctor 0x57B870 sets table 0xFC3310, the skeleton at 0x28, the lists LocalBindPose at 0x8C, WorldBindPose at 0x9C and IkChains at 0xAC (allocation texts), the look-at indexes 0xBC to 0xE4 to -1 and 0xE8 to 0. 0x57C180 loads a rig and ends with 0x57B3B0 (0x57C601) on the same object.
- Arguments checked at a caller [verified]: 0x57B4F0 the hash (0x574E2A), 0x57B6B0 first, last, value (0x57BA84), 0x57B6F0 destination, count, value, and a fourth (0x57BA9E), 0x57B730 first, last, destination (0x57BD30). The others take only the object.
- 0x57C180 reads per chain a list of joints, eleven numbers at 0x10, then 0x3C, 0x40, 0x44, 0x48 [verified]; what the numbers mean was not read.
- The list behind 0x5C9480 and 0x5CF6A0 (0x1155AB8) is filled by 0x5D4D10, which another lane calls CAS_LoadVertexAnimBlendWeights_ExpressionKeyList [verified: address; name from that lane].
- No text for the four hashes 0x54E55FB3 to 0x54E55FB6 was found in the exe with `t/fnv.py`.
- Weak spots for the judge: 0x57B4F0 (order of the four ids: jump table 0x57B580; "sorted list" rests on 0x5CF6A0), 0x57B4A0 (that 0x5EC9E0 not 0 means a rig of a Sim is [inferred] from its other callers), 0x57B7B0 (class name is ours; meaning of the numbers), 0x57B3B0 (0x5756B0 as the parent index: field 0x58 of the joint), 0x57B6B0, 0x57B6F0 and 0x57B730 (bone transform as the element: from the bind pose lists that 0x57BCE0 serves).
- 0x57B4A0 and 0x57B4F0 keep the first answer for good. If a Sim rig were asked before the Sim service or the CAS list is there, the wrong number would stay [verified for the code]; whether that can happen was not read, so it is not listed as a bug.

## Batch 30-10, result (3 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 3 rows, each with medium confidence on the meaning. The frozen file `l30g10/prop0.txt` is not changed (sha c41a656ff841) and was added as it is; `addlane.py` ran twice with the same result. No name changed, no row rejected. The full answer is `blind/out0-raw.txt`; `out0.txt` is a shortened version in the four fields.
The reader's brief was not fully neutral: it gave the two texts 0xFC300C (_0x) and 0xFC3008 (exclamation mark), and asked for both ways of 0x579F50, for other readings of the two fields of 0x57A740 and for the argument of 0x57ADF0. No draft name, area or answer was in it. So the match on these points is a little weaker than in other batches; the judge therefore read them again:
- 0x579F50 [verified: disassembly]: the second argument is at esp+0x80; not null goes on to the cut and the self call, null goes to 0x57A1BD. There the part after the exclamation mark is cut from the original string, the other one from the rest after the first underscore, so it starts at 0x. The age codes come from the old prefix, 0x579D80 writes the adult one to another string.
- 0x57ADF0 [verified: disassembly]: the argument is a RigResource. 0x5841C0 uses the skeleton at 0x28 of it, where the ctor 0x57B870 (allocation text Animation/RigResourceFactory/CreateResource) puts one, and calls Skeleton_FindJointIndexByNameHash with it. This no longer rests on the caller alone.
- 0x57A740: the arithmetic is [verified]; frame count and frame time stay [inferred]. The reader reached the same reading from memory of the clip file header, which is no proof.
- Seen by the reader: 0x57ADF0 tests the argument for null only after its key was used, and does not test the allocation [verified: disassembly]. No case with a null argument is known.

## Batch 30-10, notes of the draft (judged, see above)
0x579F50, 0x57A740, 0x57ADF0. The three listings were read, 0x57A740 and 0x57ADF0 also as raw code, and the code around the callers 0x5F43EF, 0x57A439, 0x569CAF, 0x83C16B and 0x54E548. No draft name is in the blind input [verified: `bl.py` and a search]; the text Animation/ClipObject stands there, so a match on ClipObject is no proof.
- Arguments [verified: disassembly]: 0x579F50 gets the string, then the pointer for the adult id (0x57A439 passes on the second argument of 0x57A400, 0x5F43EF passes null). 0x57ADF0 gets the rig of the pose, field 0x30 (0x54E53E).
- 0x57A400 already has the name ClipName_ToInstanceId and only wraps 0x579F50 for a plain text [verified], hence ClipNameString in the draft.
- 0x5843F0 picks 0x5841C0 or 0x584230 by the number at 8 of the clip data; both do the same with records of 0xC or 0x14 bytes and look the name hash up with 0x575B00, which gives -1 for an unknown name [verified].
- Weak spots for the judge: 0x579F50 (long; the two ways for _0x and which argument selects them, the part after the exclamation mark, the order of the string slots on the stack), 0x57A740 (frame count and frame time are [inferred] from use as a length), 0x57ADF0 (that the argument is a rig rests on the caller only).

## Batch 30-9, result (8 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 8 rows, 6 with high and 2 with medium confidence (0x5798F0, 0x579BB0), none low. The frozen file `l30g9/prop0.txt` is not changed (sha 1a124c2d8f5b) and was added as it is; `addlane.py` ran twice on `l30g9` with the same result. No name changed, no row rejected, no text corrected. The reader answered in free text; `out0.txt` is a shortened version in the four fields.
The weak rows were read again as raw instructions, with the stack offsets counted by hand [verified: disassembly]:
- 0x579870: the stored first character is byte 0 of the argument slot, the second is read from byte 1 of the same slot (0x579883, 0x579897). The reader found the same fault without a hint.
- 0x579BB0: the first part goes to the high byte (0x579C78), the second to the low byte (0x579D35), the whole string to the high byte (0x579D5B).
- 0x5798F0: what is stored is the hash with bit 63 cleared, before the age bits go in (0x579941).
- 0x579B40: the first string is appended first (0x579B8E), and its allocator is used (0x579B6E).
- 0x579A80 is the left part, 0x579AD0 the right part (start is length less count, 0x579AE4).
- The reader could not see the table and the text 2 at 0xFB0FD8. So age, clip and prefix rest on the data and on the caller 0x579F50, not on the blind reading.

## Batch 30-9, notes of the draft (judged, see above)
0x579840, 0x579870, 0x5798F0, 0x579A10, 0x579A80, 0x579AD0, 0x579B40, 0x579BB0. All 8 listings and the caller 0x579F50 were read; other callers only around some calls. No draft name is in the blind input [verified: `bl.py` and a search].
- Arguments counted with the hidden pushes and checked at a caller [verified]: 0x579840 (0x579981), 0x5798F0 (0x57A35B), 0x579A10 (0x57A020 and 0x8763E9: text, position, length), 0x579A80 (0x57A05A), 0x579AD0 (0x57A177), 0x579B40 (0x57A2FC: result, first, second), 0x579BB0 (0x57A339).
- Texts [verified: data]: 0xFC300C is _0x, 0xFB0FD8 is 2, 0xFC3008 is an exclamation mark.
- Weak spots for the judge: 0x579870 (the leftover second character rests on one reading of the stack bytes at 0x57987A to 0x579897; age words come from the table data, which the blind input does not show), 0x579BB0 (long; which part goes to which byte), 0x5798F0 (which hash is stored through the last argument), 0x579B40 (order of the two strings), 0x579A80 and 0x579AD0 (one is the left part, the other the right part). The class words Eastl and String8 follow other lanes.

## Batch 30-8c, result (9 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 9 rows, 5 with high and 4 with medium confidence (0x578D60, 0x5790A0, 0x5797D0, 0x579810), none low. The frozen file `l30g8c/prop0.txt` is not changed (sha 61b15b32e97b); two corrected texts are in `l30g8cc/prop0.txt` (sha starts 6e09494b966b, written by `t/fix308c.py`), and `addlane.py` ran twice on `l30g8cc` with the same result. No name changed, no row rejected. The corrected texts were not read blind.
- 0x578D60: the chains of a pair change places, and 0x577EA0 moves the target joint of each entry to the opposite joint (0x5756D0) [verified]. That pair 0 and 1, or 2 and 3, is left and right is [inferred]; the draft had it as a fact. Added from the reader: bit 3 stays set when a call fails, so a later call returns true [verified]. Both callers ignore the result [verified: 0x56934B, 0x56A0C4].
- 0x5790A0: read again in full, the draft holds. Added: the list of different first texts on the stack has room for 60, without a check [verified: 0x579117, 0x579285 to 0x5792B4]; see "Possible EA bugs".
- 0x579790: the reader could not see the table, as expected. Read again from the exe: 16 entries, codes 0 to 6, 8, 9, 0xA, 0xD, 0xE, 0x10 to 0x13, then the end key -1 [verified: data at 0x114F6B0]. The age words rest on that data and on AnimationAge.cs only.
- 0x579000: the reader found the same unset first four bytes. The temporary element starts at esp+0x10, only its list at esp+0x18 to 0x20 is written before 0x578DE0 copies it [verified: 0x579034 to 0x579053].
- 0x579810: the constant at 0x114F7C0 is 0x8000000000000000, so bit 63 holds [verified: data].

## Batch 30-8c, notes of the draft (judged, see above)
0x578930, 0x578B80, 0x578C10, 0x578D60, 0x579000, 0x5790A0, 0x579790, 0x5797D0, 0x579810. All 9 listings were read, and the code around the callers that matter. No draft name is in the blind input [verified: `bl.py` and a search].
- 0x578B80 swaps the two target lists at 8 of the chains, not the whole chains as the first note said [verified: 0x578C60 adds 8 to both before the call].
- Table 0x114F6B0, 16 entries of 0x10 bytes: prefix text at 0, adult prefix at 3, code at 8, key at 0xC [verified: data, 0x579D80, 0x579870]. The keys are values of the script enum AnimationAge (AnimationAge.cs:8 to 19) [verified: adult, teen and deer compared by number, adult, baby, child, teen, elder, puppy and kitten also by hash].
- Argument order, checked at 0x73A040 [verified]: 0x5797D0 gets ageHashX, ageHashY (the first goes to bits 56 to 63); 0x579810 gets the id, then the age bits, each low half first. 0x7F8B88 passes them the same way.
- 0x5790A0 (0x569CF4, 0x57A603, 0x7F9AA5, 0xD5B1A6): resource, then 0xA [verified].
- Weak spots for the judge: 0x5790A0 (long), 0x578D60 (left and right come from the name of 0x578C60 in another lane), 0x579790 (the blind input does not show the table data, so age words cannot be expected), 0x579000 (the unset first four bytes rest on one reading of the stack offsets).

## Batch 30-8b, result (8 rows)
The blind reader (`ts3-lean`, input file only) described the same action for all 8 rows, all with high confidence; the class words were low for 0x5776A0, 0x577700, 0x577E30 and 0x578650. The frozen file `l30g8b/prop0.txt` is not changed (sha 6953be0caf8d); two corrected texts are in `l30g8bc/prop0.txt` (sha starts 7b6201696144, written by `t/fix308b.py`), and `addlane.py` ran twice on `l30g8bc` with the same result. No name changed, no row rejected. The corrected texts were not read blind. The reader answered in free text (`blind/out0-long.txt`); `out0.txt` is the same answer put into the four fields by script.
- 0x577700, the value at 0xF4: an index, -1 when there is none [verified: 0x569160 sets -1 first]. 0x5695F0 hands it to 0x54DD20, and 0x54E630 uses it as index into the list at 0x10 of the IK chain record (0x54EA31 to 0x54EA34), which gives the joint of the pose that is the target [verified]. Corrected.
- 0x577700 and 0x578650, "slot": 0x569160 looks the hash at 0x108 up as a joint name in the skeleton of the target object (0x575B00) [verified]. So it is the name of a joint; the word slot stays for that use. Corrected.
- 0x578650: the test of 0xCC is bit 0 (mask 1); the draft said bit 1 [verified]. Corrected.
- 0x577E30: the text of the list at 0x90 is Animation/ClipIkInfo/mIkSlotInfoArray, those at 0xA0 and 0xB0 are mNamespaceArray and mNamespaceHashArray [verified: 0x578AB0]. So "namespace" is proven. No text names the 0x110 byte entry; ClipIkTarget stays ours [inferred].
- 0x577CA0, 0x577CE0: the code works on plain ranges; the only caller is the insert of the list, 0x5783F0 [verified]. "Vector" stays, as in 0x568BA0.

## Batch 30-8b, notes of the draft (judged, see above)
0x5776A0, 0x577700, 0x577C20, 0x577CA0, 0x577CE0, 0x577E30, 0x578650, 0x578870. All 8 listings were read, and the code around the callers that matter; other callers only by name. No draft name is in the blind input [verified: `bl.py` and a search].
- Arguments counted with the hidden pushes, each checked at a caller [verified]: 0x5776A0 (0x5691BF), 0x577700 (0x5691F9: chain, target, result), 0x577C20 (0x5791E1: first, last), 0x577CA0 (0x5784B8: first, last, value), 0x577CE0 (0x5784D3: destination, count, value), 0x578650 (0x569546: chain, target, object, first hash, second hash), 0x578870 (0x579318). 0x578910 passes the same with a null object.
- IK target entry of a clip, 0x110 bytes [verified: 0x577E30, 0x5790A0, 0x578650]: text at 0 and its hash at 0x104, text at 0x70 and its hash at 0x108, object id 0xE0 and 0xE8, value from the clip resource 0xF4, index into the list at 0xA0 at 0x100. That the first text is the namespace rests on 0x5777A0 and 0x577A80, that the second is a slot is [inferred].
- The 0x70 byte string has begin, end, end of buffer, then the 0x60 byte buffer at 0x10 [verified: 0x577C00].
- Weak spots for the judge: 0x577E30 (the class word ClipIkTarget is ours; IkTarget alone is taken by the 0x40 byte entry of a pose), 0x577700 (what the value at 0xF4 means was not read), 0x578650 (long; the object is ignored when the first hash is unchanged, and 0x100 stays -1 after a change), 0x577CA0 and 0x577CE0 (Vector in the name follows 0x568BA0 of another lane; they work on plain ranges).

## Batch 30-8a, notes of the draft (judged, see above)
0x575B40, 0x575E30, 0x576030, 0x576CB0, 0x577120, 0x577260, 0x5775E0, 0x577660. All 8 listings and the code around their callers were read. No draft name is in the blind input [verified: `bl.py` and a search]. The texts MirroringFlagRestrictions, mapL2R, mapR2L and Animation/RigResource stand there, so a match on mirror or rig words is no proof for 0x576030 and 0x575B40.
- Arguments counted with the hidden pushes [verified]: 0x575B40 (0x576030 pushes side, position, name, result), 0x577120 (listener, id; 0x5678A7, 0x566D2B), 0x575E30 (0x54E6C6 pushes the text world_offset), 0x5775E0 (0x578741, the object that 0x578650 got).
- Table 0x114F690: node with id 0, listener list 4, bytes 0x18 and 0x19, next 0x1C. The pass 0x576FB0 (from 0x577060) calls slot 0 of the listeners for 0x18 and slot 4 for 0x19, then removes the node [verified].
- Weak spots for the judge: 0x576030 (long; the flag values per name were worked out by hand, the meaning of the bits at 0x60 and of the list at 0xAC of the rig was not read), 0x576CB0 ("start together" is inferred), 0x5775E0 (class word), 0x577660 (the word namespace rests on 0x577A80 and 0x581840, names of other lanes, and on 0x5790A0, read only in part).
- 0x577260, a limit in the code, not a proven bug: the quaternion comes from rows that are not divided by the scale, so with scale the rotation is wrong [inferred from the formula]. Whether a caller (0x5561DA, 0x5592E7, 0x55957E, 0xB3CDF5) passes a matrix with scale was not read, so no player effect is claimed.
- 0x5790A0: see "Possible EA bugs".

## Batch 30-7b, notes of the draft (judged, see above)
All 7 listings were read with every push. No draft name is in the blind input [verified: `bl.py` and a search]. The text Animation/Skeleton/Joint/Name stands there for 0x575720, so a match on Skeleton or Joint is no proof in that row.
- Joint, 0x70 bytes [verified: 0x575720, 0x575800, 0x575E80, 0x575B00]: link of the hash chain 0, position 0x10, rotation 0x20, scale 0x30, name 0x40, own index 0x50, opposite joint 0x54, parent 0x58, name hash 0x5C, flags 0x60. The ctor does not set the link at 0. That 0x54 is the opposite joint comes from 0x5756D0 as used in 0x577EA0 (AnimTrack_MirrorBone) [inferred].
- Joint map at 0x14 of the skeleton: 13 buckets, end mark at 0x34, count at 0x38 of the map [verified: 0x5757A0, 0x575800].
- Argument order checked at a caller: 0x5753C0 (0x54EC98, 0x57E6EF, 0x57E7AD), 0x5756F0 (0x57B635: the joint is pushed last, so it is the first argument), 0x575800 (0x575EFF: result, joint, a third one the code never reads), 0x575870 (0x576767), 0x575B00 (0x56BA45, 0x573B76).
- Weak spots for the judge: 0x5753C0 (the class word IkTargetSetList is ours, and what the sum at 0x3010 is used for was not read), 0x575600 (that 0x20 is a scale rests on 0x577160, which multiplies the matrix rows with it).

## 0x4AE510, the two open points (2026-12-25)
- Flag value: always 0 [verified: disassembly]. 0x4A9150 sets ebx to 0 at 0x4A917C and does not change it before 0x4A92F8, where it pushes ebx twice (flag and key filter), then the old package (esi, source) and the new temporary package (edi, target). 0x4AE6E0 passes the flag on, and there is no other direct call or stored pointer to either function. So in this exe the raw path deletes the source record and the slow path does not.
- Slot 0x40 does not always delete [verified: disassembly]. For packed files (both tables 0xFB2600 and 0x1048DA0) it is 0x4A85A0. It deletes only when the package is open for writing or can be opened so, the key is in the index and the record is not open; else it returns false, and 0x4AE510 ignores that. It takes the key out of the index in memory and gives the space free; it does not write the file itself.
- In the compaction these conditions hold when it starts [verified: checks at 0x4A916B and 0x4A917E], and 0x4AE510 has just read the key from the index. So there every raw copy removes the record from the index of the old package. The exception would be another thread that opens the record in between [inferred].

## Possible EA bugs
- 0x5790A0 (row of a later part, not named yet): no limit on the number of different namespaces in a clip [verified: disassembly; not run].
  - The array has 0x3C (60) entries of 0x70 bytes at esp+0x50 and ends at esp+0x1A90, exactly the top of the frame (0x1A84 plus three pushes). The loop adds an entry for each new name (0x5792A3 to 0x5792B5) and never tests for 60. Entry 61 therefore lies on up to 12 bytes of alignment, the saved ebp, the return address and the frame of the caller [verified].
  - Entry 61 has no constructor run on it, so 0x577C20 takes old stack values as its text pointers and copies the name to where they point [verified]. So a crash or damaged memory; which one is [inferred].
  - Nothing before it limits the count: the numbers of chains and targets come from the clip resource, and 0x579690 only turns offsets into pointers and tests the type id at the start [verified]. The argument 0xA is only a minimum size for the list [verified].
  - Reach: loading a clip resource (0x57A540), setting a clip (0x569C50), 0x7F9500 and the thumbnail code (0xD59C10) [verified]. So a damaged or custom clip with 61 or more different namespaces can do it [verified for the code]. That an EA clip has so many is very unlikely, but the clips were not counted [inferred]. Player effect: none known without such a custom or damaged clip [inferred].
- 0x99C9C0 (not our function) with 0x577C20, 0x577CA0, 0x577CE0: a text of 96 or more characters is copied to address 0. Confirmed, read a second time [verified: disassembly; not run].
  - When the text does not fit, 0x99C9C0 does not allocate: it copies to address 0 (0x99CA24 pushes 0 as the destination, 0x99CA33 writes the new part at the old length) [verified]. The buffer of these strings is 0x60 bytes, so 95 characters fit [verified: 0x577C00, 0x578AB0].
  - Reach: 0x5790A0 copies three texts of a clip resource this way without a length test: the namespace and the slot text of each IK target (0x5791E1, 0x579203) and the text at 0x14 of the resource (0x57941B) [verified]. The resource leaves 0x200 bytes for a namespace text [verified: the slot text starts at 0x204, the namespace text at 4]. The load 0x57A540 calls 0x579690 before it, which checks no lengths [verified].
  - Player effect: none known with EA clips; a custom or damaged clip with such a long text would crash the game when it is loaded [inferred]. The clips were not checked for long texts. No exception handler is in 0x57A540 or 0x5790A0; the code above them was not read.
  - EA knew the limit elsewhere: 0x933250 cuts its text to 0x5F characters before the same copy (0x933457 to 0x933490) [verified].
- 0x943260 (not our function) has the same fault with a buffer of 0x100 bytes: a description of 256 or more characters is copied to address 0 [verified: buffer set up at 0x943289 to 0x9432A8, copy without a length test at 0x943334; not run].
  - The text is the description of the running animation from 0x57C9A0, which is nested: PhaseBlend(, Transition(, HeldPose( and so on, with the clip names and a number for each part [verified]. So blends of several clips with long names can pass 255 characters [inferred; no lengths were measured].
  - Reach: the script function 0x767930, used by AnimationUtil.GetActiveClips. Callers are ScriptError.cs:284 (for each Sim in the dump of all objects of a script error) and AnimationDebugWindow.cs:551 [verified: text search].
  - Player effect: the game could crash while it writes a script error report, so a harmless script error becomes a crash [inferred]. Whether the full dump runs in a normal game (ScriptError.cs:189, not the mini error at 198) was not read. Worth a check: look in crash reports for a write to address 0 in memmove, called from 0x99CA33.
  - Answer (2026-12-25) [verified: decompiled code]: a script error by itself does not run the full dump. ScriptErrorWindow.cs:222 and 383 write the mini error, which skips DumpAllObjects. The full one is called only at ScriptErrorWindow.cs:340, for the action kWriteFullError of the error window; a button "print full error" is wired at line 103. Not read: the click handler, and whether the default action from the switch ScriptErrorAction (Gameflow.cs:393) can choose it. AnimationDebugWindow.Instance always returns null (line 79). So the fault needs someone to ask for the full dump; no effect in normal play is expected [inferred].
- 0x569840 and 0x578200 (not our functions), lists of IK targets: room for ten entries in the chain itself. When more are needed, both build the new entries at address 0, as 0x99C9C0 does; the first is skipped because its address is null, the second is written at 0x110 [verified: 0x569882 to 0x5698B1, 0x578371 to 0x5783D8, 0x577E00, 0x569110; not run]. The target count comes from the clip resource without a check (0x5790A0 to 0x5787C0) or from a save (0x579490) [verified]. So a clip with 11 or more IK targets in one chain should crash the game when it is loaded [inferred]; EA clips were not counted, so no player effect is known without a custom or damaged clip.
- 0x578D60 with 0x569330: turning mirroring off again does not swap the chains back. The setter calls 0x578D60 on every change, but that returns at once when bit 3 of 0xCC is set [verified: disassembly]. Callers are 0x83DB7C and 0x93EC79; both set the clip first (0x569C50), and neither ever turns mirroring off on a controller that was mirrored.
  - Both call it once, on a controller they made themselves a few instructions earlier (0x568820 at 0x83DB3E and 0x93EC2C) [verified]. The ctor sets the mirrored byte 0x5F9 to 0 (0x5688AE) [verified], so "off" changes nothing there. The only other caller of 0x578D60 is the load (0x56A0BF), on a map whose flags, with bit 3, come from the save [verified: 0x5794B9]. Byte 0x5F9 has no other writer than the ctor, the setter and the load [verified: search for the offset in the code].
  - Player effect: none. The fault can not be reached in the game as shipped [verified for direct calls; a call through a pointer was not found].
- 0x577260: the quaternion comes from rows with scale [verified: disassembly]; whether it matters is open. 0xB3CDF5 builds its matrix from a quaternion, so without scale [verified]. 0x5561DA, 0x5592E7 and 0x55957E (0x5561C0 and 0x558FD0, vtable slot 0xFC1394) pass matrices made from the world matrix of an object, and at 0x5592E7 also a slot matrix [verified]; whether these can have scale was not read. No player effect is claimed.
- 0x4AE510 uses its last flag in opposite ways [verified: disassembly, read three times; not run]: raw copy deletes the source record for 0 (0x4AE5AD), slow copy for not 0 (0x4AE6A6). The only chain passes 0, see the section above. Which meaning EA wanted is not known [inferred].
- 0x4A9150 with 0x4AE510: when closing the new package fails (0x4A9320, for example a full disk) or a later step fails, the old package stays in use, but the raw copies have already taken their records out of its index in memory, and nothing in 0x4A9150 puts them back [verified: code of 0x4A9150]. When only the new package fails (jump to 0x4A93CB), the old one is still open, and its flush 0x4A9B70 ignores the result of 0x4A9B20 and goes on to slots 0x90 and 0x84 [verified]. That this writes the emptied index over the old file, so that the package loses its records, is [inferred]: slots 0x90 and 0x84 were not read. Worth a check, because it could lose save data.
- 0x4ED300 compares two stack buffers. For a full path of 0x103 or more characters, or for null, it never fills the buffer and compares old stack bytes [verified: disassembly; not run]. Player effect: none known; only very long folder paths [inferred].
- 0x4DEFA0 takes size minus position without a check for a position after the size, and 0x4DEF30 allows such a position in a stream that can grow (it grows the buffer, not the size). A read then is not limited and can go past the buffer [verified: disassembly; not run]. No caller that does this is known.
- 0x4A4540 walks the file map and a stream list without the lock at 0x80 that 0x4A46D0, 0x4A4C10 and 0x4A4610 take [verified: disassembly]. Its callers were not read, so one of them may hold the lock. Player effect: none known; a crash would need another thread that changes the list at that moment, and only for loose file folders [inferred].
- 0x4A46D0 copies the file name without a size limit [verified]. Its caller 0x4A62B0 passes a buffer on its stack [verified]; a name longer than that buffer is not expected [inferred].
- 0x4AE870 can miss the signature [verified: disassembly; not run]. After the first block the buffer holds 0xF old bytes plus the new ones, but the end check at 0x4AEA71 compares with the count of new bytes only. A match at offset 0x1E2 to 0x1F0 of a later full block is dropped and the search stops with -1. Player effect: none known; only a package attached to another file is searched this way [inferred].
- 0x5670A0 drops waiting entries until one has the id and flag 2, and does not test for an empty list [verified: disassembly; not run]. The start test asks only for the id and flag 4. An entry with 4 but without 2 would make it run past the list head. Both functions that queue clips (0x566CB0, 0x567830) set 2 and 4 together [verified], so only a damaged save could cause it. Player effect: none known [inferred].
- 0x568210 never ends when the length at 0x5E8 is 0, the loop count is not 1 and the time is above 0, or when the time is so large that taking the length off does not change it [verified: loop at 0x568280, not run]. Where it can be reached:
  - The ctor 0x568820 sets loop count 1 first, so it is safe there [verified].
  - Slot 0x10 (0x5682E0) is started only by 0x8492B0 (0x8492F8 and 0x84931C). The other float calls through a slot 0x10 in the controller code (0x56A0E0, 0x56C7D0, 0x56E230, 0x56F650, 0x56FB10) are the slot 0x10 methods of other controllers that hand the time on [verified: search of the whole code for calls that store a float as last argument, `t/v10b.py`; a call that pushes the float in another way was looked for only in the animation, script and routing ranges, `t/v10p.py`].
  - 0x8492B0 passes the result of slot 0x20. That is loop count times length, but the largest float for an endless loop (count 0) or a controller without a clip [verified: 0x5682F0, 0x114F594]. With count 0 that would hang for any clip, also one with a normal length [inferred].
  - Its callers measure a clip that was just made: the script functions 0x73ABC0 and 0x73AEE0 make one with the ctor, the locomotion code gets one from the clip source, whose slot 0xC (0x83DAD0) makes a new one [verified]. Neither sets the loop count; only 0x5681E0 does, called from 0x567A50 and 0x93EBE0 (clips of the animation state machine), and the load [verified: callers and a search for the field]. So the count is 1 there and the loop is not entered. That the blend source (0x83E380) also gives only new clips was read only in part [inferred].
  - The load 0x569D90 can still get there, only for a version 1 record whose clip is not found (it ignores the result of 0x569D30); the game now writes version 3 (0x5683D0) [verified].
  - Player effect: none in normal play; at most a hang when loading a very old save with a missing clip [inferred].
- 0x56BA20: refuted as a player bug. The code does start a new move from the old target, not from the current position [verified: disassembly]. But its only caller is the script function 0x73A220, and both timed moves in the script (ProgressMeter.cs:224, SkillMeter.cs:390) come directly after a call with time 0 for the same bone, which sets the start on purpose [verified: all SetBonePosition calls in the decompiled DLLs]. Only a mod that starts a timed move on top of another would see a jump [inferred].
- 0x56CE20 and 0x56DD70: the code gap is real, a player effect is refuted for the game without mods. Save and load leave out the blend time (0x78) and the track mask (0x34) of a RandomClipController [verified: both read; the common part 0x565830 writes only 0x20 and 0x24]. The script does not start these clips again at load [verified]. But it never starts them at all: only IdleManager.StartFacialIdle (IdleManager.cs:779) makes one, only PlayOneFacialIdle (IdleManager.cs:815) calls that, and nothing in the decompiled DLLs calls PlayOneFacialIdle [verified: text search]. The facial idles in use go through a state machine (RequestFacialIdleState). A mod that calls it could still see the effect after a load [inferred].

- 0x56F830 calls slot 0x20 of the controller in its second argument (the call after 0x56F87A) before it tests that pointer for null, and the null branch would hand a null list to 0x566170 [verified: disassembly; not run]. A null controller would crash the game. Its six callers were not checked for that. Player effect: none known [inferred].
- 0x7776C0 (script call AddBoneDeltaFromBuilder): the leak is confirmed in the code [verified: disassembly; not run]. 0x5E0FD0 adds a reference for its caller (0x5E1064). 0x7776C0 keeps the pointer only in its own stack slot, 0x574800 does not store it, and nobody else gets it, so nobody else can release it. The other user, 0xD59C10, does release its own (0xD5B77A). The Sim builder gives back only its own reference, in 0x5E39B0 at 0x5E3BE6, and then the count stays above 0.
  - How often: once per BoneDeltas object, and 0x5E39B0 (script SimBuilder.Clear, through 0x5AD800 [inferred]) drops the object, so it is once per clear of the builder that had such a thumbnail, not once per CAS session (CASLogic.cs:3716 clears while CAS is open). More thumbnails between two clears leak no more memory.
  - Size: 0x14 plus 0x30 bytes per bone [verified]. The rigs in docs/67 section 27.6 have 225 and 257 bones [measured there], so about 11 to 12 KB each; that a CAS Sim uses such a rig is [inferred].
  - Second leak, the copy made by 0x574800: confirmed in the code, nobody frees it [verified: disassembly; not run]. 0xD582F0 stores the plain pointer in the list at 0x20C of the request. 0xD59C10 only reads the data pointer of the entry (0xD5B6FF to 0xD5B712). The function that empties a request, 0xD4F240, frees the array at 0x20C but does nothing with its entries (0xD4F244 to 0xD4F254); the copy of a request (0xD59350) copies the pointers only. The other releases found at an offset 0x20C (0xD542E0, 0xD5C5D9) work on the manager, whose list there holds Sim builders. On the early way out (0xD58342) the copy is lost too [verified].
  - How often: once per call, so once per thumbnail made from the live CAS builder (ThumbnailHelper.cs:2322, the only managed caller) [verified: text search]. Unlike the first leak it does not stop at one per clear. Same size as the first one.
  - A fix must release only copies from 0x7776C0: 0xD5A5EE puts pointers from another record (0x208) into the same list, and who owns those was not read.
  - Player effect: slow memory growth, some 12 KB per clear of the builder plus some 12 KB per CAS thumbnail; no crash by itself [inferred].
- 0x5752D0: confirmed in the code [verified: disassembly; not run]. An IK list has room for 16 records. The 17th goes to 0x5752D0, which does not allocate but copies to address 0 (first write at 0x304, from 0x57520F), and the game crashes. 0x5749F0 is built the same way for the 11 entries, but 0x54E630 tests at most 11 per record.
  - No caller caps the count at 16 [verified: 0x5753C0 tests only the two weights and the end of the buffer; its callers 0x54E630, 0x57E560, 0x57E730 have no count]. The only limit above them is the child list of the track blend node: a fixed pool of 32 nodes (0x83E190: 0x200 bytes, 0x10 each).
  - The need: 17 clips with IK on the same chain, all with weight above 0, blended on one Sim. A clip gives at most one record per chain, but a Blend2 node inside a track adds up both sides. The remaining mask weight does cut covered tracks, because 0x5753C0 skips a record without weight [verified].
  - Player effect: none known; a crash only with very many animations blended on one Sim [inferred].
- 0x554EE0 (not our function): when the pool of 32 is used up it takes node 0 and writes to address 8 [verified: 0x554F27 to 0x554F35; not run]. Needs 33 tracks on one Sim; player effect none known [inferred].
- 0x574800: confirmed [verified: disassembly; not run]. When the allocation fails, 0x57483E reads address 0xC and the game crashes, if this object has bones. That happens only when memory is already used up, and the crash then comes a little earlier than elsewhere [inferred].
- 0x579870 (batch 30-9): confirmed in the code, also found by the blind reader. The second character of the age part is not set when that part is empty or has 3 or more characters; the code then compares byte 1 of the string address on the stack [verified: disassembly, 0x57987A to 0x579897; not run]. The callers let through prefixes of up to 5 characters (0x579BB0).
  - An empty part does no harm: its first character is the end zero, and no table entry starts with that [verified: data]. So only parts of 3 to 5 characters count.
  - A wrong age comes out only when the first character is that of an age code (a, b, p, c, t, h, e) and the leftover byte is 0 or its second letter; a with 0 gives code 0, the right result [verified: data]. For a name that starts with cut_ the result would then be child instead of adult.
  - All three calls pass a string object on the stack (0x579C6A, 0x579D20, 0x57A338) [verified], so the leftover byte is byte 1 of a stack address. It depends on how deep the stack is, so the fault is rare and may differ between callers [inferred].
  - Player effect [inferred]: a clip with a prefix of 3 to 5 letters that is no age prefix (custom clips) is now and then looked up under the wrong id, so that animation does not play. EA clip names were not checked for such prefixes. 0x579D80 has the same length test but returns false there, so it is not affected [verified: 0x579E87, 0x579F3C].

- 0x579F50, candidate only: _0x is searched behind the first underscore, so a name whose only underscore is the one of _0x (form name_0x1234) is hashed as text and the id in it is not used [verified: disassembly; not run]. The script call 0x739FF0 reaches it with a null second argument (0x73A022) [verified]. Player effect: none known; no clip name of that form was looked for.

## Use
Batch 30-23 [inferred]: settings 0x58B040, Mac only 0x58ADD0; load (is a save valid) 0x594650; stutter (longest step per frame) 0x5944C0; messages from the simulation to the renderer 0x5941C0.
Batch 30-22 [inferred]: settings 0x58A970, 0x58AC30, 0x58ACC0, 0x58AD80; Mac only 0x58A9A0, 0x58AA10. No link to stutter, save, routing or clouding.
Batch 30-21 [inferred]: stutter (per clip and frame) 0x5842A0, 0x5855F0, 0x585990, 0x585D80, 0x586300; console commands 0x58A820; settings 0x58A930.
Batch 30-20 [inferred]: sounds, effects and visibility of clips 0x583050, 0x583120, 0x5834D0, 0x5835C0; stutter (once per clip and rig) 0x5841C0, 0x584230.
Batch 30-19 [inferred]: props in the hand of a Sim (parent and unparent events) 0x5825E0, 0x582610, 0x5826D0, 0x582930.
Batch 30-18 [inferred]: save 0x581CE0; load 0x581AD0, 0x581F40, 0x582090.
Batch 30-17 [inferred]: save 0x581960; load 0x581510, 0x5815A0, 0x581750, 0x581910.
Batch 30-15 [inferred]: load of old saves 0x57EE40, 0x57EEF0, 0x57EF30; look-at of Sims per frame 0x580800, 0x580BA0; save 0x580BA0.
Batch 30-13 [inferred]: load of old saves 0x57E970, 0x57E9D0, 0x57ECC0; stutter (pose blending per frame) 0x57CF60, 0x57E500.
Batch 30-12 [inferred]: load 0x57B980, 0x57BCE0, 0x57C180; stutter (pose blending per frame) 0x57CCD0, 0x57CD20, 0x57CD80, 0x57CE30.
Batch 30-11 [inferred]: load 0x57B3B0, 0x57B6B0, 0x57B6F0, 0x57B730, 0x57B7B0; stutter (pose blending per frame) 0x57B4A0, 0x57B4F0.
Batch 30-10 [inferred]: choice of the clip by name and age 0x579F50; stutter (first use of a clip on a rig builds the table under a lock) 0x57ADF0.
Batch 30-9 [inferred]: choice of the clip by name and age (wrong id for custom clips) 0x579870, 0x5798F0, 0x579BB0. The four string functions are general.
Batch 30-8c [inferred]: load 0x578930, 0x579000, 0x5790A0; choice of the clip for an age 0x579790, 0x5797D0, 0x579810; crash (too many namespaces or long texts in custom clips) 0x5790A0.
Batch 30-8b [inferred]: load 0x577C20, 0x577E30, 0x578870; crash (long texts in custom clips) 0x577C20, 0x577CA0, 0x577CE0.
Batch 30-8a [inferred]: load 0x575B40, 0x576030. Stutter (IK per frame) 0x577260.
Batch 30-7b [inferred]: stutter (pose blending per frame) 0x5753C0, 0x575B00; load 0x5756F0, 0x575720, 0x575800, 0x575870.
Batch 30-1 [inferred]: load 0x4A1500, 0x4A5340, 0x4A4F10, 0x4ADE60. Save 0x4AD810, 0x4AD970 (records above 2000000 bytes go through a temporary file).
Batch 30-2 [inferred]: load 0x4AE870, 0x4DD850, 0x4DE780. Save 0x4AE2E0, 0x4AE510, 0x4AEEF0, 0x4DC4A0, 0x4DDB80, 0x4DDDF0.

Batch 30-7 [inferred]: stutter (pose blending per frame) 0x5743A0, 0x574F50, 0x574C40, 0x5749B0, 0x575200; memory and CAS 0x574800.
Batch 30-6 [inferred]: load 0x56DCF0, 0x56DD70, 0x56DC40. Routing 0x56E1E0, 0x56E8E0.
Batch 30-5 [inferred]: load 0x568370, 0x569420, 0x569D30, 0x569D90, 0x56A520.
Batch 30-4 [inferred]: save 0x565EA0, 0x566960; load 0x565B70, 0x566290, 0x566420, 0x566A80.
Batch 30-3 [inferred]: load 0x4DEFA0, 0x565760. Save 0x4AE510, 0x565780, 0x5657A0. Routing 0x55DED0, 0x55E090, 0x55E4B0. Memory 0x4DEBA0, 0x4E0510.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane30-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==30' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 30-1, folder `l30g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l30g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l30g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l30g1/prop0.txt > l30g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l30g1/prop0.txt l30g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l30g1/blind/out0.txt`.
7. Check `sha256sum -c l30g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l30g1/approved.txt`, one per line, then run `python addlane.py 30 l30g1`. Run it twice: the second run must change nothing.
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
