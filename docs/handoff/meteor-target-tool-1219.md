# Handoff: meteor-target-tool-1219 (2026-12-19)

Done: handler rewritten with no impact (destroy in the same call), core + selftest `tools/harness/meteor-target-core.ts`, repro
`meteor-lot-sv`, queue `meteor-lot-1219` (dry-run green), package `ts3agent.package.meteor-lot-1219b` (fix: survivor/restore FAIL, docs/1036 §11) registered (no repin), docs/1036 §9-10,
docs/51 V-1036-1..4, PLAN line, fix-ledger line. test-audit: no J lines.
Left: `node tools/selftest-all.ts` result (log in the lane's scratch) and `gate-check.ts --branch feature/meteor-target-tool-1219` on base
`rc1219d-fold-1219-steam167` (record the result here), push to dev, then run the queue after the release chains (about 21:30 PHT):
`node tools/harness/chain.ts` with `tools/harness/queues/meteor-lot-1219.json`. Unproven: landing, EA 1.69, whether the SelectRandomLot swap
reaches the hook's compiled call (HOLLOW if not), persisted alarms after a save.
