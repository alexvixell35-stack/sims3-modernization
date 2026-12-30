# Handoff: travel home household rule (2026-12-09)

Design and evidence: docs/370 §167, docs/51 §739.

## Pushed (dev)
- `bugfix/ea-travel-home-1209` (off fix2c 7a2754c3d): 41b7dd6ce fix, bfa86d4d5 EA set `clouded-1208l-ea169-sp-fix2d` + queue
  `world-census-ep-fix2d-1209-ea` (dry-run 0 fail). selftest-all 0 FAIL.
- `bugfix/clouded-travel-home-1209` (off merge/clouded-cost-1208): 463a9d856 fix, 7b0ef53a8 Steam ts3fixes
  `clouded-travel-home-1209` + repro `clouded-travelhome-sv` + queue `clouded-travel-home-1209`, 6c4000a0c repro order fix.
  selftest-all: 1 FAIL (repro order), fixed and that check rerun; full suite not rerun.

## Left
1. Steam: full `env -u TS3_EXE node tools/selftest-all.ts` on the Steam branch head.
2. Steam: dry-run `clouded-travel-home-1209` on the Steam machine (1208o asi/ini/agent are not on the EA laptop); repin to 1208p at the fold.
3. Run EA `world-census-ep-fix2d-1209-ea` (RUN FIRST). Pass: `born-deferred-unknown-hh n>=1` at the WA/SU marks, status left 0,
   no household-born / household-held-born, SU roundtrip listed >= 1 differs 0, barn worth equal, bike equal or `left-during-wait`.
4. Rodney decides: residential lots are no longer born at new-game marks (vacant-later / NPC-home rows gone until re-cloud), or
   build a deferred second mark pass once the household is known.
5. Worktrees ../s3m-ea-travelhome and ../s3m-travelhome have game-copy junctions: unlink them before any worktree removal.
