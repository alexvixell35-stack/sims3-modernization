# Safety copy arm: two save guard gaps (2026-12-24, bugfix/safety-copy-arm-1224 from 56d6214f23)

Code only. Not built, not tested, not pushed. Both gaps are also on master 20b72d2f94 (read in source).

- a. Cannot arm + damaged normal save: refused once (11, notice UnarmedNotice, counter 9581), next save written with the old
  warning (9582). Never: nothing damaged, travel save, town move, travel hold. Background save: refused, not counted as asked.
  Reset: world quit (SgShortReset, also covers loading another save) and any successful write. Save As under another name in the
  same session is not a reset (second save writes).
- c. SbRunOnce starts with SgDisarm (ClIcCarry op 13 id 1: arm, strict, trip name). No interface version bump: an older native
  only answers op 13. Quit to menu / another world: native statics survive, the next save run clears them.

## Open
- Save As over a name or Passport: EA deletes the target before the info step [inferred, old code comment]; a refusal then leaves
  no file at that name. The loaded save is untouched. Rodney to confirm "refuse once".
- Hooks unarmed AND a lot without scripts or a lost urn: two refusals (damage question, then no copy) before the write.
- op 15 (g_clPendStrict) is also left set by a throw; every save run re-arms it, not changed.

## Build and test
ts3native ASI and ts3fixes package; native selftest; selftest-all (saveguard, saveaudit, savebarrier, others that compile or
grep CloudedSaveBarrier.cs / CloudedSaveGuard.cs); mutants at the fold. Live: save hooks off (or forced arm failure) with a
damaged lot: first save refused, old file byte-identical, second writes.
