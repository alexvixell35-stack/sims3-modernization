# 2974: Four look-ups that the game repeated without need

2026-12-28. Code: `mods/ts3fixes/src/TombSkip.cs`, `HouseholdHere.cs`, `LogicHome.cs`, `HudPace.cs`. Four switches, all on by default.
Test: `relookup_force`, repro `relookup-force`.

All scripts share one thread. EA works these four answers out again each time, although they rarely change. The times are script time
in Icopolis at ultra speed.

| Switch | EA | Now |
|---|---|---|
| `tombskip` | Before each route it looks at all doors and stairs of the lot for undiscovered tomb rooms, 22 ms a second. Each interaction test asks whether the object is in such a room, 24 ms a second. | It asks the lot's own room table first. No undiscovered room: no walk. Else the list of doors is kept while the same rooms are undiscovered. |
| `householdhere` | A Sim that picks a place to go asks for about 110 places whether each member of your household is there or on the way, 6.5 ms a second. | Once per game tick it notes where the members are and where they go. |
| `logichome` | For each new object it asks all script assemblies one after the other for the object's class, 6.5 ms a second. | The assembly that had the class is asked first the next time. |
| `hudpace` | Each change of a need fills the whole panel data of that Sim again, 10 ms a second with 8 Sims. | The Sim on the panel is filled at most 5 times a second, the others once a second. |

## 1. What stays the same

- **Tomb rooms:** a room that your household has just found opens at once, because "undiscovered" is always asked again. Only "this object is
  not in such a room" and "this object is in a tomb room" are remembered, for up to 10 seconds. In build and buy mode nothing is remembered.
- **Household:** the two tests are those of `Lot.IsActorHereOrComingHere` and `RabbitHole.IsActorHereOrComingHere`.
- **New objects:** all script assemblies are loaded before the first object is made, so the answer cannot change.
- **Panel:** each fill reads all needs and the mood as they are, so nothing is lost, only shown up to a fifth of a second later. While the
  game is paused, nothing waits. Moodlets and relationships are not paced.

## 2. Results

Icopolis at ultra speed, on and off in turn (2026-12-23), `tombskip`, `householdhere` and `hudpace` together with two native switches that
are not part of this change: the script part of a pass fell from 18.04 to 16.51 ms, frames of 25 ms or more from 67 to 40 a minute. By
method: `tombskip` 19 to 22 ms a second less, `hudpace` 7.6, `householdhere` 3.9. `logichome` in a later run: 7.0 to 0.6 ms a second.

In game, `relookup_force` (2026-12-28, simler90's core loaded), the same calls of EA's own methods with the switches off, then on:

| | Bridgeport off | on | Icopolis off | on |
|---|---|---|---|---|
| `tombskip` | 126.5 ms | 41.9 ms | 409.8 ms | 116.5 ms |
| `logichome` | 24.0 ms | 2.2 ms | 22.6 ms | 2.0 ms |
| `householdhere` | 1.8 ms | 0.6 ms | 8.8 ms | 1.4 ms |
| `hudpace` | 6.1 ms | 0.2 ms | 5.4 ms | 0.6 ms |

All answers with the switches on were the same as EA's (6106 in Bridgeport, 6176 in Icopolis), and the last change of a need reached the
panel. Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 3. Saves

Nothing is written.
