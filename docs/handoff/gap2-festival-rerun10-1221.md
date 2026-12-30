# Handoff: VOID triage of chains gapa2-timestatue7-rerun5-1221 and gap2-festival-rerun10-1221 (2026-12-21)

## There is no single shared cause
- verdict.ts run from the main checkout says VOID "no results rows" for both chains. One reason for that is the same in both: `worktreeRoots()` (tools/harness/verdict.ts:29) scans only `.claude/worktrees`, but these chains run from `C:\ts3wt\*` (the chain JSON gives the `cwd`). A small fix would be to also scan the `git worktree list` paths. This is not done yet. Workaround: run with `TS3_REPO=<cwd>`.

## A: timestatue (exit 2): the queue refused to start, and the chain said nothing about it
- The chain log (log-lines.ts) says: `refusing to start: no gate pass for the sha ... stamp 42407983b6: game-copy/ts3agent.package.gapa2-timestatue7-1221-ea169: built sha unknown (no commit in builds.json)`. That text comes from gate-stamp.ts:34.
- The chain's triageHook (chain.ts:210) then wrote "no agent needed" for exit 2. Branch `bugfix/chain-refusal-alert-1221` exists for that, and I did not check it.
- Another agent (a7ece6fec322427c4, started 16:09 PHT) owns the fix in C:\ts3wt\gapa2-timestatue5-1220. Its changes are still uncommitted: it adds commit 7539e3a9c to the builds.json row, and it staged `clouding-gap-a2-timestatue3-rerun6-1221.json` with gateWaived. Its selftest was still running (pid 20332). Do not duplicate that work.

## B: festival (exit 1): a real HOLLOW, not a VOID
- `TS3_REPO=C:\ts3wt\gap2-rerun7-1220 verdict.ts` gives HOLLOW: `recloud refused lot=0x7D6F001A00D62480: festival kick pending (markers=1 sub=kEP8_Festival)`.
- Cause: an hour-only `test_env fixed` forces summer and restarts the season. That puts the season on day 0, where the target is Construction (5). Once the clock passes 0:00, the kick is pending again.
- Fix: af5c199fb on bugfix/gap2-rerun7-1220 adds season "keep" to repro steps 13-15, 28-31, 34, 36-39.
- Still open:
  1. Run `node tools/selftest-all.ts`.
  2. Bring c2f919c4b into the lane. It needs detach.ts and hide-spawns.ts; detach.ts arrives with 3da3a6467, which is 21 commits behind. Merging `bugfix/hidden-spawns-1221` brings 90 commits.
  3. Write the rerun queue `clouding-gap2-rerun12-festival-1221.json` and dry-run it.
  4. Push to `dev`.
  5. Start the rerun with the main checkout's detach.ts, --after the pending chains.
  6. Post the PR #3 comments.
- The chain process 33616 is dead (the chain JSON says ended 08:21:27). `chain.ts status` still says running because the argument `chain-autoshare.ts 33616` (pid 6528) matches the pid.
