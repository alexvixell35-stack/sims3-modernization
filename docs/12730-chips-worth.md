# 12730. What a trait chip is worth, and two more slips (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-04a). Source `mods/ts3fixes/src/ChipsWorth.cs`, checks in `ChipsWorthChecks.cs`; two lines in `EpBatch2Logic.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `chipprice` | on | 124080-124082: chips judged by the catalogue price (off) / by their own value (on) / errors. Every look at a price counts |
| `chipworth` | on | 124090-124092: chips unpacked without a value (off) / given their value (on) / errors |
| `pupilsstay` | on | 124100-124102: pupils taken out of school (off) / left there (on) / errors |
| `singwishes` | on | 124110-124112: wishes thrown away (off) / offered (on) / errors |

## chipprice

`TraitChip` declares `public new int Value`, but `GameObject.Value` is not virtual. Code that holds an `IGameObject` therefore reads the catalogue price, which is 600 for every chip. The bot shop's consignment window and its own stock use the chip's value (Cleaner 130, Sentience 1615). Four other places in `BotShopRegister` do not:

- `GetValueOfSale`: what the seller is paid. A Sentience chip sold on the first day brings 1020 and not 2745, a Cleaner chip 1020 and not 221.
- `GetChanceOfSale`: the value is part of the chance.
- `OnBoughtItem`: the buyer's moodlet. A cheap chip always gives Got a Good Deal, a dear one always Got Ripped Off.
- `OnDailyAlarm`: whether the seller gets Made a Good Sale. Here both sides of the comparison were wrong by the same factor, so it has to change together with the first.

While one of these runs, the chip's purchase price is set to its own value, and put back afterwards. Nothing of it reaches a save. `GetValueOfSale` and `GetChanceOfSale` are swapped by `consignmentlastday` already; the new step sits in those hooks.

## chipworth

`TraitChip`'s `ImportContent` restores the name and the chip's data, but not `mValue`. Only `InitializeTraitChip` writes it, which runs when a chip is made and when a save is loaded. After a trip a chip from the pocket is worth 0: the sell field pays nothing for it. The fix calls `InitializeTraitChip` after a successful import. With this switch off and `chipprice` on, the bot shop uses the value of the chip's data, so it does not pay 0 either.

Chips that lost their value in an existing save get it back when that save is loaded, as before.

## pupilsstay

`GameEntryMovingModel.SetTargetLot` lists everybody who lives in the receiving home. `Apply` takes every pupil on that list out of boarding school, also those who have lived there all along. The pupils of the household on the other side stay at school.

Skipping the removal alone is not enough: the same loop would then put the pupil into town while still enrolled. So these pupils are left off the list while `Apply` runs and put back afterwards. `GetHouseholdFunds` counts the heads on the list to work out how much money moves along, so it gets the full list. When nobody but pupils would be left in the receiving home, nothing is changed, because an empty list means to the game that the family is gone. A pupil who changes family is taken out of school as before.

`boardingmovein` (docs/2042) does the same for moves in the running game. It has been off by default since v0.3.6, the release it came with, and is not changed here.

## singwishes

`JobTypeVenueExistsInWorldCheck` decides whether the wish "perform three ... Sing-A-Grams" can be offered. It calls `PerformanceCareer.VerifyUserHasLotForJobIdType`, which knows the venues of five kinds of gig and answers no for everything else. A Sing-A-Gram needs no venue. With the fix the wish is allowed when the Sim is a singer whose level is high enough for that kind, the rule by which the game hands out these jobs. `VerifyUserHasLotForJobIdType` itself is not touched, because other code asks it too.

## Not covered

- The window in which you take back a consigned item still shows 600 for a chip (`ConsignedObject.ActualPrice`).
- Money from chips sold before this fix, and pupils who were taken out already.

## Test

`chipprice-force`, `chipworth-force`, `pupilsstay-force` and `singwishes-force`. The first runs the game's daily sale with one chip of the seller on the list until it is sold; the seller's skill and the family's money are put back. A second chip, whose owner does not exist, stays on the list. Its price fields, and those of the three chips bought, are compared before and after, and with the fix on the check also wants to see that each of them was changed in between. No register is made or destroyed: the buying step uses nothing of it. The second runs the game's pack and unpack step without a trip. The third makes two families, puts one into an empty house and runs the game's own move between them, outside Edit Town. The fourth asks the game's own node test; the made Sim is a singer only for that moment, and three finished jobs are handed straight to the wish's own counting step; no event is sent, so the wish's listener is not tested.

## Result (2027-01-01, run multi-04a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `chipprice` | Every trait chip counts as worth 600 at the bot shop. Sentience (1615) sells for 1020 and 660, Cleaner (130) for 1020. Buying Sentience at its price feels like a rip-off, Cleaner like a good deal | Sentience sells for 2745 and 1776, Cleaner for 221. At its own price neither moodlet comes, at 60 % a good deal. The chips themselves are not changed |
| `chipworth` | A chip worth 1615 is worth 0 after a trip | 1615 |
| `singwishes` | A singer is never offered the four Sing-A-Gram wishes | At level 1 the two she can get, at level 3 all four. Not offered to somebody who is no singer |
| `pupilsstay` | When somebody is moved into the family in Edit Town, its pupil at boarding school is taken out and stands in town | The pupil stays at school. The move itself, the money and the new member are right in both |

Forced: the game's own code was called with test Sims and chips. Edit Town is not opened and no real trip is made.
