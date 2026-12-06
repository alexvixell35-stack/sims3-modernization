# Queue bar-service-smoke-1201 2026-11-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/bar-service-smoke-1201-2026-11-30.jsonl`.

## 2026-11-30T16:44 UTC, build cbd1e0cc8, jobs bp-bar-service-m1201

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-bar-service-m1201 | 16:44 (00:44) | 9.2 | PASS | PASS: C:\Users\<user>\IdeaProjects\sims-3-modernization\probe-out\save-reload\BP-play-2026-11-30T1646Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching Attempting to yield in a non-yielding context / StackOverflowException: The maximum stack depth for the interpreter has been exceeded<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 0 | 1775.2/1683.3/1829.1 -> 1960.2/1877.2/1560.6 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi d5dae59e5800 ts3native.asi.m1201 ts3native 0.36.308-m1201 (log ok); ts3fixes tuning 374d1ea8e246 ts3fixes.package.m1201 (expected game-copy/ts3fixes.package.m1201); noise: medium (other apps 17.2% of game CPUs); others on game CPUs 17.2%; clock avg/min 4130/4084 MHz [cut: full row in the jsonl] |
