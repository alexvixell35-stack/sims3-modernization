# Handoff: save without page-in, offline merge on real data (docs/1060 section 11.11)

2026-12-26. Branch `feature/save-no-page-in-1226`. `tools/save-page-merge.ts` merged 314 real pages into `saveload-source.nhd` and reparsed the output.
No GO or STOP. Replaces "Left 1" of `save-no-page-in-step2-1226.md`.

## Left
1. Independent reader with planted errors (another agent, without reading the tool or docs 11.11): ref, class, key and vint rewriting, `len` sites
   (`Protected`), task and method offsets, `mTaskIndices`, lot record numbers.
2. Pages that belong to one known save (the current set mixes worlds; 293 of 314 lot ids are not in the save).
3. Not done: see "Not done" in 11.11. The 90% bar of 11.4 is not met (3279 of 4964 pages accepted).
4. Full incremental selftest-all and gate-check not completed on this head (stopped for a running gate slot).

## Data
Page copies: `_pagecopies` next to the worktree, outside any repo, read-only. Runner `_tsc/real.ts` (object id dedup), output `_tsc/out`.
