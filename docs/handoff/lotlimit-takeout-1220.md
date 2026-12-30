# Handoff: bugfix/lotlimit-takeout-1220 (2026-12-20 night, EA 1.69)

Done: 6ef3c2339 (EvrReset at world quit, pushed); 2012733a0 audit fixes + selftest worldquitreset + docs/405 §10.1
entry, docs/index, PLAN (committed, not pushed); EA build `ts3fixes.package.lotlimit-takeout-1220-ea169`
(sha256 fdde67d0..., in game-copy/ and builds.json; refs-resolve-check vs assemblies-ea169 0 unresolved).
Worktree has a game-copy junction (unlink before removing the worktree).

## Next (steps 3-5 of the brief)
- Repro `clouding-worldquit-reset-sv` (append at end of repros.json): copy steps of `clouded-epvenue-save-pending-sv`
  up to `save_game` (new game SV, Play, normal speed, value_check 6272 handed >= 1 untilS 60, pause, 6273/6274 atMost 0
  = re-cloud in flight), `save_game` Repro-WqReset, then `main_menu` (in_world false), `load_save` Repro-WqReset.sims3
  (LiveModeState), `patches {cloudedrecloudauto:false}`, value_mark handed2 = 6272, normal speed, game_state waitS 150
  (> 60 s limit + 60 s give-back), value_check handed2 atMost (mark) = no session-2 hand, main_menu, delete_scratch.
- Queue `tools/harness/queues/clouding-worldquit-reset-1220.json`: template job = clouding-gap2-rerun3-1219.json
  (asi/ini rc1219d-fold-1219-ea169, agent gap2-rerun3-1219-ea169, fixesPackage the new package, gateBranch
  bugfix/lotlimit-takeout-1220, edition ea, clearUserDirs ts3native/lw/clouded/skip, copy logForbid + regexCases).
  logRequire `cloudedborn: ep-venue recloud queued=[1-9]` 1, `cloudedborn: mark skipped world` 1 (session-2 marker,
  save load). logForbid (session 2, (?s) after marker): `mark skipped world[^]*?(recloud route-cancel|lot-limit:
  queued-take-out|cloudedborn: ep-venue recloud lot=)` 0 (check queue.ts supports multiline regex; else use counters
  only). Lines: EvrStep answer `cloudedborn: ep-venue recloud lot=0x.. out|stays in`, LimitHit `lot-limit:
  queued-take-out lot=0x.. ms=..`, `recloud route-cancel ... scope=npc`. regexCases per new regex, until.progress on
  polls, fix-ledger entry, dry run exit 0. Commit.
- Then brief step 4 (selftest-all base 75a37317a when no other selftest-all/gate-check/run-mutants node runs; gate-check;
  push) and step 5 (chain at tail, autoshare, rc4-ea-handoff line, PR #3 note).

## Step 3 done (2026-12-20)
Repro `clouding-worldquit-reset-sv` appended to repros.json; queue `tools/harness/queues/clouding-worldquit-reset-1220.json`
(job worldquit-reset, dry run exit 0); fix-ledger row. queue.ts logForbid is per line, so no session-2 window: the check is
value_check handed2 (6272) atMost 0 after 150 s in session 2. No `mark skipped world` logRequire: CloudedBorn.cs logs it only
when the save load reads 0 manifest lots (n == 0) and session 1 writes a manifest.

## Next (handed over at the context limit, 2026-12-20)
Step 4 not started: selftest-all (pid 5804, base 432e3fe13) and gate-check of bugfix/recskip-census-1220 (pid 10760) were
running. Wait with ONE background `node tools/harness/waitfor.ts no-proc <args> --timeout 2h` (kinds: log|pid-exit|no-proc|...;
no sleeps over 60 s), check twice 10 s apart, then selftest-all --base 75a37317a, gate-check, push, ls-remote. Then step 5.
