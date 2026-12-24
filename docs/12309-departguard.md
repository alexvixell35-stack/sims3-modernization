# 12309: one bad Sim no longer keeps the family from being exported at a departure (departguard)

**Status:** built 2026-12-23 from code, NOT RUN in game. Switch `departguard` (tuning `kDepartGuard`), default ON (crash guard).
Source `mods/ts3fixes/src/DepartGuard.cs`, repros `mods/ts3agent/src/plugin/Handlers/ForceDepartGuardHandlers.cs` (agent command `departguard_force`).
Counters 116643-116652 (116652 spare). No tuning value, no number of ours.

## Cause

[verified, decompiled]

1. `GameStates.SwitchWorlds` calls `MiniSimDescription.AddMiniSims` and only then `Bin.ExportHouseholdForTravel`. `AddMiniSims` goes through
   every Sim of the town with no catch per Sim. `SwitchWorlds` has one empty catch around everything, and the game travels all the same.
   One error for one townie: no family in the new world. On the way home the same catch also skips setting the home world's file name.
   The switch for editing another town uses the same loop.
2. What throws: a parent entry in a family tree with neither a Sim nor a mini Sim. `SimDescription.Dispose` only clears the entry's Sim,
   the entry stays linked to the children. A family deleted from the library together with its lot (`Bin.DeleteLot` does not take the tree
   apart, `Bin.DeleteHousehold` does) leaves such entries behind. So does a horse sold at the equestrian center when the center does not
   keep her (it disposes her). `Genealogy.IsFatherSideUncle` / `IsMotherSideUncle` read that parent's sex with no test.
3. A second source: the baby of a pregnant foreign Sim whose mother has no Sim object.

## Fix

Five hooks, always installed from `Fixes.Apply()`, the switch is read per call.

- `UpdateMiniSim` and `FixUpForeignPregnantSims` (the mini record and the baby of one Sim) run under their own catch. The Sim that
  throws is skipped, counted and logged (step and type of the error, no name); EA's loop goes on. A new record that failed half-way
  was never listed, so the tree entry gets its Sim back and forgets that record.
- A pregnancy is ended only when a newborn of hers is really there (in a household or in the mini Sim list), so the same baby is not
  born again on the next trip. In every other case she stays pregnant, and a half-made newborn that is in neither place is taken out of
  the family tree again.
- `IsFatherSideUncle` / `IsMotherSideUncle`: a parent with neither Sim nor mini Sim is passed over (sex unknown, so neither side). All
  other parents are answered as EA does.
- `Bin.ExportHouseholdForTravel`: an error in the export of the family itself is logged (116650) and passed on, EA has no clean way back
  at that point.
- A reset request is never held back.

## Limits (said openly)

- A failing export of the family itself is only logged; the game still travels without the family.
- Twins: if the first newborn is recorded and the second birth fails, the pregnancy is ended and the second child is lost.
- The sold horse causes this only when the equestrian center cannot take her; that is a rare order.
- Empty spouse entries: looked for, no way found to make one throw, unchanged.
- Side effect that stays: EA writes the outfits for travel into the travel cache, as in every departure.

## Test

- `uncleguard` (docs of v0.3.5, on by default) already passes over an empty parent in `IsFatherSideUncle` and `IsMotherSideUncle`. In a game with it on, that one case no longer stops the loop; departguard then adds the catch per Sim for every other error (null parent entry, birth, record). The forced repro turns `uncleguard` off in both arms to show EA's own behavior.
- simler90's core mod has the same null check in its `IsFatherSideUncle` and `IsMotherSideUncle` (read in its decompiled code).
- Forced repro `departguard-force` (queue `force-departguard-1223`, about 8 min, estimate): EA's own `AddMiniSims` three times on an empty
  mini list of its own (town as it is = control, empty parent, null parent), so no record of the game is changed. List, both references
  of every family tree entry, the added parent and the game speed are put back after each pass (also after a throw) and read back.
  With simler90's core mod in the game (the test game has it) the empty entry stops nothing, switch off or on: its two uncle checks
  ask first whether the parent is somebody. The off arm then says so and rests on the null entry alone.
  Off `verdict: BROKEN` (both entries make EA's loop throw, fewer Sims seen than in town, 116643 up). On `verdict: FIXED` (nothing thrown,
  all Sims seen; empty parent: every Sim gets a record and 116649 rose; null parent: exactly the thrown-on Sims skipped, 116644 = 116646).
  NOBUG with a bad control pass = the town already had such a Sim. `setup:` = no verdict.
- Real trip `departguard-trip` (queue `trip-departguard-1223`, ALONE and LAST, about 20 min, estimate): saves as `Repro-DepartTrip-1223`
  first and travels only when `game_state load_file` is that file (EA's travel saves go to the current file; that a save-as makes it the
  current file is the reading of the agent's comment, NOT tried; if not, the job ends before the trip). France, 2 days, back at once.
  Family = humans (EA's trip takes no pets), pets checked at home. Residents = Sims with a home; service Sims and visitors are not
  counted. A birth, death or move in town during the trip would also fail "lost 0, new 0": read the line before blaming the fix. The scratch
  save is deleted at the end and after a failed step (not after a crash; the next run's first step deletes it).
- The trip shows only that a normal departure still works with the switch on, not that the guard saves a bad one; that is the forced repro's part.
- Earlier passed runs of the same trip steps: `docs/data/results/2026-10-18-queue-travel-all.md`.
- Test tool changed: `tools/harness/repro.ts` (`delete_scratch` now also works in "cleanup").
