# docs/1003: rabbit-hole PARTIAL re-cloud (2026-12-11, first game run 2026-12-13: our rule refused every lot with workers inside, see §6)

Branch `feature/clouded-rabbithole-1211`. Rodney 2026-12-11: re-cloud a rabbit-hole lot PARTIALLY: keep the rabbit hole and its door jigs live,
page out the rest; NPCs inside stay inside; a household, selected or unknown-scope Sim inside keeps the lot whole. Switch
`[Clouded] RabbitHoleCloud` (ts3native.ini, default 0; needs `KeepObjects=1` and the ts3fixes switches `kCloudedKeepObjects` + `kCloudedRecloud`).
Handoff with the full agent history: `docs/handoff/clouded-rabbithole-1211.md`.

## 1. Design
- Native `clouded.cpp`: Mark op 14 `ClRhKeepArm` (kept id into the section 56.5 identity set, only for the lot of the open page-out), op 15 switch read-back.
  The page row gets CL_KEEPS; its page-in runs keep gate 2 (kept record = twin, EA's tail destroys it, the rest loads around it). OutBegin clears the arm,
  OutWrite consumes it, a kept id on the mark's cloud list is twinned on page-in, a full identity table refuses before the twin-all rule. CL_IC_VERSION 13.
- Managed `CloudedRabbitHoleLive.cs`: `RkBegin` (keep set by type over the native vector via `CloudedCore.KeepPlan`; inside Sims from the rabbit hole and proxy
  `ActorsUsingMe`), `RkTrim`, `RkStays`, `RkSims`, `RkArm`, `RkExit`, hidden-NPC scan (`RkScanBegin`). `CloudedRhCloudCore.Decide` = off / keep / cloud.
- Inside = listed on the proxy AND within 0.5 m (XZ) of `PositionToHideSimInRabbitHole` [verified, RabbitHole.cs enter/exit animation]: EA lists a Sim before
  the walk-in and until after the walk-out, so "listed" alone can be visible on the door.
- NPCs inside stay inside: no cancel, no far step. A cancel would only end `DoLoop` and still pay the hours [verified, WorkInRabbitHole decompile]; no cancel
  = EA pays the shift once at its end.
- A walk-out on a SEEN lot pages in (RkExit, before `AfterExitingRabbitHole` sends the NPC home); on an unseen lot the next 1 s scan pages in as today.
  A keeps row skips UdLive, so no worker is de-simmed at shift end (choice [inferred]).
- Normal play entries [verified, source]: ScStep (after a game save) and Cb2FeedStep; both name the lot, RcOut decides. Harness picks use `RcPickOk`.
- World load clears rows and the native identity; managed state is cleared at load and quit (`RkWorldReset`), so no partial row outlives a load.
- Household commute: no new trigger. `CldSimRefs` pins the lot of every queued interaction target; a queued work trip pages the lot in before departure;
  route-through `HpMust` is the second net [verified in source, not run].

## 2. Counters (registry `fixes-9236`, `fixes-9246`)
[9236] keep sets armed, [9237] kept whole (household / selected / unknown-scope inside), [9238] kept whole (unknown scope / map tag / no keep set),
[9239] NPCs left inside, [9240] objects kept live, [9241] native keep arm failed, [9242] page-ins before a walk-out, [9243] errors,
[9246] partial lots paged in again (any cause), [9247] of those, for a Sim on the lot or on its way. Churn = [9247] against [9236] per sim day.

## 3. Static review (diff against this design)
- Household / selected / unknown-scope: `RkBegin` refuses (lot stays whole, [9237]/[9238]); the scan leaves out only NPCs proven hidden; unknown scope counts as household.
- Only the identity set of the lot being paged out is armed; arming starts the lot's identity over (stale ids no longer twin paged objects).
- A kept jig that dies while the lot is out: ClKeptOn counts live ids only; the page-in runs, EA's tail destroys the dead jig's record; census says `differs` (expected, [kRcInDiffer]).
- Jigs are remade with new ids at world load (hbdock lane owns CbKeptNote); a partial row never outlives a load, so id-based arming is not affected.
- OFF = byte-identical to before: `Decide` returns the old refusal when the switch is 0.
- 2026-12-31: the City Hall ceremony guard (sec. 14) refuses for every Sim and changes no save data. `counts-diff` (a test read) now reports lost door jigs as `jigs=K`, apart from `lost=N`: EA remakes them with new ids at each load (docs/370 sec. 56.6). Any other lost object still counts in `lost`, and `objects=N/N classes=same` still has to hold.

## 4. Pre-mortem [inferred]
- Sims inside may sit in the native lot vector: RcObjectsRefusal "a Sim" then refuses (lot stays, safe).
- FpoEnd (frozen page-out) compares census and dropped sets: kept objects may FAIL it (stepped mode only).
- Churn: a worker's walk-out pages the lot in, so a lot may flap per shift: measure [9247] / [9236].
- Merge: CloudedBorn.cs (CbScan wrap; hbdock owns CbKeptNote), `kCounterSlots` 10000 (same value as liveness-g), tools/registry.ts MAINT_FIXES comes with world-liveness-g.
- Test (2026-12-31): a jig that is really lost, not remade, shows as `jigs=K` too; `objects=N/N` and `classes=same` then fail, unless another object of the same class appeared.
- Test: a Sim on City Hall at 02:00 refuses the page-out with "a Sim" first; the on arm retries, the control goes HOLLOW.
- Test: the counts snapshot is a static and must survive `load_world` in one process; if not, the compare answers `REFUSED counts, no snapshot` (FAIL, never a false pass).

## 5. Tests
- `node tools/selftest/rhcloud/run.ts`: shape rows, rules, 11 mutants (CloudedRhCloudCore.cs) killed. `native-mutate.ts`: 11 native mutants of the keep arm killed. clouded-test.h asserts.
- Queue `tools/harness/queues/rabbithole-cloud-1231-ea.json` (EA, set `rabbithole-cloud-1231c-ea169`, NOT RUN): repros `rhcloud-cityhall-sv-1231` (`RabbitHoleCloud=1`) and `-off` (control, 0). City Hall, Sunset Valley: count snapshot, page-out, `rh-keep` and `recloud out` on that lot id, page-in, compare, save, reload, compare. Read-backs: the born line with `KeepObjects=1 RabbitHoleCloud=1`, `kCloudedRecloud`, `kCloudedKeepObjects`. Not covered: a resort, a forced -7 save, a Sim inside the rabbit hole.
- Count compare (commit c3b1a53614): `counts-snap` / `counts-diff` count placed objects only. Sims, anything under a Sim in the slot chain and random objects (`RcRandom`) are left out on both sides (`RecloudCore.PlacedLines`); the answer format is unchanged. Limit: a placed object a Sim holds at one side only still shows (lost=1 or one extra).
- Count compare (commit 850114453c, set 1231d): effects (product key type `kEffectType`) are also left out on both sides; they have no script proxy, so one that started or stopped between snap and compare gave a false FAIL. `counts-diff` logs `recloud counts-line lot=0x.. missing|extra <line>`, at most 8 of each, door jigs last.
- The 12-11 queue `clouded-rabbithole-1211` and its reruns are archived (`tools/harness/queues/archive/`, old pins); repro `recloud-rabbithole-sv` and the `recloud-rh*` ops stay.

## 6. First game run 2026-12-13: workers inside refused their own lot
- Job `sv-rh-on` of `clouded-rabbithole-1211-rerun1-1212` (0.36.348-int1212c): in 900 s `recloud-rhnpc` answered 60 times: 56 refused, 4 "none inside". The last refused lot was rule 8 (a Sim is on the lot) 53 times and rule 9 (near a household Sim) 3 times, over 5 lots. Workers were there: the sampling counted 24 inside on Tuesday 10:00.
- Cause [verified in the source, not yet in the game]: `RkBegin` arms the keep set and `RkSims` takes the NPCs inside out of the Sim list. `RkSimsOn` then looked for the hidden NPCs in that shorter list, found none, and its fallback ("EA's count stands") said a Sim is on the lot. `RcOut` reads the same facts, so normal play was refused too.
- Fix: `CloudedRhCloudCore.SimsOn(listed, kept, other)` counts the kept NPCs. Household, selected, unknown-scope and visible Sims are never in the keep set and still refuse.
- Still correct refusals: a Sim at the door, a Sim elsewhere on the lot, a household Sim near or inside, a map tag.
- The OFF arm could never pass that step: with the switch off no Sim counts as hidden. It now has its own repro, `recloud-rabbithole-sv-off`, without the worker step.
- Passed in that job: household Sims inside keep the lot (2 inside, refused), job diff 0 differs (twice), 18 rabbit holes unchanged. Not reached: page-out, stay inside, page-in, churn.

## 7. Two faults that kept `RabbitHoleCloud=1` from being right (2026-12-13, `bugfix/clouded-deeds-1213`; fixed, compiled for both editions, not run in the game)
- **Household deeds never matched a rabbit hole.** EA's `PropertyData.RabbitHole.LotId` is the constant 0 (IL read in Steam 1.67 and EA 1.69), so `p.LotId == lot.LotId` was false for a rabbit hole the household is a partner in. With the switch on such a lot could page out; before, the rule "rabbit-hole lots stay in" hid the fault. `HouseholdDeeds.cs` now places each property: EA's lot id, else the lot of the live object, else the record of a clouded rabbit hole. A property that cannot be placed counts for every lot (nothing re-clouds) and logs `household deed: object 0x.. not found, every lot counts as the household's` once. Another world's property counts for no lot here. Callers: the census facts, the born home gate, the second mark, the keep re-cloud, the carry, the save-load check and `FarObj.cs`.
- **The in-play trigger refused every lot with workers inside.** Four reads in `CloudedRecloudTrigger.cs` counted a hidden NPC worker as a Sim on the lot: the ready rule (`GetSimsCount`), the Sim references (in the pre-check and in the sliced walk), the facts and `RtNpcHold`. All use the scan of section 1 now. Once the job holds its keep set, only the NPCs of that set are passed over (`CloudedRhCloudCore.StaysInside`).
- Still held by the trigger: a lot with a household, selected or unknown-scope Sim inside, a Sim at the door, an NPC that went in after the keep set was taken, a Sim elsewhere on the lot or heading there.
- Why a partnered lot must stay in: `RabbitHole.Dispose` calls `RealEstateManager.OnRabbitHoleDispose`, which sells that property (IL). The page-out keeps the rabbit hole live, so this does not happen today; the exemption does not depend on it.
- Proof offline: `cloudeddeeds` (rules, shape, 7 of 7 mutants), `rhcloud` (30 of 30), `recloudtrigger` (138 of 138). Proof in the game: queues `clouded-rabbithole-1211-rerun2-1213` (Steam) and `-ea`, job `sv-rh-auto` (no forced re-cloud). Both wait for the build that contains this branch. `RabbitHoleCloud=1` ships only after they pass.

## 8. Third fault: the walk-stale check refused every rabbit-hole lot (2026-12-30, `test/rabbithole-cloud-1230`; fixed, NOT compiled into a package, not run in the game)
- **Fault [verified in the source].** `RkBegin` takes the kept rabbit hole and door jigs out of the job's object list. `RcStale` then read the whole lot again and compared it with that shorter list, so they always differed. All three calls in `RcOut` come after `RkBegin`. A job with a sliced walk (the in-play trigger) therefore always ended with `walk stale, the lot's objects changed`. The compare dates from 2026-12-11, so `sv-rh-auto` could not have passed on the 12-13 build either [inferred].
- **Fix.** `RcStale` trims the fresh list with `RkTrim`, as the frozen census check already did. With the switch off `RkTrim` does nothing.
- **Static review.** `RkTrim` acts only for the lot whose keep set is armed. A new, lost or replaced object that is not kept still refuses. The Sim, camera and route stamp (`RcGen`) is unchanged. Exemptions: `RkBegin` refuses for a household, selected or unknown-scope Sim inside (`UdPlayer`, `Sim.ActiveActor`); an unreadable scan counts every Sim.
- **Pre-mortem.** A kept object that dies during the job is no longer seen by this compare (the frozen check has the same gap); `KeptOn` counts live ids only. Still to read: whether `KeptOn` also counts the ids of the other keep set (`RkKept`, `RecloudKeep=1`), because `RcDropEnd` subtracts both; whether `RcTaskPre` refuses a rabbit hole for a script task; the page-in compare by id and the save path for a lot with kept rabbit holes.
- **Test.** `node tools/selftest/rhcloud/run.ts`, row "stale check compares without the kept rabbit holes".
- **Reading of 2026-12-30.** `KeptOn` and `RkKept` are separate sets, no double count [verified]; the kept rabbit hole is on both sides of the compare by id and its page record loads as a twin, not a second object [verified]. The `RkTrim` row fails without the fix [verified]. Five suspected faults and the unread parts: `docs/handoff/rabbithole-cloud-1230.md`, "Reading step".

## 9. Five suspected faults settled (2026-12-30; compiled, no package registered, not run in the game)
- Drop list: real, narrow. The first keep set is closed over parent links, so script-less children known at `RkBegin` never reach `RcNativeOnly`. After a freeze reset the census is read again, and `RkTrim` removed only the first set: an effect started on the live hole since then would have been destroyed. `CloudedRhCloudCore.Grow` adds it to the keep set. A Sim never joins late. [verified by reading]
- Two keep sets: real. `RkRegister` names a fixed count without the rabbit holes, and the native page-in prefers it: -7. The lot now stays in whole (`PairRefused`). A summed count was not used: an effect that ends or an NPC that leaves would make it too high, again -7. [verified by reading]
- Script tasks: not real. Only `BirdCage`, `MinorPet`, `MarineLifeBase`, `Lot` and `Sim` override `GetScriptExecuteType` in the EA 1.69 gameplay DLLs [verified, IL], so a rabbit hole or door jig is not threaded. EA's lot save writes kept objects too, so a threaded object in the kept set must go on refusing. Workers are skipped as Sims.
- NPCs inside: real. A Sim on the lot sits in the native lot vector (docs/370 sec. 59), so `RcObjectsRefusal` answered "a Sim". The hidden NPCs and what they carry now join the keep set (`Content` = false for them). Household, selected and unknown-scope Sims inside still keep the lot whole.
- Compare: real. `RcFinish` leaves out effects of kept objects and the kept NPCs (`Compared`) before the save guard, the fx restore and the census read them; poses skip the keep set; `RcDropBorn` knows its ids. A rabbit hole that died still shows as missing.

## 10. Save with a lot partly out (2026-12-30; read in part, not run in the game)
- Page-in before the save [verified by reading]: `SbPass` (CloudedSaveBarrier.cs:772) calls `RecloudSavePageInCount` and `ScPageInAll`, then `SgRetry` for every lot `SgOut` lists. `SgOut` (CloudedSaveGuard.cs:890) asks only for the paged bit; a partly clouded lot is a page row with one more bit (`ClPageRowFlags`, clouded.cpp:1612), so it is listed like any other.
- Fault, fixed: `SgLoaded` (CloudedSaveGuard.cs) judges the page-in before `RcFinish` and read the census with the kept NPCs still in it. An NPC inside, or a thing it carried, that was gone by then read as lost page content: short page-in, the row stays out and the save guard sees a lot that is out. It now uses `Compared` first, as `RcFinish` does. A kept rabbit hole that died still reads as short.
- Objects beside the kept ones: native answers -7 when the lot holds more than its kept ids (clouded.cpp:2692), for example an effect the live hole started while the lot was out. In the retry of a save `CbClearEnsure` runs with `last`, so `KeepBeside` accepts them and the page loads beside them. Kept ids are not taken for spawns (`CbSpawns`, CloudedBorn.cs:1314). `CbEnsureObjects` (CloudedBorn.cs:1421) has no such filter and its objects are destroyed; that no kept object matches the ensure rule is [inferred].
- Not proven yet: no doubled object (the twin of a kept record that EA's tail destroys), the manifest, a stuck page-in of a partly clouded lot.

## 11. Two keep sets on one lot (2026-12-30; compiled as a local build, no package registered, not run in the game)
- The live keep re-cloud never holds a rabbit hole [verified by reading]. `KeepKind` (CloudedCore.cs:823) is the rule for born rows. The live op starts only for a lot in `sRcKeepWant` (CloudedRecloud.cs:1796); all feeds (CloudedSecondMark.cs:130, CloudedStoneRecloud.cs:196 and :216) and `RkPlan` itself ask `RecloudKeepKinds` (CloudedCore.cs:996), which accepts only vehicle, urnstone, gangway and weather stone. A rabbit hole gives the kind "rabbit hole" (CloudedBorn.cs:277), so such a lot is never fed. `PairRefused` did not stop ordinary rabbit hole lots.
- The one lot that could have both sets: a houseboat port with a rabbit hole (`sHsKeepPort`, hull and gangway stay live). It stayed whole; now it goes out. `PairRefused` is gone.
- Merged by id, no native change: `HsBeforePageIn` already gives native the kept count again right before the page-in (RcKeep op 4, allowed on a page row). `HsLotKept` now also counts the kept rabbit hole ids that are on the lot at that moment, each once (`KeptNow`), so an ended effect or an NPC that left is not counted. The drop (`RcDropBorn`) and the pose compare read the union (`Join`, `HsSkip`). Interface and ini keys are unchanged.
- Other kept kinds on a rabbit hole lot: the weather stone lot still stays whole (`StoneLot` fact, no keep op). Urns and vehicles go out with the page and need no keep set [inferred: `RcObjectsRefusal` names no vehicle, and an urnstone only with kCloudedStableIds off].
- The shipped ts3native.ini has `RabbitHoleCloud=0` (the rhcloud shape check asserts it), so the feature is off unless an ini turns it on. Not changed here.
- Static review: household, selected and unknown-scope checks in `RkBegin` and `RcUnitGate` still run first. Pre-mortem: an NPC that walks into the hole after the page-out, or an effect the live hole starts then, is in neither set and still gives -7 on the first try (as in section 10).
- Not examined: `CbEnsureObjects` against the kept set (destroy or second copy), and the doubled object question for a save (memory and manifest).

## 12. Kept objects at the page-in and at a save (2026-12-30; compiled as a local build, no package registered, not run in the game)
- `CbEnsureObjects` only lists; `CbClearEnsure` destroys the list after a -7 [verified by reading]. The list goes by interface (mailbox, trash can, helm, post box, resort front desk) and never asked whether an object is kept, so a kept one, for example something parented to a rabbit hole or on a live hull, would have been destroyed. Fixed: `CbKeptLive` (native identity, plus the boat set of a houseboat port) takes it off the list. That a real lot has such an object is [inferred].
- Second fault of the same kind, fixed: `CbDropKeepTwins` treats an object with the key, level and spot of a kept original as its twin and destroys it. A kept object without a page record was not known as an original. Kept ids and all Sims are now off that list. No case seen in the game [inferred].
- No second copy from the page [verified in the source]: `ClCreateBody` asks for every record whether its id is live or kept (`ClGateAct`); such a record gets a fresh id and is flagged for EA's tail, which destroys it before the layer add. A twin the tail leaves is what `CbDropKeepTwins` is for.
- Save manifest: it lists the lots that are out, not objects, so a lot that is back is not in it. That EA writes each kept object once follows from the lot vector holding it once [inferred; EA's writer was not read again, and no save was compared].
- The -7 of an NPC that entered or an effect that started: the save's odd tries call `CbPageIn(id, "savecomplete")`, so `CbClearEnsure` runs with `last` and loads beside them [verified by reading]. **It does not always succeed:** `KeepBeside` still answers -7 while script sees more objects than native has (possible for a thing the NPC carries [inferred]), and a placeholder in use gives -7 too. `SgLastTry` helps deferred lots only, not a page row. The tries then end at the `SaveRetry` ceiling with the lot still out. By rule 12-27 (`SgWriteJudge`) the save is written all the same; the refusal checks behind it were not read to the end.
- Tests: `Spare` is run by `rhcloud`; one mutant for the rule and one per call site, all killed (42/42). The call sites are checked as text only, as the game DLLs do not load there.
- Static review: the fixes only shorten two destroy lists; household and unknown-scope checks are unchanged. Pre-mortem: a kept placeholder makes the first try answer -7 with a lag, so the lot comes in on a later try.

## 13. Open build items before the set (2026-12-30)
- Pair number stays 2. [verified] `native/` has no diff against the lane base bb1c255654 and the managed diff adds no native op; `clouding-final-1231` is at 2 too.
- `FpoEnd` (frozen page-out, stepped mode): kept rabbit holes and the §217.6 keep set stayed on the lot and counted as `extra`, so every such page-out would FAIL; it also read only the first `left` entries of the lot list. Fixed: whole list, kept ids out. [verified in the source and by a text check; not run in the game]
- `RcPageSet`: nothing unfinished for objects. A kept object parented on or held by a paged one classifies as kept-slotted / kept-inventory (detached and reattached) or the page-out is refused. [verified, `RecloudCore.Classify`] Script fields of a kept object that point at a paged object are not tracked (`RcRefs` reads paged objects' fields only): a design question, not changed. [inferred effect]
- `TokenPrune` against kept objects: no fault. It drops an id only after EA destroyed the object and no live proxy holds it (`TkpIdDead`), so a live kept object is never pruned even though `Compared` takes kept NPCs out of the lot census. [verified]

## 14. City Hall award ceremony (2026-12-31; rhcloud selftest only, not run in the game)

`CityHall.AwardJig` (a `SocialJigTwoPerson`) is not in the keep set, so a page-out would take it during a ceremony. `RkBegin` now refuses the lot with "award ceremony at City Hall (retry)" while it is set, for every caller and every Sim. [verified, IL of the EA 1.69 Sims3GameplayObjects.dll]:

- Set by `CityHall.CreateCelebration` (called by `TriggerCelebration.Run`), which adds an AlwaysPersisted alarm of 60 sim minutes (`kPreCelebrationTime`) for `GreatSuccessCelebrationStart`. That one adds an AlwaysPersisted alarm of 120 sim minutes (`kMaxCelebrationTime`) for `MissedCelebrationCallback`.
- Cleared by `GreatSuccessCelebrationCleanup` (from `GiveAward.Cleanup` of the master, `CancelGathering.Run`, `MissedCelebrationCallback`, the last also when the guest has no live Sim) and by `Dispose`.

So the refusal ends at the latest about 180 sim minutes after the ceremony is triggered (both values are the code defaults and tunable). [inferred] It could stay set for good only if a persisted alarm were lost or a callback threw before the cleanup; the lot then just stays loaded, which loses nothing, so no second timeout.
