# Handoff bugfix/audit-gaps2-1212 (docs/1014 items 1-5 built, gate NOT done)

Done and pushed to dev: items 1-5 (see docs/1014 "Status update"). Left, in order:
1. Merge dev master (and `bugfix/audit-gaps-1212` if it landed) into this branch: real 3-way, `git -c rerere.enabled=false merge`, never take a side. Expected conflicts: `tools/harness/audit/regex-freshness.ts` (the other lane may have converted MUTANTS to `// mutant:` marker lines: re-express my 4 new mutants as markers), `tools/selftest-pure.txt`, `docs/data/fix-ledger.jsonl`, PLAN.md.
2. `gate-check.ts --run-mutants <file>` on changed files: regex-freshness.ts, audit/judge.ts, audit/split.ts, apply-queue.ts (own `--self-check --mutants` pass: 17/17, 10/10, 8/8, 6/6).
3. Full `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing` (no external timeout), `gate-check.ts --base master --full-timing`.
4. If no game job runs: merge to dev master, `node tools/agent-merge.cjs finish bugfix/audit-gaps2-1212`, push, fast-forward the main checkout. Do not publish public.
Not checked: selftest-all after the last commits (only `--only apply-queue.ts`); test-audit.ts mutants list untouched. No background runs alive.
