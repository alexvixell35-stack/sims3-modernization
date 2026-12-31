# Handoff: time statue load/unload (2026-12-05)

Branch `gaps/time-statue-1205` (from `gaps/clouded-integ-1205`), docs/370 §61.

- Code: `mods/ts3fixes/src/CloudedTimeStatue.cs`, `CloudedTimeStatueCore.cs`; hooks: `CwtPin` / `CwtRow` / `CwtMarkStart`
  (CloudedWorldTypes.cs), `ApplyCloudedTimeStatue`, `CbFinish` tail, `CbStep`, `CbSaveFlush` (CloudedBorn.cs). Switch
  `kCloudedTimeStatue` default off.
- Builds: `native.clouded-timestatue-1205` (integ native, no native change), `ts3fixes.clouded-timestatue-1205` (--on kCloudedBorn,
  kCloudedVacant, kCloudedWorldTypes, kCloudedDesimStub, kCloudedTimeStatue), staged in game-copy under those names.
- Queue `tools/harness/queues/clouded-timestatue-1205.json` (not armed): `ol-clouded-timestatue`, `ol-clouded-timestatue-save`,
  `bp-clouded-timestatue`. Repros `clouded-timestatue-ol`, `clouded-timestatue-ol-save`. Harness op
  `Ts3Fixes.Fixes.CloudedTimeStatueCheck(state | verify | build | pagein | unresolve:<type>)`.
- Open: re-cloud page-out (keep or rebuild the sculpture, §61.3); ledger ids renumbered at the integ-1205b merge: I-660-51..53 -> I-660-80..82.
