# 2072: the walk to the school bus / carpool car is not "going to work"

2026-12-15. Static + decompiled (simler90's core; vanilla has the same code) and one in-game observation (ball8 run ball-1214l28). Built, selftest passes.

Switches (default on): `carpoolgoingwork` + `carpoolgoingworkhh` (EA bug, so the household too). Code: `mods/ts3fixes/src/CarpoolGoing1215.cs`, rule in
`CarpoolGoing1215Core.cs`, self-check `tools/selftest/cgwfix1215`, status op `CarpoolGoing1215Check` (`status`, `result`). Counters 24360-24363 (would, fixed npc / hh, errors); nothing saved. Checked against the mod first:
no hook on `Occupation.IsSimGoingToWork` / `Career.IsMissingWork`; `Batch589Logic.cs` only builds the pickup, `Career2Core.cs` only notes the skipping alarm.

1. **carpoolgoingwork** [verified in game]. `Occupation.IsSimGoingToWork` tests only `InteractionQueue.RunningInteraction`: `ICountsAsWorking`, target lot = job lot, or
   `ITakeSimToWorkLocation.IsTakingSimToWork()`. `CarpoolManager.GetInCarpool` (school bus riders get `SetTakingSimToWork`, CarpoolManager.cs ~337) walks to the car inside a
   nested `GetInCarPassenger.Singleton.CreateInstance(...).RunInteraction()` (~152). While it walks, the running interaction is the nested `GetInCarPassenger`: none of the three tests
   pass (target lot = street). In school/work hours `Career.IsMissingWork()` is then true: red "Skipping School" in the career panel, `MissWorkPerfPerHour` in the performance
   update, the Workaholic MissingWork buff, and the 30-minute `kSkippingWork` check when it lands in that window. In game: a field-trip child had `going=False missing=True` for
   13 sim minutes while walking to the school bus (interaction `Objects.Vehicles.GetInCarPassenger`).
   Hook: `Occupation.IsSimGoingToWork` calls EA's body; when that says false and the queue head differs from the running interaction, EA's same three tests run on the head
   (the outer `GetInCarpool`). Twin off: the owner of the occupation decides. Cost: nothing when EA already says true or head = running; else one head read plus type tests
   (the UI calls this on refresh). No allocation, no polling.

In-game result (2026-12-16, local build ball-1214l29, Baseline-BP-Spring, field trip of a household child started with EA's FieldTripSituation.Create, sampled every sim minute): switch off, 17 sim minutes with `MissingWork` true during the trip (running interaction `GetInCarPassenger` while walking to the bus); switch on, 0 minutes, the rest of the trip unchanged (bus ride, `RabbitHoleFieldTrip` at the Cineplex, ride home).

## Forced repro

Repro `carpoolgoingwork-force`, queue `tools/harness/queues/force-pr1149-1221.json`. The agent step `carpoolgoingwork_force` puts an NPC's
queue into the walk-to-carpool state for one call (head `GetInCarpool` taking it to work, running `GetInCarPassenger`, never started),
calls EA's `IsSimGoingToWork` and puts the NPC's own lists back, off then on. Off must count `would` 24360, on `fixed` 24361,
errors 24363 stay 0; `CarpoolGoing1215Check result` logs that line. Built from code, not yet run in game.
