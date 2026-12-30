# Handoff: clouded-reentry-cpark-1211 (lane A, items 1 + 6), BUILT, NOT REGISTERED, NOT RUN

Branch `feature/clouded-reentry-cpark-1211`; worktree `.claude/worktrees/clouded-reentry-cpark-1211`. Reserved: fixes 6271-6274, docs/51 §814.

## Done
- Code compiled (ts3fixes + ts3agent). docs/405 §9/§10 (static review + pre-mortem), docs/51 §814, docs/index.md, PLAN.md, fix ledger.
- EvrStep tolerates the shared `sRcJob` (lane B trigger, save-complete feed, harness): `CloudedReentryCore.EpAfter` (wait / one lost-answer retry / no loop).
- Selftests: cloudinggates VEN +21 core mutants killed (recorded with gate-check), 4 shape checks; frozenpageout pin moved. Test agent phase `npc_home_recloud recloud-here`.
- Builds staged (not yet in builds.json): `game-copy/ts3fixes.package.clouded-reentry-cpark-1211` (sha256 b608f7a0682f23d2...),
  `game-copy/ts3agent.package.clouded-reentry-cpark-1211` (c3aff1d352202d83...). Built from the tree of this commit.
- Repros `clouded-epvenue-recloud-sv`, `clouded-destroy-gate-sv`; queues `clouded-epvenue-recloud-1211.json`, `clouded-destroy-gate-1211.json` (gateBranch set, NOT armed).

## Left
1. `selftest-all --changed` result (was running at commit time; earlier pass: only frozenpageout failed, now fixed).
2. Register both builds: `node tools/builds.ts add game-copy/<pkg> --name <pkg name> --commit <this commit> --note ...`, then `builds.ts check`.
3. `node tools/harness/queue.ts tools/harness/queues/<q>.json --dry-run` for both queues (regexCases included); fix what it reports.
4. Full `node tools/selftest-all.ts` in background (no cap), then `gate-check.ts --branch feature/clouded-reentry-cpark-1211 --json`.
