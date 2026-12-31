# 12616. Looking at stones and flowers (2026-12-30)

Status: built from code; the before/after test did not pass (see Result), so not proven in game. Source `mods/ts3fixes/src/ViewSmall.cs`, checks in `ViewSmallChecks.cs`. No tuning file changes, nothing new in a save.
Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `viewsmall` | on | 120976 would, 120977 done, 120978 errors, 120979 no way there either |

## What happens in EA's code

`ViewObjects.CreateRouteToObject` plans a ring round the object and sets `ForcePhysicsBasedRaycast`: a place counts only when a ray from eye height (1.6 m) hits the object [verified, decompiled]. Stones, gems, metals, wildflowers and small animals are viewable (`IViewable`) and can be chosen by a Sim on its own.

Measured in Sunset Valley with a Sim put a few metres from 85 outdoor objects [verified, game run]:

| Object | Tried | A place with EA's ray | A place without it |
|---|---|---|---|
| Wildflower | 25 | 0 | 25 |
| Rock, metal, gem | 15 | 0 | 15 |
| Small birds, snakes, rodents, lizards | 14 | 0 | 13 |
| Statues, fountains, vases, plants and other decorations | 31 | 31 | 31 |

Aiming 0.4 m higher, standing 1.5 m further away, or both changed nothing. So the ray does not fail because of the ground or the distance. It never hits these objects at all. Why is not known; a missing collision shape would explain it [inferred].

A Sim who already stands within the viewing distance and can see the object only turns to face it (`CanSeeObject`, then `PlanRouteTurnToFace`), without a route and without the ray [verified, decompiled]. The first forced tests (solo-2295d, solo-2295e) put the Sim 4 m away, inside that distance, so their results depended on which way the Sim faced. The test now starts beyond it. The distance of the camera changes nothing: 6 of 6 wildflowers and small animals had no place at 10 to 800 m, 26 of 26 decorations had one [verified, game run, ar-vc1].

In a week-long run every unseen townsperson who chose to look at a wildflower gave up (14 of 14) [verified, game log].

## The fix

A plan that ended without a goal or without a path is made once more without the ray. On a lot the second plan is limited to the object's own room, so nobody looks at a painting through a wall. EA does the same in `InventingSkill`'s detonate route: with the ray first, then without it. A plan that succeeded stays as it is.

`PhotographableUtil.GetRouteForTakePhoto` has the same rule and gets the same second plan. Whether it fails for anything in play was not measured.

`viewlenient` (docs/686 section 16) already hides the route-fail balloon for things that are looked at; it works after the failed plan and does not give the Sim a place beside the object.

## Result (2026-12-31, run solo-2295g)

Switch off, Sunset Valley: a viewing spot was found for 0 of 4 wildflowers, 3 of 4 stones and gems, 4 of 4 statues and fountains. Wildflowers show the fault. Stones laid out by the test mostly do not, unlike the stones counted in the town before. The cause of that difference is not known. The test wanted both kinds to fail, so it ended there and the switch-on part was not reached. No further repair of the test is planned.
