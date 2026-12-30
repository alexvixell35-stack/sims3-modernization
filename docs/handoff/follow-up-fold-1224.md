# Follow-up fold, step 1 (2026-12-24)

Branch `merge/follow-up-fold-1224`, worktree `.claude/worktrees/merge-follow-up-fold-1224`.
Merge `daaf8bb2d0` = third fold `56d6214f23` (not landed) + `dev/merge/farsim-live-duet-1223` `26cd645c99`. Not pushed.

## Conflicts (all resolved as union)
- `docs/data/registry-reservations.json`: both sides' rows kept (1537 rows, no duplicate id, no fixes/doc range overlap from 9500 up).
- `Fixes.cs`: third fold `fartakete` line (docs/1056) plus `farwalk`, `farviewcars`, `farschoolbus`.
- `Instantiator.cs`: third fold `kFarTakeTeenElder` line plus `kFarWalk`, `kFarViewCars`, `kFarSchoolBus`.
- `tools/harness/repros.json`: far-Sim changed no existing row; its 10 new rows appended to the third fold's text (1900 rows).
  The third fold's file is not in `JSON.stringify` format, so the keyed merge driver refuses it on every merge. Not reformatted here.

Read back: 10 far-Sim switches OFF (kFarView, kFarSceneGroup, kFarSceneLease, kFarScene, kFarSceneAct, kFarScenePacks,
kFarSceneYard, kFarWalk, kFarViewCars, kFarSchoolBus). The merge removed no household-exemption line.

## Not done (waiting for a quiet PC: third fold game queues)
- No compile (ts3fixes, ts3agent, native) and no selftest. Zero checks run on this merge.

## Next
1. When TS3W.exe and the chain are gone and 8 GB RAM is free: build ts3fixes, ts3agent, native; run `tools/selftest/far*/run.ts`,
   unloaddesim, desimrefs (pin "T4 demote scrubs before its destroy" was red before), cloudedidentity, cloudinggates,
   interaction-sweep-report, check-log-paths (list from `.claude/follow-up-fold-plan-1224.md` in the main checkout).
2. `node tools/agent-merge.cjs finish merge/farsim-live-duet-1223` not run: it removes that worktree; decide after step 1 passes.
3. Rule re-review of the far-Sim save paths (none on record after findings 1-8), then plan section 4 step 2 (recloud-scripttask).
4. If the third fold head moves, merge it in.
