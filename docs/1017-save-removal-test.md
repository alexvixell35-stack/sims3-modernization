# docs/1017: mod-removal save test (timers), 2026-12-14

Question: does a save made with our mod lose game timers (alarms by callback name) when it is loaded and played without the mod? That decides v0.3.5 (docs/1016, `docs/handoff/save-removal-1214.md`, `docs/handoff/save-alarms-1214.md`). Switch state: no new switch; this is a test, the agent op `save_census` (read only) and harness scripts.

## Design
- Queue 1 (`save-removal-1-1214-ea|steam`): unmodded reference (make, one game day), the released v0.3.4 files (make, day without the mod = loss expected, day with the mod = control). Stops at the first FAIL.
- Queue 2 (`save-removal-2-1214-ea|steam`): the v0.3.4 save loaded and saved once by the fixed build (`ts3fixes.package.v035-saves3-1214-ea169|steam167`, the v0.3.5 candidate of bugfix/v035-saves-1214, with the v0.3.5 asi and ini (earc-v035-1213b, steam-v035-1213b)), then without the mod; a save made by the fixed build, without the mod and with it. Saves it needs from queue 1: `SaveRm-v034` (`savesFromEarlierQueue`).
- Queue 3 (`save-removal-3-1214-ea|steam`, own saves `SaveRm3-*`): food going bad and a pregnancy up to the birth, both mandatory; v0.3.4 and the build with the save fix against the unmodded reference (section "Queue 3" below).
- **Since 2026-12-14 ~15:30 PHT one queue replaces the three:** `save-removal-all-1214-ea|steam` (10 jobs). Queue 1 stopped at its second job (the repro's plants were removed by the load, fixed in the agent); queues 2 and 3 never ran. Order: unmodded make and day (a FAIL stops the queue), v0.3.4 (make, day without the mod, day with it), the fixed build (make, day without, day with), the v0.3.4 save loaded and saved once by the fixed build, then without the mod. The saves hold plants, food and pregnancy together, so queue 1's and queue 2's plant-only loads are covered by these and dropped. Every load job counts the Sims that start over.
- Plant gates of the day jobs: exactly four household plants, each with one growth alarm, right after the load and a day later; after the day none is still at state 0 with progress 0. Summer is set again after the first census of every load, in every arm.
- Judge the healed save with the make log of v0.3.4 (`srm3-make-v034`) and the day log `srm3-day-up-removed`: the food and the pregnancy were made there.
- Verdict: `save-removal-verdict.ts` (names with a count before the save and 0 after the load, minus those the unmodded arm also loses; plant growth steps; plants and pregnancy alarms from the repro gates) and `save-names.ts` per save.

## Pre-mortem: what could make the test prove nothing
1. The setup is a shortcut (cheat-built household, garden, platter, forced pregnancy). It shows what the census sees on that save, not that every player save is safe. Labelled so in the repros.
2. Food: it is not known whether `add_platter` food has a spoil alarm. A census of 0 means food is not covered; the verdict says so and does not pass it.
3. The birth alarm exists for one game minute only; its loss is not covered.
4. Sim resets are counted only in jobs with the mod (`agentArm` needs our mod); the unmodded jobs list them as not covered. `reset_other` is reported, not gated.
5. The unmodded arm may lose names too (EA's own); those are subtracted. A save that never reaches the census (load fails, hollow repro) must FAIL or be N/A, not pass: `stopQueueOnFail` and the repro gates guard this.
6. `Baseline-BP` is assumed to hold none of our names (docs/1016); `save-names.ts` is run on `SaveRm-van` and must find 0 `Ts3Agent` names. That was seen on one old harness save only.
7. The fixed build ran offline suites only so far; if its formatter hooks are refused the run is void: any `savenames: formatter hook refused` line FAILs the job. The "0 lost" check line of `SwapDelegatesCheck` is not part of these queues.
8. Load order: queue 2 needs the saves of queue 1; the end sweep of queue 1 would delete them unless `player-record-saves.json` is refreshed after the start.
9. Machine noise or another process on the game: the game is free at start; no timing is judged, only counts.

## Static review: what was checked
- Queue files: `queue.ts --dry-run` for all four (queue 2 needs the chain for `SaveRm-v034`; the audit rule `input-exists` counts a save an earlier queue of the chain writes); registered builds in `docs/data/builds.json`; version line and refusal rule with `regexCases`.
- `save_census` handler read only; field list in the handoff; gameplay-precondition row added; self-checks for `queue.ts`, `preflight.ts`, `save-names.ts`, `save-removal-verdict.ts` exist and are classified in `tools/selftest-pure.txt`.
- `fix-repro-check.ts` ok; one full `selftest-all` before the last edits was green except `realism.ts` (fixed by its csv row); a full run on the final head is part of the gate.
- Mutants for the changed tools: see the `// mutant:` lines in each file and the records in `probe-out/mutation`.

## Queue 3: food and pregnancy (pass rule written 2026-12-14, before its first run)
Question: do food going bad, pregnancy hour 71 and the birth come at the same Sim time as in the unmodded game, when the save is loaded without our mod and when it is loaded with it?

Judged by `save-removal-verdict.ts <van make log> <van day log> <arm make log> <arm day log> --timers`:
1. The census before the save must show the meal with its spoil alarm and a household pregnancy with its alarm, in the judged arm and in the reference. A kind missing there is a FAIL, not "not covered".
2. Each event must have been read back from the game (`IsSpoiled` true, hours left 0 or 1, household of 3 or more). Its time is the next clock answer, counted from the clock answer right after the meal or the pregnancy was made. A missing event is a FAIL in the judged arm and in the reference. The meal must be the same one before and after its wait (ids read both times).
3. The time may differ from the reference, earlier or later, by at most:

| Event | Tolerance (Sim minutes) | Why |
|---|---|---|
| food went bad | 15 | polled at normal speed about every 6 Sim minutes, in every load |
| pregnancy hour 71 | 15 | printed with the meal polls, about every 6 Sim minutes |
| birth | 60 | the trip to the hospital and the birth itself vary between runs |

The tolerances are not changed after a run. All rules of the plant verdict stay in force.

- v0.3.4 without the mod: `--expect-lost --timers`. Its plant loss must show; a missing or late food or pregnancy event is printed as a result about v0.3.4, not judged. Rule 1 applies there too.
- Shortcuts, not play: the meal and the pregnancy are made by the agent, the pregnancy is set to hour 60, autonomy is off and needs are full in every arm.
- What a PASS does not show: the long stages of a pregnancy (hours 1 to 59) and the second and later quality steps of the food.
- If the birth of the reference arm does not come within the day, the reference job fails and there is no result.

## 2026-12-20: EA queue archived

`save-removal-all-1214-ea` moved to `tools/harness/queues/archive/` with the two superseded rc3 / rc4 EA queues (reasons: `docs/data/queue-archive-1220-v036rc4.md`). It pins the v0.3.5 candidate. For v0.3.6 the question was run on Steam rc3; the Steam queue stays.

- Pre-mortem: (1) an EA-only loss when the mod is removed would go unseen, because this test never completed on EA (it stopped in job 2 on 2026-12-14); a new EA queue on the current build is needed to answer that. (2) `v036-ea-v036rc4b-1219` now names `bugfix/v036-rc4-ea-unblock-1220` as its `gateBranch`: a later commit there makes the gate pass stale and the queue refuses to start.
- Static review: the archived files are moved unchanged; the rc4b EA queue has the same four jobs and pins; `queue.ts --self-check` was run with `TS3_LAUNCH` unset, `direct` and `ea`, all ok. The child has no `TS3_LAUNCH`, so it cannot start another one.
