# 2089: a reset that empties the school, a toddler on a fire escape, a moodlet that stays

Three new switches, all default on, and two that were off and are on now. Files `ResetSpread.cs`, `CandidateLoops.cs`, `SpotEdgeMemo.cs`.

A player's log and pictures (another person's PC): a child did homework instead of going to school, a toddler sat on the lowest platform of a fire escape, and a Sim kept the "love is in the air" moodlet of an incense holder far away from home. The first two are EA bugs, the third is ours.

| Switch | What happens | Now |
|---|---|---|
| `holeresetone` | A Sim inside a rabbit hole has the building as the container of its posture. `Sim.DoReset` resets that container, and `RabbitHole.DoReset` resets every Sim in it. A household was split at 10:07 on a school day (`GameEntryMovingModel` resets each moved Sim): the log shows twelve pupils of three families reset in the same tick, each with homework, all sent home. The same happens when a mod resets one worker. | Only the Sims that are being reset leave the building's lists. EA's body still runs when the building itself is reset, when nobody else is inside, and while a door is open or a reset Sim holds an entrance. |
| `workafterreset` | EA sends a Sim to school or work once, at the start of the day. A Sim that is reset there stays away for the rest of the day. | Five Sim minutes after the reset EA's own `RegularWorkDayGoToWorkHandle` runs again for the Sims whose shift lasts another hour or more. Its rules stay (autonomy level, party hosts, one order at a time). |
| `safespotcap` (docs/141 §7.1; was off) | Every reset looks for a safe spot near the front door with one full route plan per cell and no limit. At that school no cell passed: 552 plans of 0.19 to 0.39 s, the game stood still for 215 s. | At most 6 plans per search, EA's own limit for a vacation start. New: one plan on a lot where the limit was reached within the last Sim hour. |
| `laddertoddler` | A reset keeps a Sim where it is, or puts it nearby, when `Sim.IsPointInLotSafelyRoutable` finds a way off the lot. EA plans that way as an adult for every age. A platform of a fire escape passes, because an adult climbs down its ladder. A toddler has no way over a ladder (measured below), so it stays there. | For babies and toddlers a place is not safe when the way off the lot goes over a ladder. One who already sits at a ladder and cannot leave is put in a safe place after the load. |
| `unseenbroadcast` (docs/144; was off, one in 16) | Our `broadcast` throttle lets a far reaction broadcaster pulse one time in four, counted over all broadcasters together. When their number and order stay the same, the same ones are skipped every time. The pulse is what takes the moodlet from a Sim who has left, so the moodlet stayed as long as nobody was at home. | On, with one in four: each far broadcaster has its own count. |

Not proven from the log: whether the child was at home before the split, and that the incense was one of the skipped broadcasters.

## Test

Repro `resetspread-check` (one game load, each switch off and on), 2026-12-26, simler90's core mod loaded:

| Switch | Off | On |
|---|---|---|
| `holeresetone`: three workers in an empty building, one is reset | the other two are out as well: BROKEN | both still inside: FIXED |
| `workafterreset`: an adult with 6 hours of the shift left is reset at work | not on the way back: BROKEN | on the way back: FIXED |
| `unseenbroadcast`: four far broadcasters, 64 rounds | pulses 0, 0, 64, 0: BROKEN | 16, 16, 16, 16: FIXED |
| `laddertoddler` (Isla Paradiso): a spot that an adult leaves over a ladder and a toddler cannot leave | safe for a toddler: BROKEN | not safe for a toddler: FIXED |
| `safespotcap`: 24 searches on 12 rabbit hole lots, Bridgeport | 24 spots found, 6552 ms, worst 3878 ms | 24 spots found, 1034 ms, worst 237 ms |
| the same, Isla Paradiso | 24 spots found, 862 ms, worst 142 ms | 24 spots found, 902 ms, worst 153 ms |

A toddler that was put on the ladder spot was taken to a safe place by the pass that runs after a load (Isla Paradiso: 1 moved, its place is safe afterwards).

School goes through the same code as work; it was tested with an adult at work, not with a child at school.
