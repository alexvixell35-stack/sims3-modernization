# 6503. Fairy gifts, tricks and treats that end the wrong way (innerbeautyabort, skivviestest, pollenpunch, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyGifts.cs`, checks in `FairyGiftsChecks.cs`. Each fix has its
own switch, all ON. Swaps are installed, with original stubs, only when on at load. No tuning value changes.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `innerbeautyabort` | `kInnerBeautyAbort` | 54050 / 54051 / 54052 |
| `skivviestest` | `kSkivviesTest` | 54053 / 54054 / 54055 |
| `pollenpunch` | `kPollenPunch` | 54056 / 54057 / 54058 |

54059-54069 are spare. All code claims are [verified, decompiled].

## innerbeautyabort

`SocialCallback.PreInnerBeauty` gives the target the -20 moodlet when the social starts, paused and told to wait.
`OnBestowInnerBeauty` applies it after the social, which also starts its timer. `SocialInteractionA.Run` skips that call when the social
ended before any animation, and a reset can cut it off too. The target then keeps a paused moodlet until it is reset or the save is
loaded.

Fix: the gift's Cleanup releases the wait, but only when its own social had begun (EA's `mSocialStarted`). A second gift that is
cancelled while it waits or walks leaves the running one alone; the forced repro cleans up such a gift first and fails when the wait is
released. EA's own code then applies the moodlet as for a finished gift, and it runs out after EA's
tuned time. If the outfit is still being built, EA's ready callback does it. The gift's other effects (tricked, events, notice) stay
with a finished social.

## skivviestest

`FairySocialPlayTrick.Definition.Test` does not ask `OccultManager.DisallowClothesChange()`; the fairy gifts do. Effect, from the code:
for a mummy, simbot, plumbot or imaginary friend `SwitchOutfitHelper.Init` sets `mNoChange`, so no clothes change. The trick still
counts as a success, sends its events and can add Embarrassed. Fix: the gifts' test, for Skivvies only. A locked transformation
moodlet is not affected: `GenerateTransformOutfit` handles it.

## pollenpunch

`FairyHouse.Drink.Run` uses the result of its timed loop only for `EndCommodityUpdates`. A drink cancelled at once still has the full
50% chance of Fairy Nectar Buzz and sends `kDrinkFairyNectar`, which wishes count. Fix: our body with EA's steps; the moodlet and the
event need a drink that ran to its end. Cooling a Too Spicy mouth stays immediate.

## Works with

- `fightbroadcastend` and `flowersinuse` also swap `SocialInteractionA.Cleanup`. The swaps chain.
- `innerbeautyonce` handles mean socials, not the start of the moodlet. `innerbeautyonceapply` (second gift) is a separate fix.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`: EA's `PreInnerBeauty` followed by the
social's Cleanup, EA's Skivvies test with a target marked a mummy for that call, and a real Pollen Punch cancelled while it runs. Off
must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0.

Repro built, not yet run in game.
