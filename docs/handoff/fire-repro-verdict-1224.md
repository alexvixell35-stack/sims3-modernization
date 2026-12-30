# Fire repros of #1885 (docs/12150), 2026-12-24

Branch `bugfix/fire-repro-verdict-1224` from acd4a52013. No game run.

## Why there was never a verdict (from the PR's proof notes, logs not held locally)
- r22-new2b (12-23): test setup faults in all four (harness), fixed by c74775579a.
- Later run (12-23): insurecar, ownedlot: the wait named no command; bravepanic: a stall before its steps; firesafe: the child was already burning (NOBUG). Fixed by 0e82c31b65, which has never run in game.
- Now: `queue.ts --dry-run` refused `force-firesafe-1222` (wait-progress: the 90 s wait had no progress guard). Fixed here: `sameMaxS: 90`.

## Checked statically (not run)
- The handler calls match EA's decompiled code (fire start sets the pre-fire value in the same call; TryToExtinguishFire off returns false, on true).
- e0bd8dede7 moved hook bodies into helpers only; the repros go through EA's methods, so they still match.
- No change to FamilyFire.cs, the agent or any default.

## Before the run (release branch)
- All four dry-runs: 15 `fix-missing` ledger rows each (master harness fixes not in this tree). Merge master's harness first, or queue from a tree that has it.
- Packages must contain 0e82c31b65 (agent handlers) and e0bd8dede7 (ts3fixes); pin there.
- Queues: `tools/harness/queues/force-{fireinsurecar,fireownedlot,firebravepanic,firesafe}-1222.json`, est. 8 min each.

## Unproven
- All four in game. firesafe off arm can still give no reading if the child catches fire in the 25 s wait, or an adult puts the fire out.
- bravepanic's trigger has never executed in game.
