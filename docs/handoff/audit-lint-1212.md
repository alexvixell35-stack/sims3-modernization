# Handoff audit-lint-1212 (docs/1011 package 10, docs/1012)

Done: audit modules `tools/harness/audit/lint-{timing,repro,save,flake,machine}.ts` + `lint-util.ts` (rules 17 19 21-23 25 59 69 73), AGENTS.md Rules cleanup (10 rules shrunk), docs/1013, PLAN, index, ledger. Mutation records: 37 killed, 0 survived over 6 files.
Checks so far: all six `--self-check` pass; `selftest-all --only 'tools/harness/audit/lint-*.ts'` PASS for the 4 PURE ones, util and machine reclassified SLOW in selftest-pure.txt (second run was waiting on the machine lock and was stopped, not finished).
Open: combine agent runs the full stamp; `types.ts` is a copy of feature/test-audit-1212's (merge should be identical); acquireHeavy marker-kind check not built; rule ids in AGENTS.md cite docs/1011 rule numbers, core's textual ids may differ.
Processes alive: none.
