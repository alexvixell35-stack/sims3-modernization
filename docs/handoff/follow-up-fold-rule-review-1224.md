# Handoff: rule-review fixes on the follow-up fold (merge/follow-up-fold-1224, 2026-12-24)

Code and tests only. Nothing built, run or pushed. All five findings handled; base 65a3bb4212.

Commits:
- 10aa36bc4f ten far-Sim switches ON (Instantiator, TUNING_XML, six selftest pins, file headers)
- 989140e1c6 school bus kept at save: driver released and destroyed (`FsbDriverGone`)
- 62c659d9fb scene rows: save or switch off is not a row failure (`ScnSaveFlush`)
- 897b310745 lease clocks restart after a 5 s gap in checks (`FarLeaseCore.Resumed`), plus the selftest follow-up
- this commit: farlease test case moved inside Main, this note

Next:
- Build ts3fixes; run selftests farview, farwalk, farlease, farsceneact, farsceneyard, farschoolbus and cloudinggates; mutants at the fold.
- In game: far-Sim queues whose baseline arms assume these switches OFF (set them explicitly); school bus with a save while a rider is aboard,
  then load; pause and Buy mode with a live lease.
- Open: what `Car.Destroy` does to a Sim still aboard is not read. `FarSceneAct` terrain rows (sea, sand, snow, Sim target) are not built
  (count `stub`); not a switch dependency.

Switch needs (all ON now): farscene needs farview; farsceneact, farscenegroup, farsceneyard and farscenelease need farscene; farscenepacks needs farsceneact.

## Third far-Sim review fixes (2026-12-24, after 95b64da073)

Not built, run or tested. No selftest case or source check added (context cap).

- Fixed: per-record try in F2 (`ScnFrame`), lease (`FlsCheck`) and yard (`YrdWatch`) loops; `ScnStep` hands off a Sim an
  unload take or desim walk holds; `FsReset` flushes the school bus; `FsaObjBool` caches the MethodInfo.
- Save question (read only): no save-loss path found. `DsBeforeSave` lists `sFt4Desc` ids in `SaveMake`; a Sim still
  "going" reads as no Sim, try 1 of `DsMake` can fail on it, `DsBuild` waits a tick, try 2 builds. Assumes `CanYield()`.
  Takes with no home stay bodiless by design (`DsDecide` odd).
- Left: `VwReset` clears `sScnL` without showing (new world only, by code reading); `FsgFrame`, `ScnTry`, `FsaSweep` and
  `FsaWatch` share the frame's try; a throw in `ScnMove`/`FsgMove` is covered by the cast's `finally`.

## Travel save and per-record follow-up (2026-12-24, after 0dfb91faf4)

Not built, run or tested.

- Yield: every EA save path sleeps just before the forwarder [verified, decompiled: `OptionsModel.SaveGameSynchronous` before
  `SaveGame` (menu, Save As, autosave, quit, move, Passport); `GameStates.SwitchWorlds` / `EditOtherTownSwitchWorlds` before
  `SaveTravel`]. So `DsBeforeSave` can wait. NRaas Saver goes through `OptionsModel.SaveGame` (docs/25).
- Fixed: travel or unrefusable save shows hidden scene Sims (`ScnTravelShow`); drain before `SaveMake` covers `sFt4Desc`
  bodies; no scene cast under the save barrier; per-record try in FsgFrame, FsaSweep, FsaWatch, ScnTry's lot loop.
- Residual: other far takes (unload, yard handed) on a travel save still depend on the two build tries; if both fail the
  Sim is written without a body and logged "TRAVEL save written with" (`DsRefuse`).
- `VwReset`: clears only old-world records (holds no new-world Sim); unchanged.
- Skipped (context cap): selftest cases and source checks for 3e99c5654e..0dfb91faf4 and the per-record commit;
  `FarSchoolBus.cs` and `FarSceneYard.cs` full read.
- Next: build ts3fixes; selftests unloaddesim, farview, farlease, farsceneact, farsceneyard, farschoolbus, cloudinggates; add the
  source checks; in game: save and switch-off with hidden scene Sims and a live bus.

## Travel-save body loss (2026-12-24, after ef8c5d5ef0)

Not built, run or tested.

- A bodiless description is not lost: it is saved with its household. Home world load rebuilds every resident with a home lot and
  no Sim (`UdReinstateArm` / `UdReinstate`, UnloadDesim.cs ~467-530) [verified, read], if `unloaddesim` and `cloudedborn` are on.
  Not rebuilt by it: household / selected / unknown scope, away, dead, role / genie / imaginary friend.
- Open: vacation, university and future world loads never arm it (`ArmOn`), and far takes have no world check (`UhGate`). A Sim
  written bodiless there stays so unless EA makes it [not verified]. Reinstating there would also make Sims EA left bodiless, so
  it needs a design (a sidecar list of the lost ids).
- Fixed: travel / move / hold saves get three more build rounds (`UD.SaveRounds`, DsBeforeSave); the barrier runs `FpSaveFlush`
  (travel save and direct SaveGame skipped it).
- bugfix/farobj-park-pageout-1224: `SaveTravelHook` is unchanged here, so its `FarSaveFlush` line merges as is and runs before the
  barrier's `FpSaveFlush` (SaveHook has the reverse order; both run before any write).
- Still skipped: cases for 3e99c5654e..0dfb91faf4 and the per-record commit; `FarSchoolBus.cs` full read.
- Next: build ts3fixes; selftests unloaddesim, savebarrier, farsimpark, farsimlive, saveguard; in game: travel with a forced failed
  build (RepairLostSimTest) and return; travel and direct save with parked Sims; save on vacation.
