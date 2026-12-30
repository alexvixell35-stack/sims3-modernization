# Sweep coverage gate rows (bugfix/sweep-coverage-1217, 2026-12-17)

Cause [verified]: test-audit rule 30 (`tools/harness/audit/env.ts`) ran `world-coverage.ts --queues <one queue>`, so one sweep queue was
judged alone against the whole-set baseline (`docs/data/world-coverage.json`): +52 uncovered for clouded-sweep-a-1208zf, +2 for
allworlds-1208x3. Coverage is a set property. Second cause: the baseline was stale (swept world egypt missing, old uncovered list).

Fix: `world-coverage.ts --with a,b` adds queues to the default sweep set (self-check case); rule 30 uses `--with <queue>`; baseline
regenerated (`--update`: 11 worlds, 79 features, 3 uncovered: pin:Vehicle, reason:tomb room or apartment shell, venue:kHangout).
Those 3 are real gaps in the swept world set, known, recorded in the baseline; closing them needs a sweep job on a world that holds them
(game run, not in this fix).

Lanes (A1, A2, B1, B2, U1, C2 and any rc1219 lane): merge `bugfix/sweep-coverage-1217` into the lane, or fold it into
`integration/clouding-1216-main` once, then merge base into lanes. Only these 3 files change (env.ts, world-coverage.ts, world-coverage.json),
so merges are clean unless a lane edited the same. Then rerun gate-check; row `build+queues` loses the two sweep dry-run failures.
