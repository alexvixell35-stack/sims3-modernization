# 4702. Temperature leaves the shown forecast after a long step (forecastjump)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled 1.67 SeasonsManager.TemperatureManager]
The daily temperature variation is a random walk (`GetRandomNextVariationWeight`, at most `kMaxVariationChange` per day).

When the weather forecast is built, `GetVariationWeight` pushes the walk ahead into `mFutureVariations`. `UpdateVariation` then uses those cached values up as days pass:
- **Step of n days, with n days or more cached:** it takes the n-th cached value. This is correct.
- **Step longer than the cache:** this happens when 2 or more days pass in one update while a forecast is cached (long sleep at high speed, travel, a slow world). EA does three things:
  - it reads the last cached value and throws it away (`_ = mFutureVariations[Count - 1]`: the IL loads it and pops it);
  - it drops the cache;
  - it walks the remaining days on from the stale `mVariationWeight`, i.e. the value from before the forecast.

The discarded read shows the intent: continue from the last forecast day. As shipped, the real temperatures jump away from the forecast the player was shown.

## Fix (forecastjump, ON: EA intent)
In that branch, the walk's first step starts from the last cached value. Nothing else changes:
- same random draws;
- same tuning;
- same number of steps.

`UpdateVariation` takes a private struct, so the hook sits on `GetRandomNextVariationWeight` instead:
1. While the forecast extends the cache, the field is set, so the hook notes the list.
2. A call with the field already null while the noted list still holds values can only come from `UpdateVariation`'s long-step branch. For that call the hook passes the list's last value, once.

Later steps chain from the corrected value, as EA's loop does. The hook goes in only when the switch is on at load.

## Counters 41820-41823
- 41820: walks continued from the last forecast day.
- 41821: would (switch off).
- 41822: errors.
- 41823: forecast lists noted.

## Proof
- Forced repro: `forecastjump-force`.
- Queue: `force-forecastjump-1222.json`.
- `ForecastJumpCheck("force")` runs EA's own steps on the live TemperatureManager:
  1. `GetVariationWeight` 2 days ahead, which caches 2 days.
  2. `UpdateVariation` 5 days on.
- Expected per arm:
  - off: would +1;
  - on: fixed +1, and the walk starts from the last cached value.
- Side effect: the variation day moves on. EA's next update resets it.
- Not yet run in game.
