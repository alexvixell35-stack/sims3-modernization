# 12641. An honest online dating profile counts as a lie (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2345a). Source `mods/ts3fixes/src/DatingHonest.cs`, check in `DatingHonestChecks.cs`. No tuning file changes, nothing new in a save.
Bug of the game. Mutation run: skipped.

| Switch | Default | Counters (honest Sims called liars about traits / cleared / errors) |
|---|---|---|
| `datinghonest` | on | 121164-121166 (121167-121169 spare) |

## What happens

After an online date, a chat decides whether the Sim is turned down for lying (`OnlineDatingManager.TestChatSuccess`). Each wrong thing in the profile gives points: body 3, traits 2, food, music and colour 1 each. 4 points are a rejection (shipped tuning).

`OnlineDatingProfile.SetDefaults` fills the profile without hidden traits. `IsLyingAboutTraits` then compares it with all traits of the Sim, so one hidden trait is always "a lie about traits".

Reward traits do the same in two cases. They are filled in, but the traits window of the profile editor knows only visible traits and drops them as soon as it is opened. And a reward bought after the profile was made is not in it.

## How often

The 2 points alone never turn anybody down. They do together with a changed body (3 + 2), or with two of food, music and colour (2 + 2). The Sim may have changed the body only after making the profile: the profile is a copy and is not renewed.

Who has hidden traits (from the game's code): vampires, fairies, genies, mermaids, unicorns, werewolves, PlantSims, mummies, simbots, Plumbots, imaginary friends made real, time travellers; Sims with some career ranks (law enforcement, military, criminal, rock music); police, firefighters, maids, burglars, pizza delivery; influence with a social group at university; genie wishes such as beauty or long life. An ordinary Sim with none of these and no reward traits is not touched. Only the Sim's own profile is checked, not the ones of the people in the list.

## The fix

When the game says "lying about traits", the question is asked again for the traits a player can put into a profile (`Trait.IsVisible`: neither hidden nor a reward). If none is missing, it is no lie. A visible trait left out or swapped still counts.

## Not covered

- A visible trait gained after the profile was made (birthday, midlife crisis, university): it looks the same as one left out on purpose. Telling them apart needs new data in the save.
- The body: a Sim who gained or lost weight since counts as lying about it (3 points), for the same reason. Alone that is not enough for a rejection.
- Both can be put right by the player by making the profile again.

## Result (2026-12-31, run solo-2345a)

Sunset Valley, simler90's core in the game, a resident given a hidden trait and then a reward trait, the game's own question "lying enough to be turned down" asked directly, switch off then on in one load, errors 0.

| Profile with a wrong body type (3 of the 4 points), and | Off | On |
|---|---|---|
| no hidden or reward trait | accepted | accepted |
| a trait that is not true | turned down | turned down |
| only the hidden trait missing | turned down | accepted |
| only the reward trait missing | turned down | accepted |

The hidden trait was not in the profile the game fills in itself. A whole online date was not played.
