# Queue doorfast-shadow-ip-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/doorfast-shadow-ip-1129-2026-11-29.jsonl`.

## 2026-11-29T12:03 UTC, build 3f385e9bc, jobs ip-doorfast-shadow

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| ip-doorfast-shadow | 12:03 (20:03) | 12.2 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: doormirror_builds 0->3317, doormirror_invalidations 120->160, owchain_alarms 0->5, owspread_types_run 0->100, stuckcheckasync_queued 0->260, stuckcheckasync_run 0->260, etspread_passes 0->1, stuckcheck_noplan 0->245, stuckcheck_notstuck 0->11, stuckcheck_rearmed 0->4<br>PASS: repro events fired [cut: full row in the jsonl] | 0 | 1719.4/1597.9/1835.9 -> 1778.2/1701.6/1790.2 | dfAsks +128716, dfPredA +66286, dfPredB +36478, dfMatch +89195, dfNo_0 +6288, dfNo_1 +736, dfNo_2 +435, dfNo_5 +4341, dfNo_6 +71, dfNo_7 +3399, dfSent +113446, dfHouse +5064, dfActors +8261, dfMissRec +108, dfMissHand +82, dfLotNo_2 +6288, dfActNo_0 +736, dfInvAll_0 +582, dfInvAll_1 +8, dfPredD +769, dfPredE +264, dfPredG +9649 | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 0206c80c1ea5 ts3native.asi.dl395-1129 ts3native 0.36.308-dl3951129 (log ok); ts3fixes tuning ccb78b4cd750 ts3fixes.package.dl395-1129 (expected game-copy/ts3fixes.package.dl395-1129); noise: medium (other apps 14.4% of game CPUs); others on game CPUs 14.4%; clock avg/min 4126/4039 MHz [cut: full row in the jsonl] |
