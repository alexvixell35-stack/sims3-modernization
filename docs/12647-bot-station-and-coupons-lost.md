# 12647. A used Bot Making Station and shop coupons get lost (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2351a). Sources `mods/ts3fixes/src/BotStationPack.cs` and `TripCoupon.cs`, checks in `BotStationPackChecks.cs` and `TripCouponChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `botstationpack` | on | 121198-121200: exports that fail (off) / that work now (on) / errors |
| `tripcoupon` | on | 121202-121204: coupons lost (off) / kept (on) / errors |

## botstationpack

`BotMakingStation.StopScreenVFX` ends the screen effect `mContextSensitiveEffect` but then clears another field a second time, so this one stays set after the first use. `ExportContent` sees it set and reads the name of `mDesignSchematicsVFX`, which is empty by then. The export throws, and an object that cannot be exported is not in the packed house.

The same happens while a Sim is working at the station.

The fix: the field is empty while the game's export runs and gets its value back afterwards. The leftover in an existing save is handled the same way, so old stations are fine too.

## tripcoupon

A bookstore or grocery coupon knows its shop by the object id of the home town. `Coupon.ImportContent` accepts a shop it cannot find only when `GameUtils.IsOnVacation()`, which is false at university and in the future. It answers false, and `Inventory.ImportContent` destroys the coupon.

On the way home there is a second gap: abroad, `Coupon.Location` can replace the id with a shop of that world, which does not exist at home.

The fix: in every travel world the coupon stays, as it does on vacation. On the way home it takes a shop of its kind, which is the game's own rule for a coupon whose shop is gone. Coupons that ran out are still removed, and imports outside a trip are not touched. Spa coupons are the subject of docs/9704.

## Test

`botstationpack-force` and `tripcoupon-force`, in a home town with a bookstore or grocery and Into the Future installed. They run the objects' own export and import. No whole household is packed and no real trip is made; the coupon test only tells the game that it is in another world for the length of one call.

## Result (2026-12-31, run solo-2351a)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| | Off | On |
|---|---|---|
| Packing a Bot Making Station never used | works | works |
| Packing one at work, or used once | error, not packed | works |
| Shop coupon arriving at university, in the future, back home | lost, lost, lost | kept, kept, kept |
| Shop coupon on a vacation (as before) | kept | kept |

The tests ran the objects' own packing and unpacking. A move of a whole household and a real trip were not tried.
