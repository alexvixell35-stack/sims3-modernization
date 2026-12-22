# Handoff: clouded save-complete (gaps/savesafe-a-1205, 2026-12-05)

State: docs/370 §54. Branch = re-cloud rc1k line (`gaps/f2-recloud-desim-1205`) + `gaps/savesafe-1205` merged (S2 wins:
`ClPrune` removed, `ClPrunePages` kept for orphan pages) + `CloudedSaveAll.cs`. Built and registered
`native.clouded-savecomplete-1205` + `ts3fixes.clouded-savecomplete-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedRecloud,
kCloudedDesimStub,kCloudedSaveComplete`). Queue `clouded-savecomplete-1205` (SV + BP) dry-run clean, NOT ARMED.

Next, in order:
1. **Arm `clouded-savecomplete-1205`** when the clouded chain allows. Hollow cases: the one re-cloud before the save is soft (no
   loaded lot RecloudDecide accepts); the required `same=1` line comes from the re-cloud after the save.
2. **Mod-off load** (not a harness job yet; queue.ts has no "load the previous job's save without our mods" step that also
   counts objects per lot). Manual, or a later harness job:
   1. after job 1, keep `CloudedSC-sv.sims3` (the end cleanup keeps saves it did not create? check `cleanup.ts saves
      --harness-only` first, or copy the save inside queue.ts's backup flow);
   2. a job with `ourMods: false`, `save: "CloudedSC-sv"`: it must load with 0 script errors and no crash;
   3. per lot object counts without ts3fixes: none in ts3agent today; add a ts3agent op (count `GetObjects` per lot id from
      the manifest of job 1) or compare against a vanilla save of the same game state saved the same way.
3. Measure the cost (pagein-ms per save, re-cloud hitches after the save) before talking about defaults.
4. Merge after `gaps/clouded-integ-1205`: conflicts expected only in CloudedBorn.cs hook lines, Instantiator.cs, build-fixes.ts,
   selftest-all.ts and docs/370 / index / PLAN / builds.json / repros.json (appended entries).

Open [inferred]: travel saves take S3's forced path (whether a forced `Destroy()` is out of the lot vector before EA's writer);
cost per save not measured; "record-skipped" lots in the brief are read as rows of the native set (born, vacant, re-clouded),
which is what EA's writer misses (docs/370 §53.1 W1).
