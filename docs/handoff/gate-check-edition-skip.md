# Handoff: bugfix/gate-check-edition-skip (2026-12-17)

Done: gate-check.ts queueEdition/forEdition (mark, else all pins -steam167 / -ea169; mixed/other = run), build+queues row lists
`<queue>: SKIP (other edition: x)`. --self-check PASS; selftest-all --changed --timing 16 PASS; run-mutants 20 killed 0 survived.
Commits fd4738ab9 (code), PLAN + fix ledger, pushed to dev.

Open, in order:
1. A full `node tools/selftest-all.ts --timing` was running in this worktree (started ~20:03 PHT); check its stamp.
2. Merge to master: scratch worktree on dev/master, `git merge --no-ff bugfix/gate-check-edition-skip` (🔀 summary, Assisted with AI),
   push dev master with the token helper, then `node tools/agent-merge.cjs finish bugfix/gate-check-edition-skip`.
   Check probe-out/queue/job-running and main.lock first.
3. Rerun gate-check for C:\ts3wt\rc1219-lotlimit-wait, rc1219-recloud-census, rc1219-saves, with
   --base dev/integration/clouding-1216-main. Use this branch's gate-check.ts.
4. The Steam packages from \\LAPTOP-M15\ts3-exchange\to-lenovo\2026-12-17-rc1219-{U1,A2,C2}-steam167 are copied into game-copy/.
   All 9 match their builds.json rows at the lane sha. A direct `queue.ts <steam queue> --dry-run` in each lane worktree can
   therefore run here too.
