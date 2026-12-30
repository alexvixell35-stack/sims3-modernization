# v0.3.7 release evidence (2026-12-26)

Done: `docs/data/release-evidence/v0.3.7-contributor.json` (186 PRs of the release notes table), built from PR bodies and the author's comments by a pattern script, not read one by one. `build` is null everywhere. Same rule as v0.3.6: a forced off/on repro is `decision-step`, not `in-game`; `--check` therefore wants a recorded acceptance for those (Rodney's decision only).

Collected 2026-12-26: `v0.3.7-ours.json` (4 Steam queues, `evidence.ts --collect` in the two worktrees with the results, joined) and `v0.3.7-lenovo.json` (EA, as reported; no PR comment id found).

## Rows corrected by hand (from the PR text)

| PR | evidence | status |
|---|---|---|
| #1051 | author's forced off/on run, Sunset Valley: acted 6, right 12, wrong 0, errors 0. Our later code change was not run in the game | decision-step |
| #1255 | author's Icopolis run PASS (9 stale holds released) and later runs without errors; hitch gain not proven. Our later code change was not run in the game | n/a-result |
| #1458 | author's forced off/on run, Sunset Valley: both skips ran, same answers, errors 0 | decision-step |
| #1630 | author's forced off/on run, Bridgeport: all three fixes ran, errors 0, after three runs with test faults | decision-step |
| #1259 | `kRegRoleNull`: no game test, by the author or by us | none |

## Test results of set v037rc3-1226

- Steam: plain smoke 5 of 5 PASS, alarm smoke PASS, aborted age-up PASS, Isla Paradiso repeat PASS with `savefail_unknown` 0.
- EA (reported by our second PC): smoke FAIL only on the food-serving known issue; alarm smoke PASS; aborted age-up PASS twice without the profiler; Fire Blast and shower plan PASS.
- Age-up save, reload and savematrix tests: not completed: some tests had faults, and in others our own test tool refused to save because a Repoman was in the household. Saving after the fix ran passed once on EA and is untested on Steam. FAIL, HOLLOW and VOID rows in the ours file are these jobs.
- Double age-up: found by reading the code (Steam scripts and EA 1.69), not seen in game; the leftover alarm case is not proven in game. Safe from the code; at worst an age-up comes about a day late (inferred).

Before these corrections, `--check` with an empty ours file: 291 new fixes (267 decision-step, 24 none), 85 older (2 decision-step, 83 none), 36 unattributed hunks in 16 files.

## Save-timing faults shipped as known issues (Rodney 2026-12-26)

v0.3.7 ships with these; fix in a later release. All but the last were found by reading code, none seen in game. If the game saves while one of our hooks is active on a Sim's task, that task may not be saved: the action is dropped and the Sim is reset when the save is loaded.

- Route planning (about 12 hooks, ON by default): action dropped, Sim reset at load. Lasting effects not checked.
- Tattoo: the fee can be paid without getting the tattoo. Hook already ON in v0.3.6.
- Toy oven and ping pong: event credit can be lost. Hooks already ON in v0.3.6.
- Rabbit hole entry: may be affected; not fully checked.
- Steam smoke run `v037-plain-smoke-ip-steam`: 3 tasks failed to save for an unknown reason (`savefail_unknown`). The repeat on 2026-12-26 had 0. Cause not proven; household Sims not ruled out.
