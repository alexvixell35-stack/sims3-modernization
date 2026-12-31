# 12620. First Romance (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2319a). Source `mods/ts3fixes/src/FirstRomance.cs`, checks in `FirstRomanceChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / kept / errors) |
|---|---|---|
| `firstromance` | on | 121010-121012 |

## What happens

`LongTermRelationship.ChangeState` runs whenever two Sims reach another relationship level, and calls `RomanceAndMarriageRelatedLtrUpdates`. If the new level is not romantic, that function takes the First Romance moodlet (+40 mood, 48 hours) from both Sims. It does not ask whether these two had a romance.

So a teen in love who gets to know a classmate, or whose friendship fades, loses the moodlet. `SimDescription.SetFirstRomance` gives it once per life, so it does not come back. While it lasts, flirting with the partner also counts double (`Conversation`), which is lost with it.

A break-up has its own clean-up, `SocialCallback.BreakUpCleanUp`, which takes the moodlet too.

## The fix

When the two Sims whose level changes never had a romance with each other, the moodlet stays. The mark for that is `Relationship.RomanceVisibilityState`, which the game makes at the first romance of a pair and keeps.

When a pair with a romance falls back to a level without one, the moodlet goes, as before.

## Result (2026-12-31, run solo-2319a)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error of the fix.

| | Off | On |
|---|---|---|
| A Sim with First Romance makes a new friend | the moodlet is gone | it stays |
| The romance itself ends | the moodlet is gone | the moodlet is gone |

Real: EA's relationship change and moodlets. Simulated: the moodlet is given and the relationship levels are set by the test. Not tested: that the moodlet runs its full two days.
