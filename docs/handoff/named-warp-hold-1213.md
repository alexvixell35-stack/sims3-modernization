# bugfix/named-warp-hold-1213 (off 9668fa0d1, merged with merge/fold-int1212e-1213 at d55816192)
Done: fix (docs/370 sec. 234), ready for the fold, NOT RUN in game. After the merge `namedwarphold` (30/30 mutants), `recloudtrigger` (153/153), `rhcloud`, `householdexempt` (87/87), `epcensus` (62/62 core, 60/60 shape) and `frozenpageout` pass; ts3fixes compiles for EA 1.69 and Steam 1.67.
What the failures were: text pins only, the guarded rules hold.
- `recloudtrigger`: the world reset has `CbWarpWorldReset` between its two pinned lines; the pre-check ends with the named-warp hold instead of `null`.
- `epcensus`: the count of late objects is followed by the docs/370 sec. 232 `CutOut` count in the same block (also failed in the base).
- `namedwarphold`: the job's `RcFacts` call got a third argument from the stone keep; the job still asks `RcObjectsRefusal`.
- `rhcloud`, `frozenpageout`: corrected by the merge. `householdexempt`: spacing in sites.json, corrected before.
Left: on the dive branch the hold must yield to a record on re-cloud (`DwOut`).
The other self-tests that read the changed files passed before the merge, not rerun after it: selftest-all of the fold covers them.
