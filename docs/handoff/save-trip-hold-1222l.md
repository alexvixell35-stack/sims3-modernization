# Handoff 12: save-trip-hold-1222 (context cap, WIP)

## FIRST: urn already linked, counted "not attached" (coordinator, found by reading 7950b9f638; not confirmed, not fixed) `BuReattach` (CloudedBornUrn.cs ~253) links `DeadSimsDescription` before the steps that can throw (~254-258). After a throw the urn holds its record but stays parked: an ordinary dead Sim passes `BuMayDestroy` (good urn destroyed), a household or live Sim ghost blocks the trip for nothing. Rule: loaded urn `DeadSimsDescription == p.Desc` = fine, no block, no destroy; one shared test used by `BuTripRefuse` and `BuMayDestroy`; a selftest case each (throw after the link: urn kept, trip goes). Note `BuMayDestroy` currently allows that case (`f.DeadSimsDescription != p.Desc` refuses only another record), and the `bu-lasttry` destroy cases rely on a throwing `sCiUrnMaterial` after the link, so they need a new way to fail. Other block cases unchanged. 
## Done
- ts3fixes compiles (`node tools/setup/build-fixes.ts`, exit 0, refs-resolve-check clean). Fixes: `var` for Inventory, `kCloudedUrnTestOps` in TUNING_XML.
- Point 4: cancel points did exist between destroy and travel save: `BoardOrig` (EA's boarding check can refuse or throw), then
  `SwitchWorlds` up to `SaveTravel` [verified in source]. Destroy moved out of `ThHold` into `SbRunOnce` (travel only, after the
  `DsRefuse` return, before settle), one `Simulator.Sleep(0)` after it. Marks are cleared by a failed hold, a refused boarding and
  any non-travel save (`BuUnmark`).
- Window left: the travel save itself refused or failing after the destroy (`CslSaveRefuse`/`SgRefuse`/EA write error). The full copy holds the urn.
- [inferred] the destroyed native object is absent from the travel save (destroy may be deferred; one frame plus the settle given).

## Left
- `tools/selftest/saveaudit/run.ts`: NOT updated, expected red. Add `BuUnmark`, `BuDestroyDoomed` to the `bu` method list (drop
  `BuDeleteDoomed`); stubs `CloudedIc.KeepFrom/Carry`, `SgTripSave`, `BuUnmark` in th-board/travel-fare/th-hold stubs. Cases: copy
  answer 2/-1/0/throw and KeepFrom 0 destroy nothing; urn not destroyed at copy time; repaired = no destroy; wiring: call sits in
  `SbRunOnce` after `DsRefuse`, not in `ThHold`; refused boarding and game save clear marks. Mutants `delete-without-copy`,
  `no-copy-again`, `mark-stays`, `keep-travel`'s `BuDeleteDoomed` stub are stale.
- Fare and visa selftests already exist (`travel-fare`, `visa-days`). Copy read-back: add in `native/ts3native/clouded-test.h` op 18
  block (read `g_swKeepDst`, compare "old save"), rebuild.
- Register builds (ts3fixes `build/ts3fixes.package`, native 0.36.373-saveaudit1222b), lineage save-audit-1222; repin note.
- Ledger/docs rows, design doc urn-rule text, changed-scope selftest-all (no TIMING).
