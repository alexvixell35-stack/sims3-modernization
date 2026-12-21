# 2064: EA bug (spring dance winner's sculpture)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). Built, not run in game.

Switches (default on): `springdancemail` + `springdancemailhh` (EA bugs, so household Sims too).
Code: `mods/ts3fixes/src/SeasonsFix1215.cs`, rules in `SeasonsFix1215Core.cs`, self-check `tools/selftest/ssnfix1215`, status op `SeasonsFix1215Check`.
No counters, nothing saved. Checked against the mod first: the method was not patched. `springdanceclear` (docs/582, EpBatch1aLogic.cs) hooks the same
`CheckForDanceWinners` for the dancer tally only; its comment lists the mail problem below as found, not fixed.

1. **springdancemail** [verified]. `SpringDanceFloor.CheckForDanceWinners`, queen (151-160) and king (196-205): `AddMail(sculpture)` succeeded, then
   `FestivalTicket.GrantFestivalTickets` fails when the winner's inventory is full (it is only reachable after a successful `AddMail`, the `&&` short-circuits).
   EA's else-if then `TryToAdd`s the sculpture that is already in the mailbox to the same full inventory, which fails, and `Destroy()`s it: the winner loses the
   sculpture, no `kWinSpringFestival` event, no winner notice. Hook: a hook on `CheckForDanceWinners` counts "judging", a hook on `GrantFestivalTickets` turns a failed grant
   into true while judging (a chained swap next to `springdanceclear`'s hook; EA's body is untouched). Result: the sculpture stays mailed, the event and notice go out;
   the tickets are still not given (no inventory room, same as EA). When the mailbox is missing or `AddMail` fails, EA's inventory path is unchanged.
   The king/queen difference (`isImmediatelyVisible` true vs false) looks like an EA inconsistency, not changed.

## Checked, not fixed

- Soccer shoot-out skill index (`SoccerGoal.ShootOut.kGreaterSkillSuccessChances`): the index looked off by one against the code default (10 entries) and its TunableComment, but the tuned table has 11 entries starting at difference 0 (0.50, 0.64, ...), so EA's indexing matches the shipped tuning. Not changed.

## Proof
Forced repro `springdancemail-force`, queue `tools/harness/queues/force-pr1140-1221.json`. The agent step `springdancemail_force` runs EA's
`CheckForDanceWinners` with one household Sim as the only dancer and her inventory made full, switch off, then on, and counts the
sculptures in her mailbox. Counters 24000-24003: would (switch off, EA's destroy path kept), grant kept (NPC), grant kept (household Sim),
errors. `SeasonsFix1215Check("result")` writes one line to ts3native.log. Built from code, not yet run in game.
