# 8901. Small Seasons fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WinterGames.cs`, checks in `WinterGamesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `onlinedatekept` | on | 76060 / 76061 / 76062 | accepted online dates, and the chat when the two first meet, survive a load |
| `snowtargetwait` | on | 76063 / 76064 / 76065 | "target this player" with a Sim who has no place in the ring no longer stops the snowball fight |
| `snowangelorder` | on | 76066 / 76067 / 76068 | a cancelled order to destroy a snow angel leaves the angel alone |
| `couplespinboth` | on | 76069 / 76070 / 76071 | both Sims of a couple spin get skill, fun and social, not only the one who asked |

76072-76099 are spare.

## onlinedatekept

- Cause: the listener that starts the "Online Dating Chat" is not saved. At a load EA adds it again in the method that checks the inbox, not in the one that checks the dates: with an inbox never opened there is no listener, with one that was opened and is empty the list of dates is deleted, and with mail there is one also without a date.
- When: A Sim accepts a date, the player saves and loads, the other Sim comes over: the chat that shows whether the profile was honest does not start. After an empty inbox the game has also forgotten that they met online.
- Fix: The list of dates is noted before EA's repair at load. Afterwards EA's own check of that list decides what stays, and one listener is added if a date is left. A listener without a date is taken off. EA's listener also reads the lot of the owner without asking whether he is in town; that error took the listener away for good, so such a call now ends at once.

## snowtargetwait

- Cause: each minute the fight looks up the place of the targeted Sim and uses it as an index, also when he has none (-1). The game removes a repeating alarm that ends with an error, and the fight never starts it again.
- When: The player targets a Sim who still waits to join, or whose turn ended another way than by quitting. From then on nobody throws; the arena stays dead until a reset.
- Fix: For a minute in which the target has no place, the fight runs as if nobody was targeted, so the others go on. The player's order is put back right after and works as soon as the Sim has a place. It ends only when he is no longer on his way into this fight, as when a player quits.

## snowangelorder

- Cause: the game runs the cleanup of every order that leaves the queue, also of one that never began, and this one melts the angel into a puddle, or in deep snow starts its melting.
- When: Queue "Destroy", cancel it: the angel turns into a puddle. The same when the Sim cannot reach it, or somebody else was faster.
- Fix: When the order never got to the angel, only the class above cleans up. An order that began works as before.

## couplespinboth

- Cause: only the Sim who leads the spin runs the loop that gives skating skill, fun and social. The partner only waits for its end, while the friendship and the event go to both.
- When: Two Sims spin together, one of them learns and has fun. While he skates alone the partner would gain too.
- Fix: After EA's step EA's own method for the gains also runs for the partner, with the same shipped values.

## Overlap

- simler90's core mod changes none of these methods (its code was compared with EA's for each class).
- `snowangelorder` is the same shape as fix/queuedcleanup1222 (docs/8303), which has other classes. No shared method.
- `DatingProfile.cs` (phantom profiles), `snowfightjoinwait`, `skateloop`, `rinkexit`, `skateoccult` swap other methods. `lookatsback` (docs/8900) brings the look-ats back after freezing solid.

## Looked at and left alone

- "Each accepted date adds one more listener" was reported: the listener is added only with the first date. Not a bug.
- An egg picked up after the hunt is over: the end of the hunt destroys its eggs, and the method keeps the controller it had at its start. Only an egg placed with a debug cheat could meet it.
- A tan on a vampire, genie, alien or werewolf that disappears when it is finished: it cannot be told from the code what EA wanted to show.
- Outerwear: read with docs/596, whose two switches cover the loop and the lost outfit. Nothing new.
- A skater who wants to spin and finds no free place tries again at each step; the place becomes free when the others are done.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
