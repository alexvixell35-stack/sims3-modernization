# lostsim-recreate-1222: when the repair of a broken Sim fails, recreate it on its own record

Design only, 2026-12-22, no code changed. Branch `bugfix/lostsim-recreate-1222` from cdef412271. Background: `docs/handoff/lostsim-repair-1222.md`, Agent 6 to 9. Rodney 2026-12-22: if the repair fails, recreate the Sim with the same details; the player should not notice. A broken Sim is never simply removed.

[V] = read in EA's decompiled code or ours. [I] = inferred, check before building. EA files: `SimDescription.cs`, `Sim.cs`, `GameObject.cs`, `GlobalFunctions.cs`, `ScriptProxy.cs`, SimIFace `Simulator.cs`. The facts settled afterwards (`lostsim-recreate-facts-1222.md`, a to f) are folded in below.

## Verdict
**Option (a): keep the SimDescription object and its ID, replace only the part that stops the build, build again.** The body is made fresh every time anyway, so "retire the old record" is never needed. New next to `DsRepair`: a part of the record may be exchanged, one at a time, each with undo.

## 1. Why a repair can fail
How a failure shows:
- `GameObject.Init` runs `OnCreation`, `PlaceObjectOnLot`, `OnStartup` with no catch [V]. `ScriptProxy.SetLogic` catches only `ResetException` [V]. A script Init that throws ends as an engine create failure, and `GlobalFunctions.CreateFromKeyAndData` then makes a FailureObject [V, native half from docs/200]. `Instantiate` casts it to Sim and gets null [V]. So the cause is probably **not** in our "make threw" log line, and a throwing `OnCreation` does fail the build (open point (d) of Agent 2) [I until seen live].
- `CreateFromKeyAndData` leaves a FailureObject at the spot and `Instantiate` drops it without destroying it [V, GlobalFunctions.cs 314-343]; a throw in `Init` ending that way is docs/200 §8.2 [I-LR-1]. Ours only when all three hold: not in the list taken before the build, within 1 m of our spot, `mErrorText` starts with "Missing object resource instance Game". Then `Destroy()`; never touch an older one. `OnCreation` links the body early (Sim.cs 56396) [V]: clear the dead link before each try.
- After the body is made, `Instantiate` still runs the Homework skill, `OccultManager.SetupForInstantiatedSim`, cause and effect, `HealthManager.Startup` and roommates, without a catch [V]. A throw there leaves a linked, valid, half set up body. `DsHasSim` tests only link and object [V], so **today's repair and normal make can accept a half-built Sim**. The completeness test in section 4 closes that for both.

| Cause | Evidence | Fails again on the same record? | Safe default |
|---|---|---|---|
| Link to a dead body | `Instantiate` returns `CreatedSim` when set [V] | no, repaired today | none |
| No valid visible outfit | `Sim.OnStartup` unlinks and destroys [V] | yes, if no outfit is valid (the repair tries the others) | new Everyday outfit |
| Outfit table null or throws | `GetOutfit`, `GetOutfitCount` [I] | yes | same |
| Home, lot or spot missing, lot clouded | `DsMake`, `DsRepair` [V] | yes, until a loaded lot is used | active home's lot corners; household and home link stay |
| Household null | `Sim.OnCreation` reads `Household.SimDescriptions` unchecked [V] | yes | none: refuse |
| Career or school | `OnCreation` calls `CareerManager.OnLoadFixup`, `AssignSchool` [V]; `Career.OnLoadFixup` indexes the level table unchecked [V] | yes | set aside for the build, put back after; replace only a job that still throws |
| One skill, trait or travel buff | loops in `OnCreation` without a catch [V] | yes | take out only the entry that throws |
| Record part null (skills, occult, celebrity, life events, pets, chips, visa, relic, tomb, singing) | `Fixup()` makes an empty one when null; `TraitManager` null is not covered [V] | yes | empty manager, as `Fixup` does; its content was already gone |
| Pregnancy | `Pregnancy.Continue` in `OnCreation` [V] | yes | set aside, put back; still throws: refuse, never end a pregnancy |
| Occult or age state | `SetupForInstantiatedSim`, `AgingState.PreInstantiateSim` [V] | yes | none: refuse |
| Engine fault, or object creation switched off | `sCreatingObjectsAllowed`, failed resource [V] | yes, for every Sim | none: refuse, exchange nothing |

Motives, moodlets, position and queue are made with each body (`OnCreation`) [V], so they are not a cause on the record.

Control before blaming the record: if every build of this save failed, the engine is at fault; stop.

Do not call `SimDescription.Fixup()` itself. In a town started from a world file it also resets lifetime happiness and home world, and it touches outfits and virtual lots [V]. Copy only its null rules.

## 2. Options
| | (a) same record | (b) new record, references moved | (c) EA's own export and import |
|---|---|---|---|
| ID | same | `Init` calls `MakeUniqueId` [V]: every ID holder must change | household import remaps IDs unless it is a travel import [V] |
| Carried by EA | everything stays | constructor from `SimDescriptionCore`: name, looks, traits, favourites, wish, supernatural data; `Init` makes **new empty** genealogy, skills, career, occult, celebrity, life events [V] | `ExportContent` covers most of the record but reads managers unchecked [V], so a broken part can break the export too |
| Not covered | nothing | relationships, partner, household, role, service, urn, alarms, listeners, mod data keyed by ID | relationships and role are not in the per-Sim export [V] |
| Two records at once | never | during the move | during the import |
| Retiring the old one | not needed | `Dispose` drops relationships, jobs, pregnancy, household, partner, role, service [V] | same |

(a) is confirmed as safest. In (b) and (c) a missed reference is a silent loss. EA's travel return also merges into an existing record (`MergeTravelInformation`, called in `GameStates.cs`) [V callers, body not read]. For wishes and moodlets EA has `DnPExportData` and `TravelBuffs`, but both are filled from the living old body, so they do not help here.

(b) could only matter when the record object itself is unreadable, and then its sources are unreadable too. Not designed.

## 3. What survives with (a)
| | Result |
|---|---|
| Name, age, life state, bio, favourites, lifetime wish and happiness | kept |
| Traits, skills, books read, opportunity history | kept; only a single entry that throws is taken out |
| Career and school | kept; replaced only when the job itself throws |
| Relationships, partner, genealogy, household membership | kept, same record and ID |
| Selected Sim | control must go to the new body: check `PlumbBob.SelectedActor` [I] |
| Memories, celebrity, visa, tomb and relic counts, health | kept |
| Occult data, robot chips, pet data | kept |
| Pregnancy | kept, `Continue` runs on the new body |
| Ghost, death type, urn | kept. The dead are not ours in `DsDecide`, so no urn ghost is rebuilt |
| Role | kept on the record |
| Service | EA's body dispose removes the Sim from all services [V]; already so when the body died, as in today's repair |
| Belongings | not on the record. What `UdKeepState` stashed comes back through the Instantiate hook (`UdRestore`, `sUdStash`) in the same session; after a load it stays in the family inventory [V]. Items on a body lost without our stash are gone before we start |
| Far record (time, career, timed moodlets) | returned by `sFt4.Drop`, `DsCareer`, FarBuff, as in the `SaveMake` success path |
| Active wishes, opportunity in progress | lived on the body, new ones are made for a selectable Sim [V: `SetupSelectableSimManagers`]: **lost** |
| Other moodlets, motives, current action, carried item, position | lived on the body: **lost**, start values |
| Outfits | kept; one is added only when none is valid |

