# Handoff: EP census fixes (2026-12-09)

Branch `bugfix/clouded-ep-census-1209` (worktree `../s3m-epcensus`, off `dev/merge/clouded-cost-1208` 99bfbf5cf). EA worktree
`../s3m-ea-epcensus` on `bugfix/ea-ep-census-1209` (off d410c8748; has a game-copy junction: delete it before any removal).
Spec: docs/370 §165 (renumbered from §162: §162-164 Steam side, §166 master-repush), ledger docs/51 §745.

## Done
- A Spirit, B tomb treasure, C bound replay calls, D social jigs (first commit).
- E SU station: `CloudedEpCensusCore.StationRemade` + `CbStationsMark` / `CbStationsNow` in the first ids pairing.
- Selftest epcensus 60/60 condition outcomes, 30/30 core + 14/14 shape mutants; selftest-all 0 FAIL; native selftest ok.
- EA: cherry-picked, EA ts3fixes built, set `clouded-1208l-ea169-sp-fix2c` registered, queue
  `world-census-ep-fix2c-rerun-1209-ea.json` (WA census + sweeps + SU sweep) dry-run clean.

## Open
- Run the EA queue (correctness, EA laptop). Read per §165 pre-mortem (a)-(i): `ts3fixes.applied` hook lines first, then the
  SU `clouded-ids: station lot=0x29BC0050C0AD99A0 ... remade=4` line and the `first` line with `unpaired=0`.
- Static checks still for the first run: `SocialJig.OnStartup` swap accepted, `SpiritMaker.MakeSpirit` 4-arg overload resolves.
