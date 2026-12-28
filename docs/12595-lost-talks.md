# 12595. Two talks nobody could use (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2249a). Source `mods/ts3fixes/src/LostTalks.cs`, check in `LostTalksChecks.cs`. No tuning file changes, no hook, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `askrecipe` | on | 120777 lists that hold "Ask for Recipe" |
| `dismissrude` | on | 120778 lists that hold "Dismiss Rudely" |
| | | 120779 errors |

## Cause

A talk (`Action` row) is offered when `SocializingActionAvailability` names it for a mood (`SAA`) or a topic (`TAA`), or when a class of its own is put on Sims. All 1,001 talks were compared with both tables and with every text in the code **[measured]**: 11 are in neither. Four of those have a name in the string tables and are complete:

| Talk | What it does | Now |
|---|---|---|
| Ask for Recipe | `TestAskForRecipe`: another household, both have the Cooking skill, a recipe is left to learn. Accepted: `LearnRecipe` teaches one | `askrecipe` |
| Dismiss Rudely | an insult with the shoo animation; not for Good Sims | `dismissrude` |
| Complain About Darkness ("Fret Over Darkness") | small talk for cowards | left out: "Express Fear of the Dark" is offered |
| Ask to Pose ("Ask to Pose for Photo") | `Photography.Pose` | left out: the camera's own `PushPose` does it |

The rest: `Buy Tutoring` (the shop register has its own), `Mrs Crumplebottom Scold` and three `Solicit Job Singer` rows belong to one role or job and were not looked into; the two `Zombified` rows are done by `Sim.ZombifiedSocials` and have no name.

Both rows say `auto="False" udo="True"`: only the player orders them.

## Fix

At each world load the talk is put into every list that holds its nearest relative, right after it: "Trade Kitchen Secrets" (topic Cooking) for the recipe, "Insult" (moods Impolite, Creepy, Frightening, topic Wedding Canceled) for the rude one. EA's own tests, reactions and animations do the rest. The lists are static game data, read again at every start, and are not saved.

Which recipe is taught stays EA's choice, a random one the learner may learn; #1114 `recipeteach` (off) can limit it to recipes the teacher knows.

## Result (solo-2249a, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| "Ask for Recipe" offered: cook of another household / housemate / on their own | 0 / 0 / 0 | 1 / 0 / 0 |
| recipes learned by EA's callback | not run | 1 |
| "Dismiss Rudely" offered: normal Sim / Good Sim | 0 / 0 | 1 / 0 |
| ordered on a housemate | not run | ran, taken as Insulting |
| lists that hold the recipe / the rude talk | 0 / 0 | 4 / 12 |
| errors | 0 | 0 |

The lists were asked through the game's own `ActionAvailabilityData.Get`. The recipe talk itself was not ordered; its accepted outcome (`LearnRecipe`) was called directly.