The losses already apply to every repair by `DsRepair`. Recreate adds only a new outfit or one replaced part.

## 4. Order of steps
New `DsRecreate(d, at)`, right after `DsRepair` failed to build (not when it waits for the copy). **Every** Sim needs the copy here, never-played NPCs too, because this step may change the record.

0. Gate: switch on, `sHhbGame`, `CnSureNow()`, `sCn.CopyThere(...)`. No copy: add to `sRpWait` and touch nothing; `CnCopy` runs in this refused save, the recreate in the next. Travel and move saves: never.
1. Stop on an engine fault, a null household, or a working body (`NoBody`).
2. Keep references: outfit table, job, school, each manager, pregnancy, default outfit key, `CreatedSim`.
3. Read test: each part in its own try. Null or throwing = suspect. Order: outfit, null managers, job, school, one skill, one trait, buffs, pregnancy.
4. Put the default in for one suspect, then `DsBuild` at a safe spot on a loaded lot. With no suspect, set the parts aside one after another in that order.
5. Build failed: keep the half-built body, `Dispose()` it in its own try, `AlarmManager.OnDispose(body)`, `EventTracker.RemoveSimReferences(body)`, link null (whether the engine disposes is unknown, I-LR-5); destroy this try's FailureObject, put the part back, `DsWait`, next suspect. Without that cleanup a second run doubles pregnancy speed (one hourly alarm per body) and orphans listeners [V]. Null managers stay filled until the final undo.
6. Build worked: **completeness test** (only for a body just built; older bodies keep `DsHasSim`): `Instantiate` returned without a throw, not null, is `d.CreatedSim`, and `CreatedSim` was null before the call; object valid, not destroyed, `sim.SimDescription` is `d`; not null: `MoodManager`, `BuffManager`, `Autonomy`, `Motives`, `InteractionQueue`, `IdleManager`, `ThoughtBalloonManager`, `SocialComponent`, `SimCommodityInteractionMap`, `LookAtManager` (last in `OnCreation`), `SimRoutingComponent`, `InventoryComp` [V]; `d.Household` holds `d`; `SkillManager`, `TraitManager`, `CareerManager`, `OccultManager` not null. Not conditions (healthy Sims can miss them): lot, worn outfit, posture, job, school, pet or chip manager. Live check per Sim kind: I-LR-3. Any miss = step 5.
7. Put the original part back on the living Sim and read it again. It reads: keep it, nothing was lost. It throws: keep the default and log which part.
8. Completeness test again, `SetObjectToReset`, then the caller's success path (far record, stash, career, `sDsResume`).
9. The barrier writes only when `DsBeforeSave` returns no names; `DsWatchTick` runs right before the write as today.

Undo at every point from step 2 to 8: end the body, put the references back, `CreatedSim` null, in a `finally`, as `ClearNpcCore.Repair` does. If the undo throws: set a broken flag like `sCn.Broken`, so nothing is saved until a reload.

Zero or two records cannot happen: the one record never leaves its household and is never disposed. Hold a swapped part across `DsBuild` only. `DsBuild` can itself wait one tick after a failure [V], so other tasks may see the swapped part then [I]: the put-back must go inside its build callback for a failed try.

Outfit default (as built, replaces the Genetics idea): an own copy of an outfit of a resident with the same age, gender and species (builder `Clear`, `OutfitUtils.SetOutfit` without yield, `new SimOutfit(CacheOutfit(uniqueName))`), put into fresh `mOutfits`/`mMaternityOutfits` maps and `mDefaultOutfitKey`; the source Sim is never changed. Face and hair change (Rodney allows). No matching resident, or a key equal to the source's: refuse. `Genetics.MakeSim` is not used: it sleeps, is random and Human only.

Body kept incomplete for want of the copy (as built): the first save asks for the copy and refuses; the next one puts items and car into the stash and car records, checks nothing is left on the body, drops it and runs the repair/recreate (`ClearNpcCore.ShortRepair`). Stash or car failure, carried/riding/holding, or no other selectable Sim: body kept, save refused.

## 5. When recreation fails too
Default: record and links stay, parts put back, save refused; the text names the Sim and the copy.

Writing after a safety copy would **not** surely lose only that Sim:
- Healthy record without a body: the record stays in the file. EA does not make a resident on load (docs/51 I-631-13); our load pass (`DesimReturn.cs`) or a household switch may. Little else at risk.
- Damaged record: at load `PostLoadFixUp` calls `Fixup()` per member and on any throw **disposes the record** [V], which drops relationships, jobs, pregnancy, partner, family tree entry and household membership [V]. That removes the Sim, against Rodney's rule, and other Sims lose their link to it.
- That dispose has no guard of its own [V]. If it throws too, the loop ends and later households get no fixup [V for the loop]. Whether the load goes on is not known: the caller was not found. This could damage more than one Sim.

So keep refusing. The way out for the player: the safety copy, or quit without saving.

## 6. Size
| File | Change |
|---|---|
| `mods/ts3fixes/src/ClearNpcCore.cs` | `Recreate`: pure step order with callbacks, about 80 lines; one more `RepairText` ending |
| `mods/ts3fixes/src/DesimSave.cs` | `DsRecreate`, `DsComplete`, part list, FailureObject cleanup; call after `DsRepair` in `SaveMake`, `HhbSave`, `DsHouseholdSave`; about 170 lines. `DsRepair` must tell "waits", "failed" and "made" apart |
| `Instantiator.cs`, `Fixes.cs` | switch `recreatelostsim`, default OFF, needs `repairlostsim` |
| `tools/selftest/clearnpc` | cases below, mutant lines |
| Harness | test-only setting that breaks one part of one named Sim |

Managers, `Pregnancy`, `OpportunityHistory`, `ReadBookDataList`, `TravelBuffs`, `AssignedRole`, stats and `Singing` are public fields; `mDefaultOutfitKey`, `SimDescriptionCore.mTraitManager/mOutfits/mMaternityOutfits/mGenealogy` and `CareerManager.mJob/mSchool/mRetiredCareer` are not [V]: static readonly `FieldInfo` with `kInstAll`, null-checked, on the declaring class; a missing field = that part is not tried.

