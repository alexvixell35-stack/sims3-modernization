# Handoff 1224c: save-trip-hold, urn destroy at every written save (WIP, selftests RED)

Branch `bugfix/save-trip-hold-1222`, worktree `.claude/worktrees/save-audit-1222`. Not pushed, no game run, nothing running.

## Goal (Rodney 2026-12-24)
Every written save: broken NPC urns marked and destroyed in SgKeepWrite, no safety copy. Household/unknown urn kept, trip goes,
repair later; copy failed for a trip = warning, no repair (docs/370 §241, added).

## Done (not compiled against EA)
- `CloudedBornUrn.cs`: BuSaveRefuse runs BuLastTry (switch kCloudedUrnTripDestroy) and skips Doomed; BuDestroyDoomed no copy.
- `CloudedSaveGuard.cs` SgKeepWrite calls BuDestroyAtWrite; removed from the SbRunOnce delegate. `UrnGoneNotice` in Core.
- `saveaudit/run.ts`: game-save mark/destroy and household-kept cases (44-47), copy mutants replaced.

## Red
1. `tools/selftest/saveaudit/run.ts`: "bu-attach: shipped code" and "bu-lasttry: shipped code" (log `build/urnfix.log`).
   [inferred] bu-attach has the switch on in its stub, so BuSaveRefuse now repairs/marks: set it off at its Main start.
   bu-lasttry: find the return code; the travel-copy cases (copy From/Res) no longer apply.
2. `tools/selftest/saveguard/run.ts`: compile error, stub needs `BuDestroyAtWrite()`. Check travelhold and cloudedsliced too.

## Next
- Merge conflict with `bugfix/save-pagein-first-1224` d48d047195: there the check is `BuSaveRefuseRun`; put the BuLastTry call and
  the Doomed skip into it. 15 files conflict.
- Native op 19 / CL_IC_VERSION 21 is now unused (left in). `kBuCopyOp` gone from C#.
- Whole-bus rule is in the farschoolbus lane (`fsbempty-finish-1224`, FsbHeld); unidentifiable-Sim case not checked.
- Older leftovers: handoff 1224b.
