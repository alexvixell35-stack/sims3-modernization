# Handoff: save without page-in, build step 2 (docs/1060 section 11.4)

2026-12-26. `tools/save-page-merge.ts` is built, its self-check passes. Read docs/1060 section 11.11. No GO or STOP.

## Left
1. Real output: the run on `_pagecopies` ends in `refused: page 258 lot 7787005353193071120: object id 7787005359106368544 twice`. Find which lot records
   hold that id (runner `_tsc/real.ts` outside the repo prints the holders), decide whether it is a real duplicate, then run `main` and record the counts.
2. Independent reader with planted errors (another agent, without reading the tool).
3. The reader must check: ref, class, key and vint rewriting, `len` sites (`Protected`), task and method offsets, `mTaskIndices`, lot record numbers.

## Data
Page copies: `_pagecopies` next to the worktree, outside any repo. Read-only. Output: `_tsc/out`.
