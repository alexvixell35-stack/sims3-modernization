# 12659. A second home sold at its old price, and a payout that stops at the resort (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2369a). Sources `mods/ts3fixes/src/SecondHomeValue.cs` and `ResortPayout.cs`, checks in `SecondHomeValueChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `secondhomevalue` | on | 121400-121402: values out of date (off) / brought up to date (on) / errors |
| `resortpayout` | on | 121404-121406: level reads that end in an error (off) / answered "closed" (on) / errors |

## A second home

A household can buy an empty house in its home town (`PropertyData.PrivateLot`) and build there with "Build on this lot". Selling pays the property's stored value. `RealEstateManager.OnExitBuildBuy` brings that value up to date after a build visit for holiday homes, resorts and venues. It leaves out `PrivateLot`, although that kind has the same method for it.

So a second home sells for the price of the day it was bought. What was built in is lost. Furniture sold out of it before is paid twice. "Move to this lot" is not affected, it makes a new entry at today's worth.

The fix calls the game's own `OnExitBuildBuy` for second homes too, at the end of the visit.

- **Older saves:** the worth at the end of the last build visit (`Lot.Cost`) is in the save. After a load every second home of this world gets it, so no new visit is needed.
- **Things taken out in live mode:** the family can carry furniture out of a second home without a build visit. When money is paid (a sale, a move to another town) the house is looked at again, and what is gone is not paid for. There the value only goes down. Something put in outside build and buy mode counts at the next build visit.
- **The home lot:** a lot where a family lives is left alone, that family is paid for it when it moves out.
- **Bought and sold at once:** the sale never pays more than the price just paid.
- **Bills:** they count holiday homes only (`GetValueOfAllVacationHomes`), so they do not change. Wishes and challenges about the family's worth now count today's value.
- **Edit Town, a way to free money that stays:** building there is free. It refuses a lot the active family owns, but it only asks about the active family. A player who switches to another family can build on the first family's second home for free, and that then counts in its value. The game has the same gap for businesses and holiday homes; for second homes it is new with this fix. It is left open: the save does not say which part of a house was built for free.
- New furniture bought in buy mode loses its first-day value before the worth is taken, as everywhere.
- **Real estate window:** it shows the value of the last build visit. If something was taken out since, the sale pays less than it shows.
- `RealEstateManager.SellProperty` is also hooked by `secondorders` (another pull request). The two hooks stack and do not depend on the order.

## A resort in another world

Properties pay on Monday at 9:00, in Oasis Landing too. `PropertyData.Venue.VenueLevel` reads the state of a resort from its lot and does not ask whether the lot is there; the resort's name and data do. In Oasis Landing the lot is not there. The error ends the whole payout: every property bought after the resort, and every family later in the list, gets nothing that week.

Now a resort whose lot is not in this world counts as closed. A resort has no weekly income in any case, it earns through its own books.

The payout alarm itself is lost after such an error too; that is another fix (`alarmsurvive`).

- **One house, two families:** the game lets two families buy the same empty house. Then its value no longer goes up for either of them, or what one built in would be paid out twice. It still goes down.

Not covered: money lost in earlier sales or weeks, a second home that two families own (above), and free building in Edit Town from another family (above).

## Test

- `secondhomevalue-force`: an empty house becomes the family's second home at today's price and gets a stereo. A step later the game's end of a build visit and its fix-up after a load run. Then the stereo leaves the house, and the game's sum for moving away and its sale run. If the stereo makes no difference to the lot's worth in the same step, the test puts 500 on the stored value instead and says so. Money, house and stereo are put back. The packing for another town itself is not run, it uses the same look at the house.
- `resortpayout-force`: the game's Monday payout for a venue alone, then for a venue behind a resort. Forced: both properties exist only for the call, and the resort's missing lot is a made-up number, not a journey to Oasis Landing.

## Result (2026-12-31, run solo-2369a)

Sunset Valley, simler90's core installed. All checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `secondhomevalue` | Second home bought for 16,230, then a stereo bought there (worth 16,380) | Value stays 16,230 after a build visit and after a load | 16,380 both times |
| `secondhomevalue` | The stereo is taken away again, then the house is sold | Sold for 16,230 | The same: no money for things that are gone |
| `resortpayout` | Monday's pay of 3,650 for a venue behind a resort in another world | 0 paid, the payout ends with an error | 3,650 paid, no error |

Forced: the end of a build visit, the step after a load and the Monday payout are called by the test, and the resort has a made-up lot number in place of a trip to Oasis Landing. Not seen in a natural run.