No job: for the build only set `mJob` aside. If the job still throws, on the living body `Occupation.LeaveJob(false, kDebug)` (never `LeaveAllJobs`, it ends school and pension too), no undo from there; if it stops halfway, clear by hand, each part in its own try: career location workers, coworkers and boss in other jobs, alarms, carpool, listener, `mJob` null [V]. School is separate: child or teen, clean the old one, null, `AssignSchool()`; grade is lost, say so. Remaking a job at a read career and level: not read (I-LR-6).

Effort [I]: about 1.5 to 2 h of agent work, one review, two live jobs of about 15 min.

Selftests can prove: order, undo after a throw at every step, no swap without the copy, the engine-fault stop, refusal of a half-built body, putting back, the broken flag. They cannot prove that EA's build accepts the defaults.

One live case, two arms, on an NPC and a household member: (1) every outfit invalid, (2) a job whose level read throws. Save 1 must be refused and copied, save 2 written. After a load compare by ID: name, age, traits, skills, job level, relationships, parents, household, item count; one record per ID; no FailureObject. A stub that only fails the first N builds proves the flow, not the defaults.

## Next steps
1. Settled in `lostsim-recreate-facts-1222.md`; still inferred: docs/51 I-LR-1 to 6.
2. Build the completeness test first: it is a gap in today's repair too.
3. Then `Recreate`, selftests, live case.

Not read: `ImportContent` line by line, EA 1.69 differences, quit-career history, academic career as the job.

`PostLoadFixUp` (section 5) has no direct caller: `Initializers` calls it by name and swallows every exception, so the load goes on; a `Dispose` that leaves the record in the member list loops for ever [V mechanism, XML entry I-LR-2]. Refusing the save stays right.

## Decisions for Rodney
- No outfit is valid: **decided**, recreate with changed clothes and, if needed, a changed face, with a message.
- Job data unreadable: **decided**, recreate with no job and let the save go on, household Sims included; career and level kept if they read; the message says the job was lost; the safety copy holds the old state.

## Handoff 2026-12-22 (agent 3, context cap)

Done and pushed: facts folded in (I-LR-1 to 6 in docs/51); `bugfix/lostsim-repair-1222` merged at 340319293a; completeness test and failed-build cleanup (`ClearNpcCore.Missing`/`OurFailure`, `DesimSave.cs` `DsBuild`/`DsMissing`/`DsDropBody`/`DsDropFailure`). Enforced only with `repairlostsim` on (the part list is not checked live, I-LR-3); off, a miss is only logged (`body incomplete part=`). Managed build (build-fixes.ts) and clearnpc, savebarrier, saveguard, householdexempt, unloaddesim pass; check-docs-code not rerun after the code step. Also fixed: mutant "put-back after the write" lived on the merged base.

Left: task 4 review minors, then task 5. Nothing of task 4 is edited yet. Plan:
- `DsWatchTick`: when `d.CreatedSim != null && d.CreatedSim != e.Value.S` and the watched body is still valid, log a second body once and drop the watch.
- `DsRelink`: add `s.SimDescription != d` to the refusing condition.
- `DsResumeTick`: `running = GameStates.IsLiveState && Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Pause`; watch tick only when running; else return if `sDsWatch.Count > 0` (the queue compares the links). The write paths call `DsWatchTick(false)` themselves. Update the run.ts check that expects `DsResumeTick() { DsWatchTick(`.
- Size count for `sDsWatch`: follow the `Count` class at `FarSimSearch.cs:137`.
- Native without op 17: add `ClearNpcCore.CannotConfirm(save, carry)` (`CopyIs && HasCopy && Ask(kKeptOp)` neither 1 nor 2); in `DsRepair` then do not add to `sRpWait`, and `SgNotice` once per process that the repair is not run. Test with a carry that answers 0.

Task 5: switch `recreatelostsim`, default OFF, steps in section 4.

## Handoff 2026-12-22 (agent 4, context cap)

Done: task 4 minors (26ed71e7d7); I-LR-3 follow-up (late throw logged and counted, `household`/`roster` separate, parts list unchanged, `returned` still strict only with `repairlostsim` on).

Live test coverage for I-LR-3 (switch off, read `late-throws=` and `desimsave: late throw`): teen, pet, horse, fairy, vampire, witch, mermaid, robot, imaginary friend, playable ghost, service, role, roommate. Not checked statically: EA 1.69 differences, mod hooks on Instantiate, a save during a move or travel.

Left: task 5 `recreatelostsim`, nothing edited. Worked out this session:
- One call site is enough: in `DsRepair`, after `ClearNpcCore.Repair` returns false, `ok = DsRecreate(d, at, haveAt)`. That covers all three callers and never runs while the repair waits.
- Move DsRepair's copy wait block into a helper both use; DsRecreate needs the copy for every Sim (no `NeedsCopy` test). Stop when `d.Household == null` or `d.CreatedSim != null`. Drop a failed body with `DsDropBody` (DsBuild already drops it and its FailureObject on a strict miss).
- Pure core `ClearNpcCore.Recreate`: parts with read test, default, original, and an optional "drop" for an unreadable original (outfit, job, school only; skills, traits, pregnancy have none = refuse). Null managers are filled once and kept across tries. Try suspects one at a time, then the other parts, then all suspects together. Success: put originals back, read, completeness again, only then drop. Undo throws: set `sCn.Broken`.
- Outfit default without a valid own outfit: borrowing a resident's outfit of the same age, gender and species avoids EA's unread Genetics code; it changes face and hair (Rodney allows). This differs from section 4.
- Switch: `Instantiator.cs` beside `kRepairLostSim`, `Fixes.cs` case at the `repairlostsim` line, `FarTake.cs` take row (line 557), `tools/setup/build-fixes.ts` line 389 tuning XML.
- Build needs `TS3_REF_DIR=<main checkout>/game-copy/assemblies`.

## Handoff 2026-12-22 (agent 5, context cap)

Done: review of 6a654c6167, blockers 1 and 2, majors 3, minor 4, tests, PLAN line. While a strict build runs (`sDsStrict.Held`), `DsBuilt`, `UdRestore` and `UdCarBack` wait; `DsAccept` runs them for a body that passed (`ClearNpcCore.Strict`). Strict now also needs the safety copy for every Sim but a never-played NPC; without it the body is kept, as with the switch off (household Sims are repaired by decision, copy first).

Switch-OFF differences kept on purpose: the save pause at DesimSave.cs (old lines 680-682) and the same-description check (old line 78).

Open [I]: with farcareer on, `FcOnCreation` still sets `r.Handed` on a body that is then dropped; the record stays, pay not checked. The healthy-Sim-refuses risk waits for the live run. The new `// mutant:` lines on `Strict` and `CannotConfirm` were not run.

