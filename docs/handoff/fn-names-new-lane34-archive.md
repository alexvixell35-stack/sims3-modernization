# Function names, lane 34: finished parts

Live file: `fn-names-new-lane34.md`. All addresses are Steam 1.67; all claims come from the disassembly.

## Batch 34-1 part 1 (folder `l34g1`, judged 2026-12-25)
The frozen draft had the right sha256 (`fafc01334b4ee629f20dcd22bdb10c56d79a72b42b810039b0e63593ed77306e`, kept as `prop0-frozen.txt`). The blind reader got only the listing. It agrees on the action of all three; its confidence in its own names is medium. After the judging `prop0.txt` was corrected (sha256 `1a14e61f8f59b984c93dcae11019d50200d4eb7f26d6844ff6f8ce15cd0e06c6`), so `prop0.sha` fits only the frozen copy.

| Address | Draft name | Accepted name |
|---|---|---|
| 0x7F3850 | `StateMachineDriver_GetActorInst` | `DecisionGraphExecutionContext_GetActorInst` |
| 0x7F3880 | `StateMachineDriver_GetActorInstById` | `DecisionGraphExecutionContext_GetActorInstById` |
| 0x7F38A0 | `StateMachineDriver_SelectEntryTable` | `DecisionGraphExecutionContext_SelectPinnedResourceList` |

### Corrections to the draft
- Class. The driver constructor 0x804FB0 (and the default one, 0x801B10) calls 0x7F5F40 on its part at 0x44 with itself as argument. 0x7F5F40 stores that argument at 0, so the object at 0 is the driver. It also gives its maps tags that start with `SACS/DecisionGraphExecutionContext/`. The `this` of the three functions is therefore this context [verified].
- The driver has the allocation tag `Objects/SacsComponent/StateMachineDriver`, member tags `SACS/StateMachineDriver/..` and mWalkers at 0x10 [verified].
- The table at 0x100 of the state machine is mPinnedResourceList: its tag is stored at 0x11C, 0x1C after the map start, as in the other maps of the constructor 0x7FFC90 [verified]. The list at 0x68 of the context is mPreloadList [verified].
- The draft said that all seven callers of 0x7F3850 pass the actor pointer of the node. That was not shown for 0x7F933F and 0x7F6DEA, so it was dropped.
- What sets bit 1 of the flags at 0x3C was not read [open].

### Field 0x88 between the release and the refresh (0x8047E0)
0x8047E0 releases the old state machine at 0x804811 and 0x7F38A0 refreshes 0x88 at 0x80497E. The old pointer is stale in between if that was the last reference.
- 0x8047E0 has three call sites. 0x805098 is in the constructor, where the old state machine is null. 0x80510F is in 0x8050B0 (driver teardown) and passes null. 0x804B70 is in the load slot 0x804A70 [verified].
- Teardown: 0x8050B0 deletes the walkers, empties the vector and takes the driver out of the manager lists (0x7FCF90) before it calls 0x8047E0. Both loops are then skipped, so only the release itself runs in between, and 0x88 is 0 before the context destructor 0x7F5B80 runs [verified].
- Load: a driver made by the factory slot 0x7FCF50 has a null state machine from 0x801B10 [verified]. That the load slot only gets such a new driver is [inferred].
- That the release of a state machine never comes back to the driver, and that no other thread still holds the driver at teardown, is [inferred]. So: no reader found, no EA bug shown.

### Use and side finds
- Use: animation; the pinned list is part of the preload of animation resources (0x7F8630).
- 0x7F3D20 has the name `StateMachineDriver_AllEntriesBit0Clear` in lane 9. Its `this` is also the context: it reads the same 0x88 and 0x68, and 0x8005C0 calls it with 0x44 added [verified]. Not our row: for the merge.

