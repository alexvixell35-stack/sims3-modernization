# Queue jit-release-smoke-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-release-smoke-1129-2026-11-29.jsonl`.

## 2026-11-29T10:08 UTC, build 075f69973, jobs bp-jit1129b-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-jit1129b-smoke | 10:08 (18:08) | 9.5 | **FAIL** | PASS: probe-out\save-reload\BP-play-2026-11-29T1011Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching Attempting to yield in a non-yielding context<br>FAIL: 2 new script errors (max 0 [cut: full row in the jsonl] | 0 | 1738.5/1672.4/1833.9 -> 1958.3/1898.3/1558.3 | - | timing: invalid (job FAIL: FAIL: 2 new script errors (max 0, 2 known EA ignored): ScriptError_<host>__11-29-2026__18-12-06__29F1B9BC.xml, Scrip; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi cce7ad013dbc ts3native.asi.jit-1129b ts3native 0.36.308-jit1129b (log ok) [cut: full row in the jsonl] |

Stopped: bp-jit1129b-smoke failed (stopQueueOnFail): FAIL: 2 new script errors (max 0, 2 known EA ignored): ScriptError_<host>__11-29-2026__18-12-06__29F1B9BC.xml, ScriptError_<host>__11-29-2026__18-17-28__ACCDA795.xml.

## 2026-11-29T11:12 UTC, build 483f3b946, jobs bp-jit1129c-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-jit1129c-smoke | 11:12 (19:12) | 9.1 | PASS | PASS: probe-out\save-reload\BP-play-2026-11-29T1113Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching Attempting to yield in a non-yielding context / StackOverflowException: The maximum stack depth for the interpreter has been exceeded [cut: full row in the jsonl] | 0 | 1766/1663.4/1828.6 -> 1953.2/1899.3/1600.1 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 681eae28234d ts3native.asi.jit-1129c ts3native 0.36.308-jit1129c (log ok); ts3fixes tuning f319eef6d2cd ts3fixes.package.jit-1129c (expected game-copy/ts3fixes.package.jit-1129c); noise: medium (other apps 15.1% of game CPUs); others on game CPUs 15.1%; clock avg/min 4117/4033 MHz [cut: full row in the jsonl] |

## Reading (2026-11-29)

- bp-jit1129b-smoke (0.36.308-jit1129b, before the bar-service fix): FAIL, 2 new script errors, both NRaas ErrorTrap `StackOverflowException` (63-frame interpreter limit) while reporting another exception. `[YieldRefuseDiag]` logged 11 identical refusals in play: `state+0x148 clear; depth 5`, records `OrderDrink.RunBehavior` -> `CarrySystem.PickUpWithoutRouting` -> `PickUp` -> `CarryUtils.Request` -> `StateMachineClient.RequestState`. Cause (static, docs/51 §646): ts3fixes `UnseenService88.SvcRunBehavior` called RunBehavior through `MethodInfo.Invoke` (runtime_invoke, not yieldable). Fixed on master 81da78314 (delegate via `Fixes.BodyOn` + `Fixes.Bind`).
- bp-jit1129c-smoke (0.36.308-jit1129c on 81da78314, ts3fixes / ts3agent jit-1129c): queue verdict PASS (JIT clean, every feature and the diag read back, 0 `yieldrefuse` lines, 0 new script errors, the known signatures reported 0).
- **Lane verdict: FAIL on the bar-service criterion.** The unseen bar service did not serve: served counters 3600-3605 stayed 0 at every mark while `unseenservice_errors` (3610) and `unseenservice_failures_logged` (4114) rose 22 (sr-pre) -> 31 (sr-reload10). So the RunBehavior call now fails before or instead of serving (the `unseenservice: ... failed at <step>` applied-log lines name the step; not read in this run). Recorded, no more fix rounds today (usage stop at 90%); release moved to Thursday 12-03.
