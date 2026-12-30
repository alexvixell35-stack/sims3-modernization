# Function names, lane 41: handoff (2026-12-25)

Branch `feature/fn-names-lane41-1225`, worktree `.claude/worktrees/fn-names-lane41-1225` (both not made yet). Base: `docs/fn-names-lists-39-42-1225`.

Work list: the 291 rows with `lane` 41 in `docs/data/fn-lanes-new.csv`, first address 0xC21FF0. Areas [inferred]: world 157, script boundary 60, routing 14, resource loading 13, renderer 12, base 11, save/load 8, objects 5, animation 5, host 4, memory 2. Names go only to `docs/data/fn-names-new-lane41.csv`.

## State
0/300 names accepted. The list holds only 291, so the lane ends short of 300. No batch started. Next step: batch 41-1.

## Method
As lane 38: read `docs/handoff/fn-names-new-lane38.md` (ways of working, worktree recipe, lessons) on `feature/fn-names-lane38-1224`, and `docs/handoff/fn-names-outward-1224.md` (proof rules) on `feature/fn-names-lanes23-38-1224`. Change the lane number to 41, the date in the branch and worktree names, and the base to the one above.

## The list
- Made as lanes 23 to 38: rows of `fn-targets-new.csv` (commit 2f6ed37968) in rank order, without functions in lanes 1 to 38, functions with a name on a local or fetched `fn-names` ref, `master`, a05da5b0d or dbe1c24f1 (generated `vt_` and `uses_` names do not count), and container templates (`templates()` of `tools/ghidra/names/lanes_new.py`). Grouped with `groups()`; a group over a lane border is cut.
- Lanes 39 to 42 take everything that is left of that file: 1,163 functions. A further lane needs a new source of candidates.
- Many rows are linked to functions of lanes 23 to 38: look up their names first.
- Some library code passes the template filter (lane 34 closed 22 such rows): close those without a name.
- The 291 rows (`grep '^41,'`, without CR) have the sha256 `7afe04f14bc20f0be6ca4cd3cd42f7557d5a171f30988505cedb314a210a9ac4`.
