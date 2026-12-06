# Queue save-portability-1119-rc-1119a 2026-11-18

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/save-portability-1119-rc-1119a-2026-11-18.jsonl`.

## 2026-11-18T23:28 UTC, build e9bd2f820, jobs sp-save-new, sp-a-new-new, sp-b-new-oldpkg, sp-d-new-vanilla, sp-save-oldpkg, sp-c-oldpkg-new, sp-save-vanilla, sp-e-vanilla-new

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sp-save-new | 23:28 (07:28) | 2.4 | **FAIL** | PASS: quit to desktop, no crash line<br>FAIL: events not fired: log /^saved frame guard: [1-9]\d* frames checked at load/ 0 lines (want >= 1)<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1754.6/1633.5/1389.3 -> 1769.5/1521.3/1389.3 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^saved frame guard: [1-9]\d* frames checked at load/ 0 lines (want >= 1); noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 6939102c61e8 ts3native.asi.rc-1119a ts3native 0.36.292-rc1119a (log ok); ts3fixes tuning e0d8d61d3974 ts3fixes.package.rc-1119a (expected game-copy/ts3fixes.package.rc-1119a) [cut: full row in the jsonl] |

Stopped: sp-save-new failed (stopQueueOnFail): FAIL: events not fired: log /^saved frame guard: [1-9]\d* frames checked at load/ 0 lines (want >= 1).
