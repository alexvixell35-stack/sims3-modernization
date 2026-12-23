# Handoff: auto-repin-1212 (2026-12-12)

Branch `feature/auto-repin-1212` (worktree `.claude/worktrees/auto-repin-1212`), pushed to dev. Design and tests: docs/1010.

Done: builds.ts `register <set> --lineage <l> [--no-repin]`, repin.ts `--auto <set> [--dry-run]`, queue.ts job-boundary hook (`repinBoundary`), chain.ts remainder insert (`pendingNext`). Self-tests are green (repin, chain, builds). Mutation records: repin 19, chain 2, queue 3, builds 3 killed, 0 survived. PLAN, fix ledger, index and doc are updated.

Left (gate):
1. `node tools/selftest-all.ts --max-hours 3` on the head (gate row "selftest"), then `node tools/harness/gate-check.ts --branch feature/auto-repin-1212 --base master --json`. Last run: everything PASS except selftest (not run yet) and mutation (now recorded).
2. Merge to dev master only between game runs (a chain is running now). Not merged, not pushed to the public repo.
3. No doc-1010 reservation cleanup needed (the doc exists).
