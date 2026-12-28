# 12594. Mock somebody's degree (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2243e). Source `mods/ts3fixes/src/MockDegree.cs`, check in `MockDegreeChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `mockdegree` | on | 120767 would / 120768 Sims / 120769 offers / 120770 errors |

## Cause

University Life has three talks about a degree: `BragAboutDegree`, `ComplimentDegree` and `MakeFunOfDegree`. `Sim.AddInteractions` adds the first two and leaves out the third. Everything else of it is there: the class with its tests (the degree must be known, both Sims free to talk), the name "Mock {0.String} Degree", the row "Make Fun Of Degree" in the table of socials (teen to elder, townspeople may use it on their own, Good Sims do not, Inappropriate Sims are drawn to it) and the balloon.

One text is missing: the row calls the other Sim's side `BeMadeFunOf`, which is in no string table. "Be Mocked" is, and takes its place in memory.

How it is taken is EA's rule: the row has one condition for a friendly outcome, `Trait y="~Good,~Friendly"` (`~` = must not have, `SocialRuleLHS.cs:123`). So most Sims laugh along and liking rises a little; a Good or Friendly Sim is insulted and it falls. The reactions "Insulting" and "Steamed" add the insulted moodlet.

## Fix

`MakeFunOfDegree.Singleton` is added to each Sim right after EA's own list, when University Life is installed. With the switch off its offers are taken out of the list again.

## Result (Bridgeport, simler90's core)

| solo-2243e | off | on |
|---|---|---|
| offered while the degree is unknown / known | 0 / 0 | 0 / 1, "Mock Technology Degree" |
| the mocked Sim shows | - | "Be Mocked" |
| ordered on a Good Sim | - | taken as Insulting, liking 25 to 20 |
| then on the same Sim without the trait | - | taken as Friendly, liking 20 to 19 |
| errors | 0 | 0 |

In solo-2243b, on a Sim who had not been insulted before, a friendly outcome raised liking from 62 to 64. Three runs in between failed because of the check, not the fix: `AddHiddenElement` refuses a normal trait, and the active household was not the one the test had made. The check now sets the trait itself. Townspeople using the talk on their own was not watched.
