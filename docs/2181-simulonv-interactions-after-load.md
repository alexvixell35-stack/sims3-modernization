# 2181. SimulonV collectable interactions after a save is loaded (simulonvload, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `simulonvload` (tuning `kSimulonVLoad`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/SimulonVLoad.cs`, check `Fixes.SimulonVLoadCheck run|result`
(`SimulonVLoadChecks.cs`).

**With this switch on, star dust and dark matter keep "Put in Inventory" and "Place" after a save and load.** These are
the Into the Future collectables a Sim brings back from the observatory's light travel. In the unpatched game both menu
entries are gone after the first load; only dragging still works.

## What EA does

- [verified, decompiled `SimulonVCollectable`] The class overrides only `OnCreation`: it adds the `ItemComponent`,
  `AddInteraction(PutInInventory.Singleton)` and `AddInventoryInteraction(IPlaceableObject_Place.Singleton)`. It has no
  `OnStartup` and inherits `AbstractArtObject.OnStartup`, which adds neither.
- [verified, decompiled `GameObject`] Init runs `OnCreation` for a new object and `OnLoad` for a loaded one, then
  `OnStartup` for both. `mInteractions` is `[Persistable(false)]`; the component list is saved.
- [verified, decompiled `ItemComponent`] `InteractionsInventory` is `[Persistable(false)]`.
- So a loaded collectable has its item component but neither interaction.
- EA's pattern elsewhere: 102 classes in the objects assembly add their `ItemComponent` and item interactions in
  `OnStartup`; this is the only one that does it in `OnCreation`.

## Fix

A swap of `AbstractArtObject.OnStartup` (method-body swap with an original stub). After EA's body, for a
`SimulonVCollectable` only:

- "Put in Inventory" missing from the object's interactions: added with EA's `AddInteraction`.
- "Place" missing from the item component's inventory interactions: added with EA's `AddInventoryInteraction`.

Details:

- A new object already has both (`OnCreation` runs before `OnStartup`), so nothing is added twice.
- With the runtime switch off the hook only counts (`would`).
- The swap goes in only when the switch is on at load. Other art objects pay one type test at startup.
- Save data: nothing new is saved; both lists stay unsaved, as EA has them.
- Not Sim-scoped: object menu entries only. No player order is blocked or redirected.
- Unbounded worlds: per-object work at that object's startup; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 29390 | interactions added again after a load |
| 29391 | would: missing with the switch off (left missing, as vanilla) |
| 29392 | errors |

## Siblings looked at

The lead scan (2026-12-22) read all 36 classes that do setup only in `OnCreation` (unsaved alarm, listener,
`AddInteraction`, broadcaster, task). No other class has this shape. `observatorymsg` fixes another member of the
observatory code and does not overlap.

## Proof status

Forced repro `simulonvload-force`, queue `tools/harness/queues/force-simulonvload-1222.json`. The agent step
`simulonvload_force` creates a dark matter collectable out of the world, empties its two unsaved lists (the state a
loaded save holds) and runs EA's `OnStartup` on it. Off must show 0/2 interactions and `would` 29391 up by 2; on must show
2/2 and `fixed` 29390 up by 2; errors 29392 at 0. A real save and reload is not part of the repro: it adds two full loads
per arm and needs the object placed in the test save; the list state is the same.
Built from code, not yet run in game.
