# Handoff: skip without create (2026-12-05)

Branch `gaps/skip-nocreate-1205` (worktree `.claude/worktrees/skip-nocreate-1205`, from `gaps/rh-roleskip-1205`). Static only,
nothing built. Findings: docs/370 §51. Ledger V-660-32..28, I-660-44..38.

Result:
- Records have no length; EA's missing-content path also creates (placeholder). The only exact skips are (A) the whole-lot born
  skip that already exists (zero objects, terrain only) and (B) a per-record seek by an index of [start, len) measured by EA's own
  reader on the same bytes.
- With Rodney's 12-05 call (no per-object keep; rabbit holes, vehicles, shells unload, readers use proxies), lot-level
  "terrain only" is option A: keep `[Clouded] KeepObjects=0`. So `SkipNoCreate` builds, queue and census were not built.

Next (option B, the base for per-object streaming), ~2-4 h:
1. Close I-660-44 (the report-flag argument of `0x939B60`).
2. `[Clouded] SkipNoCreate` (default 0): the create gate logs `x <lot> <obj> <start> <len>` + block size and hash per world file on
   normal creates; on a later world-file load with a matching hash it seeks over skipped ids and returns 0 with the flag cleared.
   On any mismatch it does not seek.
3. Subset page-in with the gate inverted. Close I-660-46 first.
4. Save safety (§51.4): verbatim layer for fully skipped lots and a page-in before save for mixed lots. World-file loads only
   until script state has its own skip.

## Update 2026-12-05 (second agent): option B built, not run (docs/370 §57)

- I-660-44 closed (a10 = report byte), I-660-46 closed natively (V-660-36..34); open I-660-47..41.
- Built `[Clouded] RecordSkip` (native, default 0) + `kCloudedRecordSkip` (ts3fixes, default off): index, seek-skip at load,
  `PageInObjects` / `PageOutObjects` (export appended, Abi 1), page-in before save. World-file loads only.
- Builds native.clouded-recskip-1205 + ts3fixes.clouded-recskip-1205 (born + vacant + recordskip read back True), staged in
  game-copy. Queue `tools/harness/queues/clouded-recskip-1205.json` (repro `clouded-recskip-sv`), dry-run clean, NOT ARMED.
- Next: run the queue on a free machine; on green, BP + IP jobs; then a pick policy and re-cloud capture for changed objects.