Left: `recreatelostsim`, not built. Untested draft of the pure core: `docs/handoff/lostsim-recreate-core-draft.cs.txt` (paste above "part C" in ClearNpcCore.cs; needs tests). Worked out:
- Call site: in `DsRepair` after `ClearNpcCore.Repair` fails, `ok = DsRecreate(d, at, haveAt)`. Copy for every Sim; keep the `NeedsCopy`/`CopyThere` text in DsRepair (source-shape order), move only the wait/log body to a helper.
- Build through `DsBuild(d, "recreate", ...)`, aside and put-back inside its delegate. Strict already holds there.
- Outfit: borrow, not Genetics. `Genetics.MakeSim` sleeps (`SleepIfPossible`), is random and Human only. EA's Fixup does own copies: `builder.Clear(); OutfitUtils.SetOutfit(builder, src, d, false /*no yield*/); new SimOutfit(builder.CacheOutfit(uniqueName))`. Refuse if the key equals the source's or no resident matches `Age`, `Gender`, `Species`. Fresh `mOutfits`/`mMaternityOutfits` maps + `mDefaultOutfitKey` by FieldInfo; record it in design section 4.
- Job: `CareerManager.mJob`; drop = `LeaveJob(false, kDebug)` then null in a finally; school `mSchool` + `AssignSchool()`; never `LeaveAllJobs`. Skills, traits, pregnancy: no drop, refuse.
- Switch places: see agent 4.


## Handoff 2026-12-22 (agent 6, context cap)

