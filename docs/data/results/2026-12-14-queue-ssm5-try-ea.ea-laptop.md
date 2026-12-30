# Queue ssm5-try-ea 2026-12-14

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/ssm5-try-ea-2026-12-14.jsonl`.

Machine: ea-laptop

## 2026-12-14T19:17 UTC, build 7fff24382, jobs ssm5-try-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| ssm5-try-ea | 19:17 (03:17) | 5.5 | PASS | PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2076.8/1744/1771.6 -> 2060.6/1767/1726.4 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5308923c5fcf ts3native-ea169.asi.earc-v035-1212/ts3native-ea169.asi.earc-v035-1213/ts3native-ea169.asi.earc-v035-1213b ts3native 0.36.350-v035rc1 (log ok); ts3fixes tuning b77bb47d8305 ts3fixes.package.stack-map-hooks-1215-ea169 (expected game-copy/stack-map-hooks-1215-ea169/ts3fixes.package) [cut: full row in the jsonl] | ea-laptop |
