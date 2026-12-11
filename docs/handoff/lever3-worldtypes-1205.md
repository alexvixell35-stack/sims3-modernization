# Handoff: clouded lever 3, world-type rules (2026-12-05)

Branch `gaps/lever3-worldtypes-1205` (from `fc55899ab`), worktree `.claude/worktrees/lever3-worldtypes-1205`. Docs: docs/370 §45,
ledger V-660-27..24, I-660-37..31.

## Done
- Static: rule 12 is ours (P1), not EA's; EA's future lot passes run only at travel arrival (§45 table). Vacation `ObjectSpawner` pin
  is needed (born load = first arrival = random pre-spawn). University has no blanket rule.
- Code behind `kCloudedWorldTypes` (default off): `CloudedWorldTypesCore.cs` (rules), `CloudedWorldTypes.cs` (arrival-pass read hook,
  per-lot rule 12 in the mark and the live scan, future pins, page-in replay after `CbWorldStartReplay`). Tuning default added to
  `tools/setup/build-fixes.ts`.
- Self-check `tools/selftest/cloudedworldtypes` (rules + wiring by text, 6/6 mutations). cloudedcensus still green.
- Offline count `tools/clouded-world-scan.ts --world-types --atlas <boundless-atlas>`: Oasis 0 -> 0 + 1 venue?; nothing else moves.
- Build: `node tools/setup/build-fixes.ts --on kCloudedBorn,kCloudedVacant,kCloudedWorldTypes --tag clouded-lever3-1205` compiles.

## Left
1. DONE: registered `ts3fixes.clouded-lever3-1205` (commit f5f0d257a, read-back kCloudedBorn/kCloudedVacant/kCloudedWorldTypes true).
2. Queue `tools/harness/queues/clouded-lever3-1205.json`: the harness `load_world` of Oasis Landing / Egypt / Sims U is NOT a travel
   arrival (no `IsTravelling`, no arrival pass, no pre-spawn), so it only smoke-tests the mark. A real check needs a repro per world:
   new game in a home world -> `travel_future` / `travel_vacation` / `travel_university` (ts3agent TravelHandlers) = mark; `travel_home`,
   main menu, new game, travel again = born load (first arrival of a new save from the world file). Soft steps; require
   `settings on: ... kCloudedWorldTypes`, `cloudedborn: mark blockers world`, on Oasis `cloudedworldtypes: arrival pass=`; forbid
   `cloudedworldtypes: .* threw`, `arrival pass state unknown`. Expect 0-1 born lots on Oasis (offline count): the run proves the
   rules and the hook, not a fill. Dry-run, regexCases, selftest-all.
3. Next levers (docs/370 §45): cause-effect pin only when the pass will repopulate (4 Oasis lots); vacation pre-spawn replay
   (random-equal, Rodney's call, 10 lots); descendant pick with the mark's recorded worth (11 lots).
