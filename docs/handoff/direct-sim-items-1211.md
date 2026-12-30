# Handoff: direct-sim-items-1211 (docs/1004 row 23)

Switch `kDirectSimItems` (off, needs kDirectSimSave). An NPC with stashed items is saved direct; the items stay in the household's
family inventory (UdKeepState), with no item data of ours in the file.
- Same session: `sUdStash` gives the Sim its own items back; only a copy EA granted at that make (`sDvGranted`) is removed for it.
- After a load the list is gone: old items stay in the family inventory, the Sim has EA's new starter set. That set is never
  stashed (it goes with the Sim), so the count stays flat over save-loads with our mod.
- Without our mod: nothing lost; one starter set per NPC at the first load only, because the Sim then exists in the file.
  Going back and forth between mod and no mod can add one set per cycle.
- Starter set [read in the code]: phone, wand, broom, unlock items if none held; umbrella, cane, future items by chance; one or
  two books, child's toy, laptop / stereo by trait, vampire fruit up to a count, alien car always. Diploma if none. Pets: none.
- EA destroys any item not marked non-purgeable when it is added to an NPC (Inventory.cs:1183): UdRestore with TryToAdd lost
  those. Fixed behind the switch (TryToAddTemporary). The same call in UdKeepState's failure path is not changed.
- Stash is capped at 512 NPCs (UdKeepState); past it the items die with the Sim, as today. Not changed.
- Logs: 46 of 62 distinct fade lines had 3 to 10 items; the rest 0, some a second fade of the same Sim.
- A starter item the Sim used is still a starter copy and goes with the Sim.

Not done: live run, 5 save-load rounds in the game (the offline model passes), docs/1004 row 23 and docs/51, builds.json.
