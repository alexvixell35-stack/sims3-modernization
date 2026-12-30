# Handoff: recover refusal for desim-return's NPC (2026-12-25, second pass)

Branch `bugfix/recover-refused-desimreturn-1225`, base `merge/third-fold-1223` @ 7ebdbd1693. NOT RUN in game, NOT gated.

## Cause (oldsave-reload-035)
ErrorTrap's `CheckRecovery` (about 1 sim-minute after load) saw the NPC between the stub's fade and desim-return's make; its
queued task asked `Allowed` after the make and `Instantiation.Perform` reset the existing Sim and logged a recovery.

## Answers from the review of the diff
- Forever / outliving: no. Deadline set only at removal and return, never by asking; `DrReset` (world start and quit) clears;
  give-up in `DrFail` and a dropped later-list entry with no Sim remove it. A Sim removed again gets a new window.
- Per-Sim state: cleared as above. Expired entries stay until world reset (one per removed NPC); count `recover-held` on the
  harness desimreturn status line.
- Truly missing NPC: ErrorTrap asks once per load [docs/184], Overwatch nightly [docs/370]. desim-return owns a removed NPC;
  if it gives up, the next save or the next load makes it (as before). Sims already missing at load have no entry.

## Done
- Unloaddesim cases pass, 154 shape checks, mutation run 144 killed (5 new), check-docs-code ok.
- `ts3fixes.package.recoverret1225-steam167` sha256 25d7289bacc5d40674fea16b1c46f70e8604f55e25df5dccdf5f2219e842985d (commit 98cb764ab4,
  lineage `recoverret`), in the main checkout's game-copy; refs-resolve-check 0 unresolved; name absent on `merge/v037-final-1224`.
- Released hook bodies gone list: same 105 lines as vpickv035.
- Queue `oldsave-third-rerun3-1225` dry-run green (3 P pending-ledger lines for older ledger rows, not ours).
- PLAN.md, ledger, docs/index.md.

## Open
1. Rule review PASS on 2b5a720ac4, no blockers. Both open minors done (own cap, read-back).
   Package now `ts3fixes.package.recover-refused-desimreturn-1225` sha256 2f1975f39131a58ad75296fd14b9603c4115fb44d1b35bfd07357e8e5770c1ee.
2. `node tools/selftest-all.ts > probe-out/selftest-recret.log 2>&1` in this worktree (not run).
3. Merger: fold the branch into the third fold, set the queue's `gateBranch` to the branch that is gated, gate-check it
   (`--record-mutation` for UnloadDesimCore.cs), then chain `oldsave-third-rerun3-1225`, verdict
   `node tools/harness/oldsave-verdict.ts oldsave-third-rerun3-1225`; grep the reload log for `recover-refused-return`.

## Not checked
The refused branch in game; no forced repro of the gap; the 60 / 10 sim-minute values are assumed.
