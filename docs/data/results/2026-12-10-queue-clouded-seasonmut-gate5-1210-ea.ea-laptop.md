# Queue clouded-seasonmut-gate5-1210-ea 2026-12-10

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-seasonmut-gate5-1210-ea-2026-12-10.jsonl`.

Machine: ea-laptop

## 2026-12-10T02:50 UTC, build a10b14b08, jobs as-lottype-fix-g5-ea, as-lottype-ref-g5-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| as-lottype-fix-g5-ea | 02:50 (10:50) | 4.8 | **FAIL** | SOFT FAIL step 10 camera: FAIL: step failed<br>clouded-lottype-as: FAIL: 1 soft step failure(s): step 10 camera: step failed (expected: lot-type page-in line ok, forbidden-left=0, re-cloud status out 0; ensure-delta equal to the vanilla arm's)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 1 | 1569/1308.3/2044.7 -> 2076.4/1771.1/1711.4 | - | timing: invalid (job FAIL: SOFT FAIL step 10 camera: FAIL: step failed; clouded-lottype-as: FAIL: 1 soft step failure(s): step 10 camera: step fail; noise high; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] | ea-laptop |
| as-lottype-ref-g5-ea | 02:55 (10:55) | 4.5 | **FAIL** | SOFT FAIL step 10 camera: FAIL: step failed<br>clouded-lottype-vanilla-as: FAIL: 1 soft step failure(s): step 10 camera: step failed (expected: lottype answer was-out=1 out-now=1; left: forbidden >= 1 (fix arm: 0))<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 1 | 1570.7/1308.3/2044.7 -> 2085.3/1754.6/1712.2 | - | timing: invalid (job FAIL: SOFT FAIL step 10 camera: FAIL: step failed; clouded-lottype-vanilla-as: FAIL: 1 soft step failure(s): step 10 camera: s; noise high; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] | ea-laptop |
