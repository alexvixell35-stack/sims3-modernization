# 2157. Hot tub seats: arrivals take free seats, no overfilling, no evicting a player order (2026-12-22)

Switch `hottubseats` (tuning `kHotTubSeats`, **default ON**, water/beach rule 12-22). Code `mods/ts3fixes/src/HotTubSeats.cs`,
check `HotTubSeatsChecks.cs`, counters 28680-28687, forced repro `hottubseats-force` (queue `force-hottubseats-1222`).
Status: built from code, offline checks pass, NOT RUN in game.

## 1. What EA does [verified, decompiled HotTubBase.GetIn]

- `RouteToHottub` plans one route to every seat's routing slot with weights 5 (the seat `pickSeat` chose), 3 (free) and
  1 (in use). An occupied seat stays a candidate and can win the plan.
- `Run`: when the reached seat is in use, `MoveSimToDifferentSeat` pushes `ChangeSeat` onto the seated Sim (priority
  UserDirected, `AddNext`) whenever `FindNewSeat` finds any free seat, then waits until the seat is free. Household Sims and
  player orders are not exempt.
- `GetIn.Definition.Test` refuses only at `SeatingGroup.Count == UseCount`; `UseCount` (`mActorsUsingMe`) counts Sims after
  `StandardEntry`, not Sims walking to the tub. Several Sims are sent to a tub with one free seat; the late ones change into
  swimwear, walk, and then evict a seated Sim or fail.
- Harness run logs: 19 autonomous `HotTubBase+GetIn` action delays (avg 1.7 s, max 6.0 s), 8 GetOut.

## 2. Rule (autonomous / NPC side only)

(a) An autonomous arrival first plans to the free seats that no other arrival has claimed, with EA's weights (EA's own
`pickSeat` choice 5, the others 3). Only when that plan fails, or there is no such seat, EA's `RouteToHottub` runs unchanged
with its full list. If every seat is free and unclaimed, EA's method runs (same answer).
(b) The autonomous GetIn test also counts the Sims already running GetIn for this tub (not yet in its use list) against the
seats.
(c) An NPC's autonomous GetIn never pushes `ChangeSeat` onto a household, selected or unknown-scope Sim whose current
interaction is a player order (not autonomous): the NPC drops out through Run's own failure path, as EA does when no seat
is free.

A player order to GetIn (and a player-ordered Ask to Join) runs EA's code unchanged: never refused or redirected.
No tuning value, teleport, faked result or save data. Household Sims are included in (a) and (b) (docs/1024: exemptions only
for teleports, fakes and save changes), so there is no `hh` twin; (c) protects household Sims.

## 3. Hooks

- `HotTubBase.GetIn.RouteToHottub` and `HotTubBase.GetIn.MoveSimToDifferentSeat`: whole-method swaps that wrap EA's method
  (it runs as it is whenever the rule does not apply); installed from `ApplyTuned` only when the switch is on at load.
  At runtime off, the hooks only count (would counters).
- (b) rides the existing swap of `GetIn.Definition.Test` (`XwgHotTubHook`, SimbotWater.cs): `HtsTest` runs after it. That
  method is not swapped again. hottubseatposture (`HotTubPosture.EnsureSeatPosture`), hottubwoohoofx
  (`CuddleSeatedWooHoo.Cleanup`) and posturecastguard (`ChangeSeat.Run`, `Relax.DoFunExit`) touch other methods.
- Arrivals table: per Sim (object id) the running GetIn, the tub and the planned routing slot. An entry counts only while
  that Sim's current interaction is still that GetIn and it is not yet in the tub's use list, so a reset, a cancel or a
  failed walk drops out at the next read (no alarm, no sweep).

## 4. Counters

| Slot | Meaning |
|---|---|
| 28680 | (a) would (switch off): an autonomous arrival planned with EA's list while a free unclaimed seat existed next to taken or claimed ones |
| 28681 | (a) planned to the free seats |
| 28682 | (a) the free-seat plan failed, EA's list used |
| 28683 | (b) would refuse (switch off) |
| 28684 | (b) autonomous GetIn refused (tub full counting arrivals) |
| 28685 | (c) would keep (switch off): ChangeSeat pushed onto a household Sim's player order |
| 28686 | (c) ChangeSeat not pushed, the NPC dropped out |
| 28687 | errors |

## 5. Forced repro `hottubseats-force`

A hot tub bought next to the active Sim, ten spawned NPCs. Per arm: the active Sim and seats-2 NPCs get in by player
orders (one seat free). (c): an NPC's autonomous GetIn instance calls EA's `MoveSimToDifferentSeat` for the active Sim's seat
in a script task (EA's own wait loop). Off: ChangeSeat is pushed and the active Sim moves; on: not pushed. (a)/(b):
autonomous GetIn on two NPCs, then on a third while they walk (`InteractionQueue.Add` runs EA's test). Off: the third is
added, the first arrival used EA's list; on: refused, the first planned to the free seat. Line
`hottubseats force (switch off|on): ...; verdict: BROKEN|FIXED`, then `HotTubSeatsCheck result`.

## 6. Pre-mortem

- Two arrivals reach the last free seat at once: the second one's free list is empty (claimed), so EA's path runs for it and
  EA's own `MoveSimToDifferentSeat` decides as before (no free seat: no push, it fails).
- A seat freed while a Sim walks: EA's list would have allowed it; our plan is fixed at the start, as EA's.
- The (b) refusal relies on the table, filled only with the hooks installed (switch on at load).
- On a 4x or streamed world nothing changes: the table holds only Sims walking to a tub, keyed by object id.
