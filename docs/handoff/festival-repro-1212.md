# Handoff: festival repro and queue (2026-12-12). Written and self-checked, not run in the game

Branch `feature/festival-repro-1212`, from `feature/liveness-ratio-1212` (2d3f562b2). V = read in code, I = inferred.
Question: does a fall festival fill up with clouding and far-Sim on as it does without our mod?

## Files
- `tools/harness/queues/event-crowds-1212.json`: `ev-smoke` (vanilla, 8 min), `ev-van`, `ev-on` (20 min each; all estimates).
- `tools/harness/repros.json`: `event-festival-fall-smoke-sv` (one new game) and `event-festival-fall-sv` (the two loads of `world-liveness-visible-sv`).
- `tools/harness/festival-read.ts`: new repro step `festival_read`; prints the `festival:` line from EA's data, read-only, needs only ts3agent.
- `live-tour.ts`: an event place starts sampling one hour before `from` and takes `hours` instead of `to`. `liveness-ratio.ts`: the hour before the opening does not count in peak and start.

## Order
1. Replace `PLACEHOLDER-1212d` in the queue (agent package, asi, ini, ts3fixes `-main`) and register the pins. `ev-smoke` needs the agent package only.
2. `--only ev-smoke`. It must deliver this line (regex and cases are in the repro); `festival-hours:` with both hours comes earlier, also when the rest fails:
   `festival: type=FallFestival open=<h> close=<h> hour=<h> target=<wanted crowd now> live=<Sims on the lot> season=Fall set=Fall days=<above 1> targets=<24 hours>`
3. **Fill in the opening hour**: `tools/harness/repros.json`, repro `event-festival-fall-sv`, step `live_tour`, place `festival`, `"from": "PLACEHOLDER-open-hour"` becomes the number from `open=`.
   It is the only place. Not filled in: the tour refuses. Wrong: `festival_read` ends the job as hollow.
4. `--only ev-van,ev-on`, then the verdict command in the note of the queue.

## Why the steps look like this
- **One `test_env` call only.** Each call starts the season again (`ForceRequestSeason` -> `mStartTime`), and it sets summer when `season` is left out. V
  EA shows the construction set while `DaysElapsed` is below 1 (`SeasonalLotMarker.cs:1084`) and sends nobody until it is above 1 (`Lot.cs:2955`). V
  So: fall once, then `clock_hour` 0 and 4 for the second 3:00. The older plan with two or three `test_env` calls would never open a festival.
- `clouded-festival-vanilla-sv` does call `test_env` several times, partly without `season`. Not changed here; its festival may not have been the one its notes name. I
- The festival check stands after the tour: with our mod the lot can be out until the Sim comes, and then the marker cannot be read.
- `target` is EA's own `Autonomy.GetDesiredNumSimsForMetaObject` with the household on the lot: venue curve, cap by processor class, live Sims against the Sims required.

## Hollow rules
Festival not up (season, set, first season day), opening hour in the repro not the game's, no sample with Sim and camera on the lot (repro);
opening hour not sampled in both arms, vanilla's peak below 4 (`liveness-ratio.ts`).

## Checks
Self-checks of the three tools pass; the 4 mutants of `festival_read` and the new one of `liveness-ratio` are killed; all regex cases of the queue and both repros hold.
test-audit: only the four `unregistered-pin` findings of the placeholders. Dry run: the job plan prints with `--no-preflight`; preflight refuses the missing pins, as it should.

## Open
- Not proven before the smoke: `reflect_call` with the venue name and with `sTunings[n].Value[k]` as an argument (conversion read in `ReflectHandlers.cs`), and that the clock jumps trigger the 3:00 change.
- `open=-1` means the venue has no hours: then the tour refuses, and the smoke needs a start hour by hand.
- A festival that opens before 6:00 or runs past midnight is cut off: the tour starts at 4:00 and ends at 24:00.
- `ev-on` has no `npcpartyhost` and `eventcrowd` yet. The house party part of the event plan is not in this queue.
