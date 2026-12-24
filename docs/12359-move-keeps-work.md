# 12359: murals, certificates and beekeeping boxes keep their state in a move

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MoveKeepsWork.cs`, repro steps `mods/ts3agent/src/plugin/Handlers/ForceMoveKeepsWorkHandlers.cs`. No tuning value changes and no number of our own. All three switches are ON by default: EA bug fixes. The hooks always go in, the switches are read per call.

## Cause, the same for all three

A move with furniture, the library and a trip make new objects and copy the state with `ExportContent` / `ImportContent`. These three kinds write nothing of their own there.

## Fixes

Each switch writes its own keys after EA's export and reads them back after EA's import. EA looks keys up one by one, so a game without the mod does not see ours, and an export without them loads as before. The state is written only when the switch is on at the export, and read only when it is on at the import. Buy mode's copy of one thing stays new, as in EA's game.

| switch | keeps | counters |
|---|---|---|
| `muralmove` | picture, stage, masterpiece mark, size, kind, painting time; a painted mural still can't be picked up in live mode | 118261-118263 |
| `certificatekeep` | skill (and with it the picture), owner, date | 118264-118266 |
| `beeboxmove` | happiness, cleanliness and hunger of the bees, the honey and wax inside | 118267-118269 |

- **Certificates in a move inside the town were never lost:** EA carries the certificate itself there. The fix counts for the library, a trip and a move to another town.
- **Owner not found:** the certificate shows its picture, "View" is not offered, nothing throws. If a copy of a household is placed while the original lives in the town, EA gives the copies new ids; the certificate then names the original Sim.
- **A full box** (five jars) stops its honey alarm as EA's own step does, in the lot's alarm list as well as the global one. EA's step looks only in the global one (`beehivealarm`, docs/907).
- **Can the box be emptied after an import?** Only its own reset does that. In the code for moving, lots and the library, the resets found are of Sims and of things in use that EA carries itself. Read, not tried.
- **Can murals be packed?** EA asks the catalogue flags of each one. The repro prints the answer ("EA packs it"). One that can't be packed stays behind; for it only a copy of the lot counts.
- **What is already blank can't be brought back:** nothing in the save tells what it was.

**Downside:** a move no longer gives a beekeeper fresh, clean and fed bees; dirty or angry ones stay so. The mood shows up to 30 Sim minutes later, by EA's own update. The smoke effect is not kept. A save or library file holds a few more values than before.

## Repros (queue `movekeepswork-1223`)

- `muralmove-force`, `certificatekeep-force`, `beeboxmove-force`: one real thing of each kind gets a state, then every field is compared after EA's packing call (`GameObject.CloneObjects`; not for certificates), after one thing's export and import as an inventory makes it, and after EA's export of the whole home lot. The part of the thing in the lot's export is read back into a new one; the lot itself is not placed anywhere. Controls: buy mode's copy or the packed certificate, an export without our keys, a full box after packing, an unknown owner. They compare fields and do not look at the picture on the wall.
- SIMULATED in `muralmove-force` and `certificatekeep-force`: the mural and the certificate stand at the entry of the home lot, on no wall.
- `movekeeps-save`: packed copies go into the family inventory, the game is saved and loaded, and they are compared again. It does not test a library file, a trip or a real move with the move window.

## Other branches

#1683, #1733 and #1850 hook the same two methods of `GameObject`; #1715 hooks `SculptureComponent`. Every hook runs the one below it first and then handles only its own kinds under its own keys, and our installer stacks different hook classes on one method, so the order does not matter. This is read in code, not built together. The shared lists (switch table, slot count, swap list, registry) will conflict in text: keep all rows and the highest slot count.
