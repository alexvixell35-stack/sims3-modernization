# 12656. A talk that moves to a free spot mixes up the places (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2365b). Sources `mods/ts3fixes/src/GroupPlace.cs`, `GroupPlaceChecks.cs`. No tuning file changes, nothing new in a save.
A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `groupcentre` | on | 121340-121346: places handed out in the wrong order (off) / in the right order (on) / unused, always 0 / first placements / of them without room / second placements / of them with room |

The first two count the order of the list. They don't prove that every place was the right one, see "Not covered".

## What happens

A Sim joins a talk. `SocialInteraction.SetupGroupSocial` asks for a circle of places for everybody (`CalcSocialPlacement(null)`). When there is no room, the Sim who was spoken to walks to a free spot and the circle is placed again round the spot he walked to (`CalcSocialPlacement(simB)`). Everybody then steps onto that circle, he too: by the numbers in the code his own place is about half a metre from where he stands.

For that second circle `SocialGroupInteractionSituation.CalculateGroupPlacementInteractions` sends the Sims to the engine in the order "that Sim, then the others", but gives answer number i to Sim number i of the talk's own order. Unless he is the first member of the talk, he and the members before him get each other's places, and they cross over on the way. Sims after him are right.

The first circle is sent and read in the same order, so it is right in the script.

## The fix

Before EA's own code runs, the Sim the circle is built round is moved to the front of the list. The list is a copy EA makes for this one call, the order of the talk itself stays. If he isn't in the list any more, nothing is changed: EA then finds the numbers don't match and gives up, as before. He still takes the short step onto the circle; what goes away is the crossing over.

`PlaceGroupSocial` has two callers. The other one, `SocialJigOnePerson`, places two Sims and reads them in the order it sent them.

## How common is it

Unknown, so the hook counts: every first placement for a newcomer, those without room, the second ones and those with room. `Ts3Fixes.Fixes.GroupCentreCheck("common")` prints them. The counters run with the switch off too, and `groupcentre-force` sets them to 0.

## Not covered: the engine's own second try

The engine has the same kind of mix-up inside one call (0x827430, three or more Sims). It fills the circle with the first list, then the second. When it finds no room it fills the circle again with the second list first and searches once more, and the answers are copied out by number only. After such a second try the places belong to the lists in reverse.

The script can't tell when that has happened. The answer has places and directions, no Sims. Asking again with the lists swapped doesn't settle it: both answers are equal when only the first order finds room and also when only the second does. Guessing from the distances would sometimes swap places that were right. It needs a fix in the engine code, where the circle still knows its Sims (call at 0x764C8D).

It can happen in both placements, so the upper bound is all placements that find room: (121343 - 121344) + 121346.

In one case EA's second try makes the result worse with this switch on. Take a talk of A and B, C joins, and the circle is built round B. The order B, A, C finds no room, the second try A, C, B does. Without the switch A gets his own place by luck, and B and C get each other's. With the switch all three get a wrong place. In a bigger talk the same goes for every member before B. The script can't see this case, and 121341 counts it like the others. The fix in the engine code should follow this one.

## Test

`groupcentre-force`: three Sims made for the test by the entrance of the home lot, taken away again afterwards. The check asks the engine for the circle round B, twice, and goes on only when both answers are the same and the places are apart. Then it makes a talk of A and B with C joining and calls EA's `CalcSocialPlacement(B)`. It reads which numbered place each Sim got: B should get 0, A 1 and C 2. The first placement and the order of the talk are read too. Nobody walks, and the talk is closed in the same step.

## Result (2026-12-31, run solo-2365b)

Sunset Valley, simler90's core installed. Passed, no errors counted. An earlier run (solo-2365a) did not test anything: only two Sims of the family were free.

| Who, when a third Sim joins a talk of two | Place meant for them | Off | On |
|---|---|---|---|
| The Sim spoken to (the circle is built round them) | 0 | 1 | 0 |
| The other one in the talk | 1 | 0 | 1 |
| The newcomer | 2 | 2 | 2 |

The order of the talk itself stays as it was in both runs. The test calls the game's own placement with three Sims made for it; nobody walked. Not seen in a natural run.
