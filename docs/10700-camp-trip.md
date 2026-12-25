# 10700. Camp fridge, camp repairs and packing up after a trip (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CampTrip.cs`, checks in `CampTripChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The repro of `packcamp` is SIMULATED and makes no trip. At home it puts down a sleeping bag and a tent of the family and a bag without an owner, and gives one more bag to a Sim. Then it calls EA's step right before the packing twice, with the state of a return from the future. Exactly the first two must come into the family's inventories, once; everything else must stay where it is. `campfridge` and `camprepair` run in the home town: the home lot answers "base camp" for the length of the test, because EA asks only that field.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `campfridge` | on | 94000 / 94001 / 94002 | the nightly cleaning of community lots does not empty the fridge of the family that stays at the base camp |
| `camprepair` | on | 94003 / 94004 / 94005 | the nightly cleaning also repairs broken things and removes puddles and burnt floor at the base camp |
| `packcamp` | on | 94006 / 94007 / 94008 | sleeping bags the family put down come home from every trip, tents also from the future and from university; a tent a traveller carries stays with that Sim |

94009-94029 are spare.

## campfridge

- Cause: every night at 3:00 the game cleans the community lots and empties the fridge of whoever lives there. A travelling family lives at the base camp, so it is their own fridge.
- When: A family is on a trip to France, Egypt, China or the future and puts leftovers or ingredients into the fridge of the base camp. In the morning everything is gone, with no message.
- Fix: the fridge of the active household is left alone when its home is a base camp; the lot is still cleaned. The guard sits on the one form of `Inventory.DestroyItems` that only this cleaning uses, so moving out and the bin are not touched. Our own `easpreadlots`, which runs the same cleaning in small steps, had the same fault and now asks the same question.

## camprepair

- Cause: the cleaning picks base camps on purpose, but the two methods behind it leave alone what counts as home, and the camp is the home of the family for the trip.
- When: A shower breaks on the first day of the trip. It stays broken for the whole stay and is still broken on the next visit, and puddles and burnt floor stay too.
- Fix: at a base camp the cleaning runs with EA's own flag for "clean although it is home", and the repair step is done once more without the "not at home" test, by EA's rules for each object (in use, in the world). `easpreadlots` does the same. Holiday homes the family owns stay as they are: EA leaves those to the player.

## packcamp

- Cause: when a trip ends the game packs only tents, and only after a World Adventures trip. It also moves the tents other travellers carry to the first Sim.
- When: The player puts down a sleeping bag at the camp, or a tent in the future or at university, and the trip ends at midnight by itself. The thing stays behind.
- Fix: at the moment EA packs its tents, tents of the family (EA's own test) are packed after a trip to the future or to university as well, and after every trip the sleeping bags a traveller put down. EA stores who put a bag down; the bag goes to that Sim, a tent to the first Sim as today. A bag without that mark belongs to the lot and is never taken. A bag at a holiday home the family owns stays there. If an inventory refuses a thing, it stays where it is. Tents a traveller already carries stay with that Sim. Only a Sim the player controls gets a thing: the game destroys what is put into the inventory of anyone else, for example a roommate at university. The thing itself is moved, no copy is made, and what lies in an inventory is never taken, so nothing can come home twice.

## Overlap

- simler90's core mod replaces `LotManager.CleanUpLotsAndInventories`; none of these hooks is on that method.
- `fix/seasonkickonce` also hooks `Lot.MagicallyCleanUp`; both chain.
- `fix/fridgemultnohome` (#1606) works on the fridge's freshness, not on its contents.

## Looked at and left alone

- Fairy houses stay behind too. EA stores nowhere who put one down, so it cannot be told from one that belongs to the lot.
- Music players, fire pits and other portable things: no mark either, and a player may want them at the holiday home.
- Food is not taken home from the trip's fridge: EA skips that on purpose in both directions.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
