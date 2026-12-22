# 12202. School: field trips that never end and the failing grade warning (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SchoolTrips.cs`, checks in `SchoolTripsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The ways out of a trip** (`FieldTripSituation`): `LeaveSituation` counts who has come out of the place, and `Exit` is called when that number equals the number of pupils and the adult is gone. Other ends are only: the adult is deleted, no adult is found, the place is gone. `OnParticipantDeleted` takes a deleted pupil off one list and not off the other. The situation is written into the save.

**Why the trip role is not taken off when a pupil leaves:** `CarpoolManager` reads it when the bus stands there, and `SimsGoingHome` takes the riders from the pupils' list. The trip therefore stays open while the bus home can still come: EA gives that bus one hour.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fieldtripend` | on | 109060 / 109061 / 109062 | a field trip that is still open an hour after school is ended, and its townies go home |
| `failwarnparent` | on | 109063 / 109064 / 109065 | the failing grade warning leaves out a parent who is not in this world |

109066-109089 are spare.

## fieldtripend

- Cause: a trip ends only when the adult and every pupil have been inside the place and have come out again. There is no time limit. A pupil who misses the bus, whose visit is cancelled, or who is deleted after his visit keeps the count from ever being right.
- When: The child is "on a field trip" for good, also in the save: the school panel says so whenever he is at school, detention is skipped, and EA's school action does not send a townie child home. The adult can wait for ever for a bus that has gone.
- Fix: one minute after a load and then once an hour, trips that are still open are looked at. A trip is over from one hour after school (EA's own time for the bus home) until the next school start; trips begin in school hours only. While anybody is still inside the place or getting on a bus, the trip is left alone until the next look. Then EA's own `Exit` runs, which takes the trip off everybody. Before that a visit that waits in a queue is removed, since it reads the trip without a test. The adult stops waiting for the bus, and townies who still stand at the school or at the place go home, as after a normal trip. A child who is still in class or at an activity is left to EA's school action. The player's Sims get no order. A child who is stuck in a save is freed in the same way.

## failwarnparent

- Cause: the warning asks each parent for the Sim in town without a test for his description. A parent who has moved to another world has none.
- When: The first F of a player's child whose parent lives in another world. The warning never comes, and the rest of the day's end is lost each school day while the grade is F: the marks "day off", "day skipped" and "was on a field trip" stay as they are, the hours until school are not counted anew, the day's career events are not cleared.
- Fix: when EA's own conditions for the warning hold and a parent has no description, the warning is given here: the talk topic for the parents who are in town, the message, the mark "warned". Then EA's method runs, sees the mark, and does the rest. In every other case EA's method runs alone.

## Overlap

- `schoolwarnreset` (#1121) hooks the same method and clears the mark after EA's body when the grade is better again; `clubdayoff` (branch fix/schooldaysoff1222) and the snow day fix on main read a flag there. All of them call the method they found, so they stack in any order: the warning is always given before EA's body.
- `fieldtripadult` (main) hooks four other methods of the trip (adult search, deleted Sims, bus home). This branch hooks no method of the trip.
- `ComboRabbitHole` (main) hooks the creation of a trip only.
- simler90's core mod changes none of these methods.

## Looked at and left alone

- A trip that begins late still gets its full visit; nothing is shortened.
- The honor roll message is the other half of the same `if` in EA's method. It cannot come together with the warning on a day at school: a day below grade A sets the count of A days to 0.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
