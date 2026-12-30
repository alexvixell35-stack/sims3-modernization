# native-fixes-1231 handoff (from 0b0fabfad7)

1. DONE: `[Clouded] StaleRestore` / `OlderPage`, default 1. selftest-only build ok, "clouded: PASS" (cases in clouded-test.h). Not done: docs/1074 mention.
2. TODO (confirmed). `SbKeepOld` (CloudedSaveGuard.cs:464) answer 4 falls through to `kSgNotSaved` (:461, "it was not changed"), and `CopyNewNameNotice`
   (CloudedSaveGuardCore.cs) says the same. Plan: helper called on answer 4 from `SbKeepOld` and `SgKeepOld` (CloudedSeparateSave.cs, SgReplaceDelete):
   say `OldSaveNotice(Bare(file), 4, folder)` (folder via Carry(27,i)), clear with Carry(26,4), remember the name; then drop the "not changed"
   clause from `kSgNotSaved`, `CopyNewNameNotice`, `kSepFailed`. Harnesses extracting these: tools/selftest/saveguard, savebarrier, saveaudit.
3. REFUTED as stated: `SgCopyFirst` already catches and sets copy=-1 (CloudedSeparateSave.cs:228), so the new-name path runs.
   Edge left (code reading, not tested): at :313 `ours && SgNothingLost(lots)` is true for an empty list after a throw, so our own separate
   save is written over with no copy. Fix: do not take that branch when the catch ran.
4. TODO, not looked at: `FsNoBody` wait in CloudedFamilySwitch.cs.

## State at stop (context cap)

- Item 3 DONE, commit 39b37eeaf4 (confirmed for the throw edge only; saveguard selftest ok).
- Item 2 DONE (the commit after 39b37eeaf4). saveguard ok; savebarrier and saveaudit ok too. Untracked build-native-fixes-1231* scratch files at the worktree root can be deleted.
- Item 4 TODO, read only so far: CloudedFamilySwitch.cs:22 `kFsDisposeTicks = 10`, FsSettle :156 loop :170, FsBodyThere :186 (second try :192).
  Plan: in FsSettle keep the 10 ticks as a floor, then go on while FsDying under a wall-clock ceiling (e.g. 10000 ms, as sSgRetryMs);
  SaveSleep(0) yields, FsNoBody stays for families no Sim of which can get a body. tools/selftest/switchdialog/run.ts pins the loop text
  and mutants at lines 30, 37, 54, 58-60: update them there.
- Left elsewhere: docs/1074 mention of StaleRestore / OlderPage. Unchecked: SaveHook write-over (`kept = SgKeepFirst`) goes on over
  the half-left folder when the answer is 4 (as before this change).

## Follow-up (after 9cdca811e4; code reading and selftests, not run in game, no build)

- SaveHook, split old save (answer 4): listed for a new name as after a failed copy; written over only if it cannot be listed or in a town move.
- Item 4 DONE: FsSettle waits 10 ticks or up to 2 s while a Sim is dying, then drops the body (DsDropBody, notice) and switches. Late EA Dispose refuted: DsDropBody runs Proxy.Dispose, which nulls mTarget, so the engine's later Dispose does nothing [verified, ScriptCore IL 1.67 and 1.69; engine disposing only through the proxy inferred]; simdisposelink (default on) keeps the new link anyway.
- docs/1074 names StaleRestore / OlderPage. Untracked build-native-fixes-1231* scratch files can be deleted.
