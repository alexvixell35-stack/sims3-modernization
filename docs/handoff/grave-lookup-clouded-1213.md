# Handoff: grave lookup while the lot is out (2026-12-13)

Branch `bugfix/grave-lookup-clouded-1213`. Steam compile done, reviewed, `gravelookup` selftest and 27 of 27 mutants pass. Not run in game, not folded. Design, review and limits: docs/370 sec. 229.2.

Open:
1. `node tools/selftest-all.ts --changed` (not run: context limit), then the full run and the lane gate.
2. `refs-resolve-check` was skipped in the compile: the worktree has no game-copy junction.
3. Register the build `ts3fixes.grave-lookup-clouded-1213`, fold, EA compile.
4. I-1213-27: in game, "Find Grave" for a Sim whose grave is out.
