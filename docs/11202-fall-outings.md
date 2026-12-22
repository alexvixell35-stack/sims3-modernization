# 11202. Raking and trick or treat (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FallOutings.cs`, checks in `FallOutingsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, tuning XML]:

- `kTrickOrTreatMaxTravelDistance` 4000: "Max distance to travel between houses.  If the next available house is beyond this distances, the Sims will return home."
- `kTrickOrTreatMaxHousesToVisit` 10: "Max number of houses trick or treaters can visit before going home."

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `rakeon` | on | 99030 / 99031 / 99032 | raking goes on with the next leaves the Sim can reach, until none are left |
| `treatfar` | on | 99033 / 99034 / 99035 | the limit between two trick-or-treat houses is read as the distance it is |
| `treatgroup` | on | 99036 / 99037 / 99038 | a trick-or-treat group sets out although one of them is gone |

99039-99049 are spare.

## rakeon

- Cause: after each spot EA takes the nearest leaves. If they lie where the Sim cannot go, the whole order ends.
- When: One click on "Rake" should clear the garden. With leaves behind a hedge, in a fenced bed or beside the pool the Sim stops there and shakes his head, and the player clicks again.
- Fix: EA's own raking, tile after tile. When the nearest leaves cannot be reached they are left out for this order, and one route plan over the rest finds the nearest ones he can walk to. The order ends when no leaves are left that he can reach, or when the player ends it. No head shaking for leaves he leaves alone. EA's rule stays that he rakes the ground he stands on (same room and level). A route plan takes at most 40 leaf tiles at a time, the nearest first; this is our own number, there is no EA value for it.

## treatfar

- Cause: EA compares the squared distance to the next house with the limit, so 4000 becomes about 63 m.
- When: One order for trick or treat ends after the own street, although EA allows ten houses.
- Fix: EA's choice comes first. Only when it finds no house, the nearest house within 4000 as a distance is taken, by all of EA's other conditions. The other limits stay: ten houses, the curfew for children and teens, houses already visited. The evening gets longer: that is what the number says.

## treatgroup

- Cause: the group sets out when the number of those who are ready equals the number of the group. When a Sim who was ready is taken away, the group gets smaller but the count does not, and it never fits again.
- When: Rare: a child of the group is removed (a mod, a move, story progression) while the others change or wait at the mailbox. The group stands there until it is reset.
- Fix: who is taken away also leaves the count of those who are ready. If he was the last one missing, the last of the others reports once more, and EA's own step to the next stage runs.

## Overlap

- `rakeroom` (#1579) chooses the first leaves for a Sim who rakes by own choice; `rakeon` takes over after the first spot, also for a player's order. Different methods, any order works.
- `rakeskip` (#1030, off by default) wraps the whole order. `rakedeadpos` makes EA's search for the nearest leaves cheaper; `rakeon` still uses that search until something cannot be reached.
- `trickortreatalarm` (docs/571) and `trickoreggs` work on other steps of trick or treat.
- docs/data/mod-method-diff.csv: simler90's core mod changes none of these methods. Its players see the same.

## Looked at and left alone

- Townie groups have no limit in EA's code and keep that.
- The first spot of a player's order: if he clicks leaves the Sim cannot reach, EA says no as today.
- Soccer odds "one step too high": the comment says the first value is for a difference of 1, but the shipped list has eleven values, from 0.5 to 1. That fits a difference of 0 to 10, and 0.5 is what EA uses for equal skill. The code is right, the comment is not. Nothing to repair.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
