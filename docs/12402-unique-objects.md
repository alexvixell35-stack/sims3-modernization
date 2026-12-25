# 12402: a lost Pangu's Axe (or Eye of Horus) can be had again

Status 2026-12-25: decompiled, built; first game run `r44-new01` (see Tests): `uniqueobjectfamily` proven, the other two to be run again. Code: `mods/ts3fixes/src/UniqueObjectBack.cs`.

A household gets Pangu's Axe and each Eye of Horus once. `Household.UniqueObjectsObtained` holds a mark for each. The item in buydebug is EA's spawner, as in the tombs: in live mode its model is hidden, and it shows a real axe only when the active household lacks the mark.

| Switch | EA | Now |
|---|---|---|
| `uniqueobjectback` | `UniqueObject.Destroy` takes the mark back only when the owner's Sim exists and has a household at that moment. Otherwise the axe is gone, the mark stays, and every spawner stays empty for good. | The mark of a lost object is taken back; spawners give a new one. |
| `uniqueobjecthome` | Before the trip home, `MoveToInventory` gives an axe that lies in the world or the family inventory to its owner. An owner who left the trip early has no household: his inventory destroys the axe as if he were an NPC, and the mark stays. An owner without a Sim throws, which stops the trip home. | An axe in the family inventory stays there, any other goes to a member who is still on the trip. |
| `uniqueobjectfamily` | On a second trip to the same world, `ImportTravellingHousehold` takes the travellers out of the household, unpacks the family inventory, then puts them back. In a household without Sims the axe loses its owner, and `ExportContent` leaves out an axe without an owner: it does not come home, and the mark stays. | The axe keeps its owner while a travelling household is unpacked. |

## uniqueobjectback: when

- One game minute after a world has loaded (then EA's spawners are asked again), and on leaving build/buy mode, before EA asks them.
- Active household only. Never while travelling or moving, never in a vacation, university or future world, and only when every member has a Sim in town (not with a child at boarding school).
- The mark stays when any such object belongs to the household or lies in one of its inventories, when its owner is unknown or has no household, or when nobody owns it and no spawner made it.
- Besides the engine's object list, the inventories of every member and of the family are read directly, because that list leaves out an object made in the same tick.
- An object that belongs to a member of another household is that household's.

## uniqueobjecthome: what EA does not destroy

- An axe carried by its owner stays with him, also when he left the trip early.
- Only an axe in the world or in the family inventory is at risk, and only when its owner left early or has no Sim.

EA destroying it was seen in game with `earlyrelic-forced` of #1191 (job r30-big01, `relic` and `relicfamily`: destroyed). `earlyrelic` (docs/12308) covers the early leaver as well; with both in, either one saves the axe. Only `uniqueobjecthome` covers an owner without a Sim: r44-new01 showed EA's error there.

## The trip out, step by step

A player lost the axe on a trip to China; it had been in "the inventory". Read for an axe that a travelling Sim carries, no step was found that loses it:

- Packing (`HouseholdContents.CreateInventories`, `ExportContent`): refused only without an owner; being put into a Sim's inventory always sets one.
- Unpacking (`Inventory.ImportContent`): the object is made and started up, the owner's number is read, then it is added without the NPC purge and claimed by the Sim.
- `LoadWorldBuilderData` destroys only objects without an owner. The spawner number does not travel, so a spawner in China cannot take the carried axe for its own.
- An axe of a Sim who stays home is not packed; it stays in the saved home town. A tomb in China stays empty meanwhile, because the mark travels.
- A cancelled quest destroys only its own set-up object (`Opportunity.Cleanup`).

The family inventory is the exception (`uniqueobjectfamily`). Whether it was the player's case is not known.

## Omni plant seeds: nothing built

EA's rare faulty reward seed (`Quality.Any`, see `omniseedquality`, #1238) throws while the object is made: no plant component and no item component, so a Sim's inventory refuses it. If the object is still in the world when the game is saved, EA's load runs `OnStartup` again and sets it up as a Neutral seed (`mbInited` is not saved, the key is). An OmniPlantSeed made without data fills it in itself. So no way was found to a faulty omni seed in a Sim's inventory or after a load.

## Other mods

The hooks run the installed bodies, with and without simler90's core.

## Tests

First run, job r44-new01:

| Repro | Result | Cause |
|---|---|---|
| `uniqueobjectfamily-force` | passed, `BROKEN` off and `FIXED` on | |
| `uniqueobjectback-force` | `BROKEN` off, `BAD` on | The test made the axe and asked in one command. The engine's object list does not know such an axe yet, so the fix did not see it, and the test did not see the new one. In play a tick passes before both checks (`ExitBuildBuyMode` sleeps first). |
| `uniqueobjecthome-force` | `NOBUG` off | `earlyrelic` was on in the combined build and is now off for the call. A destroyed object also still counts as there until the command ends, so "destroyed" is now read from the listener that EA's `Destroy` removes at once. |

The repaired tests have not been run yet.

`uniqueobjectback-force`, `uniqueobjecthome-force`, `uniqueobjectfamily-force`, SIMULATED in one command each, queue `uniqueobject-1225`.

`uniqueobjectback-save` (same queue, built, NOT RUN) covers the check after loading, with real saves and loads:

1. SIMULATED start: mark set without an axe, EA's spawner placed, saved.
2. Loaded with the switch off: mark still set, spawner empty (`BROKEN`).
3. The same save loaded with the switch on: mark gone, the spawner shows one axe (`FIXED`).
4. The axe is put into the active Sim's inventory with EA's own add (no walk), saved, loaded: mark and axe stay, no second axe (`KEPT`).

The spawner is made by its name, `PanguAxeSpawner` (it is in World Adventures' name map, object 0x989721); if that fails, by a search by type. The setup line says which one worked. The fix finds the spawners by their interface, as EA does for others (`Queries.GetObjects<IMausoleum>`); the test compares that number with a search by class. Not covered by any repro: buy mode itself, a tomb, a real trip.
