# 2282: Uninvited Sims walk into a private home for a karaoke machine or a snack (`strangerindoors`)

Status: proven in game (forced, Bridgeport and Sunset Valley, 2026-12-30), default on. ts3fixes `StrangerIndoors.cs`, tuning
`kStrangerIndoors`.

## What the player sees

A player bought a karaoke machine for a home in Egypt. From then on Sims whom nobody had invited walked in, sang, and chatted with the
family.
The same happens with a bowling lane, an arcade or casino table, a mechanical bull or a jukebox, and with food and naps: the snack bowl,
the chocolate fountain, the grills and ovens of the store, soda and candy, the rocking chair.

## Cause [verified, shipped XML and decompiled]

Three things of EA's come together:

- A Sim on the street takes the nearest home it knows within 100 m as its own surroundings and looks at every object there
  (`Autonomy.FindClosestLotForLocalAutonomy`, `kDistanceThresholdForClosestLot`). It knows the homes of everybody it has met.
- The tuning rows of these actions name the finer rules: strangers only outdoors, anybody on public lots, guests who were greeted. They also
  have `AllowOnAllLots`. `Autonomy.CheckAvailabilityOnLot` tests that flag first, so the finer rules never count. Comparable objects (darts,
  foosball, guitar, computer games) do not have the flag, nor do "Watch" and "Dance" at the karaoke machine itself.
- A Sim who stands indoors on a lot may use everything there, and that includes talking to the family.

## Fix

The rows that have both the rule for greeted guests and `AllowOnAllLots`, and that promise Fun, food, sleep, a skill or a trait's wish (10
or more), get a scoring function after a world has loaded. EA asks it for free will only. It gives 0 for a stranger and an object in a
room of a private home, which takes the action out of the choice.

Unchanged:

- orders of the player;
- objects outdoors: EA lets neighbours use the hoop or the karaoke machine in the garden, and it still does;
- greeted guests, the household, owners of the lot, service Sims, and Sims who are indoors already;
- public lots, base camps, dormitories and the public rooms of apartment houses;
- care for babies, fires, graves, repairs, roles, phones and computers.

No method of EA's is hooked, and other rows cost nothing. Nothing is written into the save. Two rows (arcade table) have a scoring
function of
EA's own, which is asked for everybody else.

## Measured

`strangerindoors-force` puts a karaoke machine into a room that is open to strangers and asks EA's own score of "Sing Alone" for a Sim of
the
town with a low Fun motive. 0 means that the Sim never picks it.

| score of "Sing Alone" and of the snack | off | on |
|---|---|---|
| stranger, machine indoors | 17.2 / 37.0 | 0 / 0 |
| the same Sim, greeted | 17.2 / 37.0 | 18.3 / 37.1 |
| stranger, machine in the garden | 1.7 / 36.7 | 1.8 / 36.8 |
| "Have Some Snack", stranger, bowl indoors | 3.6 / 15.1 | 0 / 0 |
| the same Sim, greeted | 3.6 / 15.1 | 3.7 / 15.1 |

First number Bridgeport, second Sunset Valley, each in the played home. The Sims asked are different ones in each run, so only 0 or not 0
counts. With the packs and mods of the test game 309 rows are changed.

## For players without the fix

Lock the front door for everybody but the household: EA leaves out rooms that a Sim may not enter.
