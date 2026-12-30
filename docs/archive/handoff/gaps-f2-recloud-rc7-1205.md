# Handoff: gap F2 re-cloud port + open rc=-7 gap (2026-12-05)

Branch `gaps/f2-recloud-desim-1205` (off `feature/recloud-1204`), worktree `.claude/worktrees/gaps-f2-1205`.
Done: D10 (c474899fd, docs/370 §42.3), harness fix cherry-picked (repro.ts retries a locked set_speed), build
`ts3fixes.recloud-rc1j-1204` registered (sha256 efa8151ad7bb, read-back born/vacant/recloud/desim true), queue `recloud-rc1j-1204`
dry-run clean, NOT ARMED.

## Open: RUN FIRST blocker for rc1j (coordinator, 2026-12-05)
rc1i log (`.claude/worktrees/recloud-1204/probe-out/queue/recloud-rc1i-1204-2026-12-04-sv-recloud-rc1i-2330-ts3native.log`):
game 2 has 17 marked lots (rc1g: 6); 14 fail the first page-in at Play with `rc=-7` (`why=play flow ... objects=-1 census=none`),
then load on the forced retry (`failed 14 forced 14`). A first-try failure at Play is a gap. Not yet analysed (context limit).
Start: docs/370 §33/§34 (rc=-7 = lot not empty: hidden / native objects still present; ensure-only, LotPond foreign classes),
compare what is on those 14 lots at Play vs the 6 of rc1g (why 17 marks now: the gaps/clouded-1205 merge changed mark rules?),
then close it in rc1j (rebuild + re-register + repin the queue).

## Notes
- rewind-smoke `--self-check` (toy build) FAILs on this branch also on rerun; passes on gaps/f-desim-stub-1205. Not touched here.
- Merger: UnloadDesim*.cs identical to be52557a7; CbDiag line identical to gap B.

## Closed (2026-12-05, docs/370 §43)
rc=-7 at Play = a first-try lag (EnsureLotObjects placeholders + script/native view), same on the born line (rerun19); 17 marks are
expected. Fix e34add8a0 (own commit, cherry-pick into `gaps/e-classifier-1205`: CloudedCore merges clean, PLAN / docs/370 / docs/51 /
CloudedBorn.cs / run.ts need a hand merge). Build `ts3fixes.recloud-rc1k-1204` (sha256 fec0a585a31f, read-back x4 true), queue
`recloud-rc1k-1204` dry-run clean, NOT ARMED. rewind-smoke passed in selftest-all here (90 s): the earlier FAILs were load, not code
(rewind sources identical to gaps/f).
