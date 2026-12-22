# Handoff: re-cloud on demand RC1b (2026-12-04)

Branch `feature/recloud-1204` (worktree `.claude/worktrees/recloud-1204`), design docs/370 §36, ledger §666.
Coordinator note: the clouded branch owns docs/370 §20 (rerun13 spawn op); `CloudedBornCheck("spawn")` exists there. Rebase onto
`bugfix/clouded-born-mark-1204` head (8930cf3e0 or later) before editing CloudedBorn.cs, or keep the re-cloud ops in their own case block.

## Built
- `CloudedCore.RecloudDecide` + facts `SelectedNear`, `ObjectsInUse`, `OpenInteractions`, `PendingRoutes` (reasons 20-23);
  selftest `tools/selftest/cloudedcensus` (each rule at yes / unknown / out of range; 6 mutations FAIL).
- `clouded.cpp`: `CL_PAGED` row flag + generation column, `ClPageNameParse`, `ClPageKept`, `ClPlanFlags`, `ClPrunePages`; selftest
  `--clouded` (3 mutations FAIL).
- Reserved: ts3fixes counters 2006-2011 (re-clouds, page-ins ok, page-ins differ, refused, page files written, page files read).

## Next (in order, one agent, Opus; ~3-5 h + 1 game run)
1. Native: move Atlas `OutBegin` / `OutWrite` (pagedlots.cpp :413-510) into `clouded.cpp` as `ClOutBegin` / `ClOutWrite`, writing
   `page.<id>.<gen>.pkg` in `ClDir()` (name = `ClPageName`, gen = next unused, both deleted in RC1 as unused; restore them with their
   first caller). Add the writer addresses (`0x7D3F70` ctor/init/dtor, set mode `0x936DB0`, script save `0x94ED90`, lot save
   `0xC6F520`, table save `0x7D6710`), `Dbpf` check and CRC from Atlas. Re-read each address with capstone on Steam 1.67 first.
2. Native page-in source: `ClPageInImpl` takes the page file for a `CL_PAGED` row (skip the world-file size/time check, check the
   header CRC instead); the -7 / foreign path unchanged. New internal calls `OutBegin(lo, hi)`, `OutWrite(count, census)`; a set
   row is added by OutWrite with `CL_PAGED` + gen, count / census = the pre-re-cloud census.
3. ts3fixes `CloudedRecloud.cs` (switch `cloudedrecloud`, tuning `kCloudedRecloud` false): facts for `RecloudDecide`, the P1 per-object
   refusals, `Seed` + `PageMarshaler` (tokens; tokenise static `ReactionBroadcasterParams` and mirror the message scope, D2 in §36.7,
   or stop and report), page set + `Detach` / `Reattach`, `Drop` (`Destroy`, vector 0), page-in via the existing born fill (the lot
   is a set row now), check = count + class census vs the pre-re-cloud census (not the mark), `Dangling` walk.
4. Harness ops in their own case block: `recloud:<hex id>` (pick: when no id, the first NPC lot `RecloudDecide` accepts, one of
   them changed by an NPC = a lot whose census differs from the mark), `recloud-in:<hex id>`, `recloud-status`.
5. Builds `native.recloud-rc1-1204` + `ts3fixes.recloud-rc1-1204` (kCloudedRecloud True), builds.json with sha256.
6. Repro `recloud-sv`: new game SV (family picker), `hold` off, page in all (`CloudedBornLeft` 0), re-cloud 2 NPC lots, page them
   in, `census=equal`; re-cloud them again, save, quit, reload, `left 0`, `census=equal` for both. Queue
   `tools/harness/queues/recloud-rc1-1204.json`: BP-free SV correctness, switch read-back, `scriptErrorsMax: 0`, household
   untouched, require the census lines, forbid `differs`, `unresolved`, `Dangling`. Dry-run, do not arm.

## Status 2026-12-05 (RC1b built, NOT RUN)
All six steps above are built (docs/370 §36.8-21.9): native page-out moved into `clouded.cpp`, `CloudedRecloud.cs` +
`RecloudCore.cs`, harness ops, builds `native.recloud-rc1-1204` / `ts3fixes.recloud-rc1-1204` (builds.json, staged in
game-copy), repro `recloud-sv`, queue `tools/harness/queues/recloud-rc1-1204.json` (dry-run clean, not armed). D1 verified static
(§36.9), D2 tokenised, D3 page-in before save. Counters 5230-5235. Next: run the queue; on FAIL use ts3-fail-triage. Then Atlas
deletes its P1 copy and calls `Ts3Fixes.CloudedNative` / `CloudedRecloud` (separate Atlas lane).
