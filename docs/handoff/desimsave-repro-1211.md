# Handoff: desimsave-repro-1211 (2026-12-11)

Live tests for the release blocker in `desimsave-1211.md`. Nothing ran in the game yet.

- Queue `desimsave-baseline-1211` (1208z, no fix): `bp-desim-base-make` holds NPCs far (>= 2 or hollow) and saves Repro-Desim1211; `bp-desim-base-check` is a fresh start and load. **PASS of base-check = the bug shows** (a held NPC has a record and no Sim). Then every missing Sim's home pages in, 60 s of play, and a `report:` line that is not judged: read it. Armed as backlog 25-desimsave-baseline.sh.
- Queue `desimsave-fix-1211`: the same with `ts3fixes.package.desimsave-1211`, plus clouding off, travel, and the kept test save (Wayne Bumble, Culinary L2). Backlog 25b-desimsave-fix.sh.hold: release once the package is in game-copy and builds.json of this branch, bugfix/desimsave-1211 has its gate, and the dry-run is green (it was green with the 1208z package in its place).
- `recloud-in:<lot>` does page in a home still clouded after a load [verified: CloudedRecloud.cs takes a save-load deferred row out of the sliced path and calls CbPageIn; CbPageIn binds it against the held reader].
- npc_ledger: hard = existence, household, home, job, age, relationships, resident count; needs are reported only. The travel check skips age_days (game days pass).
- load_save: an agent that answers from outside a world for 60 s in a row, or a dialog up for 60 s, fails the wait. [inferred] that the agent never answers for 60 s in a row during a healthy load (save-reload.ts relies on the same).
- 26 npc-ledger and 4 repro-loop mutants killed.

## Next agent (nothing of this is started)
Baseline armed as backlog `25-desimsave-baseline.sh`. The fix build exists: `ts3fixes.package.desimsave-1211` f7be8cd4603c (a445f804e, bugfix/desimsave-1211), file in game-copy; copy its builds.json entry to this branch.
1. FIRST fix job, mid-fade: hold NPCs, then save with an NPC fading out, without waiting for the fade (UdFade in UnloadDesim.cs and FarTake.cs:111-115 fade with `FadeOut(false, true)`; EA disposes one tick late). Find or build a trigger (agent op, test only), save in the same step, fresh start + load: the NPC exists, no "Save not written" dialog. Settles I-836-1/2 (docs/51). The save must not be paused if that stops the fade.
2. Cost job: at least 20 held NPCs, one save; read back the `desimsave:` line's `made` and `ms=` (stage 0 of the direct-save design). Rounds of farnpc + recloud-npc hold about one NPC each, so 20 needs another way to hold many.
3. fix jobs logRequire `desimsave: held [1-9].* made [1-9].* refused 0 simless-by-us 0 kind=save` (travel: `kind=travel save`) and, after the load, `desimsave: load census simless-by-us 0`; logForbid `desimsave: save REFUSED` and `TRAVEL save written with`. The kept-hold lines of 1208z (`kept held through the save flush`, farstate `kept=[1-9]`: repro step 20 of make and step 26 of travel) may not hold on the fix build, which makes the NPCs before the save: check before the run, and split the fix make repro from the base one.
4. Take `gateBranch` out of desimsave-fix-1211.json (test build, coordinator), dry-run.
5. Arm it: the watchdog only starts `<digits>-<name>.sh` (idle-watchdog.ts backlog()), so `25b-...` would never start: use `26-desimsave-fix.sh` with the sidecar `26-desimsave-fix.json` = `{"after": "chain desimsave-baseline-1211 END"}`.

## Fix queue armed (2026-12-11, not run yet)
Backlog 26, waits for the baseline chain's END; supersedes the "Next agent" list above. Agent `ts3agent.package.desimsave-fix-1211` (new op `desim_save`, test only), no gateBranch.
- `bp-desim-fix-midfade` (first) + `-midfade-check`: 2 NPCs destroyed and not disposed go through the fix's own `DsBeforeSave` (log `kind=probe`), then 3 more fade and the game saves in the same step (`kind=save`); none of either = FAIL. The probe calls the fix directly because EA's save yields one tick before our hook, so a Sim the test destroys may be disposed by then [inferred].
- `bp-desim-fix-cost` (last): `save_ms` of the second save (nobody faded by the test) and of the third (>= 20 faded out, else FAIL) are in the `timed-save` steps; making time is `ms=` / `made` in the `desimsave:` log line.
- All fix jobs forbid a refused or threw line; save, travel and load lines are required. `load census simless-by-us 0` counts any resident without a Sim whose home is clouded, so an EA-made gap would fail it [verified: UdReinstate].
- Not built: a trip started mid-fade (the fade ends long before a trip's save).
