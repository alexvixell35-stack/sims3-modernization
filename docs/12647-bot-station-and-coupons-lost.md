# 12647. A used Bot Making Station and shop coupons get lost (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/BotStationPack.cs` and `TripCoupon.cs`, checks in `BotStationPackChecks.cs` and `TripCouponChecks.cs`. No tuning file changes, nothing new in a save.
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
