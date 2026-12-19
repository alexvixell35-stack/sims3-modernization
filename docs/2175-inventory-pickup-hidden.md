# 2175. A reset during an inventory pick-up leaves the object hidden for good or out of every inventory (`invpickhide`)

2026-12-19, static (decompiled 1.67 scripts, confirmed with ilspycmd), built, **not run in game**. Switches `invpickhide` and
`invpickhidehh` (both off). Counters 11350-11353 (registry `fixes-11350`, reserved by hand; `kCounterSlots` 11400).
Code: `mods/ts3fixes/src/InvPickHide.cs`, rules `InvPickHideCore.cs`, self-check `tools/selftest/invpickhide`.

Claim marks: **[verified]** = read in the decompiled code and with ilspycmd; **[inferred]** = our reading, not yet seen in game.

## 1. EA's code

- `CarrySystem.PickUpFromSimInventory(Sim, ICarryable, bool)` [verified]: `Inventory.TryToRemove(target)` (adds the object to the
  scene at `Vector3.OutOfWorld`), `AddToWorld`, `SetHiddenFlags(HiddenFlags.Everything)`, acquire and enter the carry machine,
  `Request("PickUp")` (the clip; the object is parented to the hand at its event), then `SetHiddenFlags(HiddenFlags.Nothing)`,
  `Request("Carry")`. `PetCarrySystem.PickUpFromSimInventory(Sim, IPetCarryable, bool)` has the same order [verified].
- `GameObject.SetHiddenFlags` writes the engine flags and also the object's saved `mFlags` bits `HiddenFlagsModel`,
  `HiddenFlagsFootprint`, `HiddenFlagsDarkLot` [verified]. `AddToWorld` applies those bits again every time the object enters
  the world [verified]. Only `SetHiddenFlags(Nothing)` clears them; in the carry code that is only the line after the clip.
- A Sim reset reaches the interaction as `ResetException` at its next yield (the clip), so the line after it never runs
  [verified: `ScriptProxy.Simulate` catches `ResetException`, docs/04a].
- Reset of the Sim: `Sim.DoReset` -> `ResetParentingHierarchy(breakConnections: true)` only sees objects parented to the Sim.
  An object in the hand with no inventory parent goes back through `inventory.TryToAdd` with its hidden bits as they are [verified].

## 2. What the player sees [inferred]

- Reset after the hand event: the item is back in the inventory, but hidden. Placed from the inventory later it is invisible (and
  cannot be clicked); only another inventory pick-up by a Sim clears it. The bits are saved with the object.
- Reset before the hand event: the item is in no inventory and parented to nothing, at `OutOfWorld`: it is gone.
- Triggers: a player reset, or any reset fix (ours or a mod's) that hits a Sim during the ~1 s pick-up clip of an inventory
  object (snack, drink, book, toy, potion; pets: their inventory toys).

## 3. Fix (switch on)

`InvPickHideHook` wraps both methods. On a normal return nothing is done (EA's result). Only when EA's method threw:
- the object's hidden bits go back to what they were before the call (`SetHiddenFlags` with those bits);
- an object that was in the Sim's inventory before the call and is now in no inventory and parented to nothing goes back into
  the Sim's inventory through EA's `TryToAdd`.
The exception is then rethrown, so EA's reset runs unchanged. Any error in the fix is counted and swallowed (the rethrow stays).
`invpickhidehh`: needed too for household and selected Sims (the fix changes their inventory and saved object flags).

Counters: [11350] pick-ups put right after a throw, [11351] seen with the switch off (or hh off), [11352] errors, [11353] of
[11350] objects put back into the inventory.

## 4. Repro (not built yet)

A Sim with a snack in the inventory; queue "Eat" from the inventory; reset the Sim from the agent the moment the carry machine
enters "PickUp" (agent step on `CarryStateMachine` state). Off: the snack is invisible after it is placed from the inventory, or
missing; on: [11350] +1 and the snack is visible in the inventory / world.

## 5. Mod overlap

None found: no NRaas, simler90 or zoezoe code touches `PickUpFromSimInventory` (grep of their sources). NRaas reset tools reset
the Sim the same way EA does and leave the hidden bits.

## 6. Same shape elsewhere (leads, not fixed here)

`SetHiddenFlags(Everything)` ... yield ... `SetHiddenFlags(Nothing)` also appears in ToyBoxToy, Newspaper, ClothingPileDry,
StuffedAnimal, PhoneCell and others (grep). Each needs its own read of what a reset leaves; see the lead list of this hunt.
