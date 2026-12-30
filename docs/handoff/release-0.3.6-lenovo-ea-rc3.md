# v0.3.6 rc3, EA 1.69 kit for Lenovo (DRAFT, HOLD: rc4 replaces these files; not posted, nothing copied to the share)

HOLD: Rodney decided the moveflagkeep fix goes into v0.3.6, so an rc4 follows. Do not send this rc3 kit. When rc4 is built, only the set name, file names, hashes, version string and queue name below change. The rc2 draft (release-0.3.6-lenovo-ea-rc2.md) is outdated.

Kit (set `v036rc3-ea169`, files in the main checkout `game-copy/`, full sha256 from docs/data/builds.json):
- `ts3native.asi.v036rc3-ea169` (7874401e714f242bdf7fa56a1a0ca40515a16927d003a84f50c524cf6cce41f1): ea169 asi, `ts3native 0.36.372-v036rc3`, install as ts3native.asi.
- `ts3native.ini.v036rc3-ea169` (5f10565f2a7075679f6069456ca3df017b69213cfbb3e707b6fccec722a0e60b): the -rc.ini from `node tools/ea-ini.ts`, install as ts3native.ini.
- `ts3fixes.package.v036rc3-ea169` (ae5d630a0cf5399aa30cc88717fa3f904e7eb899f2e927b2c4401d277caa5237): same package as Steam.
- `ts3agent.package.v036rc3-ea169` (54027983eae7313cc3cd522e9b237adf725b35ce62580e6c600fe30c43523b2a): same package as Steam.

Needs: branch `release/0.3.6` (pushed by the main agent), EA 1.69 install, game exited, Bin state apex.

Start (Lenovo, from the release-0.3.6 worktree root, through the chain runner as docs/283 requires):

    TS3_PROPAGATE=0 node tools/harness/chain.ts start v036rc3-ea tools/harness/queues/v036-ea-v036rc3-0306.json

Jobs (a FAIL stops the queue): v036-smoke-ea, v036-hh-stairlanding-ea, v036-hh-privacyshoo-ea, v036-showerpeeplan-ea (new in rc3; needs the Baseline-SV-Spring world, never run yet). Each reads back `ts3native 0.36.372-v036rc3` and fails if kClouded*, kMoveFinishHh or kSaveStackMap show in "settings on". Report the verdict (`node tools/harness/verdict.ts`, with TS3_REPO set to the worktree) on PR #3.

Not covered: no job loads a save made mid-mount (horsemountltr one-time reset), EA save matrix, timing.
