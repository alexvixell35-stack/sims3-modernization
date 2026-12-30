# Handoff: sync-plan burst caller diagnostic (2026-12-27)

State: built, registered, queue dry-run green, selftest-all green (269 PASS, 0 FAIL, 80 TIMING deferred), pushed to dev.
Gate NOT finished, chain NOT started. Newest state: last sections.

- Build `ts3native.asi.syncroute-1227-steam167` (sha256 d2f06d21b00a, commit bfd9e9c19f, `--no-repin`). `game-copy` junction made in the worktree.
- Queue `tools/harness/queues/syncroute-caller-1227.json`: fireblastbake with default switches, then the same with `[Clouded] Born=0`
  (VOID without the `born version 1 Born=0 ... off (Born=0)` line). Both: `[StallWatch]` 4 s and `[HitchAttr] HitchMs=4000`.
- Caller log covers engine-internal searches: `CallPlanBudget` (ts3native.cpp:4232) is the detour on `Route_PlanLocked`;
  `PdPlanBegin` / `PdPlanEnd` (plandeadline.cpp:810, 821) to `PdClose` (740) to `PdBurstNote`. Stack = script frame records
  (`FbStackText`); "unreadable" likely means no script frame. Not counted: exempt IC plans (`t_pdNoCut`, plandeadline.cpp:775), StallWatch only.

Next (from the worktree, no game running):

1. `node tools/harness/gate-check.ts --branch bugfix/syncroute-caller-1227` WITHOUT a short `timeout`: a 900 s wrapper killed it
   (exit 124) while its queue dry-runs were still going. Use the worktree's copy (V037 waiver). Run it in the background.
   Mutant runs waived by Rodney; nothing else.
2. PASS: `TS3_PROPAGATE=0 node tools/harness/chain.ts start syncroute-caller-1227 C:/ts3wt/syncroute-caller-1227/tools/harness/queues/syncroute-caller-1227.json`
3. Read: `sync burst first:` / `sync burst frame:`, `stall watch`, `hitch:` lines, `kdWouldCut`, whether the agent answered.

## First gate run failed, fixed in data (2026-12-28)

- 21 queue dry-runs: the failure was `V superseded`, not the `P pending-ledger` lines the gate prints last (those are proposals, exit 0).
  This build was registered with `lineage: v037into`, so it superseded the set those queues pin. Its lineage is now `syncroute` (a row
  without any lineage fails the `tools/builds.ts` self-check). The farsim-life-1222 ledger row stays as it is.
- Missing row for the lane: the build's note now names the branch. Hash, version, commit and pins unchanged.
- Review: both jobs now require the `sim loop: sync burst diagnostic` startup line (hook not armed = FAIL, not "no bursts").
- Known limits of this build (need a rebuild): `sync burst first:` is per frame, not at most one per 2 s, and shares 20 lines/min with
  `sync burst frame:`; the caller text is cut at 119 characters, so outer callers can be missing (use the `stall watch` stack then).
- Left, in this order, on the head that holds this text: ts3-rule-reviewer PASS (51614e386f passed; only the lineage and this file changed
  since), `node tools/selftest-all.ts` (268 PASS, 1 FAIL on 51614e386f: the lineage rule, fixed here), then the gate and the chain above.

## Caller text and line budget (2026-12-28)

- Build `ts3native.asi.syncroute-1228-steam167` (sha256 42ba824b61d2, commit 93cd5af6a7, lineage `syncroute`). The queue pins it; the
  1227 build named above is superseded.
- `sync burst first:` now carries up to 16 script frames (was 6 frames cut at 119 characters). It no longer counts against the 20
  lines per minute of `sync burst frame:`; the 2 s spacing bounds it at 30 per minute. The "Known limits" bullet above is fixed.
- `sync burst frame:` lists up to 3 callers, each cut at 480 characters; read outer frames from the `first` line.
- Limits: a caller deeper than 16 frames is still cut; a name part is cut at 80 characters. No live run yet, so whether 16 frames
  reach our placement code or EA's caller is not measured.
- Checked on this tree: native build selftest ok, `builds.ts --self-check` ok, the 22 dry-runs of `probe-out/dryfail.txt` 0 failures,
  `selftest-all` 269 PASS 0 FAIL. Left: the gate and the chain above (the rule review is recorded outside this file).
