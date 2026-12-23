---
name: ts3-agent-merge
description: Parallel agent hygiene for sims3-modernization: reserve counter versions/slots before building, merge agent branches with known-conflict auto-resolution, clean up worktrees safely. Use for "merge the agent branch", "reserve counters", "clean worktrees", agent briefs that add counters.
---
# Agent branches: reserve, merge, clean

Before an agent adds counters (tell agents to do this in their brief):
```
node tools/registry.ts reserve native <n-int32> --by <who> --what <text>   # ts3native counters version + offsets
node tools/registry.ts reserve fixes <n-slots> --by <who> --what <text>    # ts3fixes counter slots
node tools/registry.ts reserve ledger --for "<topic>"                     # next docs/51 `## N.` section, before writing one
```

Gate first (every input branch; exit 2 = refuse and report): `node tools/harness/gate-check.ts --branch <branch> --base <master or fold head>`. Exit 4 = a gate-check for that branch already runs (stderr names holder pid/start/command, plus `[log <path>]` if started with env `GATE_LOG`): do not restart it, wait for it and read its output. Locks (timing lock, heavy slots, per-branch single-instance claim) are ONE set of files in the main checkout's probe-out/selftest, shared by every worktree, so two worktrees never run timing checks or the same branch's gate at once. Run it from the main checkout's tools so a lane branched before a tooling fix still gets it: `node <main checkout>/tools/harness/gate-check.ts --branch <lane>` (it reads the commit and dry-runs in the lane's own worktree).

Merge an agent branch into master:
```
git merge-tree --write-tree --quiet HEAD <branch> >/dev/null && echo clean
git merge --no-edit <branch>        # on conflict:
node tools/agent-merge.cjs          # resolves counters arrays, switch lists, tuning lines, registry rows, ledger § (incoming renumbered past reserved §, refs fixed)
```
After the merge commit (mandatory, docs/283): `node tools/agent-merge.cjs finish <branch>` removes the branch's worktree (clean, merged, not used by a chain; junction-safe), exit 1 names the blocker.
Rebuild what changed (native: build.cmd + selftest; ts3fixes: node tools/setup/build-fixes.ts; agent: node tools/harness/build-agent.ts) before committing the merge. Never merge tools/harness/*.ts while a queue job is starting.

Before `git worktree add`: `node tools/harness/cleanup.ts gate`. Bulk cleanup with every safety check: `node tools/harness/cleanup.ts worktrees [--apply]` (skill ts3-cleanup).
Remove a worktree by hand (deletes a game-copy junction first, never its target):
```
node tools/worktree-clean.ts <path>            # dry run
node tools/worktree-clean.ts <path> --yes
```
Do NOT use `--all-merged --yes` while agents or worktree-based queues run (a fresh worktree looks merged).
