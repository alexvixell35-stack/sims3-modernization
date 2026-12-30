OUTDATED: this rc2 draft is replaced by release-0.3.6-lenovo-ea-rc3.md (set v036rc3-ea169). Do not send rc2.

# v0.3.6 rc2, EA 1.69 kit for Lenovo (DRAFT, not posted, nothing copied to the share)

Kit (set `v036rc2-ea169`, files in the main checkout `game-copy/`, sha256 prefixes from docs/data/builds.json):
- `ts3native.asi.v036rc2-ea169` (8bec53806313a1ee): the ea169 asi, `ts3native 0.36.371-v036rc2`, install as ts3native.asi.
- `ts3native.ini.v036rc2-ea169` (5f10565f2a707567): the -rc.ini (ts3native-ea169-rc.ini from `node tools/ea-ini.ts`), install as ts3native.ini.
- `ts3fixes.package.v036rc2-ea169` (e77fc56f080e65ed): same package as Steam.
- `ts3agent.package.v036rc2-ea169` (54027983eae7313c): same package as Steam.

Needs: branch `release/0.3.6` (pushed by the main agent), EA 1.69 install, game exited.

Run, from the release-0.3.6 worktree root:

    node tools/harness/queue.ts tools/harness/queues/v036-ea-v036rc2-0306.json

Jobs (~30 min, a FAIL stops the queue): v036-smoke-ea, v036-hh-stairlanding-ea, v036-hh-privacyshoo-ea. Each reads back `ts3native 0.36.371-v036rc2` and fails if kClouded*, kMoveFinishHh or kSaveStackMap show in "settings on". Report the verdict (`node tools/harness/verdict.ts`) on PR #3.

Not covered: no job loads a save made mid-mount (horsemountltr one-time reset), EA save matrix, timing.
