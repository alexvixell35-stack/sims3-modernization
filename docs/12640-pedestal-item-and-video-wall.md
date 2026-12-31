# 12640. A pedestal in use changes its item; a video wall keeps a forgotten mood effect (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2344b). Sources `mods/ts3fixes/src/PedestalSwap.cs` and `VideoWallOnce.cs`, checks in `PedestalSwapChecks.cs` and `VideoWallOnceChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `pedestalswap` | on | 121156-121159: changes in use (off) / waited (on) / errors / let through after 6 waits |
| `videowallonce` | on | 121160-121163: second broadcasters started (off) / old one ended first (on) / errors / forgotten ones ended |

## pedestalswap

A shop pedestal shows another item from time to time (`ObjectPedestal.UpdateDisplayedObject`). When the pedestal is in use the game sets the next alarm, but the `return` is missing: the item changes anyway. `ShoppingPedestal.Purchase` reads item and price after the animation, so the Sim gets and pays for the new item, not the one that was ordered.

The fix: when the alarm rings while the pedestal is in use, or while a Sim of the played household is carrying out a purchase there (the walk included), the item stays and the next alarm is set. After 6 waits in a row the game's code runs, so a pedestal that stays "in use" by mistake still changes.

Not covered:

- an order that still waits behind another action in the queue,
- a second Sim who uses "change item" while the buyer walks,
- leaving Build/Buy mode, which changes the item when the pedestal is not in use.

## videowallonce

"Turn On" for the room or the house also reaches video walls that are on already. `FuturisticWall.StartBroadcaster` then makes a second reaction broadcaster and forgets the first. The first stays on the lot and in the save, and goes on giving "Soothing Scenery" after the wall is off.

The fix: the old broadcaster ends before a new one starts. Forgotten ones in an existing save end when the world has loaded, and when the wall is turned on or off. Only broadcasters of the same wall with the scenery callback are ended. When the wall is on, a forgotten one ends without its exit callback, so Sims beside the wall keep the moodlet.

Not covered: a forgotten broadcaster whose callback was lost in the save. It is left alone.

## Test

`pedestalswap-force` and `videowallonce-force`, both need Into the Future. The pedestal is used in two steps: `make` places it and gives the order, `force` rings the timer while the Sim walks. A Sim who has already arrived gives `verdict: SETUP`, not a result. The wall test tries `futuristicWall6x1` first, then `futuristicWall3x1`, and its line starts with the one it used. The object names come from the game's data; that they can be placed by these names has not been seen in game yet.

## Result (2026-12-31, run solo-2344b)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| | Off | On |
|---|---|---|
| Pedestal timer rings while the buyer walks there | another item | the item stays |
| Pedestal timer rings while the pedestal is in use | another item | the item stays |
| The item still changes in the end (the 6 waits at most) | yes | yes |
| Video wall turned on twice: mood effects | 2 | 1 |
| Then turned off: effects left | 1 | 0 |
| A leftover as in an old save, after the step that runs at load | stays | gone |

The test rang the timer by hand and called the step that runs at load by hand. A whole purchase to the end and a real save and load were not tried.
