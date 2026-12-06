# Handoff: spawner handling (docs/380 §6), 2026-12-06

Branch `feature/spawner-handling-1206` (worktree `.claude/worktrees/spawner-handling-1206`), based on
`gaps/clouded-integ-1205c` + `docs/spawner-sweep-1206`. The first agent stopped at its context limit after the code commit.

## Done
- Code, switches, counters 6013-6018, docs/380 §6, docs/51 §684, PLAN line (this commit).
- ts3fixes built: `build-fixes.ts --tag spawner-handling-1206 --on <c1205c16's 41 kClouded*>,kCloudedCeCatchUp,kCloudedMeteorSkip,kCloudedWildflowerSkip,kCloudedShopStock,kCloudedNpcParty`,
  parked as `game-copy/ts3fixes.package.spawner-handling-1206` (rebuild from this commit before registering if the source moved).
- selftest-all: 0 FAIL (run on this tree before the commit).

## Left (next agent, in order)
1. Done: builds.json `ts3fixes.spawner-handling-1206` (commit 71b867c4a).
2. Queue `tools/harness/queues/spawner-handling-1206.json`: copy one job of `clouded-integ-1205c13` per world (asi/iniBase/logRequire base,
   `fixesPackage` = the package above), add steps with `reflect_call Ts3Fixes.Fixes.CloudedSpawnerCheck` + logRequire and a regexCases entry per new line:
   - ol (Oasis Landing, S5 + S6): home world game 1, `ce-dirty` before trip 2 to the future; in OL `meteor`. Require `cloudedborn: ce-catchup lot=0x[0-9A-F]{16} spawners=[1-9]\d* changed=1`, `cloudedborn: spawner meteor ok`.
   - sv (Sunset Valley spring, S9 + S21 census): `test_env` season spring, then `wildflower`, `pagein-due`; require `cloudedborn: wildflower skip lot=`, `cloudedborn: wildflower placed lot=0x[0-9A-F]{16} ok=1`.
   - uni or bp (S24): `party` op; require `cloudedborn: npc party home lot=0x[0-9A-F]{16} why=\S.* paged=1`.
   - ip or bp shops (S21): round trip `differs 0` with kCloudedShopStock on (counter 6017 > 0 in the counters line if added).
   Every job: `scriptErrorsMax: 0`, switch read-back (`^ts3fixes: settings on: (.*, )?kCloudedNpcParty(, |$)` etc.), household-untouched check as in c13.
   Dry-run (preflight 0 fail); do not start (a chain uses the integ worktree).
3. Fix-ledger rows on master: `node tools/propagate.ts add --scope clouded` per row S5 S6 S9 S21 S24.
4. Push the branch to dev with `$PERSONAL_GITHUB_TOKEN` (never pub).
