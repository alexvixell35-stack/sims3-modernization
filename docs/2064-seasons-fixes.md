# 2064: two EA bugs (soccer shoot-out skill index, spring dance winner's sculpture)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). Built, not run in game.

Switches (all default on): `soccerskillindex` + `soccerskillindexhh`, `springdancemail` + `springdancemailhh` (EA bugs, so household Sims too).
Code: `mods/ts3fixes/src/SeasonsFix1215.cs`, rules in `SeasonsFix1215Core.cs`, self-check `tools/selftest/ssnfix1215`, status op `SeasonsFix1215Check`.
No counters, nothing saved. Checked against the mod first: neither method was patched. `springdanceclear` (docs/582, EpBatch1aLogic.cs) hooks the same
`CheckForDanceWinners` for the dancer tally only; its comment lists the mail problem below as found, not fixed.

1. **soccerskillindex** [verified]. `SoccerGoal.ShootOut.kGreaterSkillSuccessChances` is `new float[10] {0.5, 0.6, 0.7, 0.8, 0.9, 1, 1, 1, 1, 1}` and its
   TunableComment says the first value is for a skill difference of 1. `ShootOut.DoOneRound` (lines 667-676) reads `[skillLevel - skillLevel2]`
   (and `1 - [..]` for the opponent): index d gives the value for d+1, so a difference of 1 already has 0.6, and a difference of 10 (Athletic 10 against 0)
   throws IndexOutOfRangeException inside the round. Hook: the array is read only in those two lines (grep over the decompile), so a pre-hook on
   `DoOneRound` installs a shifted copy `[v0, v0, v1 .. v9]` (11 entries, `shifted[d] = orig[d-1]`) in the private static field, and EA's own array when the
   switch is off. EA's code is untouched; nothing is restored (the hook re-arms every round), cost one reference compare per round. A tuning reload that
   replaces the array is noticed (neither reference matches) and the new array is shifted. With the twin off, a household round and an NPC round running at once share the
   one array (the later round's choice wins); not a default configuration.
2. **springdancemail** [verified]. `SpringDanceFloor.CheckForDanceWinners`, queen (151-160) and king (196-205): `AddMail(sculpture)` succeeded, then
   `FestivalTicket.GrantFestivalTickets` fails when the winner's inventory is full (it is only reachable after a successful `AddMail`, the `&&` short-circuits).
   EA's else-if then `TryToAdd`s the sculpture that is already in the mailbox to the same full inventory, which fails, and `Destroy()`s it: the winner loses the
   sculpture, no `kWinSpringFestival` event, no winner notice. Hook: a hook on `CheckForDanceWinners` counts "judging", a hook on `GrantFestivalTickets` turns a failed grant
   into true while judging (a chained swap next to `springdanceclear`'s hook; EA's body is untouched). Result: the sculpture stays mailed, the event and notice go out;
   the tickets are still not given (no inventory room, same as EA). When the mailbox is missing or `AddMail` fails, EA's inventory path is unchanged.
   The king/queen difference (`isImmediatelyVisible` true vs false) looks like an EA inconsistency, not changed.
