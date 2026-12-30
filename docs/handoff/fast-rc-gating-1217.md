# Fast RC gating decision (2026-12-17)

Source: Rodney's decision of 2026-12-17 (late evening PHT), after ~500 changed lines would have taken ~7 h to reach game tests. Recorded here so citations can be checked.

## What was decided
1. Build and test the RC build (clouding base + lanes) before the master fold; fold into master afterwards, in parallel with testing.
2. Lane gates: no mutant runs, no mutation records, no full `selftest-all`; `selftest-all --changed` only. The gate rows "mutation" and "full-selftest stamp" are waived for lane gates.
3. Test only what changed: `selftest-all --changed`; game tests only for the changed lanes' queues, not census sweeps.

## Limits
- The waiver covers lane gates. It does not cover the fold head: fold, master and release gates still require the mutant record and a full stamp (see the merger rules in AGENTS.md).
- Item 3 says census sweeps are not part of "test only what changed". It is not an approval to run census queues.
- Approved (Rodney 2026-12-19): the rc1219 census reruns (`tools/harness/queues/rc1219-census-*-rb.json`) run without the mutation and full-selftest gate. Limited to these reruns, not a general rule; the fold-head mutation and selftest gate is run separately (Duet, incremental on top of Alienware's incremental run, PR #3).
- Queue `gateWaived` text must state what was and was not gated and must not claim approval that is not recorded.
