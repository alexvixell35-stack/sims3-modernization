# 12369. What a won protest gives and what a cancelled one leaves behind (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ProtestPrize.cs`. University Life. The swaps always go in; the switches are read at
each call. No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `protestspawncount` | on | 118581 / 118582 / 118583 | the prize "World resources too low" also gives one more gem, metal or insect per place, and a second win runs its full time |
| `protestcancelstart` | on | 118584 / 118585 / 118586 | a protest cancelled on the way there leaves no listener behind |

118587-118610 are spare.

## protestspawncount

- Cause: winning this cause sets two numbers on every spawner for three days (shipped): 3.0 on the chance, which works, and 1 on the number, which EA reads once and throws away. Every win ends by its own alarm, and that alarm clears the prize of a second win, too.
- When: after the win gems, metals and insects come back more reliably, but never more than usual at one place. A second win within three days ends with the first one.
- Fix: a place that is full by EA's normal number and has room by the prize waits for one more object instead of for the removal of its oldest. A second win removes the end alarm of the first. When the time is over EA's normal number holds again; nothing is removed by us, and EA's own rule for objects nobody takes goes on.
- **Read, not proven:** that the number means "one more per place". EA's code doesn't say it. The name is "count reward", the comment says "The boost to # spawned - 0+ because it's added", and EA's message promises more bugs, gems and metals. It could also mean "one more per try", which without a higher limit per place would give nothing extra at a full place.
- Only gems, metals and insects, the three EA's message names. EA sets the number on seeds, shells, fish, pets and dig sites as well; those stay as they are.
- `spawnfix` and `spawnoffworld` (docs/857) hook other methods of the same class and work with this one. `CloudedReplay.cs` calls the hooked method by a delegate now, no longer by Invoke.

## protestcancelstart

- Cause: the protest has its child situation when the organiser sets off. If the walk fails or is cancelled, EA cleans and disposes the root only; the child keeps its handler on every lot change of every Sim. (EA's list of situations holds only roots, so it says nothing about a child; the child still naming its protest does.)
- When: the player cancels the own protest on the way. Nothing is seen; it is hidden work until the game is left.
- Fix: the child gets EA's `CleanUp` and `Dispose`, as `Situation.Exit` gives every leaf. Same fault as `protestexit` (docs/590 B2), which covers a cancelled protest of an NPC. A cancel before the walk begins already ends correctly in EA's code.

## Repros

`protestspawncount-force`, `protestcancelstart-force`, queue `protestprize-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `protestspawncount-force` fills one place, sets EA's prize numbers and runs the place's own next step twice; then it sets the numbers back. A second win is EA's end alarm plus a second call. No protest is held and three days don't pass.
- `protestcancelstart-force` is SIMULATED: EA starts the protest for an NPC, his order is taken out of the queue and EA's own `Run` of it is called from the test. EA refuses a walk the Sim's own task did not ask for, so `Run` goes the way of a failed walk; then the callback for a failed order is called and the test looks for the handler. Nobody walks and the player's click is not used.
