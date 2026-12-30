# v0.3.6 rc1, EA 1.69 run for Lenovo (2026-12-19)

Needs: the `release/0.3.6` branch (pushed by the main agent), the set `v036rc1-ea169` files in `game-copy/` (ts3native.asi / ini, ts3fixes.package, ts3agent.package, suffix `.v036rc1-ea169`; sha256 in docs/data/builds.json), game exited, EA 1.69 install.

Start, from the release-0.3.6 worktree root:

    node tools/harness/queue.ts tools/harness/queues/v036-ea-rc1-0306.json

Jobs (~30 min, a FAIL stops the queue): v036-smoke-ea, v036-hh-stairlanding-ea, v036-hh-privacyshoo-ea. Each reads back `ts3native 0.36.371-v036rc1` and fails if kClouded*, kMoveFinishHh or kSaveStackMap show in "settings on". Report the queue verdict (`node tools/harness/verdict.ts`) on PR #3.
