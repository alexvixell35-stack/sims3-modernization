# 12627. A teen's birthday drops the pet as best friend (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2331c). Source `mods/ts3fixes/src/TeenBff.cs`, check in `TeenBffChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters (would / kept / errors) |
|---|---|---|
| `teenbff` | on | 121080-121082 |

## What happens

Best Friends Forever is a friendship of teens. When a teen becomes a young adult, `AgeUp.RunNonPersistable` ends it: it takes the first relationship with the `BFF` bit, removes the bit and stops.

Pets came later and use the same bit for the person they belong to most. So a teen with a pet can lose the pet instead, without a message; a best friend among the people then stays. A teen who has only the pet loses that.

`LongTermRelationship.FindAndRemoveBFF` in the same game keeps pets and people apart, so this place was most likely forgotten.

## The fix

`RemoveInteractionBit` is hooked for one case: the bit is `BFF`, the relationship is between a pet and a teen, and the teen is in the birthday interaction. The pet stays, and the best friend among the people is dropped instead, as the game means it.

Reached by teens who have their birthday as an animation: the played household. Townies out of view grow up without it and are not affected.

Lost pet friendships in existing saves do not come back by themselves; the player can ask the pet again.

## Result (2026-12-31, run solo-2331c)

Appaloosa Plains, simler90's core in the game, a teen with a pet and a person as best friends, birthday to young adult forced, switch off then on in one load, errors 0.

| After the birthday | Off | On |
|---|---|---|
| Pet still best friend | no | yes |
| Person still best friend | yes | no |

Two earlier runs could not set up the case and gave no result.
