# 12759. Calm nights, a client's needs, and grey pet food (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CalmNight.cs`, check `CalmNightChecks.cs`, and one line in `LnFire` (`SupernaturalLogic.cs`). No tuning file changes, nothing new in a save. Mutation run: skipped.
The first two are side effects of our own switches `lunacysocials` (docs/572) and `clienthold` (docs/9202, in the open pull request #1767 and not in this branch), the third is a fault of the game. `clientneeds` does something only together with #1767; either can be merged first.

| Switch | Default | Counters |
|---|---|---|
| `lunacysleep` | on | 125120-125122: rings that hit sleep or a player's order (off) / that gave no order (on) / errors |
| `clientneeds` | on | 125130-125132: extra looks at a busy client let through (off) / held back (on) / errors |
| `petfoodfree` | on | 125140-125143: food left in use (off) / freed (on) / errors / of these freed at load |

## What happens

- **Full moon.** Lunacy lasts 11 game hours. In the game alone one shared alarm serves the whole town, so one Sim acts out. `lunacysocials` gives every lunatic an alarm of his own, every 15 to 75 minutes. About half of the rings are a freak-out, which outranks an order of the player and breaks off sleep. So every Insane or Supernatural Fan Sim was pulled out of bed about seven times a night.
- **Stylist's client.** While a makeover waits, the game looks every 5 minutes whether the client still waits, and calls the client back. `clienthold` adds a look every minute. Both calls outrank a need: the walk to the toilet, a meal and sleep are broken off. A toilet visit that has begun is not.
- **Pet food.** "Feed" on a pet food in the bag makes the order for the bowl. Making it marks the first pet food of the bag as in use; then the clicked one takes its place, and the clean-up frees only that one. With two kinds in the bag and one cat or dog the first stays grey and cannot be taken out any more, also after loading; only feeding it from the bowl's own menu still works. The same mark stays when the queue refuses the order.

## The fix

- `lunacysleep`: a ring while the Sim sleeps, or while an order of the player runs or waits, gives no order. An order from the pie menu, and what follows from it, also counts after it has made itself uncancellable (baking fortune cookies, blowing out birthday candles). The next ring is set as before. The game's own freak-out at the start stays, and so do the rings while the Sim is awake and free.
- `clientneeds`: an extra look leaves a client alone who has something in the queue and is on the lot. The game's own look stays. It is told apart by the time its alarm rings next, which the game moves on just before the call. Without `clienthold` every look is the game's own, so nothing changes.
- `petfoodfree`: after the order is made, pet food in the bag that is marked but that no order of this Sim has to do with is freed, and the clicked one is marked until the order ends. The same search runs once at load, over pet food in Sims' bags, for older saves.

Not covered: the game's own look at the client still cuts a need, every 5 minutes. Other kinds of things that stay grey in a bag.

## Test

`lunacysleep-force`, `clientneeds-force`, `petfoodfree-force`, Sunset Valley. Each makes its own Sims on the home lot and takes them away. Stand-ins: the sleep is the mark of a sleeping Sim without a bed, the rings are called one after the other until a freak-out comes, the order that cannot be cancelled is a walk to the toilet with that mark set by hand, and the makeover is a job the stylist never took. `clienthold` itself need not be there.
