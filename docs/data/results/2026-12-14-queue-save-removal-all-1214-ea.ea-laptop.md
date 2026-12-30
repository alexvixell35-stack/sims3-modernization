# Queue save-removal-all-1214-ea 2026-12-14

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/save-removal-all-1214-ea-2026-12-14.jsonl`.

Machine: ea-laptop

## 2026-12-14T08:54 UTC, build c9088cb85, jobs srm3-make-van-ea, srm3-day-van-ea, srm3-make-v034-ea, srm3-day-v034-removed-ea, srm3-day-v034-kept-ea, srm3-make-fix-ea, srm3-day-fix-removed-ea, srm3-day-fix-kept-ea, srm3-resave-up-ea, srm3-day-up-removed-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| srm3-make-van-ea | 08:54 (16:54) | 5.4 | PASS | save-removal-timers-make-van: PASS: steps done (no watch) (expected: four household plants with one growth alarm each, a group meal with its spoil alarm and a pregnancy at hour 60 with its hourly alarm, and the save is written)<br>PASS: clean baseline: clean: no Bin/ts3native.log, /native null, no ts3fixes*.package on disk, ts3fixes.applied null, no counter above 0 [cut: full row in the jsonl] | 0 | 1671/1406.5/2044.7 -> 1675.7/1447.8/2044.7 | - | timing: invalid (noise high); noise: high (other apps 30.4% of game CPUs, NOT comparable (load or clock)); others on game CPUs 30.4%; clock avg/min 3013/2742 MHz; [est 8 min] reference save without our mod: plants, food, pregnancy | ea-laptop |
| srm3-day-van-ea | 08:59 (16:59) | 5.4 | **FAIL** | FAIL: set_speed until [{"path":"","equals":true}] not met in 180 s: false<br>PASS: clean baseline: clean: no Bin/ts3native.log, /native null, no ts3fixes*.package on disk, ts3fixes.applied null, no counter above 0<br>N/A (ourMods false): asi build check, ts3fixes build check, ts3native.log version gate, ts3native.ini features, hook FAIL lines and route hook state, counter gate and /native counters | 1 | 1647.8/1354.2/2044.7 -> 1610.8/1326.3/2044.7 | - | timing: invalid (job FAIL: FAIL: set_speed until [{"path":"","equals":true}] not met in 180 s: false; noise high); noise: high (other apps 36.6% of game CPUs, NOT comparable (load or clock)); others on game CPUs 36.6%; clock avg/min 2763/2521 MHz; [est 8 min] reference: when the food goes bad, pregnancy hour 71, the birth | ea-laptop |

Stopped: srm3-day-van-ea failed (stopQueueOnFail): FAIL: set_speed until [{"path":"","equals":true}] not met in 180 s: false.
