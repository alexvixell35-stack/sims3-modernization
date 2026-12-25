# 12397: households that leave town

Status 2026-12-25: decompiled, built. `emigratemarriage` is not shown in game yet: its test failed twice while it made the test couples (2026-12-25). Code: `mods/ts3fixes/src/EmigrateTown.cs`, both hooks on the story action `EmigrateHousehold`.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `emigratemarriage` | EA bug | `Execute` disposes the household Sim by Sim without `keepPartnerGenealogy`. That divorces a couple in the family tree, though both leave. Their travel records still name each other as partners. | After EA's method the link is put back with EA's own Marry, Engage or Dating. |
| `emigratekin` | beyond EA | `Multiplier` gives a household the played family has a relationship with 0.1 of the weight. A blood relative without a relationship counts as a stranger. | Such a household gets the same factor, once. |

## Rules

- `emigratemarriage`: only couples of the same household, and only when EA cut both sides. A partner who stays in town is cut as in EA (`gonepartner`, docs/12001, hooks the same method for those).
- `emigratekin`: EA's own test `IsBloodRelated` (parents, children, siblings, aunts, uncles, cousins), humans only, stopped at the first hit. It compares each member with each member of the played family, once per call of `Multiplier`. A protected household keeps 0. `Notifications.HasSignificantRelationship` is not changed: other story actions ask it too.

## A spouse who is only a travel record

`FutureDescendantService.ProcessSim` reads `Genealogy.Spouse.SimDescription.SimDescriptionId` without a null test. The link is therefore put back only while both are travel records and neither has a SimDescription in the world.

That is enough at the moment of leaving. It does not cover one of the couple coming back alone later: that Sim then has a spouse who is only a record. `ProcessSim` works only on members of the played household and catches every exception, so nothing breaks, but such a Sim would get no new entry for descendants in the future world while it is in the played family and its spouse is away. EA's own couples have the same gap when one partner is only a record. Read in code, not tested.

Not read: `MidlifeCrisisManager.GetRelationshipValue(spouse)`.

## Other mods

simler90's core replaces `Execute` with the same disposal and tidies only relationships with Sims of other households. Both switches apply with it and without it.

## Save

No type or field of ours is stored. The link is EA's own, between two travel records. EA stores the same for couples on trips. No save and load test was made.

## Tests

`emigratemarriage-force` and `emigratekin-force`, queue `emigrate-1225`. Both are simulated: one command calls EA's method on test houses. Not covered: a couple that comes back, a save and a load, how often relatives leave over weeks.
