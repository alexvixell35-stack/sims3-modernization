# lot-repair follow-up 4, second handoff (2026-12-28)

State: line 713 failure fixed (007b8262b); not yet gated.

- Cause [verified: build without the c3c8e37d1 block fails on the same assert]: the test added in 848585ba4 had never run. It
  deleted `<page>.older` and expected the save to write it, but `ClOlderCarry` only extends a mark the loaded save is listed in.
  The load's scan creates the mark (`clouded-stale.inl`, `ClOlderAt(.., 0, g_clStaleTicks)`) [verified: read]. Test setup
  fixed; product code unchanged, assert stronger (also checks the new save's clock).
- On 007b8262b: `--clouded` PASS, saveguard 497/497 (sepsave 1004, shape 41). Undos `older-not-carried` (line 714) and
  `drop-loaded-clock` (line 526, pattern updated for the bounded loop) fail on their own asserts.
  Script: `probe-out/lot-repair-followup4-1228-proof.py` (untracked).
- Proof logs of `damaged-released` (503), `marks-not-pruned` (540), `other-game-damaged` (575) show their own asserts, before
  the old failing line (pre-c3c8e37d1 line numbers); not rerun.
- Left: full native selftest, `selftest-all`, gate-check.