## Batch 34-1 part 2 (folder `l34g1b`, judged 2026-12-25)
The frozen draft had the right sha256 (`5cb29b38021a6f43d45eb1deaa9e0b73b33f4f9814cc9953baf5283aaf090ca7`, kept as `prop0-frozen.txt`). The blind reader got only the listing. It agrees on the action of all three; its confidence in its own names is low for 0x7F3950 and medium for the other two. After the judging `prop0.txt` was corrected (sha256 `705df14d8fed29362c1c0c7ab323f3fcae30f08553cb86cae4a76487fdd526f0`), so `prop0.sha` fits only the frozen copy. None of the three has a name in `docs/data` or `tools/ghidra/symbols` on master or any `fn-names` ref [verified by script, `l34g1/w/sym.py`].

| Address | Draft name | Accepted name |
|---|---|---|
| 0x7F3950 | `DecisionGraphExecutionContext_CanWalkerRunActor` | same |
| 0x7F41A0 | `SACS_DecisionGraph_AddNode` | `SACS_DecisionGraph_AddDecisionMaker` |
| 0x7F4220 | `DecisionGraphExecutionContext_ClearPreloadRequests` | same |

- 0x7F41A0 was renamed: it inserts only in the set at 0x48, and the constructor 0x7FDF70 gives that set the tag m_decisionMakers (0x101F534). The entry points (0x28, tag 0x101F558) are filled by the loader 0x7F44F0 itself, at 0x7F45BB [verified].
- 0x7F3950: the blind reader could not say what a true result means. The meaning comes from the callers and the walker fields; the parts that are not shown are marked [inferred] in the row.
- 0x7F4220: 0x802D20 writes 0 to 0x24 of the walker when its queue is empty, and only then does 0x8039B0 take the clear at 0x803CE2 [verified].
- Use: animation. 0x7F41A0 runs on load of a state machine, 0x7F4220 drops preloaded animation resources.

## Batch 34-1 part 3 (folder `l34g1c`, judged 2026-12-25)
The frozen draft had the right sha256 (`9f8c71442594ff961bce12e95a365abb7a78d4822c1d79a3729d389ea06941fb`, kept as `prop0-frozen.txt`). The blind reader got only the listing. It agrees on the action of all three; its confidence is high for 0x7F5380 and medium for the other two. It did not have the jump table of 0x7F5400, so the link from phase to slot rests on the judge's reading. After the judging `prop0.txt` was corrected (sha256 `13b2eacf836af490f338501cde5063957731392a5749672076f41a33d235b120`), so `prop0.sha` fits only the frozen copy. None of the three has a real name on master or any `fn-names` ref [verified by script, `sym.py`]; 0x7F5380 has only a generated `uses_LogString_007F5380`.

| Address | Draft name | Accepted name |
|---|---|---|
| 0x7F4300 | `DecisionGraphExecutionContext_PlayControllerGroups` | `DecisionGraphExecutionContext_FinishPhase` |
| 0x7F5380 | `SACS_AppendFormattedLogString` | same |
| 0x7F5400 | `SACS_DecisionGraph_RunPhase` | same |

- 0x7F4300 was renamed: its argument is the phase, it runs at the end of every phase, and for phases 2 and 3 it also empties mPreloadList. "Play" names only one of its steps [verified].
- 0x7F5400: the phases were checked in the slots of the node classes [verified]. 0 selects nodes (slot 9 adds children to the pending set). 1 executes (slot 10). 2 commits (slot 12 forgets the stored result without undoing it; the next state node sets the next state). 3 cancels (slot 11 undoes). The draft said that phase 2 "ends" the nodes: wrong, it does not stop an animation, and 0x8021A0 can run it directly after phase 1.
- 0x4060C0 inserts and doubles the block when the list is full [verified]; the draft had this as inferred.
- Use: animation. 0x7F5400 is the main loop of the decision graph.

