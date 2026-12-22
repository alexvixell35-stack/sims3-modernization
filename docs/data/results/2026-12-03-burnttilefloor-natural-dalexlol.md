# burnttilefloor natural play (By Dalexlol, PR #837, 2026-12-03)

Contributor harness evidence, imported as is; no maintainer rerun (AGENTS.md "Contributor repros count").
Details: docs/277 §8.4. Repro: `burnttilefloor-natural` (switch on, list tiles, no push).

Setup: SV-Spring (`Baseline-SV-Spring`), local natural-play jobs of 60 min, release defaults plus `Interp.Depth128=1`
and `EaCrashFixes.FglStaleObject=1`; `mopunreachable` on in both arms.

| Arm | Runs | Failed `MopBurnt` plans per 60 min | Distinct goal tiles | Script errors from this path |
|---|---|---|---|---|
| off (1201g, 1202b, 1202f, 1202j) | 4 | 4690, 5544, 5578, 6030 (mean 5460) | 1 | 0 |
| on (1202k, 1202l) | 2 | 902, 920 | 80 | 0 |

On-arm counters (hour 1 / hour 2): learned 432 / 428, NoDestination repeats on a learned tile 19 / 32.
Crashes: none. Earlier forced repro: `2026-11-17-queue-burnttilefloor-sv-1116-rerun3-1117.md` PASS.

Verdict at import: **default ON**. EA bug fix (an unreachable tile offered again after every failed try), autonomous
`MopBurntTiles` targets only, outcome as vanilla (the tile is never mopped either way, household Sims included),
nothing written to the save. Limit: the off runs are earlier queues on the same save with other seeds (no same-queue A/B),
but the cut is about 5x with no overlap between arms.
