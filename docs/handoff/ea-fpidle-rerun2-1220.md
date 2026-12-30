# Handoff ea-fpidle-rerun2-1220 (EA laptop, 2026-12-20 ~05:10Z)

## Verdicts
- rc1219d2-fpidle-rerun1-1220-ea: VOID, harness. Log: "refusing to start: no gate pass for the sha the pinned set of
  test/ea-fpidle-rerun1-1220 was built from: stamp 5c4c401dd5: game-copy/ts3fixes.package.rc1219d2-fpidle-1219-ea169 was
  built from 6d84d8ee06, not part of that sha". Fix: this branch merges 6d84d8ee0 (a9ffe86f2), queue
  rc1219d2-fpidle-rerun2-1220-ea.json gateBranch = this branch (c16a23446), dry run exit 0.
- clouding-worldquit-rerun1-1220-ea: 5 PASS, 2 FAIL (wq-firstload-ip-a, -ip-b; never-allowed lot-limit line).
  - ip-a: machine/noise. "lot-limit: load lot=0x08F300536F64EA00 ms=15600 limit-ms=15000 end=finished"; machine.jsonl other CPU
    avg 19.1% max 21.9% (python3/python ~6% each). Same noise in every job of the queue.
  - ip-b: our bug, suspected, not fixed. Crystal Waters Beach (0x08F3005353628250, kind=beach, WeatherStone kept late) CbCheck
    never leaves sCbChecks after its replay: 243x "recloud refused ...: page-in check in flight (retry)" from the stonercl
    re-cloud, then "lot-limit: queued-take-out ... ms=60866 limit-ms=60000 end=refused"; refusals continue to the end of the
    job. ip-c (same noise, same beach page-in) finished. Which CbRunChecks condition holds it (Held/PreStartHold, Parked,
    CheckReady, WbdLeft/CbStillOnLot) is not logged: needs a diag line per check pass at >30 s (CloudedBorn.cs ~2001-2034).
  - Autoshare label fixed: C:/ts3wt/_selftest-logs/autoshare-aw-wq1220b/chain-autoshare.ts now says test/ea-worldquit-rerun1-1220
    (its "reply to 7878776026" id may also be the meteor one: check).

## Left to do
1. Heavy run started detached (pid in heavy.log header): waits for C:/ts3wt/_selftest-logs/heavy-turn.lock (held by
   savematrix-slot4-1220), then selftest-all --base c582658e5 + gate-check --branch bugfix/ea-fpidle-rerun2-1220 --base
   c582658e5, frees its own lock. Log: C:/ts3wt/_selftest-logs/ea-fpidle-rerun2-1220/heavy.log.
2. On exit 0: stamp check, push (PERSONAL_GITHUB_TOKEN credential helper; plain fetch of dev said "Repository not found"),
   chain the rerun2 queue after the alive tail (recskip-fix2-1220b pid 14808 was running at 04:47Z), autoshare from
   chain-autoshare-gap2r4.ts in its own folder.
3. PR #3 reply to the Alienware with the verdicts above.
4. worldquit: no rerun queued; ip-b needs the diag above first.
