# Handoff: household exemption tests (test/household-exempt-1208, 2026-12-08)

Lane: close docs/392 gaps 1 and 2 (household / selected / unknown-scope branches without a behaviour test). Stopped at the usage
cap: work in progress, selftest-all not run, no mutation numbers yet.

Base: bugfix/census-objdiff-identity-1208 @75d84c4e0 (`merge/clouded-cost-1208` is not on dev). The docs/392 audit branch
(compile gate, `tools/mutate-clouding.ts`) is NOT merged into this branch. Its mutator was run from a scratch copy with `--tree`.

## Done (compiles: `tools/setup/build-fixes.ts` into a temp dir, 0 errors)
- New pure core `mods/ts3fixes/src/PlayerScopeCore.cs` (`PlayerSim`, `PlayerDesc`). `PlayerSims.IsPlayerSim` / `IsPlayerDesc`
  call it. Same results as before [inferred from reading the code, not run in game].
- New core functions, each called from its shell (pattern of test/clouding-gates-1208):
  - `CloudedRhLiveCore.Scope(player, created)`, called by `CloudedRabbitHoleLive.RhScope`
  - `CloudedHouseholdCore.NpcCarDrop(...)`, called by `CloudedHousehold.HpNpcCars`
  - `CloudedRhHouseholdCore.WaitStarts(...)`, called by `CloudedRabbitHoleHousehold.RhHhTick` (was line 231)
  - `CloudedHouseboatsCore.HullHousehold(...)`, called by `CloudedHouseboats.HbBuildUnits` and `CloudedRecloudUnit.RcUnitGate`
  - `UnloadDesimCore.KeepScope(...)`, called by `UnloadDesim.ClearArea`
- New selftest `tools/selftest/householdexempt/` (not yet in selftest-all.ts):
  - `HhTest.cs`: behaviour cases for the cores above, plus RouteAroundApplies, CarPins, Candidate, Classify, WalkStep,
    and `CloudedCore` Decide / AllReasons (gap line 422) / RecloudDecide / VacantRow with household unknown or none.
  - `run.ts`: behaviour cases, 42 core mutations (drop / invert of each exemption): the last full run killed 42/42 and exited 0 after the
    RouteAroundApplies NPC case was added. There are also 19 wiring shapes and the inventory.
  - `sweep.ts` + `sites.json`: inventory of all 232 scope sites in the Clouded* / FarSim* / UnloadDesim* / *Trip* shells.
    Classes: exempt 107, lot 19, read 27, harness 55, switch 4, vanilla/other 20. Each site has the test that covers it.
    An unlisted new site, or a changed or dropped pinned site, fails the test. `run.ts --list` prints the table.
  - `--quick` passed (inventory 232, shape 19).

## Bugs found and fixed (household rule; flag these to Rodney)
1. **CloudedRabbitHoleLive.RhScope**: with no active household (no selected Sim = unknown scope), a Sim of another household
   with no live Sim was classed kUnseen instead of household. It now uses `IsPlayerDesc` (no active household = household).
2. **FarSimT4.Ft4Frame**: `MustWake(..., d == null || d.Household == act, ...)` treated a description with no household, or
   any Sim while there is no active household, as a non-household Sim, so the wake for household scope did not fire. It now uses
   `IsPlayerDesc(d)`.
Both are [verified] by reading the code only. They have not been run in game.

## Findings, not changed
- Gap-1 line FarSimT4:357 (`mode == "household"`) is a harness check op, not an exemption. CloudedProxy's two sites are harness
  code in CbCareersCheck. Neither one guards a game decision.
- CloudedBorn CbWbdLateKill: `ah == null && !GameStates.IsPlayFlowState` lets the late kill run on household lots during PlayFlow,
  when no household is active yet. This looks deliberate, but Rodney should confirm it.

## Left / next steps
1. Done: `run.ts` passes (42/42 killed).
2. Add it to `tools/selftest-all.ts` (`'tools/selftest/householdexempt/run.ts': CSC`). Then run `node tools/selftest-all.ts` and
   get 0 FAIL. The rhlive / cloudedhousehold / unloaddesim / farsimt4 shape tests may pin the old text and may need updating.
3. Mutation kill, before and after, with `--n 6`, plus `--op drop-hh-branch`, on CloudedHousehold, CloudedHouseboats,
   CloudedRabbitHoleHousehold, CloudedRabbitHoleLive, CloudedProxy, FarSimT4, FarSimPark and UnloadDesim:
   - before: detached worktree `.claude/worktrees/household-exempt-1208-base` at 75d84c4e0 (a run started there and did not
     finish)
   - after: this branch, using `node <copy of dev/feature/clouding-test-audit-1208:tools/mutate-clouding.ts> --tree <tree> --only <regex>`
   The mutator finds a test for a file when the test names the file in quotes, so sites.json makes householdexempt count for every shell.
4. Review the 107 "exempt" rows whose test is "PlayerSim / PlayerDesc + pin". These are wiring-only pins of the shared
   predicate. The decisions with several inputs (FarSimShadow.FsExcl, CarTrip, FieldTripAdult.FtaCarpool,
   CloudedIdentityUrn.CiRelPlayer) still need their own core.
5. Register the ts3fixes build in builds.json as `ts3fixes.household-exempt-1208` with its sha256. Add docs (docs/392 part B
   row) and a PLAN.md line. Remove the base worktree with `node tools/worktree-clean.ts`.
