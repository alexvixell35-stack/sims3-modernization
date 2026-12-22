# Queue rc1119-smallfix-rc-1118n 2026-11-18

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/rc1119-smallfix-rc-1118n-2026-11-18.jsonl`.

## 2026-11-18T16:08 UTC, build 7aa59d619, jobs bp-pkg-abba-m1-rc1119, bp-bouncerskip-loop-rc1119, bp-takeariskguard-check-rc1119, bp-menumaven-check-rc1119

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-pkg-abba-m1-rc1119 | 16:08 (00:08) | 2.1 | **CRASH** | FAIL: game died at 16:10:26 (TS3W.exe process gone)<br>FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void<br>PASS: repro events fired<br>PASS: no forbidden log lines | 1 | 1728.6/1630.8/1805.3 -> ? | - | timing: invalid (job VOID: FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a7eddd0847f9 ts3native.asi.rc-1118n ts3native 0.36.287-rc1118n (log ok); ts3fixes tuning f0dd9bca27b3 ts3fixes.package.rc-1118n (expected game-copy/ts3fixes.package.rc-1118n); noise: medium (other apps 21.1% of game CPUs) [cut: full row in the jsonl] |

Paused after bp-pkg-abba-m1-rc1119 (AI usage 5h - | 7d 82% (reset 14:00 PHT) | read 2 min ago); resume with `--from bp-bouncerskip-loop-rc1119`.
