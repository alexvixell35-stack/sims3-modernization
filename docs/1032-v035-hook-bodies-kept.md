# v0.3.5 hook bodies kept as `_v035` for v0.3.6 (branch bugfix/hookbodies-v035-1219, 2026-12-19)

Goal: a save made on released v0.3.5 (release/v035-final-6, package sha256 0140b3c5) while a Sim sleeps inside one of our hooks still loads with the Sim's frame. No game run. Mechanism: docs/1021. Verdicts per hook: release-notes file v036-hookbodies.md (not in the repo).

Marks: [verified] = read or measured offline here; [inferred] = our reading.

## Result [verified, compiled with the repo's csc]
- 13 of the 14 changed hooks keep their v0.3.5 body as `<Method>_v035`: RxsSlotHook.SlotHook (v0.3.6 rc3, RhExitShare.cs; the v0.3.5 body uses ShlScope, the new one RhExitShareCore.Scope + IsPlayerSim), MotivesUpdateHook.UpdateHook, AgeUpAbortHook.PreHook, DoorGenOccultHook.RemHook, WlsHerdHook.HerdHook, WcHook.InitHook, StrayLeaveHook.HelperHook, BPhHook.FundsHook, DdPregMergeHook.MergeHook, WlsAnimalHook.SimHook, CcActionData.TestHook, RagUncle.FatherHook, RagUncle.MotherHook; the last, MountHook, is allowed (below). SlotHook has no allow line (Rodney did not approve one): a Sim saved asleep in SlotHook finds SlotHook_v035 by IL checksum.
- IL checksums of all 12 `_v035` bodies in the new Ts3Fixes.dll equal the same-named method in the Ts3Fixes.dll extracted from the published v0.3.5 asset (sha 0140b3c5 checked after download), and are unique in the new DLL: `node tools/selftest/ssremap/run.ts --dll <new> --old <old> --tag v035`.
- MotivesUpdateHook.UpdateBody: checksum identical old vs new (1e1ea700); UpdateOrig and ctor too. UpdateHook itself changed (kept as UpdateHook_v035, 7f5e4706).
- No 14th hook: `hookbodies --base=v0.3.5` on bugfix/npcstall-linked-order-1219 @1ac930047e gives the same 13 FAIL as release/0.3.6, against v0.3.5 and against final-3 alike (the "14" was the summary FAIL line).

## RagUncle.FatherHook / MotherHook: KEEP the body
The audit path goes through SimDescription.get_IsFemale, whose closure reaches Localization and IsPerformingAnyServiceOfType (callgraph query depth 14) [verified]; IMiniSimDescription.IsFemale is an interface call. No sleep-free proof was read hop by hop, so no allow line [rule: when unclear, keep the body]. Cost: two tiny methods.

## RideRunHook.MountHook: kept body impossible, allowed
The v0.3.5 body (`RideNoteRun(this); return MountOrig();`) has an IL checksum shared by DismountHook, BeingDismountedHook and 10+ other tiny hooks [verified by ssremap: MountHook_v035 failed "checksum shared by ..."]. SsRemap refuses a shared checksum, so MountHook_v035 could never be found: removed. MountHook is allowed with a reason (allow.txt `RideRunHook.MountHook@v0.3.5` and `#locals`): a Sim asleep in Sim.Mount.Run resets once. The same sharing existed in v0.3.5 itself [inferred: how the game picked a twin there is unknown].
Decision (Rodney 2026-12-19, relayed by the coordinator): accepted. v0.3.6 ships MountHook as changed, horsemountltr and horsemountltrhh ON, with the one-time reset for a Sim saved while mounting a horse. Not a publish blocker any more. (Rejected alternative: revert MountHook to the released body and drop the swap; the swap needs try/finally around MountOrig, so it cannot live outside the body.)

## Check changes
- ssremap `--tag vNNN`: only `_vNNN` bodies are compared to `--old`; no tag = all kept bodies (as before), so other releases are checked by their own `--old`/`--tag` run. The check now lists every failing body. Proof: MotherHook_v035 with its return negated fails (0xe9bf319c vs 0x8785122f); without `--tag` the _v034 bodies still fail against the v0.3.5 DLL (16 lines).
- hookbodies default base: the tag v0.3.5, else release/v035-final-6 on origin or dev, else commit 06fe70f0b4 (was final-3, never shipped; its src differs in 15 files).
- household-sleep-hooks.ts still defaults `--release` to final-3 (tuning only, left).

## Static review
Diff: 12 `_v035` copies (source from tag v0.3.5, comments aside), two allow lines, ssremap flag, hookbodies default base. No behaviour change: nothing calls a `_v035` body. The `_v035` methods are public/instance as released so the checksum (opcodes, not tokens) matches.

## Pre-mortem
- A callee the old body names changed binding (helper became virtual): checksum still matches but the Sim lands in a changed callee; ssremap does not see it. UpdateBody is the one helper checked.
- Compiler drift: the check compares real DLLs, rerun it on every rebuild.
- The Sim is household and resets anyway where MountHook applies.

## Game test (prepared, not started)
Need a v0.3.5 save made while a Sim sleeps in Motives.UpdateMotives (Simulator.Sleep(0) at Motives.cs:655, when the motive loop runs over 1 ms). No such save exists in the repo [inferred: none listed in docs/data]. Make one with the released v0.3.5 build (Bin state apex, package 0140b3c5): a lot with many Sims, save through the harness save step while UpdateMotives is mid-loop (a debug sleep-force is not in v0.3.5; try a crowded lot and save right after a time jump, check `ssremap` counters in the v0.3.6 log). Pass: the Sim keeps its interaction queue, the ssremap landing counter rises, scriptErrorsMax 0, household save untouched, backup-docs --full first. Queue not written (needs Rodney's go).
