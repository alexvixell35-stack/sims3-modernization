# Handoff: fourth and fifth review fixes, bugfix/clouding-separate-save-1227

Done and committed: queue counts, Passport upload sweep ceiling, dead mutant markers, docs/1061, and the fifth review fault (a failed Passport upload counted as running; own flag, commit 4670ab8ec, selftest red without the fix and green with it). `saveguard` and `savebarrier` selftests pass. No default changed.

EA 1.69 build `ts3fixes.package.separate-save-1227-ea169-r5` (sha256 `629dae4ddcb060f4c085ac459a80e6e9b9da11d0f07dfab9b3889d593bcb5a3b`, from 4670ab8ec), copy in this worktree's game-copy. Both queues pin it; dry run 0, gate audit of the two together 0.

To do:
1. Mutants, not run: the scope guard allows them only to ts3-merger on a fold branch. Files: `CloudedSaveGuardCore.cs` (`--check "node tools/selftest/saveguard/run.ts"`), `CloudedSaveBarrier.cs` (`--check "node tools/selftest/savebarrier/run.ts"`). The new markers for the sweep restart, the 10 min ceiling (both in CloudedSaveBarrier.cs) and the failed-upload flag (CloudedSeparateSave.cs) are only tested by `saveguard`, so check them with that command; `savebarrier` alone would report them as survivors.
2. Gate and game runs. No push, gate or game run so far.

Sixth review: the reported fault (failed Passport start counted as running) is not real, see docs/1061 (EA passes null to `SetUploadSim` before the start call). No source change, no -r6; queues stay on r5.
