# proof-fireparty-1231: clouding on-proof for party and meteor

Queue `tools/harness/queues/proof-fireparty-1231-ea.json` (WRITTEN, NOT RUN, about 35 min, estimate). Package `ts3fixes.package.fireparty1231-ea169` (sha256 12a60adb13eb..., copied to game-copy; native and agent pins stay clfinal1231d).

| Switch | Trigger | Proof |
|---|---|---|
| kCloudedNpcParty | loaded NPC homes re-clouded, then EA's bonfire party | `npc party home ... paged=1` (CloudedSpawnerSweep.cs, SwPartyPage) + `party-state ok ... born-homes 0` (new test-only check); paged=0 or born home = FAIL, no party or unborn host = HOLLOW |
| kCloudedMeteorSkip | existing repro `clouded-spawner-ol` (meteor op) | `meteor draw loaded-only lot=0x...` (CloudedSpawnerSweep.cs, MeteorHook) + roundtrip differs 0. Rocks stay; not checked |

## kCloudedCatchUpFireDamp: feasible by source, job NOT built (context cap)
- [V] IL, EA 1.69 Sims3GameplaySystems: `Fire` is a GameObject whose `OnLoad` restarts its full-fire effect, so a fire is meant to survive a save. `FireManager` is persistable. Not proven in game, and no burn-out or save refusal check was read [I].
- [V] `start_fire` takes object, sim or x,z (StoryHandlers.cs:571) and calls `FireManager.AddFire(pos, true)`; it needs an active Sim with a home lot.
- [V] No existing op gives a far lot's position or says whether one lot is in the save list. `catchuppick` (CloudedCatchUp.cs:548) only picks lots with plants; `saveload-roundtrip` prints counts only. So the job needs two test-only ops and a new ts3fixes build.
- To build: (1) op `firepick`: from `sCbMarkClasses`, a loaded lot with no household, vacant or tagged venue, no Sim on it, not `CxRefused`, far from camera and household Sims; `AddFire` at its centre; set `sCxPick`; print lot id or none. (2) op `firelisted`: is `sCxPick` in the list the last save wrote (CloudedSaveLoad.cs:601-625).
- Repro (model `clouded-catchup-sv`): move camera far, set_speed paused, firepick (hollow), `catchupstate` `fires=[1-9]` (hollow), save with Clouded.SaveLoad=1 in the queue ini, firelisted (hollow), `catchupstate` `fires=[1-9]` (hollow), reload, `catchupstate` `born=True` (hollow), `catchuppage` `born=True`, then log_match `fires-out=[1-9]` for that lot and `catchupstate` `fires=0 .*born=False` (no hollow on the last two). `fires=` on the catch-up line counts alarms fired, not burning fires: use the state line for fires=0.

## Unverified
- Build refs came from game-copy/assemblies; edition match with EA 1.69 not confirmed (the build's ref check reported 0 missing).
- Party: EA picks the host at random, so HOLLOW is possible. Guests are not checked. A party that pages in through another path than SwPartyPage reads HOLLOW.
- Audit fix 12-31: party sends 10 recloud-npc pairs (poll ends on out or refusal, maxS 60, ignored on failure), waits 5 s, checks the paged=1 line last; meteor checks a lot is out while paused and reads missing cause-effect data as HOLLOW (extra log_match step). The party-start hollow text also covers a thrown exception; read the step answer on HOLLOW.
- Meteor: `clouded-spawner-ol` FAILs its meteor step if EA takes the household branch (no draw).
- 12-31 later: clouded-spawner-ol waits now have progress guards and the dialog window is 900 s, re-armed before trip 1, new game 2 and trip 2; party throw no longer reads HOLLOW. test-audit write/start and queue dry run exit 0.
- No game run, gate, selftest-all or push.

## Fire damp job built (12-31 third pass)

- Re-audit fixes for party and meteor jobs: done.
- Test op `firepick` only (`firelisted` and the save-time set removed; born=True after the reload proves the lot was listed).
- Package `ts3fixes.package.firedamp1231-ea169` (lineage fireparty-ea169, registered with --no-repin so the party queue keeps its pin), built with assemblies-ea169 refs, refs check 0 unresolved.
- Repro `clouded-firedamp-sv`, queue `proof-firedamp-1231-ea.json` (WRITTEN, NOT RUN, about 15 min). fix-repro-check, test-audit write/start, dry run exit 0.
- Inferred, not seen in game: AddFire works while paused; a lot that is out runs no fire alarms; the home camera after reload does not page the picked lot in before the camera step (else HOLLOW at born=True).
- Selftests: 64 covering run.ts, 62 exit 0 first pass; householdexempt fixed (firepick line listed in sites.json, rerun 0). rhquery still FAILs its "records written before the list closes" pin: the line it pins (`int listed = CloudedIc.Mark(2,`) is already there at 7a8b2296eb, before this work. Not fixed. No gate, selftest-all, push or game run.

## Fire damp audit fixes (12-31 fourth pass)

- Queue pins `ts3fixes.package.firedamp1231b-ea169` (lineage fireparty-ea169, --no-repin; party queue unchanged).
- `clouded-firedamp-sv`: 20 s burn before the save; `hold` after the load (keeps the background fill off; `catchuppage` pages directly); last state also needs `firecount=0`.
- `firepick` moves to the next lot when `AddFire` gives null. Scene is forced / stress (rare in normal play): the lot is loaded and burning at the save and the load leaves it out; a burning lot is never re-clouded.
- NOT RUN. Inferred: the fire is still burning after the 20 s (else HOLLOW before the save).
