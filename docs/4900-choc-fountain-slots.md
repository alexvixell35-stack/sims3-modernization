# 4900. Chocolate fountain slot reservations (chocfountainslots, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `chocfountainslots` (tuning `kChocFountainSlots`), default ON. Source
`mods/ts3fixes/src/ChocFountainSlots.cs`, check `Fixes.ChocFountainSlotsCheck run|result` (`ChocFountainSlotsChecks.cs`).

## Bug

- [verified, decompiled `Sims3.Store.Objects.ChocolateFountain`] `OnStartup` adds the instance handler
  `OnPlacedInWorldHandler` to the static `World.OnObjectPlacedInLotEventHandler`. The handler tests `placed == this` only
  for the spoil part (dirty material, stink effect); then it calls `SetupRoutingSlots()` for every object placed anywhere
  in the world, on every fountain.
- [verified] `SetupRoutingSlots` ends with `mTableSlotsInUse.Clear()` whenever the fountain sits on a surface slot.
  `RouteToFountain` adds the slot it picked to that list once, before the Sim walks there, and `RemoveTableSlotInUse`
  frees it when the Sim is done. A clear in between frees a slot a Sim is walking to or standing at, so the next Sim
  picks the same spot. Nothing adds the slot back.
- [verified] `Dispose`, `Destroy` and `PreDispose` never remove the handler. A sold or deleted fountain stays reachable from
  the static list and runs the handler for every later placement (the leak half is also swept by `storeworldevents`,
  docs/557 section 4.2, which is off by default and runs hourly).
- [inferred] How often the engine raises the placed-in-lot callback outside build/buy is not measured (docs/200 lists it
  on the buy placement path). In build/buy the clock is paused, but a Sim that took a slot before the player opened buy
  mode still holds it after the exit.

EA's intent is clear from the code: the slots can only change when this fountain or the table under it moves.

## Fix

A swap of `ChocolateFountain.OnPlacedInWorldHandler`: EA's body runs when the placed object is this fountain or its
`Parent` (the table moved). For any other object the handler does nothing, so the reservations stay. A swap of
`ChocolateFountain.Dispose` removes the handler after EA's body (EA's own delegate: same target, same method). A fountain
that is already destroyed (handler left from a session before the fix) removes itself on the next placement event.

- Player orders: untouched. Only EA's own slot bookkeeping in its route code is kept.
- Scope: all Sims. No teleport, fake or save change.
- Cost: the hooks go in only when the switch is on at load; per placement event one object lookup per fountain, as EA.
- Unbounded worlds: per-fountain work; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 43000 | would: switch off at runtime, another object's placement cleared held reservations |
| 43001 | fixed: reservations kept |
| 43002 | errors |
| 43003 | handlers removed (Dispose or a dead fountain) |

## Proof status

Forced repro `chocfountainslots-force`, queue `tools/harness/queues/force-chocfountainslots-1222.json`. The setup buys a
dining table and a fountain, puts the fountain on a free table slot (`ParentToSlot`) and runs EA's `SetupRoutingSlots`.
Each arm reserves one slot as `RouteToFountain` does, then raises the engine's own callback (`World.OnObjectPlacedInLot`)
for a bystander object on the lot. Off must show the reservation cleared (`would` 43000), on must keep it (`fixed`
43001), errors 0. At the end the fountain is destroyed and its handler must be gone from the static list. Needs store
content (the chocolate fountain); without it the setup step fails and the job is N/A. Built from code, not yet run in game.
