# 12616. Looking at stones and flowers (2026-12-30)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ViewSmall.cs`, checks in `ViewSmallChecks.cs`. No tuning file changes, nothing new in a save.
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

Stones that a test lays down by script (`RockGemMetalBase.Make`, `SetPosition`, `AddToWorld`) can be looked at with EA's ray [verified, game run, solo-2295d]. The 15 in the table are the town's own. What makes the two differ is not known, so the forced test goes by the town's wildflowers and only reports the laid stones.

In a week-long run every unseen townsperson who chose to look at a wildflower gave up (14 of 14) [verified, game log].

## The fix

A plan that ended without a goal or without a path is made once more without the ray. On a lot the second plan is limited to the object's own room, so nobody looks at a painting through a wall. EA does the same in `InventingSkill`'s detonate route: with the ray first, then without it. A plan that succeeded stays as it is.

`PhotographableUtil.GetRouteForTakePhoto` has the same rule and gets the same second plan. Whether it fails for anything in play was not measured.

`viewlenient` (docs/686 section 16) already hides the route-fail balloon for things that are looked at; it works after the failed plan and does not give the Sim a place beside the object.
