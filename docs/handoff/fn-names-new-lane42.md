# Function names, lane 42: handoff (2026-12-25)

Branch `feature/fn-names-lane42-1225`, worktree `.claude/worktrees/fn-names-lane42-1225` (both not made yet). Base: `docs/fn-names-lists-39-42-1225`.

Work list: the 290 rows with `lane` 42 in `docs/data/fn-lanes-new.csv`, first address 0xB32CE0. Areas [inferred]: world 153, script boundary 35, routing 19, save/load 18, renderer 17, base 12, resource loading 11, objects 10, memory 5, animation 5, host 4, Mono 1. Names go only to `docs/data/fn-names-new-lane42.csv`.

## State
0/300 names accepted. The list holds only 290, so the lane ends short of 300. No batch started. Next step: batch 42-1.

## Method
As lane 38: read `docs/handoff/fn-names-new-lane38.md` (ways of working, worktree recipe, lessons) on `feature/fn-names-lane38-1224`, and `docs/handoff/fn-names-outward-1224.md` (proof rules) on `feature/fn-names-lanes23-38-1224`. Change the lane number to 42, the date in the branch and worktree names, and the base to the one above.

## The list
- Made as lanes 23 to 38: rows of `fn-targets-new.csv` (commit 2f6ed37968) in rank order, without functions in lanes 1 to 38, functions with a name on a local or fetched `fn-names` ref, `master`, a05da5b0d or dbe1c24f1 (generated `vt_` and `uses_` names do not count), and container templates (`templates()` of `tools/ghidra/names/lanes_new.py`). Grouped with `groups()`; a group over a lane border is cut.
- Lanes 39 to 42 take everything that is left of that file: 1,163 functions. A further lane needs a new source of candidates.
- Many rows are linked to functions of lanes 23 to 38: look up their names first.
- Some library code passes the template filter (lane 34 closed 22 such rows): close those without a name.
- The 290 rows (`grep '^42,'`, without CR) have the sha256 `10a93188393fff7fb6e630a963fc02abf55951efa6a21d707a9c8d3c9c01fd8e`.
