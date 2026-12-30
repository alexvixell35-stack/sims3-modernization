# Handoff: catch-up cost (feature/catchup-cost-1210, 2026-12-10)

Branch `feature/catchup-cost-1210` from dev `merge/clouded-cost-1208v` @de0c4f511 (catchup-timed 38c28b5cd and season-jump
935ec1641 are already folded there). Design and pre-mortem: docs/370 §54.10. Ledger: docs/51 §785. Counters 6190-6197
(`fixes-6190`).

## Done
- `CloudedCore`: `CatchUpRun` is now a resumable state (`CatchUpState` with `CatchUpBegin` / `CatchUpStep` / `CatchUpShifts`).
  Each slice fires at least one alarm. Also new: `CatchUpLeftAt`, `CatchUpParkKeys`, `CatchUpMustDrain`, and the timer-list
  cache `CatchUpCache` (handle plus Timer identity, evicted per pass, leak count).
- `CloudedCatchUp.cs`: the driver (`CxJob`, `CxSlice`, `CxPark` / `CxUnpark`, `CxPump`, `CxDrain` / `CxDrainAll`, cancel on
  lot gone / household / unknown scope). A failure in a later slice goes to the `CxFail` late handler.
- Call sites:
  - `CbFinish` and `RcFinish` pass the late handler.
  - `CbStep` runs `CxPump`; world quit runs `CxJobsReset`.
  - Both save hooks run `CxDrainAll`; `RcOut` runs `CxDrain`.
- Switches: `kCloudedCatchUpCost` ON and `kCloudedCatchUpFrameUs` 2000, in source and in the tuning XML.
- Native: `[Clouded] CatchUpCost` (default 1, 0 = kill switch), GetOption2 q 17, version 0.36.335-cu1210. The native build
  and its selftest passed (output folder `out-catchup-cost-1210`).
- Tests: cloudedcensus PASS. The `CatchUpCost` unit cases pass, all 169/169 core mutants are killed (13 of them new) and
  12/12 new wiring mutants are killed. The existing §54 wiring checks were updated to the new signatures.
- Staged (NOT registered): `game-copy/ts3native.asi.catchup-cost-1210` (sha256 521f49e4...) and
  `game-copy/ts3fixes.package.catchup-cost-1210` (sha256 08bc1444..., built before the final CRLF-only source normalise).
- Repro `clouded-catchup-cost` in repros.json. Queue `tools/harness/queues/clouded-catchup-cost-1210.json`: dry-run OK
  (49 / 48 ok, 0 warn), NOT chained.

- Ordering (second session): `CtsReplay`, `SwPageIn` and `CbSeasonRecloud` wait for the run's end as its continuation
  (`CxThen`, docs/370 §54.10 Ordering; I-785-2 resolved). 12 ordering mutants are killed. The three FAILs in selftest-all
  (cloudedalarmcarry, savecomplete and householdexempt pins) are fixed.

## Left
1. Chain the queue `clouded-catchup-cost-1210` after the exact-page-in chains. Tune the frame budget from the `slices=` field.
2. Fix-ledger entry, if the merger wants one (`propagate.ts`).
