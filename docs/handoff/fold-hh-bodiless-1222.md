# fold-hh-bodiless-1222: household Sim without a body at save time

Status: **built, not run in the game** (branch `bugfix/fold-hh-bodiless2-1222`, off `0a42045cb2`). Unloaddesim and clearnpc selftests and check-docs-code pass; the full incremental selftest-all, gate-check, mutants, static review, build registration and queue are NOT done. The sections below the decisions are the earlier design, kept for the reasons.

## Rodney's decisions (2026-12-22)
1. Household Sim whose body our code lost, not repairable, no home lot: refuse the save, with an in-game notice that says what is wrong and recommends loading the previous save. Never placed on another lot.
2. A household member missing but not removed by our code: not now, no check built.
3. Trips and town moves (the game ignores a refused save): keep saving, warn in the game.
4. `kClearLostNpc`: at most 3 lost NPCs per save; above that the save is refused and none is cleared.
Settled before: a safety copy before any reset.

## Built
- Cap: `ClearNpcCore.kMaxClear = 3`, checked in `Plan`.
- Switch `hhbodiless` (`kHouseholdBodyRepair`, **default True**, as other clouding switches in the fold; 0 = as before). `HhbSave` (DesimSave.cs), core `UnloadDesimCore.HouseholdFix`: repair (`DsMake` try 1 and 2), then reset (home lot only, player's own game save only, old save copied first through the `CnCopy` copy-only save), else lost. Ids = `sDs` plus `sFt4Desc`; unknown scope counts as household.
- Flow for a failed repair with a home lot: first save refused and copied, next save under the same name resets (notice names the Sim).
- "Your previous save is intact" is said only when a file of this save name is there at the refusal (Save As deletes an old file before our hook); else "load your last save again".
- Trip, town move, travel hold: repair only (no copy possible, so no reset), written with a warning.
- `UdAway` accepts a null home.

## Not done / game test needs
- No counters (design wanted 4), no correctness queue, no `builds.json` entry, no change-ledger row, PLAN.md not updated.
- Test needs: an agent step that takes the body of a test household Sim (with and without home, repair forced to fail), then game save twice, a trip, and a switch read-back of `hhbodiless`. Check the trip warning is still visible after the loading screen (it may not be), and that the copy-only save writes nothing.
- On a background save a reset never runs (refused until a player's game save copied the old file).

Order decided by Rodney (2026-12-22): repair, then reset, and only if both fail refuse the save. Household = household, selected and unknown scope. The longer rule is in `clouding-fold-1221.md`, "Rodney's rule for household Sims in the same case".

## What the fold does today (read in the code at 183504fce0, not run)
- `DsHouseholdSave(true)` (DesimSave.cs) makes a missing member with `Instantiate(home entry point)` and `SetObjectToReset`. This is already the reset step. `UD.HouseholdMake` tries it once per save; a member still missing goes into `hhLost`, and `DsRefuse` refuses with a notice that names the Sim.
- It looks only at claims in `sDs` whose description is in the active household or is the selected Sim.

Holes, where the save is written without the Sim:
1. A far record (`sFt4Desc`) of household scope that `sFt4.Flush` did not rebuild: `DsHouseholdSave` does not get these ids, and `DsDecide` answers `kRsScope`, which `SaveMake` only counts.
2. A claim with no household (`d.Household` null, so unknown scope): also `kRsScope`. Only a read that throws gives `kRsUnsure` and a refusal.
3. A claim with no home lot: `DsHhSkip` is true for `home == null`, the claim answers `kHhNone`, and `HouseholdMake` counts that as fine.
4. A household member without any claim of ours is not looked at.
5. Trip, town move that cannot be stopped, and hold: written even with a Sim lost, because EA ignores a refusal there.

## Planned build
- Core, in UnloadDesimCore.cs: `HouseholdMake` takes two steps, `repair` and `reset`, and asks the claim again after each. Per id the outcome is repaired, reset or lost. A step that throws counts as failed and the next one runs. Each step runs once per save attempt, so there is no loop.
- Repair: `DsMake(d, 1)` (it takes the spot from `FrbAt`; the Instantiate hook gives back stash and car). Reset: the present body of the `DsHouseholdSave` delegate. Check `CreatedSim` between the steps, since a throw in `Instantiate` can leave a body behind.
- Ids: the union of `sDs` and `sFt4Desc`, for holes 1 and 2. A successful make must also end the far record (`sFt4.Drop`), as the `SaveMake` delegate does.
- Refusal: the existing `DsRefuse`. Its text should name what the player can do: go on playing and save again, or go back to the last save.
- `SbRunRedo` can run `DsBeforeSave` twice in one save: count and log an outcome once.
- Log per outcome: `hhbodiless: repaired|reset|REFUSED sim=... why=...`. Switch `hhbodiless`: `[Tunable]` in Instantiator.cs, `ShortcutOn` case in Fixes.cs, `sUhSw` list in FarTake.cs for the read-back. Off = today's behaviour. Counters: `node tools/registry.ts reserve fixes 4` (repaired, reset, refused, errors).
- Selftest: extend the A1 block in `tools/selftest/unloaddesim/UnloadDesimTest.cs` (it pins `HouseholdMake`) with repair OK, repair fails and reset OK, both fail = refused with the name, a second save that heals, and each step at most once per save.
- Repro queue: needs an agent step that takes the body from a test household Sim. No search for an existing one was made.

## Open choices, they can change save data
A. **Safety copy before the reset?** The rule in `clouding-fold-1221.md` says the copy of the old save must have succeeded first; the brief of this lane does not mention it. With it, the first save is refused and copied, and the reset runs at the next save. The copy-only call exists only on `feature/fold-clear-npc-1222` (4fe8bf9d4d, `CnCopy`), so this lane would have to start from there.
B. **Members we never removed (hole 4)?** Known reasons to have no body: boarding school, free vacation, passport trip, death, a placeholder (`UdAway`, `DsHhSkip`). Whether that list is complete is not checked. A missing reason would make a second body or refuse every save.
C. **No home lot (hole 3):** there is no place for a reset body. Refuse, or make the Sim at another lot? A homeless active household may be normal while moving; not checked.
D. **Saves EA does not let us refuse (hole 5):** written with a warning as today, unless decided otherwise.

## Merge note
`feature/fold-clear-npc-1222` changes the same lines of `DsBeforeSave`, `DsDecide`, `DsMake` and `DsRefuse`. Building on top of it avoids that conflict and gives the copy for A.
