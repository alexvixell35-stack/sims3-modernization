# 12244. Three more complaints of players: roaches, a paid snack, lost fame (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Complaints4.cs`, checks in `Complaints4Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The sources.** The reports are rows 44, 165 and 168 of our own list of player complaints. The causes come from EA's code. Which cause a given player had is not known: the reports hold no log.

**Our numbers.** None. The limit of failed tries is EA's own (`Lot.FindNearestObjectToClean` offers a thing while its count is 4 or less), used here in a place where EA has no limit.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `roachunreachable` | on | 115020 / 115021 / 115022 | a roach nobody can get to is removed after five failed tries |
| `snackpaid` | on | 115023 / 115024 / 115025 | the price of a snack comes back when the Sim did not get it |
| `famekeep` | off | 115026 / 115027 / 115028 | story progression does not take a fame level from families the player has played |

115029-115049 are spare.

## roachunreachable

- Cause: `StompInsect.Run` fails when neither of its two routes works. The roach stays, nothing remembers the failure, and autonomy offers it again (shipped tuning: BeResortMaintenance and BeMaid 200, no limit). EA tests a new resort roach with `World.IsSimRoutable(x, z)`, which has no height; a place that becomes blocked later is never tested again. Shipped values: 8 % per check, 1 or 2 roaches, at most 10 on the lot.
- Case trace: a resort with roaches, one of them where no Sim can walk. Staff try it again and again, and it goes on counting against the resort's rating.
- Fix: when the try of a Sim the player does not control fails, both of EA's routes are planned again without walking. If both plans fail, the try counts. At the fifth the roach is destroyed, as EA does with a new one that has no walkable place. EA stops offering a thing to clean at the same count in the cleaning of roommates and neat Sims. The count is kept for the session only.
- Limit: a roach behind a door that is locked for the staff goes away too after five tries. Tries of the player's own Sims never count. That staff who fail routes at a resort do so because of a roach is likely, not shown.

## snackpaid

- Cause: `ShowBuyFoodDialog` takes the money, then `CreateFoodAndPushConsumeOnSim` makes the snack. When it cannot be put into the right hand it is destroyed and `false` comes back; `ConcessionsStand` drops the result.
- Case trace: a Sim buys a snack at a festival stand, the money is gone, there is no snack.
- Fix: when EA's method returns false and no new thing is in the hand, the household gets back what it paid in the dialog: the drop in funds, at most EA's price for this Sim, so a celebrity's discount or a free snack gives no gain. When the snack is in the hand and only the order to eat it was refused, nothing is paid back.
- Limit: what fills the hand at a stand was not found, so how often this happens is not known. A purchase broken off by a reset is not paid back. Resort stands charge nothing.

## famekeep

- Cause: EA's story progression has an action `CelebrityLevelDown` (shipped weight 2 in most worlds, 0 in the three travel worlds, 1.5 in one more). It draws a Sim outside the active household and sets the level one lower and the points to 0, without a message. EA's protection of Sims (`IsFullProtected`) works for major actions only, and this one is not major.
- Case trace: play a star, switch to another family, come back: a star is missing.
- Fix: the action is not valid for a Sim whose household the player has played (the list this mod keeps per save, `PlayedHouseholds.cs`). Raising the fame stays as it is. Off by default: it is EA's design, so a choice.
- Limit: a family counts as played from the time this mod runs with the save. Without the ts3native store the list holds this session only. Only EA's own action is touched, not the story progression of another mod.

## Checked and left out: a Sim reset while tending a bar (`tendresetsocial`)

The lead was that such a Sim stays closed to others because `TendingPosture.OnExitPosture` gives the count back only where yielding is allowed. Not confirmed. `Sim.DoReset` calls `GameObject.DoReset` first, and that resets every component; `InteractionsDisabledComponent.OnReset` counts down to 0 before the posture ends. The Sim is open to others after the reset, so there is nothing to fix.

## Overlap

- simler90's core (docs/data/mod-method-diff.csv) changes `ResortManager.CanBeWedAtResort` and `TryHaveWedding` only; none of the methods hooked here. tiny-ui-fix changes `BaseFoodStand.ShowBuyFoodDialog`, which is not hooked.
- `FoodFix.cs` filters the list of the stand (`GetAvailibleFoodGuids`), another method. #1887 (a bartender who never reaches his bar), #1758 (things reserved in a renovation), `taskloopguard` and `barcloseorphan` hook none of these methods.

## Repros

| Repro | What it does |
|---|---|
| `roachunreachable-force` | A test Sim gets five orders to stomp a roach that is outside the world. That is a surer block than a real spot at a resort. |
| `snackpaid-force` | The right hand of the active Sim is filled, then a hot drink is paid for and made. EA's shopping dialog is skipped; the repro notes the funds and pays the price itself. |
| `famekeep-force` | A Sim of an unplayed household gets level 3, his household is marked as played for the session, and EA's action runs for him. |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Funds, fame and the list are put back.