## Batch 34-1 part 4 (folder `l34g1d`, judged 2026-12-25)
The frozen draft had the right sha256 (`a8cc6111fa2499f5c932860b787d47673b8caa1520616ecfebb6daeb652efa18`, kept as `prop0-frozen.txt`). The blind reader got only the listing and agrees on the action of all seven; its confidence is low for 0x7F63E0 (no jump table in its input), medium for 0x7F6810, 0x7F8630 and 0x7F8860, high for the rest. After the judging `prop0.txt` was corrected (sha256 `a3e2336910b4de268a429a802c00bfddfdcbe9e386d9fc55ed6978232301524e`), so `prop0.sha` fits only the frozen copy. None of the seven has a real name on master or any `fn-names` ref; 0x7F6810 and 0x7F8630 have only generated labels [verified by script, `sym.py`].

| Address | Draft name | Accepted name |
|---|---|---|
| 0x7F6340 | `SACS_CombineAgeAndSpecies` | same |
| 0x7F63E0 | `SACS_PlayAnimationNode_GetClipAgeBits` | `SACS_PlayAnimationNode_NextClipAgeBits` |
| 0x7F6810 | `SACS_DecisionGraphNode_LoadEndTag` | same |
| 0x7F84E0 | `SACS_DecisionMakerSet_UninitializedCopy` | same |
| 0x7F8530 | `SACS_DecisionMakerSet_UninitializedFillN` | same |
| 0x7F8630 | `DecisionGraphExecutionContext_PreloadResource` | same |
| 0x7F8860 | `SACS_StateMachine_HasResource` | same |

- 0x7F63E0 was renamed: each call also moves the try counter on, so it is not a plain "Get". The draft had the two flags wrong: they mean a clip with two actors and an object clip [verified in 0x7F8AC0]. The jump table 0x7F6648 has the order z, y, x, w [verified].
- 0x7F6340: seven more result words were found by script (adult_dog, adult_little_dog, adult_cat, adult_horse, baby_horse, adult_deer, adult_raccoon).
- 0x7F8630: 0x549320 always adds an entry, so a second request for one key does not lose a holder [verified].
- 0x7F8860: that its object is the state machine stays [inferred].
- Use: animation. 0x7F63E0 and 0x7F8860 choose the clip for age and species; 0x7F8630 preloads.

## Batch 34-1 part 5 (folder `l34g1e`, judged 2026-12-25)
The frozen draft had the right sha256 (`ab6c09864e1b1f70e2189b27498f3cd3ccb65a761f159fc1463bd72d76bdc318`) and was not changed. The blind reader got only the listing and agrees on the action of all eight; its confidence is medium for 0x7F69D0, high for the rest. None of the eight has a real name on master or any `fn-names` ref; 0x7FA850 has only a generated label [verified by script, `sym.py`].

| Address | Accepted name (all as drafted) |
|---|---|
| 0x7FA850 | `SACS_DecisionMakerSetVector_Resize` |
| 0x7FAA70 | `SACS_PathDeque_At` |
| 0x7FACD0 | `SACS_PathDeque_PushBackNewBlock` |
| 0x7FADC0 | `SACS_PathDeque_PushFrontNewBlock` |
| 0x7FC320 | `SACS_PathDeque_Assign` |
| 0x7F6680 | `SACS_CreatePropNode_SetPropParameter` |
| 0x7F6780 | `SACS_DecisionGraphNode_LoadFromChunk` |
| 0x7F69D0 | `SACS_PlayAnimationNode_ReadClipIkTarget` |

- 0x7F69D0: the judge checked the argument order at 0x7F9B43 to 0x7F9B50 and the two hashes in 0x5790A0 (0x104 from the string at 4, 0x108 from the string at 0x204) [verified].
- 0x7F6780: all eight tables with 0x7FE4E0 in slot 14 were read again [verified]. It does not test for a null data pointer.
- 0x7FC320, 0x7FAA70, 0x7FACD0: the calls in 0x7FC880 fit the stated purposes, also the test of the bytes at 0x4F and 0x28 of a node [verified].
- Use: animation (state machine files, clip choice, props) and the path finder of the state machines.