Done: `recreatelostsim` (default OFF, only with `repairlostsim`): `ClearNpcCore.Recreate` + test (commit e7c8a4776e), site code `DsRecreate` in DesimSave.cs, called from `DsRepair` after a failed repair; switch places; counters. `build-fixes.ts` builds (set `TS3_REF_DIR` to the main checkout's `game-copy/assemblies`). savebarrier, saveguard, householdexempt, check-docs-code pass.

FAILING, fix first: source-shape checks only (they match old text; confirm each, then update the shape and its mutant), no behaviour test fails.
- clearnpc: "a waiting repair refuses; no wait on a travel save or with no old save" (wait block moved to `DsNoCopy`), "every build of a save goes through DsBuild, only the tick makes one itself" (`DsRecreate` calls `Instantiate` inside its DsBuild delegate), "a body just built is judged, ... dropped with its FailureObject" (drop delegate now counts first).
- unloaddesim: "hhbodiless: ... the trip warns, far records are asked too" (not looked at; likely the `DsCount` line in `DsRefuse`).

Not done:
- Coordinator follow-ups from the passed review of f11a0c4b34 (all in DesimSave.cs): (1) DsBuild with repairlostsim on and no copy: an incomplete household or played-NPC body is kept and the save written, no refusal, no copy requested; it must call `DsNoCopy(d)` and refuse this save as DsRepair does (default path unchanged); test with mutant. (2) switched-to path: delete the second `d.CreatedSim.SetObjectToReset()` after DsBuild (line after the `"switched-to"` DsBuild call); a throw there counts the member lost. (3) farcareer: a strict body drop with `r.Handed` set can reach `FcHandGone`, losing the far record, unpaid pay and pending level; clear or do not set Handed on drop; test if reachable offline.
- Design section 4 text (outfit: borrow from a resident of same age, gender, species as own copies, source never modified; `Genetics.MakeSim` out: sleeps, random, Human only; no match = refuse), PLAN.md row, registry/fix ledger rows (slots 9622-9629 reserved: tried, ok, failed, outfit borrowed, job or school dropped, strict body drops, save refusals, waits for copy), README switch line if the area lists switches, build registration.
- `// mutant:` lines on Strict, CannotConfirm and Recreate not run: the selftest scope guard denies lanes; the merger runs them. clearnpc's own wiring mutants were 33/33 before the site code.
- `build/recreate.py`, `build/wire.py` are used one-off edit scripts (ignored, not committed).

Inferred, confirm in game: borrowed outfits pass EA's Instantiate and are disposed independently of the source; empty maternity map on a pregnant Sim; `SimBuilder.CacheOutfit` with our name gives a persistent own key; a readable outfit that only fails the build is restored afterwards (design choice); `LeaveJob` on a job that reads as broken.

## Handoff 2026-12-22 (agent 7, context cap)

Done: item 1 (8c95cef32b, the four source-shape checks: all moved harmlessly). Items 2, 3, 4 in this commit.
- Item 2: `sDsShort` + `DsShortSave` (DesimSave.cs), `ShortText` (ClearNpcCore.cs). A body kept for want of the copy refuses that save and each later one until complete. It is NOT dropped in session (it has lived, items and car are on it); loading the previous save rebuilds it with the copy there. Decision for Rodney if he wants in-session repair instead.
- Item 3: second SetObjectToReset removed.
- Item 4: `FcOnCreation` stops after `DsBuilt` while the body is judged, `DsAccept` calls it again; a drop keeps the far record and strips the re-armed alarms (`FcBodyDropped`, `FcStrip`); `FcL1Strip` ORs its record.

Open: item 5 (design section 4 text, PLAN.md line, registry rows 9622-9629, fix ledger rows, build registration `fixes.lostsim-recreate-1222`) and item 6 (run managed build with `TS3_REF_DIR=<main checkout>/game-copy/assemblies`, clearnpc, savebarrier, saveguard, householdexempt, unloaddesim, farcareer, farrhl1, check-docs-code; all passed on this code except as noted in the commit).
Mutants for the merger (scope guard denies lanes): the `// mutant:` lines on Strict, CannotConfirm and Recreate in ClearNpcCore.cs.
Inferred: EA work alarms re-armed by a dropped creation are covered by the strip; FailureObject and alarm behaviour of a dropped body in game.

## Handoff 2026-12-22 (agent 8)

Done: in-session repair of a short body (0031beb751); design section 4, PLAN.md line, fix ledger row, build `fixes.lostsim-recreate-1222`. Slots 9622-9629 are already reserved in the main checkout (`fixes-9622`, by lostsim-recreate).
Open: final checks on the head (clearnpc and the managed build passed on the code; unloaddesim, farcareer, farrhl1, savebarrier, saveguard, householdexempt, check-docs-code not rerun), gate-check, mutants for the `// mutant:` lines on Strict, CannotConfirm, Recreate, ShortRepair in ClearNpcCore.cs.
Stale lock: `docs/registry.md.lock` in the main checkout (pid 516 of a crashed `registry.ts reserve`, 2026-12-22 21:38 local); delete it by hand.
Gap: a household whose only selectable Sim is the short one keeps the body and refuses every save (never without a selected Sim).
Final checks (after the above): unloaddesim (counts updated), farcareer, farrhl1, savebarrier, saveguard, householdexempt, check-docs-code all pass.
Mutants (merger only, scope guard denies lanes): `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/ClearNpcCore.cs`.

## Rule review of 2797931758: FAIL (agent report, not rechecked)

Agent a564fadfba6cd8eae, session 30e8f348, 2026-12-22. Final message, verbatim except local paths.

Review of `f11a0c4b34..2797931758`, paths under `mods/ts3fixes/src/`.

`DesimSave.cs:494-505,511-562`: MAJOR [verified]: `sDsShort` is only pruned on success, and `DsShortRepair` has no dead, invalid, away or clouded-take check. A short Sim is remembered, then dies, is culled, moves away or is faded far before the next save. `complete()` is false, so `DsRepair` builds a body for it, or fails and refuses every later save. Re-run `DsDecide`/`UdAway`/far-record checks each pass and drop stale entries.
`DesimSave.cs:564-573`: MAJOR [verified code; `HasCopy` behaviour inferred]: a never-saved town (or an old native) with one short Sim can never be saved. There is no old file, so `DsShortRepair` returns `kShWait` every time and the name is refused forever. Before this range that body was only logged and the save was written. With nothing to copy, write the save with a warning, or get Rodney's explicit OK.
`DesimSave.cs:535-538`: MAJOR [verified]: some states refuse every save with a misleading "could not be put back complete". `UdCarOff` keeps the car when `LotHome == null`, so `GetReservedVehicle() != null`. Items also stay with no family inventory, a non-playable ghost, or a rejected `TryToAdd`. Handle these, or log and name the blocker.
`DesimSave.cs:536` with `UnloadDesim.cs:362`: MINOR [verified]: `UdKeepState` releases bed ownership before the car and item checks, and `undo` does not restore it. A kept body loses its bed on every attempt, and a successful rebuild loses it too. Only the harness counter `beds=` records it. Log it per Sim and release it only once the drop is certain.
`DesimSave.cs:650-665`: MINOR [inferred]: recreate on a pregnant Sim with a bad Everyday outfit empties the maternity map and never restores it. A pet gets another pet's whole outfit, so breed and coat change. An occult resident can be the source.
`DesimSave.cs:520-526`: MINOR [inferred]: `s.Posture`, `s.Inventory` or `SelectActor` throwing on a broken body escapes `ShortRepair`. `names` becomes `?` and the save is refused every time. The selected Sim is still restored.
`docs/registry.md`: MINOR [verified]: the 9622-9629 row (`fixes-9622`) is only in the main checkout's uncommitted file. The branch still says `9591+ next free`. No clash seen; commit the row with the merge.

Checked and found OK:
- **Items and car:** they go back exactly once after success, failed rebuild (the records stay for the next body), a failed keep (undo) and a second attempt. The drop copy spares restored items.
- **Selected Sim:** control switches before the drop, and the `finally` switches back only if a body exists. A failed rebuild or failed switch back leaves the other household Sim selected, so there is never none.
- **Source Sim and record:** the outfit source is only read. The record, ID, relationships, household and skills are not rewritten. A job is dropped only when unreadable.
- **Refusal loops besides the above:** one selectable Sim, carrying or riding, and a completeness check that always misses (the part list has not been checked in game).
- **Four source-shape checks in `8c95cef32b`:** each protection is still checked where the code moved.
- **Defaults:** both switches are OFF. The only changes seen with them off are harmless: a duplicate `SetObjectToReset` removed, `sFcL1` now ORed, the refusal counter 9628 written, and `short=` added to a status line (no queue regex matches that spot).
- **Tests:** they run the real `ClearNpcCore.cs` and `StashBook.cs`. `clearnpc` passes (66/66 shape, 42/42 mutants), as do `unloaddesim`, `farcareer`, `farrhl1` and `check-docs-code`. Commit trailers are correct.

Not checked:
- Nothing run in game.
- Outfit persistence across save and reload, or after the source is disposed.
- Outfit cache key behaviour.
- EA's `Sim.Dispose` on a lived-in body.
- Which items the family inventory rejects.
- `gate-check`, the other selftests and the `// mutant:` lines in `ClearNpcCore.cs`.

No runs of mine are still alive. One temp worktree is left at `<temp>/tmp.w4FjzhPLrd/wt`: the hook blocks `git worktree remove`, and `worktree-clean.ts` refuses that path.

VERDICT: FAIL sha=2797931758a96cfd31e3b503199ed599f007479e

## Recreating the only Sim of a one-Sim household (agent report, not rechecked)

Agent ab77c8a7deaf10b9b, session 30e8f348, 2026-12-22. Final message, verbatim except local paths.

**Answer:** use EA's own deselect. Call `PlumbBob.ForceSelectActor(null)`, drop the old body, build the new one, then `PlumbBob.ForceSelectActor(newBody)`. [V] = read in decompiled 1.67 code, [I] = inferred. Paths are under `game-copy/decompiled/Sims3GameplaySystems/`.

**1. Selected body destroyed**
- [V] `PlumbBob.OnObjectPendingDestruction` (PlumbBob.cs:492) calls `LotManager.SelectNextSim`. If the dying Sim is still selected, it calls `SelectActor(null)`, so EA already ends at "nobody selected" for a lone Sim. Whether this fires inside `Destroy` or later is native and unknown.
- [V] `Household.ActiveHousehold` is just `ActiveActor?.Household`, so it becomes null too. `Sim.Destroy` and `Sim.Dispose` never touch the selection. `Dispose` stops camera follow, drops wishes and always sets `SimDescription.CreatedSim = null` (Sim.cs:56427).
- [V] Unchecked readers: `BuffEnsorcelled.OnAddition`:80, `PlayDateManager.OnDailyPlayDateCheckAlarm`:156, `PieMenu.OnMenuItemSelect`:379, `HarvestPlant.UpdateGardeningSkillJournal`:1158. This came from a text scan, so it is not complete. [I] None run if the swap never yields.

**2. EA precedents**
- [V] Null selection: `Urnstone.cs`:2017-2022 (death, lone Sim), `GameStates.cs`:2544 (died while travelling), `Household.MoveToPreviousTravelerHousehold`:3870, plus Bin, PlayFlowModel and EditTownModel.
- [V] New body, same description: `GameStates.cs`:2244-2459 (aged-up traveller: notes it was selected, destroys, unlinks, `Bin.ImportSim`, reselects), and `AgingState.cs`:120-150 (destroy, `Sleep(0)`, `Instantiate`).
- [V] `AgeUp` and `AgeDown` reselect the same `Actor`. [I] CAS edit, stylist, surgery and occult changes keep the body; I did not trace them.

**3. Order inside one frame**
1. `ForceSelectActor(null)` while the old body is intact. [V] Hides the plumbbob, clears the pie menu, sends `kEventSimSelected(null, old)`. `HudModel` unhooks the old Sim and empties its list; the panels I read handle an invalid ID. The household-change block is skipped.
2. Stash items, drop the old body, set `CreatedSim = null`.
3. `Instantiate(at, addInitialObjects: false)`. [V] With nobody selected, `IsSelectable` is false, so the default `true` gives the player's Sim NPC starter items (`SeedNPCInventory`).
4. `ForceSelectActor(newBody)`, then check `PlumbBob.SelectedActor == newBody`. [V] Plain `SelectActor` refuses here, and `DoSelectActor` returns true even after a swallowed exception. The current `finally` in `DesimSave.cs`:556 (`bugfix/lostsim-recreate-1222`) uses plain `SelectActor`, so it must change.
- [V] Force reruns `OnBecameSelectable` for the whole household (wish, opportunity and map-tag managers, role removal, leaving an academic career outside University), refreshes neighbours and tomb rooms, removes neighbour pet adoptions, and sends `kHouseholdSelected`. Same household, so no party cancel, `Situation.OnActiveHouseholdChanged` or camera jump. Job and tomb music may restart [I].

**4. Two bodies at once: reject**
- [V] `Instantiate` returns the old body unless `CreatedSim` is nulled first. The old body's later `Dispose` then unlinks the new one, removes the shared trait listeners and calls `Occupation.OnDispose`. Relinking fixes only the link.

**5. Risks of the recommended method**
- If the build fails, nobody is selected. Retry or recreate in the same frame; if that fails too, refuse the save and tell the player.
- Wishes and opportunities live on the body. [V] `DesimSave.cs` has no wish or opportunity handling, so multi-Sim households are exposed too. Export wishes before the drop and restore them after step 4 (`EaVacation.cs`:138-153 is our precedent).
- **Only a game run can show:** when the pending-destruction callback and the queued `Dispose` land (a late one could deselect or unlink), that nothing yields, HUD, camera and music afterwards, kept wishes, opportunities and job, and a clean reload.

Not checked: `CameraController` internals, NRaas selection hooks, EA 1.69. No ledger entries, edits or live runs.

## Handoff 2026-12-22 (fix agent 1, context cap; no code changed)

NOTE: the "deleted files" seen here were a git config fault, since fixed; no file was ever deleted. Do not restore the working tree from HEAD here: it would overwrite uncommitted work.

Fix agent 2 (2026-12-22), one commit each, managed build and source selftests pass, no game run, no mutants. Done: item 1 (`ClearNpcCore.ShortStale`, `sDsShort` keeps the remembered body), item 2 (`ClearNpcCore.ShortWrites`, written with a notice), items 3 and 4 (car comes off a homeless Sim too, what stays is named in the refusal, beds released at the drop and claimed again in `DsAccept`). Left: item 5 (maternity map, pet outfit; waits for Rodney), item 6 (throw escaping `ShortRepair`, one-Sim household with `ForceSelectActor`), PLAN.md and ledger lines, build registration, gate-check, mutants, live cases below.

All seven review findings were checked against the code; none is wrong. Fix plan, paths under `mods/ts3fixes/src/`:

1. Stale `sDsShort` (DesimSave.cs 483-501). Make it `Dictionary<SimDescription, Sim>` (body, null once we dropped it). Drop an entry before DsShortRepair when `!IsValidDescription`, dead and not playable ghost, `Household == null`, `UdAway(d, DsHome(d))`, `sFt4Desc` has the id, or (stored body != null and `d.CreatedSim` differs or `!DsHasSim(d)`). Pure rule in ClearNpcCore; unreadable keeps the entry. Unchecked: can a broken record report `IsValidDescription` false.
2. Never-saved town / old native (`kShWait` forever). In DsShortSave on `kShWait`: if `sHhbGame` and (`!CnFileThere()` or `sCn.CannotConfirm(sCnName, CloudedIc.Carry)`), warn with SgNotice, do not add the name, keep the entry, do not call DsNoCopy.
3. Kept car / items. Car: `UdCarOff` also for a homeless Sim on the short path (`UdCarBack` restores). Items that stay (no family inventory, TryToAdd refused): message naming the Sim and items, log; still refuse.
4. Beds. `UdKeepState(s, beds: false)` on the short path. In the drop delegate record (Bed, BedData) where `part.Owner == s`, log, relinquish. In DsAccept restore with `bed.ClaimOwnership(newSim, part)` (dictionary by id, cleared in DsReset).
5. Recreate (`DsOutfitPart`/`DsBorrow`). Pet: refuse the borrow (breed/coat; ask Rodney). Replace `mMaternityOutfits` only when null; `AddOutfit` writes to the maternity map when `IsUsingMaternityOutfits`, so pass `bMaternity` explicitly. Source must have the same `OccultManager.CurrentOccultTypes`.
6. `free()` is not wrapped in `ShortRepair`. Make `ClearNpcCore.Holds` public; read posture, Parent, riders, car and leftover items through it (unreadable = holds nothing, logged; the copy has it). `s.Position` throwing = `haveAt` false.
7. One-Sim. Remove the "select another Sim" loop; `selected = PlumbBob.SelectedActor == s`. Last step of keep: `PlumbBob.ForceSelectActor(null)`, false if still selected (undo). finally: `ForceSelectActor(d.CreatedSim)`, check `SelectedActor`; on failure ForceSelectActor another member of the household captured before the deselect, else log. Static `sDsNoGrant` during the rebuild: every `d.Instantiate(at...)` in DsRepair/DsRecreate passes `addInitialObjects: !sDsNoGrant`; check run.ts shape texts. BusyText: drop "or as your only selectable Sim".
   Wishes: in drop `d.DnPExportData = new DnPExportData(d)` if `s.DreamsAndPromisesManager != null`; in DsAccept `NullDnPManager(); SetUpDnPManagerFromExport();` in try, `NullDnPManager()` on throw (EaVacation.cs VacExport/VacSelectHook). Opportunities not covered.

Then: selftest cases in tools/selftest/clearnpc (stale rule, may-write rule, Holds) with `// mutant:` lines; clearnpc, unloaddesim, farcareer, farrhl1, savebarrier, saveguard, householdexempt, check-docs-code; build-fixes.ts with `TS3_REF_DIR` = main checkout `game-copy/assemblies`.

Live cases: one-Sim household rebuild (HUD, camera, wishes, no starter items, reload), pregnant and pet broken Sim, homeless Sim with a car, bed after rebuild.

selftest-all after fix agent 2: 505 PASS, 3 FAIL (tools/builds.ts, directsave, savecomplete shape), not triaged, unknown whether older than these fixes; stamp VOID (tree changed mid-run). Rerun with --failed.

## Handoff 2026-12-22 (fix agent 3, context cap)

Done:
- Three selftests: `directsave` and `savecomplete` shape checks were stale (this branch: `!sDsStrict.Holds(this)` guard, `DsWatchTick(false)`); code right, checks tightened. `tools/builds.ts --self-check` still fails: the `fixes.lostsim-recreate-1222` row in builds.json has no `tuningDigest`. Fix: re-register from the final head with `tools/builds.ts`.
- Throw escaping `ShortRepair`: reads in free/keep go through `ClearNpcCore.Holds` (unreadable = holds nothing), undo wrapped. `UdKeepState`/`UdCarOff` throwing still refuses (items must never be lost). clearnpc 69/69 shape, 45/45 mutants. Managed build not rebuilt since.

Left, nothing edited:
- One-Sim household (plan item 7 above). Also required: during `ForceSelectActor(null)` `Household.ActiveHousehold` is null, so `PlayerDescRead` (PlayerSims.cs:128) calls the household an NPC (`DvGrant` would note its items). Use `act = Household.ActiveHousehold ?? sDsDeselected` there and in DsRepair's spot fallback. Deselect as last step of keep (false if still selected); finally: `ForceSelectActor(d.CreatedSim)`, check `SelectedActor`, else another member of the captured household, else notice. `Instantiate(at, !sDsNoGrant)` in DsRepair (and the outfit-key call, DsRecreate). Wishes: in drop `d.DnPExportData = new DnPExportData(d)` if the manager exists; after the reselect `NullDnPManager(); SetUpDnPManagerFromExport();` in try. Drop the select-another loop; BusyText loses "or as your only selectable Sim"; update the run.ts "behind copy, free and kept items" shape.
- Pregnant recreate keeps the maternity map: `DsOutfitPart.Aside` replaces `sCtMaternity` with an empty map; replace it only when null/unreadable, and check `AddOutfit` does not write borrowed outfits into it when `IsUsingMaternityOutfits`.
- Pet outfit: open, Rodney undecided.
- Then build-fixes, build registration, selftest-all (no edits while it runs).

## Handoff 2026-12-22 (agent: one-Sim household, context cap)

Done (one commit): the one-Sim household item. `DsDeselect` is the last step of keep, `DsReselect` checks the pick (new or old body, else another of the stored household), `DsActive()` = `ActiveHousehold ?? sDsDeselected` in `DsScope`, `PlayerDescRead` and the repair spot fallback, no starter items while deselected, wishes exported and set up again, BusyText shortened. Managed build passes; clearnpc 70/70 shape, 45/45 mutants. No game run.

- Correction: `PlayerDescRead` did not read the household as NPC with no active household (`PlayerScopeCore.PlayerDesc` returns true when activeNull). `DsScope` did (`UD.SaveScope`).
- Limit: the old body can be kept and reselected only up to the drop. A rebuild that fails after the drop (two bodies at once are ruled out) leaves no old body: another household member is selected, in a one-Sim household nobody is; the save is refused, the stored household stays the answer and the next save tries again.
- Not covered: opportunities. Live only: HUD, camera, pending-destruction callback timing.

Left:
- Pregnant recreate keeps the maternity map: `DsOutfitPart.Aside` replaces `sCtMaternity` with an empty map; replace it only when null/unreadable, check `AddOutfit` does not write borrowed outfits into it when `IsUsingMaternityOutfits`; selftest case.
- Register `fixes.lostsim-recreate-1222` from the final head (`tools/builds.ts`; row lacks `tuningDigest`). Build: `TS3_REF_DIR=<main>/game-copy/assemblies node tools/setup/build-fixes.ts`.
- Full `node tools/selftest-all.ts`, no file edits while it runs; gate-check.
- Pet outfit: open, Rodney undecided.

## Pet stock outfit (2026-12-23, WIP, NOT COMPILED against the game DLLs)
Rodney 2026-12-23: a pet with no usable outfit gets a stock non-CC EA one, nothing borrowed. Design: probe-out/re-pet-stock-outfit-1223.md.
- Done: `PetStockCore.cs` (order, seed) with `tools/selftest/petstock/run.ts` PASS; `PetStock.cs` (steps 1-5, CC check, queue, tick); hooks in `DsOutfitPart`, the frame tick and the barrier. Switch: `recreatelostsim` (default OFF), no new one. The save refuses once; the next frame with the game running builds.
- Left, in order:
  1. Compile: `tools/setup/build-fixes.ts` needs `game-copy/assemblies` in the worktree. A plain csc run stops at `EnvListExact.cs` (needs the script's refs), so PetStock.cs errors are not checked yet.
  2. Tests still missing: copy failed, the game half (CC check, preset path); run the mutant markers; add source-shape checks to `selftest/clearnpc` (pet never borrowed, save only queues).
  3. `petwait=` size in the FarReproChecks watched line; README switch text; fix ledger and PLAN.md row; registered build.
  4. Repro queue (cat, dog, horse; adult, young, elder; save, reload, same outfit), dry-run only.
  5. Not built: raccoon and deer fixed outfits (refused), unicorn horn, the player message for steps 3-5.
- Only a game run shows: outfit loads after reload, `IsCustomContent` really flags CC, child and elder look, travel import and dispose of the throwaway record is harmless, `CacheOutfit` persistence.

## Handoff 2026-12-23 (second leg of the pet outfit, context cap)

Done: compile against the game DLLs passes (junction `game-copy` in this worktree to the main checkout: unlink before removing the worktree, use worktree-clean.ts). Pet queue cleared on a new world, pet tick skips a gone pet, `petwait=` in the watched line, 4 pet shapes and 5 mutants (clearnpc 74/74, 50/50), petstock PASS. "Copy failed = no build" is the pure case "no copy changes nothing" plus the copy shape.

Open:
- Repro queue NOT written. It needs a test-only agent check that does not exist: invalidate a named household pet's outfits (mOutfits, maternity map) and destroy its body, so `hhbodiless` (HhbSave, DesimSave.cs) rebuilds it at the save. Switches: hhbodiless, repairlostsim, recreatelostsim. Then: save refused once, pet built in the next frame, save, reload, same outfit, no CC; cat, dog, horse x child, adult, elder.
- Check in game: DsPetTick only calls DsRepair; the far record, stash and career hand-back of the save success path wait for the next save.
- DsRecreate does not itself stop on a null household (only the pet tick does).
- Mutants of PetStockCore.cs markers: not run (lanes may not). README switch text, gate-check.

## Handoff 2026-12-23 (third leg of the pet outfit, context cap; reading only, no code)

Leg 2's selftest-all ended: build/selftest.log, 116 PASS, 0 FAIL, 44 TIMING deferred (log closed 06:05:31, commit c038cee344 is 06:05:42; no rerun since). Queue, agent check, README switch line and gate-check are NOT done.

Save flow for a household pet with empty outfit maps and no body, read in DesimSave.cs, CloudedSaveBarrier.cs, PetStock.cs (no game run):
1. Switches: `hhbodiless` is on by default; set `repairlostsim` 1 and `recreatelostsim` 1 (control 0).
2. Save 1: no copy of the old save yet, so refused, and the copy is made (HhbSave, `kHbNeedCopy`).
3. Save 2: copy there; the recreate only queues the pet (`sDsInSave`), so refused again.
4. Dismiss the dialog, run unpaused: `DsPetTick` builds (`petwait=` 1 then 0, a `recreated sim=` line).
5. Save 3 is written; reload and check the pet and its outfit. Save 1 must be to an existing Repro-* name (the copy needs an old file).
Control: every save refused, pet stays bodiless, no `recreated sim=` line. So the dialog count differs from the leg 2 note ("save refused once").

Agent check to build (mods/ts3agent/src/plugin/Handlers, beside DesimSaveHandlers.cs):
- Household pet: `pet_adopt {active: true, species: "dog"|"cat"}` exists (PetHandlers.cs). No such path for a horse.
- `pet_break {id}`: empty `SimDescriptionCore.mOutfits` and the maternity map (field: `sCtMaternity` in ts3fixes), then `CreatedSim.Destroy()`. Accept only the id this run's pet_adopt returned: the test tooling rule refuses household Sims otherwise.
- `pet_state {id}`: body valid, Everyday outfit valid, no `IsCustomContent` part, outfit key.
- Not checked: what EA's Instantiate does with completely empty outfit maps (throw or destroy); whether an EA outfit cache or the pool refills the maps.
- Not read yet: queue format for save and reload (`save_game`, `save_result`, `load_save` exist).

Point 3 (quit between the refused save and the next one), [I] from the same reading, not traced: a queued pet means that save failed to build it, so HhbSave / DsShortSave name it and the save is refused. Nothing is written, so the disk keeps the old save and a quit loses only unsaved play. Exception: travel, move and hold saves write despite it (`DsRefuse(travel || sSgMove || kHold)` returns false). There the pet is written without a body, and whether its far record, stash items and career survive in that file is still unchecked. DsPetTick itself calls only DsRepair.

## Handoff 2026-12-23 (fourth leg: pet_break and the repro queue; no game run)

Done: agent steps `pet_break` / `pet_state` (f9fb386e8b; refusals in PetBreakRules.cs, offline test tools/selftest/petbreak PASS). Queue tools/harness/queues/pet-recreate-1223.json (run with TS3_PROPAGATE=0): pet-recreate-dog-on/off, pet-recreate-cat-on/off, repros of the same ids. Agent ts3agent.package.lostsim-recreate-1222b, fixes ts3fixes.package.lostsim-recreate-1222b (= fixes.lostsim-recreate-1222b), asi/ini cfold1221b-steam167. The queue drops the `save: end result [1-9]` forbid rule, since refused saves are expected.

Unproven (nothing run in game):
- EA behaviour with empty outfit maps; whether Destroy and Clear leave the pet broken (pet_break throws if not).
- A refused save shows as save_result "error ... refused the save", and the autopilot closes its dialog.
- Control arm: `petwait=0` and every save refused.
- The recorded pet id survives load_save in the same session (agent statics).
- "Valid outfit" is checked; no-CC parts and same outfit key after reload are not.
- reflect_get of `Ts3Fixes.Fixes.sDsRe[i]` returns a bare number.
- Still open from leg 3: gate-check, README switch line, horses.

## Handoff 2026-12-23 (fifth leg: rule-review findings, code done; context cap)

Rodney 2026-12-23: these repairs are fallbacks, so no extensive game tests; a smoke or simple repro that shows the logic works is enough. Queue pet-recreate-1223 cut to pet-recreate-dog-on/off (cat jobs removed). Review findings all stay in scope (save data).

Done (code, petstock PASS, clearnpc shape 79/79, build-fixes builds):
1. Copied pet outfit gets the pet's species, age, gender (PetStock.cs DsPetCopy).
2. Only unreadable outfits are replaced (DesimSave.cs DsOutfitPart, PetStock.cs DsMend, PetStockCore.Mend).
3. SgNotice after a rebuild that changed clothes, job or school (ClearNpcCore.RecreatedText).
4. A pet with a far record is built and handed back (DsPetTick, DsShortGone, DsHandBack).
6. A parent gives only its breed (step 4). The header comment in PetStockCore.cs still says "breed or look".
7. DsBorrow refuses CC parts. NOT closed: CC coat patterns or blends can pass DsPetClean (only CASPart keys are checked; patterns sit in each part's preset XML, blends in SimOutfit.Blends).
5 (part): DsRepair comment corrected.

Left:
- 5: add the `recreatelostsim` row to docs/1024 under "Broken Sim at a save" (changes outfits, job, school of household and selected Sims without an exemption; Rodney decisions 1 and 2 of lostsim-recreate-facts-1222.md, 2026-12-22; 2026-12-23: a broken pet gets a stock non-CC EA outfit closest to the original, no borrowing from another pet, never remove a broken Sim).
- 8: docs/index.md entry still says "not built"; README switch line. Registry slots 9622-9629 are for the merge.
- Note finding 7's open CC pattern point in that doc too.
- Register the build under a new id (tools/builds.ts, with tuningDigest), repin pet-recreate-1223.json. Extra check (other outfits survive, age/species unchanged) only if existing steps in dog-on allow; no new agent steps.
- selftest-all changed scope without TIMING, test-audit.ts on the queue, gate-check without mutants. The new mutants in clearnpc/petstock (`// mutant:` lines) were not run.
- Unproven in game: everything. No game run.

### Next leg, first items (lane parked, Rodney 2026-12-23: focus on clouding)

Second review of cecc5831d0: FAIL. Nothing below is fixed.

1. MAJOR, `mods/ts3fixes/src/DesimSave.cs:820`: `DsBorrow` (humans) returns null when every matching donor has one CC part, and humans have no stock fallback, so a Sim without a usable outfit is refused at every save. Proposed: skip only the CC category (require a clean Everyday), and add an EA preset fallback for when no donor is left.
2. MINOR, `DesimSave.cs:774`: a null result is not remembered, so later tries scan every resident again and cache up to 7 outfits per donor before the CC check. Proposed: remember "no donor" in `DsSwap`, check source parts before building.
3. Inferred, unchecked: a pregnant Sim with a broken Everyday loses invalid maternity entries with no replacement; a throw between a successful build and the hand-back leaves the far record for the next save.

Closed by the review: age, gender and species; valid outfits kept; player message; far record; a parent gives the breed only. CC coat patterns: removing that CC later should only give a default or missing texture (inferred).

Leg 6 (mechanical): docs, registration of ts3fixes 1222c and the queue repin are done; still not run in game.

## Handoff 2026-12-23 (leg 7: stock clothes for Sims)

Second review finding 1 and 2 fixed (ddf88ebb39): `DsHumanStock`/`DsHumanLook` (PetStock.cs), `PetStockCore.Clothes`/`Dress`/`CleanCopy`, `DsSwap.NoDonor`. Build `fixes.lostsim-recreate-1222d`, queue repinned. Not run in game; no new queue. One step a later smoke could add: point one adult household Sim's outfits at a missing key with every same-age donor in CC, save, reload, check the Everyday is valid and EA-only.
Unproven: the random-wardrobe bit in `CASPart.CategoryFlags` (if wrong, only EA defaults are used); no yield in `PartSearch`/`AddMissingParts` during a save; how the built clothes look. Finding 3 (maternity map) is still open. Gate-check and mutation record not done for legs 6 and 7.
