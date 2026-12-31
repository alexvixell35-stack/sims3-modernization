# 12387. Visitors on clouded lots: what happens today, and whether a far visit is needed

2026-12-27, branch `docs/clouded-lot-visitors-1227` (design), `feature/clouded-lot-visitors-1227` (counter). Static: our
code and the decompiled EA scripts were read. **No REA session was run** (context budget went to the code reading); part 2
rests on the existing ledger and on managed code, and section 6 lists what REA still has to confirm. Of the designs only
the visitor counter (0.6) is written. **No game run yet.** Ledger: docs/51 §882.

Markers: [verified] = line read by me; [agent] = line read by a read-only sub-agent in this session, not re-read by me;
[inferred] = not read. File paths without a folder are in `mods/ts3fixes/src`; EA paths are in the local decompile of the
gameplay assembly.

## 0. Answer to Rodney's question first: does a far visit make sense?

**Mostly no. For the Sims that far-Sim covers, the far visit already exists. A separate visit system is not worth building.
What remains is small and has one cause: animals, service Sims and role Sims are outside far-Sim.**

### 0.1 The two distances

| | Goes out | Comes back |
|---|---|---|
| Clouded lot (auto re-cloud) | More than 370 m from every household Sim and route end, more than 390 m from the camera target and eye (476 m at Lot LOD 300), not in view, idle 120 s (30 s when memory is tight), no Sim on it and none heading to it. `Instantiator.cs:1199-1201`, docs/416 §1 and §1c [verified] | Preload ring: 310 m of a household Sim, 330 m or more of the camera (docs/416 §1c) [verified in the doc, ring code not read: `CloudedPreload.cs` is the Lenovo's]. Also any body that queues for it, routes to it or sets foot on it (section 1) |
| Far-Sim body | Unseen and past the far radius plus a 50 m gap of every viewer. Far radius: 450 m, Sunset Valley 300 m (`FarSimShadow.cs:127-133`, `FarSimT4.cs:50`). A take made for clouding uses 250 m instead (`kUnloadDesimFarWake`, on, `Instantiator.cs:1062`; `CloudedCensus.cs:28`), so past 300 m [verified] | On screen, or inside the same radius (250 m for a clouding take), one per real second, at an unseen spot (`FarSimT4Core.cs:66-78`) [verified] |

A lot can only be clouded at 330 m or more from every viewer. A clouding take is allowed from 300 m. **So there is no ring
between the two distances**: every eligible, unseen Sim at or heading to a clouded lot is already far enough to be taken
[verified from the numbers above; not measured in the game].

### 0.2 What a covered Sim does with a trip to a clouded lot today

- An unseen, eligible NPC that queues an interaction on a clouded lot, or plans a route to a point on it, is taken at the
  start of the trip: EA fade, no route, no placement. Our record holds the Sim id, the lot, the goal point and a due time
  from the walking distance; after that time the record stands at the lot's entry point. `CloudedTeleportGate.cs:21-23`
  (comment), `:159-195`, `:243-254` [verified]. This is the far visit: who, which lot, where, from when.
- A Sim that is already without a body runs no EA autonomy, so it starts no trip of its own [inferred from EA: meta autonomy
  scores bodies]. The far model and `farsimaway` choose for it (`Instantiator.cs:1224`); the picker code was not read.
- Nothing is simulated on the clouded lot for such a visit: no motives, skills, theft or damage [inferred: the trip record
  has only the four fields above; `FarSimRecord.cs` not read].
- A lot paged in later: its far visitors get bodies through the near wake, one per real second at unseen spots. This is
  after the lot shows, not before [inferred from `FarSimT4Core.cs:66-78`; conflicts with "a lot shows its visitors only
  when complete" for a lot that comes into view fast; far events solve the same for events with `StageLive`].

### 0.3 Who far-Sim does not cover

`FarSimT4Core.AgeTake` refuses every non-human (`FarSimT4Core.cs:53-61`); the exclusion list names pets, service Sims,
Sims in a situation, no home, pregnant, age-up, dying (`FarSimShadowCore.cs:12-15`); role Sims, genies and imaginary
friends are never faded by the unload (`UnloadDesim.cs:54-63`); children and younger are refused; occults are off
(`kFarSimOccult`, `Instantiator.cs:1068`) [all verified].

Not covered: **stray pets, wild horses, unicorns, deer, raccoons** (deer and raccoons are role Sims as well), **service
Sims** (maid, burglar, firefighter, police, repairman, babysitter...), **role Sims** (bartender, paparazzi, tourist...),
children, ghosts, occults.

### 0.4 What these do today: they are not kept off the lot, they keep the lot in

The task's reading ("cannot go onto such a lot") is wrong in one point. Nothing refuses them. For an uncovered creature:

1. Heading to a clouded lot: the take is declined and **the whole lot is paged in** for it (`CloudedArrive.cs:57-71`,
   `:90-102`; venue gate and queue hook) [verified / agent].
2. Standing on a loaded far lot, or heading to it: **the lot is never clouded** (`RtNpcHold`,
   `CloudedRecloudTrigger.cs:426-457`, no species test) [verified]. Wild horses stay on a lot 720 minutes or longer, deer
   and raccoons 60-120 minutes and then pick the next lot, strays 30-90 minutes [agent].
3. One real block exists: with `kCloudedRecloudNpcCancel` (on) the trigger cancels an **unseen NPC's route to or use of**
   a lot it wants to cloud (`Instantiator.cs:1204`; `CloudedRecloudTrigger.cs:448-452`) [verified the switch and the call,
   `CloudedRecloudNpcCancel.cs` not read]. That NPC does lose its visit.

So the cost is memory and page-in work (a park paged in for one raccoon; a park that never goes out because the herd is
on it), not missing visits.

### 0.5 Remaining cases

| Case | Size | What to do |
|---|---|---|
| Pool animals (stray, wild horse, unicorn, deer, raccoon) | [inferred] 10-25 bodies in a Pets world; each holds or pages in one lot | Section 4, design A |
| Service Sims at non-household lots | [inferred] rare: most services serve the active home first (`Service.FindAssignment`) [agent] | Leave: page-in is right, the service needs the objects |
| Role Sims with a giver object | none: role-giver lots stay loaded (docs/370 §43.5) [verified in the doc] | Leave |
| Role Sims without a giver (tourist, paparazzi, explorer) | [inferred] a few per world | Count first |
| Seen Sim walking to a clouded lot out of view | correct today: it walks, arrival pages the lot in | Leave |
| NPC whose route the trigger cancels | unknown | Count first; better: take instead of cancel when eligible |
| Far visitors appear one per second after a lot shows | every page-in of a visited lot | Section 4, design B (small) |
| Children, occults | existing far-Sim lanes (docs/1041, `farsimoccult`) | Not here |

### 0.6 Cheapest measurement that counts the remaining cases: the visitor counter

Final design. Report only, no behaviour change. Switch `cloudedvisitorcount` / `kCloudedVisitorCensus`, default OFF.
Code: `CloudedVisitorCount.cs`, `CloudedVisitorCountCore.cs`.

- **Own read-only pass.** Not counted from `RtNpcHold`: it changes NPC-cancel state (`RtNcFree` marks a sent cancel timed
  out, and it can collect cancels).
- **All clouded lots.** The re-cloud trigger checks one lot per step and ends its round at the first ready lot, so its
  round does not visit every lot. The counter's pass covers every lot itself, with a time bound per tick
  (`RecloudTriggerCore.kSliceUs`), one sample per real minute.
- **Script reason.** A script reason (Situation or service request) usually also keeps a service Sim's lot loaded. Those
  lots are reported as `scripted=`, not in `held=`.
- **No side effects.** Quiet mode `sRvQuiet` keeps the shared checks it reuses from writing the warp-link cache, counters
  and logs. Not quiet: the `played: ownhas` query and its cache, which the trigger would fill with the same answer, so it
  may log or ask earlier.
- **Time limit.** The slice bound applies between lots; one visitor-held lot can run over it (two refusal checks, each with
  a full Sim reference walk). Slice inside the lot before this is ever armed. `max-us` includes the setup and last step.
- **Holders and `SimsOn`.** The refusal check the counter reuses gets `SimsOn = no`: every counted Sim on the lot is a
  holder. Before this fix (2026-12-28) a community lot with a visitor on it counted as `reason=`, not `held=` or
  `scripted=`; `held=` numbers from builds of `35c3e3fe12` are invalid.
- **No counter slots** (the registry had no free block): log lines only.

One line per sample, each column as now/average/peak (`sample`, `clouded`, `cand`, `unreadable`, `max-us` are single values):

`visitor-count: sample=N clouded=C cand=K deer= raccoon= unicorn= horse= stray= role= service= held= onlot= passing= hh= tied= other= scripted= reason= unreadable=E max-us=U`

**The answer is the average (the middle number) of `held=`.** Below about 3 lots we stop here. Above it, a later lane
handles animals heading to an unseen clouded lot without a body; those with a household relationship keep theirs.

Test: 2 jobs of 30 min from new games (repros `visitor-count-ap`, Appaloosa Plains, and `visitor-count-bp`, Bridgeport),
queue `tools/harness/queues/clouded-lot-visitors-ea-1228-ea169.json`. A job without samples or without clouded lots is HOLLOW.
**No game run yet.**

## 1. Part 1: today, per class

EA columns: [agent] unless marked. "Ours" = section 0.4 rule 1 or 2 unless a row says more.

| Class | Who starts the trip (EA) | EA placement and leaving | Ours on a clouded lot |
|---|---|---|---|
| Townie visitor | meta autonomy, `VisitCommunityLot` (`Autonomy.ScoreInteractionsForMetaAutonomy`) | body routes; front door optional; leaves by autonomy | eligible and unseen: trip take (0.2); else page-in |
| NPC resident going home | `Sim.MakeSimGoHome`, `GoHome` | routes into `LotHome`, body stays | pre-hook pages the home in (docs/370 §42); far-Sim holds residents of homes that stay out |
| Service Sim | `Service.Simulate` / `FindAssignment` / `CreateSim` | made hidden at the road, service car; leaves by car, fade, destroy; description stays in the service pool | `CreateSituation` and `DoRouteToLot` hooks page in (`CloudedVenues.cs:319-337`); never taken |
| Burglar, firefighter | service alarm (burglar: random, night) | start at the lot corners or mailbox | same as service |
| Role Sim | `Role.SetupAlarms` / `StartRole`, daily | body made off screen, walks to the role lot; giver must be in the world when there is one | giver lots stay loaded; body never faded |
| Stray pet | `StrayPets.StrayPetHelper`, hourly; active home or random lot | `InstantiateOffScreen` + `GoToLot`; buff ends after 30-90 min, then `MakeSimGoHome`, which fades and destroys a Sim without a home lot | page-in; holds the lot |
| Wild horse | `WildHorsePool.HerdBehaviorCallback`, every 120 min; any lot by weight | off screen near the lot; new lot after 720 min at 10 % per check | page-in; holds the lot |
| Unicorn | `UnicornPool` alarm, hour 8; fishing lots or a qualifying active home | off screen, invisible, spawn interaction; despawn hour 18 | page-in; holds the lot |
| Deer, raccoon | roles (`NPCAnimal.StartRole`, `ScoreLot`: any lot by weight) | made as a role Sim, routes; on route failure teleported to mailbox or road; new lot after 60-120 min; `EndRole` fades and destroys | page-in; holds the lot; never faded (role) |
| Small animals, insects | `ObjectSpawner` products: objects, not Sims [agent, inferred from file names] | - | our spawn gate (objects only, `CloudedSpawnGate.cs`) |
| Zombies | `LunarCycleManager`: existing townies near the selected Sim's lot | body stays after sunrise | near the selected Sim, so on loaded lots |
| Babysitter, invited guests, party guests | phone / `HouseParty.TimeToInviteGuests` | missing bodies made off screen near the lot, then walk | target is a household lot: never clouded; arrive for real |

Is the spawner object needed? Wild horses, strays, deer and raccoons use no spawner object: their managers pick a lot and
make the body off screen beside it [agent]. So paged-out objects do not stop these spawns. `ObjectSpawner` lots are pins
or handled by the spawn gate (docs/370 rule 16, §106).

## 2. Part 2: what the engine needs (static, from the ledger and managed code; REA not run)

- The lot shell stays when its object layer is out; the lot lookup still finds it (docs/370 §75.2 "World-lot tree",
  `ClFindLot`) [verified in the doc]. `LotManager.GetLotAtPoint` on a clouded lot works (used at
  `CloudedTeleportGate.cs:249`) [verified].
- A body can be made beside any lot with no object on it: `Service.GetPositionInRandomLot` searches footpath, then outside
  the lot, then the entry point; no door or mailbox needed [agent].
- Removing a body and keeping the description is an EA pattern: `GameObject.FadeOut(false, true)` and `Sim.Destroy`
  (docs/370 §42.1 D1 [verified in the doc]), `Sim.DestroyMyself`, `NPCAnimal.DisposeNPCAnimalCreatedSim` [agent].
- Pool animals have a `SimDescription` in the pet household that survives the body. The pool counts descriptions, not
  bodies; a wild horse without a body is made again at the next herd check; a stray is chosen again only when it has no
  body; `PetPool` drops ids without a description at load [agent]. So EA's managers already treat the body as disposable,
  and nothing is deleted or double-counted when it goes.
- Routing on a lot whose objects are out (footprints, rooms, door portals, terrain only): **not read**. Known addresses to
  start from: inside-lot test `0x869360`, lot lookup `0xC62D40`, lot front door `0x631800`, placement core `0xB46160`
  (docs/51, Steam 1.67; EA 1.69 addresses not looked up). Not needed for design A or B, which never put a body on a lot
  that is out.

## 3. Rules that bound every design

Household, selected and unknown-scope Sims are never taken; guests of the household arrive for real; player actions are
never refused; nothing that matters is lost in a save; a paged-in lot shows visitors only when complete; an event lot gets
no extra Sims; no sleeping frame of ours on a script stack; no fake success. `RecloudCore.cs` and `CloudedPreload.cs`
are not changed by any design here.

## 4. Designs

### A. Animal away (recommended): let EA's own managers do it, veto only clouded picks

No record, no body rebuild of ours.

1. Pick side: in the four EA pickers (`StrayPetHelper` random-lot branch, `WildHorses.FindGoodLot`,
   `NPCAnimal.ScoreLot`, unicorn lot list) a clouded lot that no viewer can see scores as today, but the trip is not
   started: the animal is recorded as "at lot X until T" (T = EA's own stay length) and no body is made. Hook at method
   entry and return only, no frame of ours stays on a stack.
2. Animals with a body on a loaded far lot that the trigger wants: unseen and not tied to the household (no relationship
   with a household Sim, not being adopted, not ridden or carried, no interaction with a household Sim) get EA's
   fade-and-destroy; the pool keeps the description. Deer and raccoon end through EA's `EndRole` path.
3. Return: at T the record ends and EA's next alarm picks again as in the normal game. A lot paged in while a record
   names it: the animals of that record get bodies through EA's off-screen instantiate plus `GoToLot` before the lot is
   shown (hook the page-in finish the far events use; no change to the preload code), capped at 4 per lot.
4. Save: the record is not saved. A save, or a load without the mod, sees pool animals without bodies, which is a normal
   EA state. Nothing to repair.
5. Limits: the pools' own caps (docs/2051). Cost per tick: none; one dictionary lookup per EA pick.
6. Household: an animal the household befriended or is adopting counts as household scope and is never touched. The
   stray's visit to the active home is not changed.

Skipped on purpose: motives, relationships, theft and damage during the stay. Raccoons knocking over trash cans on an
unseen NPC lot is the only lost effect [inferred]; the lot's objects are out anyway.

### B. Complete visitors at page-in (small, independent of A)

When a lot with far trip records (`sTgVisits`) or far residents is paged in for a viewer, build those bodies before the
lot is shown, through the far-event staging (`StageLive`, `FevHolds` to skip event lots). Reuses existing takes and
returns; adds no new record. Known gap in the reused part: when a staging build stops, the lot shows with what is there
(far-events core, `FarEvent.cs:542`, comment) [agent].

### C. Full visit records for every class (not recommended)

One record type for all classes with simulated stay, motives and effects, saved in our sidecar. It repeats far-Sim for
humans, needs body rebuild for service and role Sims that our save path refuses today (`UdNoReturn`), and its only gain
over A is service and role Sims, for whom page-in is the correct answer.

### Recommendation

Run the census (0.6) first. If it shows held lots: build A, then B. Never C. Also change the trigger's NPC cancel to
"take when eligible, cancel only when not" so no human visit is lost; that is a far-Sim lane change, not a new system.

## 5. Build plan (Claude wall-clock; only L0 started)

| Lane | Work | Time | Game runs (separate) |
|---|---|---|---|
| L0 | `kCloudedVisitorCensus` report line + selftest (code written, not run in game) | 40 min | 2 idle runs of 30 min (Appaloosa Plains, Bridgeport) |
| L1 | A pick-side veto and record, switch `kCloudedAnimalAway` (off), pure core + selftest with mutants | 2 h | smoke 10 min; AP 30 min with and without |
| L2 | A step 2 (unseen animal on a wanted lot), `kCloudedAnimalAwayTake` (off), household-tie exemption test | 1.5 h | repro: stray befriended by the household must keep its body |
| L3 | A step 3 / B staging at page-in, `kCloudedVisitorsStage` (off); waits for the far-events core to merge | 2 h | page-in repro: no body appears after the lot shows |
| L4 | trigger cancel becomes take-first, `kCloudedRecloudNpcTake` (off) | 1 h | existing recloud-auto queue |
| RE | section 6 | 1 h | none |

## 6. Open questions (REA or decompile)

1. `Sim.GoToVirtualHomeInternal.Run` after line 4470: is it really the stray's exit, and does it destroy the body in
   every branch? [agent: not read to the end]
2. `Sim.Dispose`: does any pool or herd list drop the animal when its body goes (herd membership of wild horses)?
3. `NPCAnimal` role: does the role manager end or re-create the role when the body is gone before `EndRole`?
4. Unicorn: `StartSpawnAlarm` has no caller in the two assemblies searched [agent]; who arms it?
5. Native: does a route planned onto a clouded lot succeed on bare terrain (needed only if a body is ever allowed on a
   lot that is out; A and B avoid it)? EA 1.69 addresses for the four natives named in section 2.
6. `FarSimRecord.cs`, the `farsimaway` picker and `CloudedRecloudNpcCancel.cs` were not read.

## 7. Decisions for Rodney

1. Build nothing until the census shows held lots? Recommended: yes.
2. Animals on unseen NPC lots lose their effects on the lot (trash, digging). Recommended: accept.
3. An animal with any relationship to a household Sim counts as household. Recommended: yes.
4. Service and role Sims keep paging their lot in. Recommended: yes.
5. Design B changes when far visitors appear (before the lot shows instead of after). Recommended: yes, after the
   far-events core merges.