## Last row of batch 34-1 and batch 34-2 part 1 (folder `l34g2`, judged 2026-12-25)
The frozen draft had the right sha256 (`2b5540c593ba7ad917fe3378fbaf66ad211d225be9aa5b40ef20979c453f6e84`, kept as `prop0-frozen.txt`). The blind reader got only the listing and agrees on the action of all ten; its confidence is low for 0x7F6900, high for 0x7FC430, 0x7FD320 and 0x7FD390, medium for the rest. After the judging the purpose of 0x7FD3E0 was corrected (`prop0.txt` now has the sha256 `4ac648f808075980abbfa407567e48762191a3bc80ce324e92d9cb60509be16f`), so `prop0.sha` fits only the frozen copy.

| Address | Accepted name (all as drafted) |
|---|---|
| 0x7F6900 | `AsyncResourceHolder_WaitForLoad` |
| 0x7FC430 | `SACS_PathDeque_Insert` |
| 0x7FC730 | `SACS_PathFinder_FindAllPaths` |
| 0x7FC840 | `SACS_PathFinder_CollectPathsToState` |
| 0x7FC880 | `SACS_PathFinder_SelectPath` |
| 0x7FCCD0 | `SACS_PathFinder_GetNextState` |
| 0x7FD320 | `SacsManager_UnregisterComponent` |
| 0x7FD390 | `SacsManager_RegisterComponent` |
| 0x7FD3E0 | `SacsManager_QueueDriver` |
| 0x7FD460 | `SacsManager_RunDriver` |

- 0x7F6900: the blind reader could not say what the call means. The meaning comes from 0x729060, which waits for the job of the request, and from 0x7F98C6 and 0xB6F03D: the first uses the pointer right after the call, the second calls only when bit 0 is set [verified].
- 0x7FD3E0: the draft gave only one reason for flag 1. All 13 call sites were read: 0x8045A8, 0x80475A and 0x800669 pass 1, the other ten pass 0. 0x804580 also passes 1 when its list at 0x11C is not empty or its byte at 0x147 was set [verified].
- 0x7FC730 to 0x7FCCD0: the argument order was counted again with the saved registers; it fits at the call sites, also the choice and the mode [verified].
- 0x7FD320: the judge read 0x7FD520 and the constructor again and confirms the stopped round of updates [verified].
- Use: animation (state machine update, path to the next state) and, for 0x7F6900, waiting for resources, also in Create a Sim, pools and thumbnails (a possible stutter; the thread was not read).

## Batch 34-2 part 2 (folder `l34g2b`, judged 2026-12-25)
The frozen draft had the right sha256 (`a76bc11cd4a95ed8b8c3598c79073cddde626d6bb6eb7ace4c4a032e89f293a2`, kept as `prop0-frozen.txt`). The blind reader got only the listing and agrees on the action of all ten; its confidence is high for 0x7FD660, 0x7FD7D0 and 0x7FD8C0, medium for the rest. Nine names accepted as drafted, one renamed, none rejected, no duplicate. After the judging `prop0.txt` was corrected (sha256 `eebcb14998841e1cb031e47c101d8853930f4cb1bce0dc11b750f64514e70bab`), so `prop0.sha` fits only the frozen copy.

| Address | Accepted name |
|---|---|
| 0x7FD5A0 | `SACS_ParameterDefinition_SetDefaultHash` |
| 0x7FD5E0 | `SACS_ParameterValue_SetHash` |
| 0x7FD630 | `SACS_State_SetDecisionGraph` |
| 0x7FD660 | `SACS_State_GetProperties` |
| 0x7FD770 | `SACS_ActorOrParameterDefinition_Load` |
| 0x7FD7D0 | `SACS_State_SetJoin` |
| 0x7FD810 | `SACS_ActorOrParameterDefinition_GetName` (draft: `SACS_Definition_GetName`) |
| 0x7FD840 | `SACS_ParameterValue_SetString` |
| 0x7FD890 | `SACS_State_GetName` |
| 0x7FD8C0 | `SACS_State_SetOneShotHold` |

