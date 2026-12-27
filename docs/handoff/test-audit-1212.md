# Handoff test-audit-1212 (packages 3 + 4 of docs/1011)

Branch feature/test-audit-1212 (dev). Built: tools/harness/test-audit.ts (core: plugin loader over tools/harness/audit/*.ts, waivers,
exit codes, --list, --self-check --mutants with 19 real text mutants, all killed), audit/types.ts (contract, pushed first),
audit/env.ts (builds, base builds, ledger, git ancestry, PROMOTE_AT 2026-12-13 12:00 PHT: new V print as P until then),
audit/pins.ts (rules 6, 16, 7, 3, 8), audit/queue-lint.ts (9, 12, 13, 34, 64), audit/proposals.ts (10, 28, 29/37, 30, 36).
Rule 1 (regexCases) left to queue.ts parse (a copy gave 105 false hits); rule 22 is runtime code (repro.ts stallGuard).
Wired: queue.ts --dry-run (V = exit 2; TS3_AUDIT_EXIT=0 in repin.ts and queue-wiring-selftest), chain.ts start (V refuses to arm),
tools/builds.ts add (register moment, print only).

Left (in order):
1. Register moment takes ~25 s, all in spawnSync (env.ts isKnown / rev-list per commit). Batch: one `git rev-list <base>` set and
   one `git cat-file --batch-check` for all ledger commits instead of rev-parse per commit.
2. Calibrate again on queues changed since 12-10 (28 queues: 4 V rewind, P merge/order/budget; no false V seen after fixes).
3. Docs: docs/1011 status lines for rules 3,6,7,8,9,10,12,13,16,28,29,30,34,36,37,64 -> CODE (test-audit.ts), static review +
   pre-mortem entry for the build, docs/index.md line, PLAN.md, fix ledger row (kind harness, scope all).
4. .claude/agents/ts3-test-auditor.md from docs/1011 §3.3 (verbatim definition).
5. selftest-all: add test-audit.ts --self-check class PURE in selftest-pure.txt if required; run `node tools/selftest-all.ts --only
   tools/harness/test-audit.ts` plus queue/chain/builds/repin self-checks; record mutation (gate-check --record-mutation
   tools/harness/test-audit.ts --killed 19). Coordinator: no full selftest, combine agent runs the full stamp + gate.
6. Commit, push, report.
