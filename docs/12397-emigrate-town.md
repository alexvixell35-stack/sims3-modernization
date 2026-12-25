# 12397: households that leave town

Status 2026-12-25: decompiled, built. `emigratekin` is shown in game, off and on (2026-12-25, jobs r44-new01 and r47-big01). `emigratemarriage` is read in the code only. Code: `mods/ts3fixes/src/EmigrateTown.cs`, both hooks on the story action `EmigrateHousehold`.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `emigratemarriage` | EA bug | `Execute` disposes the household Sim by Sim without `keepPartnerGenealogy`. That divorces a couple in the family tree, though both leave. Their travel records still name each other as partners. | After EA's method the link is put back with EA's own Marry, Engage or Dating. |
| `emigratekin` | beyond EA | `Multiplier` gives a household the played family has a relationship with 0.1 of the weight. A blood relative without a relationship counts as a stranger. | Such a household gets the same factor, once. |

## How sure `emigratemarriage` is

Read in the code: `SimDescription.Dispose` calls `ClearPartner`, which sets the partner of the other Sim to null, and that setter calls `Genealogy.Divorce`. Just before, `AddMiniSim` has written the partner into both travel records. So a couple that leaves together is divorced in the tree only.

The off half of the last test (job r48-new02) showed it: both left, and they were no longer a couple in the family tree. It gave no verdict, because its control failed: the pair with one partner staying was still linked, though EA's code cuts it. Why is not known; the test Sims had no home and no Sim in the world. The switch was never on in a test, so the test is no longer run.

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

`emigratekin-force`, queue `emigrate-1225`, simulated: one command calls EA's method on test houses. `emigratemarriage` has no test. Not covered: a couple that comes back, a save and a load, how often relatives leave over weeks.
