# 12690. Wishes that are judged wrongly (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2405b). Source `mods/ts3fixes/src/WishCounts.cs` (checks: `WishCountsChecks.cs`). No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `countwishkept` | on | 122620-122622: wishes thrown away after a part was done (off) / kept (on) / errors |
| `perfectplants` | on | 122630-122632: last plants that do not count (off) / counted (on) / errors |
| `ltwalreadydone` | on | 122640-122642: fulfilled lifetime wishes left open (off) / completed (on) / errors |
| `wishknownside` | on | 122650-122652: wrong answers and wrong numbers shown (off) / put right (on) / errors |

## What happens

- **Learn N traits about a Sim, catch N new types of fish** (`LearnNTraitsAboutSimCheckFunction`, `CatchNNewTypesOfFishCheckFunction`). Both are thrown away when what the Sim knows plus N is more than there is. What was learned or caught since the wish began is counted in the wish, but it is also in what the Sim knows, so it is counted twice. Example: a Sim has 5 traits, 3 are known, the wish asks for 2. After the next one 4 + 2 is more than 5, and the game's test every two hours takes the promised wish away, although one more trait would fulfil it.
- **Have N different perfect plants** (lifetime wish). `Plant.SetGrowthState` tells that a plant is mature before it sets the plant's stage. The wish counts the mature plants in that moment and does not see the one that has just ripened. A lifetime wish is not tested again later, so it stays open until one more plant ripens.
- **Scientific Specialist, Major Master** (University Life). When a lifetime wish is chosen, the game tests it and completes it at once if everything is done. These two have no test function in the wish data, only one that answers their own event. A Sim who did everything before is not paid until the event comes again: for the first that can mean a second career, for the second more studying.

- **Wishes about what your Sim knows about X** ("Learn N traits about X", "Find out X is evil", "Learn that X is a snob"). Their tests ask `Relationship.KnownTraits(X)`. That function answers what X knows about the other Sim, so the wish looks at what X knows about your Sim. Your Sim can be offered a wish to find out what is known already, which no longer can be fulfilled, and loses a good one as soon as X knows enough about your Sim. The number under "Learn N traits" is taken from the same wrong side.

`countwishkept` first failed its test for that reason: with the wrong side nothing is counted twice. The double count shows only when the right side is asked, so for traits it needs `wishknownside`.

The same wrong side is in the list of a second client's traits for interior designers, fixed in pull request 1767. The copies of these tests for the online challenges are not used in the game and were left alone.

The other test functions of that class were searched for the same double count. The two wishes about businesses also add N and what is owned, but count what is owned on purpose and are right.

## The fix

- `countwishkept`: only when the game throws such a wish away and a part of it is done, the same sum is made with what is still missing. A wish that can't be fulfilled any more is still dropped.
- `perfectplants`: when the game says "not yet" on the event of a plant, its own count is made once more with that one plant as mature. The plant must be perfect and on the home lot. The event is not moved.
- `ltwalreadydone`: at the place of the game's own test these two wishes are asked with their own function, and completed the same way as the others. It looks at the Sim only. A Sim who has not done everything keeps the wish open.

- `wishknownside`: the three tests are made again with what the wish's owner knows about X. The number shown is what was learned since the wish began, because that is what fulfils it. When X lives in another world the game has one list only, the right one, and its answer stays.

Each asks the game first and keeps no state.

The lifetime wish Made the Most of My Time, which is not paid when the time statue comes last, is fixed by `madethemost` (docs/12685, pull request 2399) and not touched here.

## Not covered

- Wishes that were dropped already.
- A Sim in an old save who has one of these lifetime wishes and has done everything: the wish is asked when it is chosen or given again, or by its own event.
- Plants that ripened before: the next plant counts them, as in the unchanged game.

## Test

`countwishkept-force`, `perfectplants-force`, `ltwalreadydone-force` and `wishknownside-force`. They use the wishes of the game's data, the game's events, its two-hourly test for one wish and its own way to give a lifetime wish. Forced: which traits of a resident are known, the number of kinds of fish caught, two planted vegetables and their stage, the number of plants the wish asks for (one more than there is), science level, a left medical career, and degrees.

Put back at the end: all of these, what the Sim and the resident know about each other, the Sim's own lifetime wish, and the lifetime happiness points of a paid wish. The Fulfilled moodlet is taken away if the Sim did not have it before. Not put back: what the game's events and the paid wish set off beside that, for example messages, progress of other wishes, a stronger Fulfilled moodlet if the Sim had one already, and a first acquaintance with the resident. The Sim's own lifetime wish is given again and starts anew. The test game is not saved.

## Result (2027-01-01, run solo-2405b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `wishknownside` | Your Sim knows the traits already | The wish stays open | The wish is dropped |
| `wishknownside` | Only the other Sim knows yours | The wish is dropped | The wish stays open |
| `wishknownside` | One of two traits learned | Shown as 5/2 | Shown as 1/2 |
| `countwishkept` | Two traits left to learn, one is learned | The wish is dropped | The wish is kept |
| `countwishkept` | Three kinds of fish left, one is caught | The wish is dropped | The wish is kept |
| `countwishkept` | A new wish that can't be reached any more | Dropped | Dropped |
| `perfectplants` | The last perfect plant ripens | Not fulfilled | Fulfilled |
| `perfectplants` | The last plant ripens, but not perfect | Not fulfilled | Not fulfilled |
| `ltwalreadydone` | A lifetime wish is chosen that is done already | Never fulfilled | Fulfilled and paid |
| `ltwalreadydone` | One skill level or one degree is missing | Open | Open |

Forced: the game's own wish tests, on test Sims. Not seen in a natural run.