- 0x7FD630: the draft marked the decision graph as inferred. It is one [verified]: 0x802150 passes the object at 0x38 of a state to 0x7F5400 (run a phase of the graph), and 0x8021A0 takes the state from 0x68 of the graph and reads its name hash (0x28) and its public byte (0x4F). The load 0x7FEC90 does not test the class of the resource [verified].
- 0x7FD810: renamed, because "Definition" alone does not say which class; the load of the same two classes (0x7FD770) already had the longer word. Both classes free the string at 0x30 (0x7FD9A0, 0x7FE040) [verified].
- 0x7FD5E0: the blind reader guessed a borrowed pointer at 8. It is a hash: 0x7FD840 stores the result of 0x800100 there, and 0x7FD900 looks it up as a hash [verified]. A caller was missing in the draft: 0x802030 is also called at 0x766F66 [verified].
- 0x7FD660, 0x7FD7D0, 0x7FD8C0: the nine bits fit the managed `StateProperties.cs` (`Sims3.SimIFace.SACS`) one by one [verified].
- Use: animation, mostly the load of state machine files. No new EA bug found.

## Batch 34-2 part 3 and three rows of batch 34-3 (folder `l34g2c`, judged 2026-12-25)
The frozen draft had the right sha256 (`348ab13f5fe08b66c8cbbf4dc8b635bb6a73a4409e69f8a5c16a7bcc0e38abe7`, kept as `prop0-frozen.txt`). The judge was also the second reader: it wrote its own answer (`blind/out0.txt`) from the listing and the callers before it opened the draft. It was not fully blind, because this handoff with its facts was read first. It agrees on the action of all nine; its confidence is medium for 0x800860, high for the rest. Nine names accepted as drafted, none renamed, none rejected, no duplicate (`sym.py`, `addlane.py`). After the judging three comments in `prop0.txt` were corrected (sha256 `51868ca9e292360435f180c15f184b21587923065b2b11f2a8bbf6d030bc76cf`), so `prop0.sha` fits only the frozen copy.

| Address | Accepted name |
|---|---|
| 0x7FD900 | `SACS_ParameterValue_GetString` |
| 0x7FD9F0 | `SACS_State_SetOneShot` |
| 0x7FDA90 | `SACS_State_SetProperties` |
| 0x7FDE30 | `SACS_StateMachine_FindParameterDefinition` |
| 0x7FEC40 | `SACS_State_AddNextState` |
| 0x7FEEF0 | `SACS_StateMachine_Load` |
| 0x800230 | `StateMachineDriver_CancelWalkerState` |
| 0x800520 | `StateMachineDriver_GetParameterValueAt` |
| 0x800860 | `StateMachineDriver_FindActorInst` |

- 0x800860: the class word was inferred and is now proven. The walker constructor 0x803E90 stores the driver at 4 and passes itself to 0x805CD0, which stores it at 0x18; 0x805200 takes the object at 4 of the one at 0x18 [verified].
- 0x800230: the second caller 0x802E90 was read. The walker is not null there and the call fits the name [verified].
- 0x7FDE30: the draft gave NamespaceMap0From as an example. The maps 0 and 1 go by hash through 0x7FDCA0; the text lookup starts at map 2 [verified: 0x7F8FC0].
- 0x7FEEF0: the judge wrote 4 arguments in its own answer; the draft is right with 3 (ret 0xC). The size check with the wrong unit is confirmed [verified: 0x7FEF14, 0x7FEFFD, 0x7FF00E].
- Use: animation, load of state machine files. No new EA bug beyond the one the drafter found.

## Folder l34g3: judged and closed (2026-12-25)
Draft sha256 `ccb4cc2b8357cbec2a74ea8d24c808c72aae46a9c11e7097c4a3425b00a16044`, right before the judging; that text is now `l34g3/prop0-frozen.txt`. The judge read the blind input before the draft (no separate reader). All 13 actions agree; one name and four comments were changed.

