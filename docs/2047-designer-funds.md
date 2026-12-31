# 2047: Interior Designer renovation counts an overspend twice

2026-12-14. Static: decompiled game code (vanilla and simler90's core, the same code). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switch: `designerfunds` (default on). Code: `mods/ts3fixes/src/MoneyFix1214.cs`, rules in `MoneyFix1214Core.cs`,
self-check `tools/selftest/moneyfix1214` (19 rows), repro `moneyfix1214-check`, status op `MoneyFix1214Check`.
Counters 23400-23403 (see Status), nothing saved, no save format change.

## The bug [verified]

Interior Designer (Ambitions), `InteriorDesigner.Renovation`. The tunable `kAllowPlayerToUseFamilyFundsToGoOverBudget`
ships True ("Allows player to use the active household's family funds to cover going over-budget on a renovation").

- `ChangeBalance(delta)` (every buy, sell or move in renovation buy mode, through `World.FamilyFundsMakeChangeCallback`):
  when `mBalance + delta < 0` it charges the family funds the new overspend at once and records the total in
  `mDebitToFamilyFunds` (= `min(mBalance, 0)`, never above 0); back under budget it refunds it. Then `mBalance += delta`,
  so `mBalance` goes negative.
- `AvailableFunds` (read by `BuildBuyModel.AvailableFunds`, the buy-mode money readout) and
  `World_FamilyFundsQueryAvailableEventHandler` (the `World.FamilyFundsQueryAvailableCallback` the catalog asks before a
  purchase) both return `mBalance + mSim.FamilyFunds`. Over budget the overspend is in both terms: subtracted twice.
  Example: budget 1000, family 5000, spend 1500. Family 4500, `mBalance` -500: 4000 shown and allowed, 4500 real.
- `CouldChangeBalance(delta)` (only caller `FireModelUpdated`: it locks the family-inventory items the renovation cannot
  pay for) tests `FamilyFunds + (delta - mBalance) >= 0`. Under budget it is too strict (balance 1000, an item worth
  1500 needs family 2500 instead of 500); over budget too loose (balance -500, family 50, an item worth 100 stays
  unlocked, and placing it would take the family funds below 0).
- Lines: simler90 `InteriorDesigner.cs` 1386, 2259, 2264-2281, 2287-2300; vanilla 1924, 2797, 2802-2823, 2825-2840.
- `OnCompletion`'s `Actor.ModifyFunds(mBalance)` (simler90 1722) is unreachable while the tunable is True: `ChangeBalance`
  already keeps `mDebitToFamilyFunds == mBalance` over budget.

## The fix

- Available: `mBalance - mDebitToFamilyFunds + FamilyFunds` (= `max(mBalance, 0) + FamilyFunds`) [verified: the self-check
  runs EA's `ChangeBalance` on every reachable state of a grid and finds this is the most the family can pay].
- Could change: `mBalance + delta >= 0` (EA's first branch) or `FamilyFunds + mBalance + delta - mDebitToFamilyFunds >= 0`,
  which is exactly "EA's `ChangeBalance` leaves the family funds >= 0" [verified, same grid].
- With the tunable False EA's results are returned unchanged (the hooks read the tunable; `mDebitToFamilyFunds` is then 0
  in buy mode anyway).
- Hooks, all on `InteriorDesigner.Renovation`, one hook class `MnyRenoHook` with hook/stub pairs only (swapdelegates maps
  it, docs/576 §1): `get_AvailableFunds`, `World_FamilyFundsQueryAvailableEventHandler(object, EventArgs)`,
  `CouldChangeBalance(int)`. The getter and lock hooks run EA's body first and fall back to its result on any doubt;
  the query hook, when on, answers with the (fixed) `AvailableFunds`, since both EA bodies are the same expression
  [verified, both decompiles]. No other `Patch` of these methods in origin/main or
  the ball6 combo [verified, grep]; none of the three bodies has an inlined shape (each has a branch), so docs/293 does not
  refuse them [verified: decompiled bodies; the build's live map lists 3 swaps].
- The World callback: `OnEnterBuildBuy` builds the delegate with `ldftn` on the target method each time buy mode opens,
  long after the swap at mod load, so it runs the hook body, as alarms and callbacks to other swapped methods do
  (docs/576 §1) [inferred, not run in game].

## One switch, no `hh` pair

A base switch that skips household Sims would be dead code. These paths run only in renovation buy mode:
`EnterRenovationMode` sets `ActiveRenovation` and opens the player's buy mode; `OnEnterBuildBuy` subscribes the World
callbacks and the family-inventory callback; `mSim` is the Sim who entered, a Sim of the active household, and the money
is that household's funds [verified]. So `designerfunds` covers the household, as EA intended, and nothing else.

## Status

`MoneyFix1214Check status`: `hooks=N/3 missed=<refused swaps or none> available=<readouts that differed from EA's>
could=<lock tests that differed> errors= overbudget-tunable=<EA's tunable> not-found=<missing reflection handles>
switches=<designerfunds>`. Repro `moneyfix1214-check` arms and reads it with the switch off then on; it does not enter
renovation buy mode. `MoneyFix1214Check result` logs "designerfunds result (switch on|off): would 23400=, fixed 23401=,
fixed lock 23402=, errors 23403=" (counters: 23400 would with the switch off, 23401 fixed readouts, 23402 fixed lock tests, 23403 errors).

## Proof status

Forced repro `designerfunds-force`, queue `tools/harness/queues/force-pr1125-1221.json`. The agent step `designerfunds_force`
makes a Renovation with EA's constructor, 500 over budget and already debited, and reads `AvailableFunds`, off then on.
Off must show family funds - 500 and `would` 23400 up; on shows the family funds and `fixed` 23401 up, errors 23403 at 0.
Built from code, not yet run in game.

## Not done

- In game: a renovation taken over budget, the readout, a purchase up to the true amount and the family-inventory locks
  [untested].
- Follow-up (money scan item 2, exact-cost surgery) [verified]: `Hospital.PlasticSurgery.ApplySurgery` (simler90 Hospital.cs
  1112) returns at `Actor.FamilyFunds <= cost`, while the interaction test (924) refuses only `< GetCost()` and the
  corrective branches use `>=`. A Sim with exactly the cost goes in, pays nothing and gets nothing, with no message. Not
  built here: the fix needs a hook on the whole 50-line body (outfit and face changes) or a temporary funds change around
  it, not a small hook.
