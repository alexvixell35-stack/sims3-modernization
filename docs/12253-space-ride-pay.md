# 12253. A ride that is paid takes place: the space simulator on a community lot (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpaceRidePay.cs`, check in `SpaceRidePayChecks.cs`. The swap is installed, with an
original stub, only when the switch is on at load. No tuning value changes and no number of ours. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `spacesimpay` | on | 115280 / 115281 / 115282 | the space simulator on a lot without a household takes the fee and gives the ride |

115283-115309 are spare.

## spacesimpay

**EA.** `SpaceSimulator.Ride.Run` and `RideWith.Run` hold the same two lines: `Actor.ModifyFunds(-kCostOfRide)`, then
`Target.GetOwnerLot().Household.ModifyFamilyFunds(kCostOfRide)`. They run when the private `IsOwnedBy` says no.

- `GetOwnerLot()` is the lot the object was put on first (`GameObject.UpdateOwnerLot`).
- `Lot.Household` is a plain field. Only `Lot.MoveIn` sets it and only `Lot.MoveOut` clears it, so it is null on a community lot and on an empty house.
- The second line then throws, after the money is gone and before `StandardEntry`. The Sim pays 10 simoleons and gets no ride. With a partner on a community
  lot the partner has often paid too (`DoRideB.Run`).

`IsOwnedBy` says yes at home, and for everybody on a community lot that belongs to the household being played. So the player's own venue works.

**Fix.** `IsOwnedBy` is asked in these two places only, right before the payment. When EA's answer is no and no household lives on the lot, the fee is
taken there and the answer becomes yes, so EA's two lines are skipped and the ride goes on. A lot with a household keeps EA's lines.

**Where the money goes.** As in EA's own cases for the same situation:

- a household that owns the lot as a property gets it: EA's `Turnstile` (Store) looks it up in the same way;
- with no owner the fee is simply spent: EA's `MechanicalBull` pays nobody at all, and the casino tables and the climbing wall pay the household of the lot only if there is one.

**Not changed.** The partner pays on every community lot, also where the rider rides free, and nobody receives that money. EA does not ask whether the
Sim can afford the ride. Money lost before is not given back.

`spacesimpartner` (docs/559) swaps `RideWith.Run` and the getter of `RideOver`. It lets a waiting partner go; the two switches do not touch the same method.

## Siblings: who else pays a lot's household without asking whether there is one

A script went through every call of `ModifyFamilyFunds` and `SetFamilyFunds` and every write to `UnpaidBills` and `DelinquentFunds` whose receiver is a
household or a lot (gameplay systems, objects, store objects).

| Place | Finding |
|---|---|
| `SpaceSimulator.Ride.Run`, `RideWith.Run` | the fault; both mended by `spacesimpay` |
| `RouletteTable`, `PokerTable`, `BlackjackTable`, `RockClimbingWall` (two places), `IndustrialOven`, `Turnstile`, `FVShoppingRegister` | ask first: fine |
| `PoliceSituation`, `ServiceSituation`, `FireManager`, `RepomanSituation.CheckIfHouseholdIsPathetic` | ask first: fine |
| `ButlerSituation.ChargeForServiceWhileActive`, the repossession in `RepomanSituation` | do not ask, but belong to a service called to a home with a household: not the same case, left alone |

So there is no further sibling.

## Looked at and not built

**Toy pen (Store, `PlaypenClassic`).** The lead: when the leading toddler is reset during play, `mSyncing` stays set and the second toddler waits for ever.
It does not happen. `Sim.DoReset` adds the container of the Sim's posture to the reset, for `InPlaypenPosture` that is the pen, and `PlaypenClassic.DoReset`
clears `mSyncing`. It also resets every other Sim in the pen's use list, so the waiting toddler is freed as well. Only a toddler deleted from the world in the middle
of the play (no reset) would leave the flag; no way there in normal play was looked for.

**Pet playing with a raccoon (`Sim.ChasePlay`).** `RunPostChaseBehavior` sends `kPetPlayedWithPet` for `Actor, Target` and then for `Target, Target`; the second
looks like a slip for `Target, Actor`. But with wild animals and minor pets EA counts one side only: `kPetWildHorse`, `kFeedWildHorse`, `kWatchWildHorse`,
`kSuccessfullyPetRaccoon`, `kCaughtMinorPet`, `kPlayWithMinorPet` and `kWatchMinorPet` go to the one who acts. `PlayPetToPet.Run` also sends the event for the
starter alone. Both sides are counted between pets of the household kind (`kPetWooHooed`, `kSnugglePetBed`). So EA's intent for the raccoon is not shown, and no switch was built.

## simler90's core

Its list of changed methods (`docs/data/mod-method-diff.csv`) has no row for `SpaceSimulator`, so his players get the fix.

## Repro

`spacesimpay-force` (agent step `spacesimpay_force`, ops setup, trigger, read, undo), queue `force-spacesimpay-1223`. No object of the installed
packs uses the class `SpaceSimulator`, so the test is simulated: EA's class is put on a base game body beside a townsperson on a community lot, and one command
does the payment step of `Ride.Run` in EA's order (`IsOwnedBy` with our hook, the fee, the household of the lot). Nobody walks or rides. Expected: off
`paid 10 of 10, then the order fails True`, `verdict: BROKEN`; on `paid 10 of 10, then the order fails False`, `verdict: FIXED`; errors 0.
The ride with a partner is not covered by the repro: it goes through the same `IsOwnedBy`.
