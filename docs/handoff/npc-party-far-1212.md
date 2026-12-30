# Handoff: far NPC party hosts and the festival test (2026-12-12)

Branch `bugfix/npc-party-far-1212`. V = read in code, I = inferred.

## 1. G3 repair: built (69f20fd6f), game not run
See docs/1002 sec. 6.1. ts3fixes compiles; selftests liveness (9 mutants killed), farsimring and householdexempt pass. The full selftest run,
gate and build registration are still to do. feature/event-crowds-1212 also plans to add `Liveness` to `FILES` in the householdexempt
sweep.ts, with rows in sites.json: keep one copy of each at the fold.

## 2. Fiance(e) of a household Sim: covered, nothing to build
- Far: `FsExcl` FTie, FarSimShadow.cs:496-507: `r.AreRomantic()` with any Sim of the active household. V
- Unload stub: bugfix/far-rebuild-1212, FarSimRebuild.cs:131-149 (`UdTieWhy`, `TieRomance`), used at UnloadDesim.cs:49 and :486,
  CloudedRecloud.cs:767, CloudedFrozenPageOut.cs:727. V. Only with `clouddesimtied` on (default off there), and only once that branch is folded.
- `AreRomantic` is true while the current relationship level is a romantic one (RomanceVisibilityState.cs:313). V. That the fiance level is
  marked romantic is in EA's relationship data, not read. I

## 3. Festival repro and queue: NOT WRITTEN (context cap). What is needed
- `live_tour`, `live_census` and the `event` check exist only on feature/liveness-ratio-1212 (it contains feature/liveness-release-gate-1212).
  A trial merge with this branch conflicts in PLAN.md only. This branch cannot dry-run the repro until that branch is in.
- Repro `event-festival-fall-sv`: copy the steps of `world-liveness-visible-sv` (same two loads), then in place of the tour:
  1. `set_speed` normal; `test_env {mode: fixed, weather: sunny, weather_hours: 48, season: fall, hour: 4}`.
  2. `test_env` hour 0, then hour 4: a second 3:00, because day 0 may show the Construction set. Same step style as `clouded-festival-vanilla-sv`.
  3. `test_env` hour = opening hour - 2. The tour fails as hollow when it starts at or after `from`.
  4. `live_tour`, everyS 10 (10 sim min at normal speed), one place: name `festival`, kind `venue`, visit `0x7D6F001A00D62480` (Central Park, the
     festival lot), `"event": true`, `from` = opening hour, `to` = from + 4. mustMatch `^live_tour: 1 of 1 places sampled, [1-9][0-9]* samples`.
- Opening hour: not on disk and not known. The smoke reads it: `reflect_call` on
  `Sims3.Gameplay.Autonomy.MetaAutonomyManager.GetTuning` with `["FallFestival"]`, and `GetTotalSimsRequired` with the hour. Not checked: that
  reflect_call turns the text into the enum, and which fields it prints. `DesiredNumSims` needs the lot object as first argument.
- Vanilla arm: `asi: "none"`, `ourMods: false`, `run.repro` only. So `CloudedBornCheck festival-state` cannot be used in the shared repro.
- Our arm: model on job `lvv-sv-main` in liveness-visible-1212.json, plus `npcpartyhost` and `eventcrowd` once that is built.
- Queue `event-crowds-1212.json`: jobs `ev-smoke` 8 min, `ev-van` 20, `ev-on` 20; pins `PLACEHOLDER-1212d`. The description starts with the
  question: "Does a fall festival fill up with clouding and far-Sim on as it does without our mod?" Verdict: liveness-ratio.ts with `--repro`.
- The house party with 8 named guests (event-crowds handoff sec. 3) has no harness step that I know of; not searched.
