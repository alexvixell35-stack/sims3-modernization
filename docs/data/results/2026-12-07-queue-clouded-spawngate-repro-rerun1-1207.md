# Queue clouded-spawngate-repro-rerun1-1207 2026-12-07

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-spawngate-repro-rerun1-1207-2026-12-07.jsonl`.

## 2026-12-07T03:46 UTC, build 6f0fa6154, jobs spawngate-repro-sv-1207, recloud-sliced-campus-ol-1207

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| spawngate-repro-sv-1207 | 03:47 (11:47) | 7.8 | **FAIL** | FAIL: load_world until: dialog up 61 s: Dialog: A serious error has occurred while loading 'Sunset Valley.world'. It is strongly recommended that you restart the application.<br>FAIL: events not fired: log /cloudedborn: spawngate cleared [1-9][0-9]* oneshot [0-9]+ native-drop=([0-9]+) lot=0x[0-9A-F]{16} via=recloud kept=[0-9]+ hh=[0-9]+ sum=\1$/ 0 lines (want >= 1) [cut: full row in the jsonl] | 1 | 1926.6/1871.3/1723.8 -> 1773.8/1779.4/1723.8 | - | timing: invalid (job FAIL: FAIL: load_world until: dialog up 61 s: Dialog: A serious error has occurred while loading 'Sunset Valley.world'. It is ; noise high); build: asi 7d84d5d90bb8 native.clouded-integ-1205c10/ts3native.asi.clouded-integ-1205c13-p1/ts3native.asi.clouded-integ-1205d1 ts3native 0.36.312-c1205c10 (log ok) [cut: full row in the jsonl] |

rewind: 0 of 1 planned jobs started from a rewind, 0 refused, 0 failed (fresh load instead); ~0 min saved vs fresh starts (75 s each: mean of this run's 1 fresh starts)

Stopped: spawngate-repro-sv-1207 failed (stopQueueOnFail): FAIL: load_world until: dialog up 61 s: Dialog: A serious error has occurred while loading 'Sunset Valley.world'. It is strongly recommended that you restart the application. | FAIL: events not fired: log /cloudedborn: spawngate cleared [1-9][0-9]* oneshot [0-9]+ native-drop=([0-9]+) lot=0x[0-9A-F]{16} via=recloud kept=[0-9]+ hh=[0-9]+ sum=\1$/ 0 lines (want >= 1); log /cloudedborn: spawngate bloc.
