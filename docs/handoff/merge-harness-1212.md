# Handoff merge/harness-1212 (second combine agent, stopped at the context cap)

Worktree `.claude/worktrees/merge-harness-1212`, branch `merge/harness-1212` (pushed to dev). No background runs of this agent alive;
a mutation sub-agent committed "Mutation records: markers on fold files, type-only gate exemption" (check its report in the log).

Done:
- dev master ae903a94b (managed-waits) was already an ancestor of the fold: nothing to merge.
- Folded feature/selftest-failfast-1212 (4ca3070bf; gate: only the stamp row failed). Keep-both 3-way; isPartial also counts --failed.
- Bugs: (a) selftest-all writes `<main>/probe-out/selftest/running/<worktree>-<pid>.json`; cleanup.ts (so agent-merge finish) keeps a
  worktree while that pid lives. (b) take(): EPERM/EACCES/EBUSY on slot/lock create = busy (slow/slot-N EPERM). (c) selftest-all refuses a
  dir that is not its own git checkout (git fell through to the main checkout: foreign changed files/stamp; chain-resume-1212 was such
  a dir: now an EMPTY unregistered dir, remove it with rmdir). (d) chain.ts self-test asserts its propagate cwd is in no git checkout.
- orchestrator-guard rule 64 REFUSE (sleep > 60 s, sleep/poll loops; deny names sleep <=60 + waitfor.ts forms; logged escape
  TS3_HOOK_ALLOW=<id>:<reason> -> probe-out/hook-overrides.log); docs/1011 rule 64 + AGENTS.md wait line updated.
- Real mutants (run-mutants): selftest-lock 11/11, selftest-all 4/4, cleanup 1/1, chain 1/1, gate-check 1/1 (rerun by the sub-agent
  after its type-only edit), run-mutants 6/6, orchestrator-guard 5/5; other fold files by the sub-agent.
- verdict-chainpath-1212: stray .claude-selftest.log deleted. managed-waits-1212: no process names it (checked 12-12).

Left (in order):
1. `node tools/harness/gate-check.ts --branch merge/harness-1212 --base master --no-stamp`: mutation row must PASS.
2. ONE `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing` (run_in_background, no external timeout), fix honestly (a fix
   changes a blob: rerun --run-mutants on it), then `gate-check --branch merge/harness-1212 --base master --full-timing`.
3. Merge to dev master if `track.ts status` shows no game job; `agent-merge.cjs finish merge/harness-1212`, then finish
   bugfix/verdict-chainpath-1212, feature/managed-waits-1212, feature/chain-resume-1212; push master; fast-forward the main
   checkout (stash/pop docs/ai-usage.md + docs/data/registry-reservations.json).
