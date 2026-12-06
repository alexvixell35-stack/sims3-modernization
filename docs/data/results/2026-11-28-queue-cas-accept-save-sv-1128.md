# Queue cas-accept-save-sv-1128 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/cas-accept-save-sv-1128-2026-11-28.jsonl`.

## 2026-11-28T07:48 UTC, build 94639b1c3, jobs bp-cas-accept-save

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-cas-accept-save | 07:48 (15:48) | 0 | **FAIL** | PASS: 0 new script errors (max 0) | - | ? -> ? | - | timing: invalid (job FAIL: exit code ?; noise unknown); [est 10 min] CAS accept, save, reload, hair read-back.; ENOENT: no such file or directory [cut: full row in the jsonl] |

Stopped: bp-cas-accept-save failed (stopQueueOnFail): ENOENT: no such file or directory, copyfile 'C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\cas-accept-sv-1128\game-copy\ts3agent.package.lot-target-1128i' -> 'C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\cas-accept-sv-1128\build\ts3agent.package'.

## 2026-11-28T07:48 UTC, build 94639b1c3, jobs bp-cas-accept-save

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-28T07:50 UTC, build 94639b1c3, jobs bp-cas-accept-save

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-cas-accept-save | 07:50 (15:50) | 4.5 | **FAIL** | FAIL: profile 8 min, seed 12345 (rng-compare.ts)<br>FAIL: repro step load_save: Cannot read properties of undefined (reading 'every')<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, etspread_passes 0->1; ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: 0 new script errors (max 0 [cut: full row in the jsonl] | 1 | 1726.9/1667.9/1825.7 -> 1781/1768.5/1659 | - | timing: invalid (job VOID: runInvalid: profiler cut short (142 of 480 s); noisy machine (others 20.3% of game CPUs); crash or abort (no "done; game; noise high); build: asi 830639419e49 ts3native.asi.m1121b ts3native 0.36.298-m1121b (log ok); ts3fixes tuning 33ae3f04e973 ts3fixes.package.m1121b (expected game-copy/ts3fixes.package.m1121b); noise: high (other apps 20.4% of game CPUs) [cut: full row in the jsonl]<br>sim ms/s 123.0; p99 <50 ms, p99.9 134, max 134, >=300 0, >=1000 0 (0.1 min) |

Stopped: bp-cas-accept-save failed (stopQueueOnFail): FAIL: profile 8 min, seed 12345 (rng-compare.ts) | FAIL: repro step load_save: Cannot read properties of undefined (reading 'every').
