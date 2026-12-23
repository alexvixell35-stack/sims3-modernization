# 12242. The igloo helper, guests who bring a friend, and the order of gifts (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallParty.cs`, checks in `SmallPartyChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. All code claims are [verified, decompiled] unless marked otherwise.

**Where the numbers come from.** The fixes add none of their own. `partyfriendodds` uses the values shipped in the game's XML for each party, as
they are loaded, so a tuning mod's values count too.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `igloohelper` | on | 114980 / 114981 / 114982 | a finished igloo also counts for the Sims who helped to build it |
| `partyfriendodds` | on | 114983 / 114984 / 114985 | a guest brings a friend with the chance of the party that is planned |
| `giftturnkeep` | on | 114986 / 114987 / 114988 | the order of gifts goes on when a Sim breaks off in his turn |

114989-115009 are spare.

## igloohelper

- Cause: `MakeIgloo.EventCallbackUpdateState` sends `kBuiltIgloo` for the first builder alone and once more for him with each helper. It is never
  sent with the helper as the one who built. A wish listens only for its own Sim. `Snowman.SendBuildEvents` sends both directions.
- When: every igloo built by two, for the one who joined.
- Fix: after EA's handler, when the igloo is finished, the event is also sent for each helper, with the first builder as the other Sim. As at the
  snowman, the helper gets the event for "together with", not a second one for "alone".

## partyfriendodds

- Cause: `Phone.CallThrowParty.OnCallConnected` draws for each guest with `HouseParty.HousePartyParams.PercentageChanceOfBringingAFriend`, for every
  party except the bachelor party. The other parties' own values are read nowhere.

| Party | Shipped for it | Used before |
|---|---|---|
| Funeral | 0 | 30 |
| Sleepover (children and teens) | 15 | 30 |
| Teen party, LAN party | 40 | 30 |
| House, birthday, wedding, fundraiser, kegger, bonfire, masquerade, tailgate, victory | 30 | 30 |

- Fix: the draw is in the middle of a long method, right after EA's party dialog. The hook is on `PartyPickerDialog.Show`, which only this call uses:
  when the dialog returns, the number in the house party's parameters is set to the value of the party just chosen, or to the house party's own.
  Nothing else in the game's code reads that number (searched in all decompiled assemblies), and it is set anew at each call. It is not saved.
- Between two calls the number of the last party stays in place. A script mod that reads the house party's number itself would see it.
- Pool, feast, costume and gift party have no value of their own and keep the house party's. A rented lot with exclusive access still brings nobody.

## giftturnkeep

- Cause: when the Sim whose turn it is breaks off, `GetGift.Cleanup` takes him out of the list first and then calls `OpenNextGift`, which looks for
  the place after him. He is no longer found (-1), so the first Sim is next again.
- When: only for a break-off in one's own turn. The pile holds one gift per Sim, so those at the end of the order (the oldest) get less or nothing.
- Fix: before `GiftPile.RemoveSim` takes him out, the Sim before him is noted as the one who had the last turn. EA's code then finds the next one.
  The first in the list has nobody before him; EA's start value is noted and the new first one is next.
- The Sim who broke off is passed over and not called again: that is EA's rule for everyone who leaves (`mSimsToIgnore`). A Sim who only cannot reach
  the pile stays in the list, also as in EA's code.

## Overlap

- #1119 (`giftpileempty`, `giftodds`) hooks `OpenNextGift` and `CreateGift`. This hooks `RemoveSim`. No method is hooked twice.
- `igloolookats` (docs/590) hooks `MakeIgloo.Run`, another method.
- #1912, #1918 and #1919 (parties, dates, costumes) hook none of the three methods.
- simler90's core mod changes none of them (`docs/data/mod-method-diff.csv`), so its players have the same bugs.
- `fix/snowman1223` is about the snowman; no shared code.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `igloohelper-force` runs EA's own handler of the last brick with two Sims in the use list. It does not play the building.
- `partyfriendodds-force` opens EA's real dialog four times, presses Okay, and reads the number the call would draw with. It does not make the call.
- `giftturnkeep-force` runs EA's own `GetGift.Cleanup` for a Sim who breaks off. Controls: the first and the last in the order.
