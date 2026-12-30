# Handoff: land merge/batch-tooling-1229 (stopped at the context limit, 2026-12-29)

State: NOT landed, gate-ready. Worktree C:/ts3wt/merge-batch-1229. Do not land before the orchestrator has the report.

## Done
- Merged question-batch, report-batch, resume-recheck-1229, main-ledger-edits-1229, and 96556e779a (registry.ts scans one checkout at a time).
- Carried the main checkout doc-12396 reservation row (doc-12392 stays with handover, four-on is 12394).
- registry.ts --self-check passes with TEMP inside and outside the checkout.
- Mutants, 0 survived: drive.ts, chain-resume.ts, chain.ts, propagate.ts, report.ts, selftest-all.ts.
- Fixed: tools/report.ts had no class in selftest-pure.txt, and two spawns without windowsHide.
- selftest-all --full: 859 PASS, 0 FAIL, 0 SKIP.
- `registry.ts check --worktrees`: 5 problems, none from this batch. fixes-9657/9658 overlap and ts3fixes 9688-9690, 9691-9693, 9694-9696 are on master; the "slots used in source but in no doc row and no reservation" list comes from other worktrees.

## Left
1. ts3-rule-reviewer on the final head, push with `refs/notes/gates`, gate-check (only with no other gate or game chain running).
2. On PASS: fast-forward master, push dev. Main checkout: compare fix-ledger.jsonl, registry-reservations.json, registry.md with the branch first and carry newer rows over. No reset, no stash.

## Found, not fixed
`node tools/harness/propagate.ts status` throws `Cannot read properties of undefined (reading 'split')`: ledger rows without `scope` (about 120, also on master) reach `inScope`. One-line guard in `scopeTokens`.

## Turn on report-batch (after landing)
Add `"report-batch@ts3-local": true` to `enabledPlugins` where auto-clear is enabled (.claude/settings.json or settings.local.json of the main checkout), restart the session. Off: `REPORT_BATCH=0`.
