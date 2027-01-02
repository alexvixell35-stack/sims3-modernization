
## verdict.ts chain paths (2026-12-12, bugfix/verdict-chainpath-1212)
- Bug: `chain-<name>.json` stores queue paths (`tools/harness/queues/<name>.json`, maybe `?only=`); `verdict.ts <chain>` looked for jsonl named after the path and found nothing. `chainQueues` now reduces each entry to the queue name; self-test case `pathx` added.
- Pre-mortem: a queue name containing `?` or a non-`.json` suffix would be mangled; chain.ts only writes `<name>.json[?query]`, so none exists. Plain names (older chain files) pass through unchanged.
- Static review: one map in `chainQueues`, one caller path (verdict chain mode), no household or game-state code touched.
- Mutants (3, all killed by the self-test): drop the `.json` strip, drop `basename`, drop the `?` split. Recorded with gate-check `--record-mutation`.
