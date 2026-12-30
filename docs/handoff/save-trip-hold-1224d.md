# Handoff 1224d: save-trip-hold, urn destroy at every written save (selftests green, not gated)

Branch `bugfix/save-trip-hold-1222`, worktree `.claude/worktrees/save-audit-1222`. Not pushed, no game run, nothing running.
Supersedes 1224c. saveaudit, saveguard, travelhold, cloudedsliced pass; `build-fixes.ts` compiles against EA. Not run: selftest-all, gate-check.

## Fold merger: what to keep for this fix
From this branch:
- `CloudedBornUrn.cs`: BuSaveRefuse runs `BuDestroyArmed() -> BuLastTry()` on every non-hold save (after BuUnmark), skips `p.Doomed` in both loops;
  BuDestroyDoomed has no copy and checks BuDestroyArmed, BuMayDestroy.
- `CloudedSaveGuard.cs` SgKeepWrite: the BuDestroyAtWrite line with its condition (nothing listed, or a write native cannot refuse).
- `CloudedSaveBarrier.cs` SbRunOnce: no `BuDestroyAtWrite` in the write delegate (never add it back); the method BuDestroyAtWrite stays.
- `saveaudit/run.ts` bu-destroy, keep-travel, bu-lasttry; `saveguard/SaveGuardTest.cs` BuDestroyAtWrite stub.
From `bugfix/save-pagein-first-1224`: the check is `BuSaveRefuseRun`; put the BuLastTry call and the Doomed skips into it, keep its page-in-first flow.
From `fsbempty-finish-1224`: the whole-bus rule (FsbHeld); it does not replace anything above. Unidentifiable-Sim case not checked.

## Left
- Native op 19 / CL_IC_VERSION 21 unused (removal needs a native rebuild).
- Older leftovers: handoff 1224b.
