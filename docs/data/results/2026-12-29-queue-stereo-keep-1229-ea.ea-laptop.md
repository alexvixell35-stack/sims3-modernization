# Queue stereo-keep-1229-ea 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/stereo-keep-1229-ea-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T12:49 UTC, build f1393a6c1, jobs stereo-smoke, stereo-kept, stereo-kept-off, stereo-due

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| stereo-smoke | 12:51 (20:51) | 4.5 | **FAIL** | FAIL: hollow repro: no community stereo was on and playing before the page-out; reflect_call until [{"path":"","matches":"^recloud: stereo state lot=0x[0-9A-F]{16} id=[0-9A-F]{16} out=0 found=1 on=1 ref=1 playing=1 hours=[0-9.]+-[0-9.]+ now=[0-9.]+$"}] not met in 30 s: "cloudedborn: REFUSED native born not live"<br>PASS: repro events fired<br>PASS: no forbidden log lines [cut: full row in the jsonl] | 1 | 1565.7/1308.7/2044.7 -> 2141.1/1818.1/1650.9 | - | timing: invalid (job FAIL: FAIL: hollow repro: no community stereo was on and playing before the page-out; reflect_call until [{"path":"","matches"; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: stereo-smoke failed (stopQueueOnFail): FAIL: hollow repro: no community stereo was on and playing before the page-out; reflect_call until [{"path":"","matches":"^recloud: stereo state lot=0x[0-9A-F]{16} id=[0-9A-F]{16} out=0 found=1 on=1 ref=1 playing=1 hours=[0-9.]+-[0-9.]+ now=[0-9.]+$"}] not met in 30 s: "cloudedborn: REFUSED native born not live".