| Address | Name |
|---|---|
| 0x7FFA30 | `SACS_SelectOnNode_Load` |
| 0x800260 | `SACS_StateMachineDriver_Walker_MarkForUpdate` |
| 0x8003D0 | `SACS_StateMachineDriver_Walker_IsWaitingForAnimation` |
| 0x8005E0 | `StateMachineDriver_CanWalkerProceed` |
| 0x800680 | `StateMachineDriver_SetWalkerNextState` |
| 0x8006F0 | `StateMachineDriver_IsIdle` |
| 0x800800 | `SACS_StateMachineDriver_Walker_GetSaveFlags` |
| 0x800CB0 | `SACS_StateMachineDriver_Walker_Save` |
| 0x8010F0 | `SACS_StateMachineDriver_Walker_Reset` |
| 0x801150 | `SACS_StateMachineDriver_Walker_GetLastRequest` |
| 0x801430 | `StateMachineDriver_Reset` |
| 0x801530 | `StateMachineDriver_CopyStateToOtherWalkers` |
| 0x8015D0 | `SACS_StateMachineDriver_Walker_AddRequestCallback` |

- 0x8005E0: was `StateMachineDriver_CanStopWaitingForAnimation`. The draft said that every caller writes 0 to 0x6C when the result is 1. 0x8023BA does not: there the walker does not wait yet, and the result says whether it may be updated [verified].
- 0x800680: 0x8031E2 passes the next state of the path or null, not the state asked for [verified: 0x80314C, 0x803167].
- 0x8003D0: "waiting for animation" was inferred, now shown by the clip monitor [verified]. 0x8015D0: "callback" was inferred, now shown by the call in 0x800AC0 [verified].
- Still inferred, as marked: seconds, "still loading" in 0x8006F0 (bit 0 of the object at 0x10), the save game as the stream of 0x800CB0, "stop the animation" in 0x801430, and SelectOn as class word of 0x7FFA30.
- 0x7FFA30 has only the generated name `vt_0101FD68::vf_06` on `feature/fn-names-auto-1224`; it counts as unnamed. The other 12 have no name on any ref [verified by script].
- Use: animation, save and load of walkers. No new proven EA bug; one lead (0x800B20) is in the handoff.

## Folder l34g3b: judged and closed (2026-12-25)
Draft sha256 `58789f1f9e30651fd67584f1c85b504a0aa91ceb5fb315956f0131ab43c352c6`, now `l34g3b/prop0-frozen.txt`; the text with the corrections is `7ed7a9d5d0b26d578cdbf0e519be1b7ce5e8ffa18fdd6a50321736be250efc57`. The judge read the blind input before the draft (no separate reader). All nine rows are accepted, no name was changed, two comments were.

| Address | Name |
|---|---|
| 0x801D20 | `StateMachineDriver_RemoveEventFilter` |
| 0x801F40 | `StateMachineDriver_AddParameter` |
| 0x801FB0 | `StateMachineDriver_GetOrAddParameter` |
| 0x802050 | `StateMachineDriver_GetParameterValueHash` |
| 0x802080 | `SACS_StateMachineDriver_Walker_ReleaseBridgeWait` |
| 0x8021A0 | `StateMachineDriver_RunStateGraph` |
| 0x8022E0 | `StateMachineDriver_IsWalkerReadyForTransition` |
| 0x8023D0 | `SACS_StateMachineDriver_Walker_DebugDump` |
| 0x802550 | `SacsEvent_CtorFormatted` |

- 0x8021A0: the judge took the call of 0x7F5400 for a debugger notice; its body runs a phase of a decision graph, so the draft is right [verified: 0x7F5400].
- 0x802550: the judge took the last two arguments for the ends of a text; they are a format and its values, so the draft is right [verified: 0x409F50, call 0x802CF5].
- 0x802080: the draft did not know where the byte at 0x24 of the actor instance is set. 0x8039B0 sets it (0x803A90, 0x803AA0) when a walker takes a request with kInterrupt [verified]; added to the comment.
- 0x8022E0: "actors that move together" for the byte at 0x3C is now marked as inferred.
- Use: animation. No EA bug found.
