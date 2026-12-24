# 11501. Townies at night: groups go home, clubs keep guests (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NightTown.cs`, checks in `NightTownChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values this rests on:

| Value | Shipped | EA's comment |
|---|---|---|
| `kTypicalNumHoursToSleep` | 8 | "Number of hours before wakeuptime at which Sims will start to consider it time to go to bed" |
| `kDefaultWakeupTime` | 6 | the wake-up hour of a Sim without a career |
| `GoHomeWhenItsLate`, Intensity | 3000 | bars and clubs pull with 40-60 |
| `GoHomeToFillQuota`, Intensity | 2 | the whole rest of the score to go home |
| Venues, dance club | 4 guests at midnight, 15 with the player there; MinLength 2, MaxLength 5 | |
| `kMinEnergyBeforeLeavingGroup` | -50 | "Min Energy level before sim leaves group" |
| `kNumHoursBeforeWorkToLeaveGroup` | 4 | |
| `kChanceNPCImmediatelyGoesHomeAfterVenueCloses` | 50 | the other half is only sent into the yard |

More counters, which part acted: 102016 group ended after EA's visit length, 102017 at a closed venue, 102018 members apart, 102019 everybody at
home; 102020 guest stays, 102021 push home added for a Sim without a home lot, 102022 push taken off a homeless vampire, 102023 visit not offered at bed time.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `npcgrouphome` | on | 102010 / 102011 / 102012 | a group of townies ends when its visit is over (EA's visit length for the place, closing time, members on different lots, everybody at home), so each can go home |
| `nightlifestay` | on | 102013 / 102014 / 102015 | from bed time on an open bar or club keeps the guests EA's table wants there at that hour; the others go home, with or without a home lot, and nobody is called out for a visit he would leave at once |

102016-102029 are spare.

## npcgrouphome

- Cause: a group of townies never goes home. While Sims are in a group none of them may choose a place, home included, and nothing ends the group but a shift within 4 hours, Energy at -50, a bad mood or a quarrel; in bars EA holds the guests' Energy at 80, so tiredness never comes.
- When: Every visit of a family or couple (80% of the visits by Sims with company): Sim.IsSimInSituationWhichRulesOutMetaAutonomy, GroupingSituation.ValidateGroupCallback.
- Fix: in EA's own check of every group (each 15 sim-minutes), for a group without a played Sim. It ends when the members stand on different lots, when everybody is at home, when the venue is closed, or when the visit has lasted as long as EA's table says for this place. The length is drawn once per visit as `RabbitHole.GetNumHoursToWait` does it for buildings; the table has the two columns for lots, too, but nothing read them. Never while a member is on his way. The group ends with EA's `Exit`; nobody is moved, and no walk or action is cut. After a load a visit is counted from the load on.

## nightlifestay

- Cause: two of EA's night rules work against each other: from 22:00 the bars and clubs ask for the most guests of the day, and from 22:00 every townie without a night shift gets a push of 3000 to go home, also before a day off. A guest comes in, does nothing and leaves again.
- When: Every evening. Readers of IsTimeForBed: GoHome.CalculateScore, GoToVirtualHomeMeta.CalculateScore, Lot.MakeSimDoSomethingAfterArrivingAtVenue, Autonomy.ConsiderSleepingEvenWhenNotSleepy.
- Fix: three hooks, one rule.
  - `Sim.IsTimeForBed` answers no for a townie in an open venue that closes after midnight, if no shift or school begins after this night and EA would call him there now if he were not there yet. That is EA's own test for calling somebody (`ScoreMetaObject` with the same count and the same number), so nobody is kept whom EA would not call; a family or couple that came as a group can still make it more, as before. Who is already going home does not count, so guests leave one by one as the number falls. At a party he stays, too. All four readers of that property agree then, also the first action after the arrival.
  - `GoToVirtualHomeMeta.CalculateScore`: a Sim without a home lot gets the same push home at bed time everywhere else. The body that is installed is not guessed: off screen the rest of the score is at most 2, so a score of 3000 or more already has the push, and nothing is added twice. With free will on the lot a Sim whose score is that high goes home anyway.
  - `Lot.HowMuchItWantsSimToCome`: at bed time a place he would have to leave at once does not call him. A lot with a show today or an opportunity keeps EA's answer.
  - Children and teens stay with EA's rule. A grown vampire is never kept in and never gets a push from us: the night is his day. While `vampbedtime` is on he has a bed time of his own by day, and the score is left alone. Sims at work, in a service job or at a party are left alone.

## Overlap

- #1543 `vhomebedtime`: replaced, do not merge both. Its two last commits (open bars, clubs and parties; vampires) are taken over here.
- simler90's core mod turns EA's test in `GoToVirtualHomeMeta` around. Both cases are covered, see above. It leaves the other methods as EA has them (`StartGroupingSituation` has one more null test).
- #1788 `selfemployedbedtime` lets a self-employed Sim have no bed time in an open bar. Then this rule is not asked, and he stays as he does in EA's game. Any order.
- `vampbedtime` (fix/vampday1222) is asked by name; while it is on, vampires are left out of the score rule. Any order.
- `clubchoice` (fix/clubnights1222) keeps townies from clubs that would refuse them, in `SharedVisitTests`. No shared hook; the two help each other.
- `nearvenue` (main) hooks `Lot.HowMuchItWantsSimToCome`, too; the hooks stack, and 0 stays 0.

## Looked at and left alone

- An unwatched Sim alone in a bar still looks for another place every few minutes, by day as at night: the lot he is on never scores for him. That is EA's design; `npcgrouphome` gives groups a real visit, and in the bar the player is in guests act by free will and stay.
- Rabbit holes at bed time: they have their own score and visit length.
- Failed trips to a building (docs/590), welcome wagon (docs/964): known, separate.
- The pull of 3000 itself: a tuning value.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Evening soak

`npcgrouphome-force` in r40-big01 (2026-12-24): off arm BROKEN. With the switch on the group did not end in the test's own call (fixed 0), but at EA's next check a moment later (fixed 1). Likely a Sim still had an action whose target is on the lot he was moved from, which counts as on his way. The repro now lays both action queues aside for the one call and says whether the group ended. In r41-big01 (2026-12-24) the off arm was BROKEN, and the on arm stopped with "no bar or club that is closed now": the place of the off arm had opened. For the one call the test now moves the opening hours of the place one hour ahead, so it runs at any hour. Not run in this form yet.

Queue `town-evening-1222`, repros `town-evening-before` and `town-evening-after`: Bridgeport, 18:00 to 04:00, the player's Sim in the club that
wants the most guests. Agent step `town_evening` looks every 10 sim-minutes and writes one line per venue and hour, and one for the town:

`town evening (after) Saturday hour 23: all: guests, (max), staff, played, wanted, idle, lost groups, at closed doors, arrivals, short visits`

Idle = nothing to do in two looks in a row on the same spot. Lost group = the venue is closed, the members are apart, or they are there longer than
the longest visit in EA's table. The step only looks; it moves the player's Sim once and keeps his needs up.
