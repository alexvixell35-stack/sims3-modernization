# Queue hhcleanup-keep-ea-rerun3-1230 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/hhcleanup-keep-ea-rerun3-1230-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T17:39 UTC, build 32c200f80d, jobs hhcleanup-keep-smoke-ea, hhcleanup-keep-unrecorded-ea, hhcleanup-keep-recorded-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| hhcleanup-keep-smoke-ea | 17:41 (01:41) | 5.5 | PASS | hhcleanup-keep-smoke: PASS (expected: hh_damage answers with the damaged household ids)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2061.9/1734/1732.6 -> 2052.7/1726/1732.6 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok); ts3fixes tuning 0d689080f1cb ts3fixes.package.hhcleanup-keep-1229-ea169 (expected game-copy/ts3fixes.package.hhcleanup-keep-1229-ea169); noise: high (other apps 77.5% of game CPUs, NOT comparable (load or clock) [cut: full row in the jsonl] | ea-laptop |
| hhcleanup-keep-unrecorded-ea | 17:47 (01:47) | 6.4 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 1 | 2054.4/1722.4/1776.9 -> 2047.8/1728.2/1756.4 | - | timing: invalid (job FAIL: FAIL: step failed; noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok); ts3fixes tuning 0d689080f1cb ts3fixes.package.hhcleanup-keep-1229-ea169 (expected game-copy/ts3fixes.package.hhcleanup-keep-1229-ea169); noise: high (other apps 83.8% of game CPUs [cut: full row in the jsonl] | ea-laptop |

Stopped: hhcleanup-keep-unrecorded-ea failed (stopQueueOnFail): FAIL: step failed.
