# refs-lost after replay (bugfix/refslost-after-replay-1228, 2026-12-28)

## Finding
- [verified, log] `refs-lost` UberBoxPedestal.mViewIop x2 (job ip, chain save-matrix-sepsave-rerun1-r2-1228) came from the save path:
  `recloud save wait lots=1`, `in-why why=save`, `recloud in`, FAIL, `recloud save page-in`.
- [verified, code] RcSaveFinish ran CbFinish without CbWorldStartReplay. The log has no replay line, so it cannot show whether the
  check task replayed during the wait. [inferred] it did not.

## Fix
- RcSaveFinish replays (CbDropArchTwins, CbWorldStartReplay, CwtReplay) once before CbFinish when not replayed and not pre-start.
  All before the write. No Sleep/Yield or interaction push in CloudedReplay.cs; EA methods it calls were not audited.
  CbSaveFlush already replays during a save.
- Selftests: saveaudit `save-replay` (two mutants killed), saveguard pass. ts3fixes builds for 1.67 and EA 1.69.

## Follow-up (same day)
- CbSaveFlush runs CwtReplay too (saveaudit flush-cwt).
- [verified, IL EA 1.69] boat idle, tether, footprint (push flag false), TV play, pool bar VFX: no yield, push or move reached (static call walk, depth 6, no virtual dispatch). StereoCommunity and BuffetTable world-start steps can queue interactions (queued only).
- [verified, IL] EA arrival pass: DisposeMeteorShowerRocks filters match ours and it calls CleanUpForMoving (queues ghost interaction). EA does it once per dirty future arrival, not every load. Kept before the write; deferring would save the leftovers for good. CwtReplay now runs once per lot (cwt-once).
- ae6e360ee: not needed and not to be merged: the replay already runs EA AddInteractionsToDisplayedObject before CbFinish. Same pair is not added twice (Equals = definition + target). A stale pair for the old pedestal instance would double [inferred]; the H3 step drops it (view-once).

- Review fixes: CwtReplay marks the lot done right after its deletes; each replay step in RcSaveFinish has its own catch (ReplayFail). The ResetException rethrow there stays swallowed by RcSavePageInAll on purpose: letting it through would reach the barrier's destroyed-task path (rollback, nothing written).

## Open
- v0.3.7 has the same gap (RcSavePageInOne); kCloudedBorn and kCloudedRecloud are false there.
- No in-game check. builds.json not registered. No gate, selftest-all or queue.
