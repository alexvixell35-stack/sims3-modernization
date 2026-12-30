# Queue clouded-spawngate-repro-rerun4-1207-clouded-1207m 2026-12-07

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-spawngate-repro-rerun4-1207-clouded-1207m-2026-12-07.jsonl`.

## 2026-12-07T07:20 UTC, build 078fdd150, jobs spawngate-repro-sv-1207, recloud-sliced-campus-ol-1207

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| spawngate-repro-sv-1207 | 07:20 (15:20) | 21.5 | **FAIL** | FAIL: repro step reflect_call answer does not match /cloudedborn: roundtrip listed [1-9][0-9]* equal [1-9][0-9]* differs 0 pending 0/: cloudedborn: roundtrip listed 46 equal 46 differs 2 pending 0 ruled 0 via save 0 pagein 46 row 0 [0x6C11001C113080A0 grew +2 BandInstrument+Jig,GuitarCase (page-in created objects); 0x6C11001C94514660 grew +1 <no script> (page-in created objects)] [cut: full row in the jsonl] | 1 | 1905.1/1845.2/1724.8 -> 2042.8/1990.1/1618.6 | - | timing: invalid (job FAIL: FAIL: repro step reflect_call answer does not match /cloudedborn: roundtrip listed [1-9][0-9]* equal [1-9][0-9]* differs; noise high); build: asi 5381eb92514b ts3native.asi.clouded-1207m ts3native 0.36.313-c1207m (log ok); ts3fixes tuning 02b84b7b5e3b ts3fixes.package.clouded-1207m (expected game-copy/ts3fixes.package.clouded-1207m); start: fresh (81 s) [cut: full row in the jsonl] |

rewind: 0 of 1 planned jobs started from a rewind, 0 refused, 0 failed (fresh load instead); ~0 min saved vs fresh starts (81 s each: mean of this run's 1 fresh starts)

Stopped: spawngate-repro-sv-1207 failed (stopQueueOnFail): FAIL: repro step reflect_call answer does not match /cloudedborn: roundtrip listed [1-9][0-9]* equal [1-9][0-9]* differs 0 pending 0/: cloudedborn: roundtrip listed 46 equal 46 differs 2 pending 0 ruled 0 via save 0 pagein 46 row 0 [0x6C11001C113080A0 grew +2 BandInstrument+Jig,GuitarCase (page-in created objects); 0x6C11001C94514660 grew +1 <no script> (page-in created objects)] | FAIL: events no.
