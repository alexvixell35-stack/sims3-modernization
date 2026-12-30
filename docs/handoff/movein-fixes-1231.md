# movein-fixes-1231 handoff

Base 0b0fabfad7. Not pushed, not built, not run in game, no gate.

- Item 1 (CmiLetGo, copy failed): refuted by reading. SaveHook calls SgCopyFirst before writing over; a failed copy gives a new name (CloudedSeparateSave.cs). No change.
- Item 2 (early "new save was not written"): fixed, sepsave case.
- Item 3 (read-back with the switch off): fixed, logs "on (save guard)".
- Item 4 (resort staff switch off): fixed, resortstaff wiring cases and mutants. 854b9c3839 does not change the switch-off behaviour.
- Item 5 (DsRefuse on the travel hold): confirmed and fixed. Both sites (CloudedSaveBarrier.cs write gate, DirectSave.cs DvRecheck) skip it for kHold; trips, moves and saves keep the notice. savebarrier case, directsave shape check and mutant.
- savebarrier "claim site" anchor was stale since 6028f8f41f (item 2); updated in run.ts.
- householdexempt: FAILs on two CloudedBornUrn.cs sites, a file this branch does not touch.
- Not run: mutants. "Copy fails and no new name" path in SaveHook: not changed.
