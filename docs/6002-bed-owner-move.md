# 6002. Beds keep owners who moved away (bedownmove, bedstartnull, 2026-12-22)

Status: built from code, no arm has run in game. Source `mods/ts3fixes/src/BedOwnMove.cs`, checks in `BedOwnMoveChecks.cs`. Default ON. No EA tuning value
changes, no Sim is moved and no player order is touched. Applies to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `bedownmove` | `kBedOwnMove` | 49640 / 49641 / 49642 |
| `bedstartnull` | `kBedStartNull` | 49644 / 49645 / 49646 |

Slots 49640-49659 are this block; the rest are spare.

## bedownmove

[verified, decompiled] Beds, charging stations and pet bowls give up an owner on `HouseholdSimsChanged(kSimRemoved)`. A
whole-household move (`Lot.MoveOut`, `Household.SetLot`) fires no such event, so `BedData.Owner` and `Sim.Bed` keep pointing
at the old lot.
- The movers: `BedSleep`'s scoring multiplies every other bed by `kAutonomyScoreMultiplierForBedAwayFromOwnedBed` (0.01)
  until the player orders each Sim to bed once.
- The next family: autonomous `BedSleep` needs a part with no owner or the Sim's own, so an owned single bed is never used.

EA clears the owners for one kind of move, `LotManager.OnMovedInVacationWorld` from a base camp, which shows the intent.

Fix, all through EA's own `RelinquishOwnership`:
- After `Lot.MoveIn` (not on load), the lot's objects drop owners who do not live there. The lots of the movers' old beds
  drop those movers.
- At world load the same test runs on every residential lot, for owners who left before the fix or while not instantiated.
  It needs proof: the Sim has another home, or another family lives on the lot. The active family is left alone while it
  is on a trip.
- `BotChargingStation` gets back its household event at load. EA subscribes it only in `ClaimOwnership`; `Bed` and `PetBowl`
  re-subscribe in `OnStartup`.

Kept: every Sim listed in the lot's household or whose (virtual) home is the lot, and any service Sim, such as the butler.
A household that moves out and back to the same lot keeps its beds.

## bedstartnull

[verified, decompiled] `Bed.OnStartup` runs `Owner.Household.HouseholdSimsChanged +=` with no null test. `PetBowl.OnStartup`
and `Bed.Dispose` have one. An owner with no household throws there on every load, and the parts after it are not subscribed.

Fix: such an owner is hidden from EA's body and put back after it. Who gives up a bed is `bedownmove`'s decision.

Counter 49643 is the part of `fixed` cleared at world load.

Sibling sweep: door locks have the same shape and are handled by `doorlockowner` (docs/582, on).

## Proof status

No verdict yet. In the 2026-12-22 load the game gave no reply after the repro's own first step, a `clock_hour` jump of 23 hours right after an earlier one: the log's last lines are stall-watch reports of the sim thread busy in script (`no Simulate iteration finished`), no dialog line and no crash. [inferred] it was still working off the skipped day's alarms. Neither case needs an hour, so the repros no longer jump; they wait until the game answers. Forced repros, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | Setup | Trigger |
|---|---|---|
| `bedownmove-force` | an NPC household, one member who owns a bed through EA's ClaimOwnership, and a free residential lot | the household moves with EA's Lot.MoveOut and Lot.MoveIn |
| `bedstartnull-force` | a copy of a bed, owned by an NPC | EA's Bed.OnStartup while the owner has no household |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0, switch read back. `undo` restores what the test changed.

Repro built, not yet run in game.
