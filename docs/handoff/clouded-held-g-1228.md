# Handoff: clouded other Sims, package G (free genie, pregnant NPC, opportunity target)

Branch `feature/clouded-held-g-1228` from `502b24256` with `9f2184928` merged. Compiles against the 1.67 and 1.69 assemblies.
Not run in the game, not gated, not registered, not pushed. docs/12392 section 8 and docs/51 have no row for this yet (fold).

## Free genie: built, off
- `OsFreeGenie` (`CloudedOtherSimsGenie.cs`, rule in `CloudedOtherSimsGenieCore.cs`): genie occult object, not tied to a lamp, home lot,
  not household scope. Asked by `UdNoReturn`, `DrDecide`, `UdRsDecide`, `DsDecide` and a fifth place the design missed: `UdRsHoldFar`.
- Off: needs `kCloudedOtherSims` on and `genie` taken out of `kCloudedOtherSimsHold`.
  Log: `other-sims: type=genie ... why=genie:<off|unknown|lamp|no home|household>`.
- `DvSort` sends a genie to the fallback, so its body is made before the save [read in our code, not tested].
- `mSummoner` is the summoner, not the genie. Two readers were opened (S:549712, S:550538): both use the lamp too. Those from S:2665616
  on were not opened. We do not clear it.
- Test: `node tools/selftest/othersims-genie/run.ts --mutate` (19 mutations).
- Limit: turning the switch off in a running game while a genie has no body leaves it without one until it is on again.

## Pregnant NPC: read and designed, no code yet, still held (`tie:pregnant` in `OsTie`)
Read in the 1.67 IL (`Sims3GameplaySystems.il`; class `Pregnancy` from line 2503401, `PetPregnancy` near 3065340) [verified]:
- Hours: motives 8, show 24, walk 32, contractions 70, birth 72. Pets: 8, 24, 72 (no contractions).
- `HourlyCallback` (2510080) adds 1, does nothing on vacation or at university, and tests 24, 70 and 72 with "equal". Only it does the
  "show" interaction (24) and the puddles, event and notice (70). It is an alarm on the body, one hour after the body is made.
- `Continue(mom, justCreated)` (2509461) sets `mMom` first, adds the hourly alarm and redoes buff, walk and belly for the hour. From 70 it
  starts contractions; at exactly 72 it has the baby after a minute. Over 72: never born.
- `Sim.OnCreation` (call at 224464) calls `Continue(this, true)` when the description has a pregnancy. So every new body sets `mMom`.
- `SetHourOfPregnancy` (2513082) is public and takes 0 to 71 only. Counting through it can never reach 72 or pass it.
- So the body must exist when the count is 23 and 69 (pets 23 and 71): the next hour is then EA's own callback.

Not confirmed: that every save path has made her body before the write (only the `DvSort` order was read, not a failed make), so a dead
`mMom` in a save is still [inferred] unlikely. Not read: what `PetPregnancy.Continue` redoes, a `SetHourOfPregnancy` override for pets.

Decision for "no body in time": stop the count at 23 / 69 / 71. Keeping the lot loaded gives her no body, so it saves nothing. With the
count stopped nothing is skipped and the birth is late by the delay only. One log line per Sim.

Design (new `CloudedOtherSimsPregnant.cs`, `...PregnantCore.cs`, selftest `othersims-pregnant` in the form of `othersims-genie`):
1. `Keeps(off, unknown, household, returnable, frozen, hour, pet)`, null = may leave. `off` = `kCloudedOtherSims` off, `tied.pregnant` held,
   or not `DrOn()`; `returnable` = `DrReturnable(d)` (no home or a role: our return never makes her); `frozen` = vacation or university.
   Hold when `hour >= Cap(hour, pet) - 4`, or from 69 (pets 71). `Cap`: 23 up to hour 23, then 69 or 71. A throw holds.
2. `OsTie` and `UdTieWhy` both ask `OsPregHolds(d)` instead of `d.IsPregnant`, in one commit. `CloudedRecloudNpcCancel.cs` lines 56 and 76
   read `d.IsPregnant` as well (76 blocks the re-cloud): same change. `ClearNpc.cs:120` was not opened.
3. Count while she has no body: from `DrTick`, for claims (`sDs`) and for `sUdRsLater` entries without a claim (after a load). Keep an
   anchor (sim-ticks, hour) per description, in memory only: `want = anchorHour + whole hours since`, never over the cap. Keep the anchor
   over a return when the count is at most 1 behind `want`, else set it anew. Without that, a Sim who leaves and returns
   every 50 minutes never ages, because EA's alarm starts from zero with each body. Clear it in `DrReset`. Do not count while `frozen`.
4. The return starts at once, as for any resident (`DrTick` pages her home in when `clouddesimkeep` is on). From cap - 4 on, `DrOne` must
   not wait for "unseen" for her. `busy`, `UdAway`, pause and page-in still wait; the stop at the cap covers them.
5. `DrFail`: never let her tries reach `kRetMaxTries`, or `DrGaveUp` drops her for good. Keep the text that unloaddesim/run.ts:266 pins.
6. Scope: `IsPlayerDesc(d)` in 1, in the count and in 4 (unreadable = household); rows in householdexempt/sites.json.
7. `tied.pregnant` into the default hold list: Instantiator.cs:1203, tools/setup/build-fixes.ts:481, pattern in othersims/run.ts:26. Update
   the `d.IsPregnant)` row in othersims-mover/run.ts. Register the new test in selftest-all.ts:354 and selftest-pure.txt:782.
8. Mutations: each cap (23, 69, 71), the lead, each hold, both callers of `OsPregHolds`, the scope test, the count's cap, the tries limit.

## Pregnant NPC: third pass, still no code (our code read for the wiring, stopped at the context limit)
All [verified] by reading our source, unless marked. No EA code was read in this pass.

Exact edits, on top of the design above:
- `CloudedOtherSimsTied.cs:37` and `FarSimRebuild.cs:152` (`UdTieWhy`): `d.IsPregnant` becomes `OsPregHolds(d)`.
  `CloudedRecloudNpcCancel.cs:56` and `:76`: the same, asked once into a local.
- `DesimReturn.cs:158` (`DrOne`): the unseen part becomes `(OsPregLate(d) || (FrbOn() ? !FrbWaits(...) : DrUnseen(home)))`.
- `DrFail` (`DesimReturn.cs:184`): for her, store at most `kRetMaxTries - 1`. `RetClaim`, `DrGaveUp` and `UdReinstateLaterTick` then follow.
- Count: call at the top of `DrTick` after `DrHeld()`, over `sDs` and `sUdRsLater`, with `d.CreatedSim == null`; clear in `DrReset`.
- Tests that pin the old text: `othersims-mover/run.ts:34` and `:45` ("UdTieWhy unchanged"), `recloudtrigger/run.ts:131`,
  `unloaddesim/run.ts:92` (and 266), `othersims/run.ts:26` (hold list). `othersims-genie/run.ts:25` pins `DvSort`, which does not change.
- `ClearNpc.cs:120` was opened: it stops the clear from killing her. Keep it as it is. `EventCrowd`, `FarGroup` and the far-Sim
  filters also leave her out by `IsPregnant`: keep.

Conflict to settle before the wiring: "the return starts at once".
- `DrOne` pages a clouded home in only through `RetLoadsHome(KoOn(), claim)`, and `clouddesimkeep` ships OFF
  (`Instantiator.cs:1059`). With it off she waits until something else loads her home, and her count stops at 23 or 69.
  (`RetLoadsHome` itself was not opened.)
- With it on, her home comes in at once, and `KoHold` then keeps it loaded while she is there. For her own home, leaving gains nothing.
- Proposal: page her home in without `clouddesimkeep` only from cap - 4 on, and leave the earlier return as for any resident.

Point 4, no body just before a save:
- `DvSort` sends her to the fallback, so `DsBeforeSave` makes the body: the normal tries, then `DsRepair` (spot, old link, other outfits).
- If all fail and `repairlostsim` is on (default): she is never cleared (`CnPlan`), but the first game save is REFUSED once behind a copy
  (`sCnWarn`, `sCnCopy`); the next one is written without her body (`sCnGo`). Trips, moves and hold saves are always written.
- With `repairlostsim` off, `CnBlock` answers "pregnant" and `CnPlan` answers refuse, so the first and later game saves look refused [inferred].
- So "the save always goes through" is NOT met on the first save. That is the shared rule for every lost Sim (2026-12-23), older than the
  standing rule of 2026-12-27; changing it touches `DsBeforeSave` for all Sims.
- Our failure path has no line that clears the pregnancy. Whether EA's `Destroy` of a half-built body, or a load with a dead `mMom`,
  loses it was NOT read. The load-time return makes her body again and `OnCreation` then sets `mMom`.

## Pregnant NPC: pure core built, not wired
`mods/ts3fixes/src/CloudedOtherSimsPregnantCore.cs`, class `OtherSimsPregnantCore`; `node tools/selftest/othersims-pregnant/run.ts --mutate`
(44 of 44 killed). Not registered yet in selftest-all.ts and selftest-pure.txt (design point 7).

Settled (replaces the conflict in the third pass): her clouded home is loaded for her only in the last 4 hours before 23 or 69, without
`clouddesimkeep`; before that she returns like any resident. Pets always hold, so there is no 71 in the core.

```csharp
const int kShow = 23, kLabour = 69, kLead = 4;
int Cap(int hour)
string Keeps(bool off, bool unknown, bool player, bool pet, bool returnable, bool frozen, int hour, int lead) // null = may leave
long Want(long anchorTicks, int anchorHour, long now, long ticksPerHour)
bool AnchorStays(int hour, long want)
int Count(bool player, bool pet, bool frozen, int hour, long want, ref bool logged, out bool log)
bool Late(bool player, bool pet, int hour, int lead)
bool MayStart(bool late, bool unseen)
bool LoadsHome(bool late, bool asResident)
int Tries(bool player, bool pet, int tries, int max)
```

For the wiring:
- `player` = `IsPlayerDesc(d)`: household, selected or unreadable scope, all true. The core does not test the scope itself.
- Ask `AnchorStays` only when she loses her body (or at the first tick without a body and without an anchor), not every tick: a tick that
  comes more than an hour late would drop the hours. No anchor or false: anchor = (now, hour), `logged` = false.
- `Keeps` takes the hour from `Count` when the anchor stays (use a throwaway `logged`). With her own hour she could leave at 18, be counted
  to 19 at once and come straight back.
- Call `SetHourOfPregnancy` only when `Count` differs from her hour; count once more just before her body is made.
- After `frozen` ends set the anchor anew, or the frozen hours are counted.
- `DrOne`: `MayStart(late, FrbOn() ? !FrbWaits(...) : DrUnseen(home))` and `LoadsHome(late, RetLoadsHome(KoOn(), claim))`.
- `DrFail`: `Tries` applies at every hour, not only late, else she could be dropped before the last hours. Only for a pregnant Sim.

## Pregnant NPC: wired, held by default
`mods/ts3fixes/src/CloudedOtherSimsPregnant.cs`. Works only with `kCloudedOtherSims` on, `tied.pregnant` taken out of
`kCloudedOtherSimsHold` (it is in the default list now) and `clouddesimreturn` on. Otherwise `OsPregHolds` = `IsPregnant`, as before.
- Asked by `OsTie`, `UdTieWhy` (so `UdTied`) and the re-cloud NPC cancel (once, into a local). `ClearNpc.cs` stays as it was.
- `DrOne`, `DrFail`, `DrReset` and `DrTick` (`OsPregTick`) as listed above.
- Count just before a body is made: in `UdRsInstantiate` (every return) and `DsBuild` (every make of a save), not in `DrOne`.
- The anchors are dropped while the world is a vacation or university world, or the switch is off: set anew after it.
- The setter `SetHourOfPregnancy` without a living `mMom` is [inferred] harmless; a throw leaves the count standing.

- Her hour is read by reflection (`mHourOfPregnancy` is not public, there is no public getter); a missing field holds her.
- Tests: othersims, othersims-mover, othersims-genie, othersims-pregnant (82 of 82 mutants), clearnpc and unloaddesim green, 1.67 and 1.69 compile.
  recloudtrigger "world load resets the clocks" was a stale pin: `OsReset();` (6e82d30a5) came between the two resets. Fixed
  here in af8b798c9 (232 of 232 mutants); passes on the release head 26a98e8d4, which has no `OsReset` yet.
  householdexempt: `--quick` failed only on two rows of package M (`CloudedOtherSimsTied.cs`), now listed.

A game job must prove (switch on, `tied.pregnant` not in the hold list, NPCs only):
1. She leaves at an early hour; her hour goes on by one per sim-hour without a body.
2. From hour 19 and 65 her clouded home loads with `clouddesimkeep` off, she is made even in view, and EA's own step to 24 and 70 runs.
3. The baby is born once, at 72. A save and load while she has no body keeps the pregnancy and her hour.
4. A household pregnant Sim or pet never loses the body. An NPC pet with a home runs 1-3 with steps 19 and 67, EA steps 24 and 72,
   the litter born once on her home lot.

## Pregnant pets: same package (2026-12-28, NOT compiled or run)
Read in the 1.67 IL, class `PetPregnancy : Pregnancy` [verified]; 1.69 compared 2026-12-28, same (below):
- Own `HourlyCallback` (+1, "equal" tests at 8 motives, 24 show, 72 birth; nothing on vacation or university), `Continue` (redoes alarm,
  motives from 8, buff from 24, walk; from 72 the birth alarm after a minute), `SetHourOfPregnancy` (0 to 71), `HaveTheBaby` (removes the
  alarm, queues `Pregnancy.HaveLitter` on her home lot), `CreateNewborns` (dad found by description when he has no body).
- No contractions step. So the caps are 23 and 71, back from hour 19 and 67. At hour 72 (in labour) she is held as `pregnant:hour`.
Built: `OtherSimsPregnantCore` takes `pet` for the second cap; `pregnant:pet` is gone. Same switch and hold name (`tied.pregnant`, held by
default). Still held: household and unknown scope; no home or a role (strays, wild horses); vacation and university; unreadable hour;
the last hours. Other hold types (`rider`, `carrier`) still apply to a pet.
[inferred]: our return (`SimDescription.Instantiate`) puts a pet on its home lot as it does a human; nothing tried.
1.67 vs 1.69 [verified, IL text compare without comments; `Sims3GameplaySystems.il` lines 1.67/1.69, no differing IL offset]:
- Same: `PetPregnancy` `HourlyCallback` 3065333/1378317, `Continue` 3065535/1378519, `SetHourOfPregnancy` 3065982/1378966,
  `HaveTheBaby` 3064792/1377776, `CreateNewborns` 3064924/1377908; `Pregnancy.HaveLitter.Run` 2505190/1368187, `SpawnOffspring` 2505659/1368656.
- Same: all 261 method bodies of `Pregnancy`, `PetPregnancy` and nested classes; field lines; `.cctor` defaults pets 8, 24, 72 (human 8, 24, 32, 70, 72).
  Only Tunable attributes on fields differ. So the caps 23 and 71 mean the same on 1.69.
- Not checked: XML tuning overrides of these fields in either install's packages; callees outside these classes; nothing run.

## Opportunity target: EA code read, design settled, still held (`tie:opportunity`)
Line numbers of `Sims3GameplaySystems.il`, 1.67. The numbers used before (2107255-2107700) are the 1.69 file; in 1.67 this code is at
690440-690860. The 14 methods compared (suspend, resume, `SimCreated`, the listeners, map tag target, `SetupInteractions`,
`PostLoadFixup`, `Sim.Dispose`, `SimDescription.Instantiate`, `RemoveSimReferences`) are the same in 1.69 [verified, IL text compare].

Answers:
1. When EA suspends: `TargetDeletedDelegate` (690441) is the only caller of `TrySuspendOpportunity` (690656, private). It runs on
   `kEventObjectDisposed` (27) of the target. It works only when the target is a Sim [verified].
2. Taking the body away starts it: `Sim.Dispose` (239751-240275) ends in `GameObject.Dispose`, which sends event 27 (30231).
   `RemoveSimReferences` (240124) runs before that, but drops only listeners whose actor is the disposed Sim; ours has no actor. `Dispose`
   does not clear `mSimDescription` [verified]. That our removal always reaches `Sim.Dispose` was not checked [inferred].
3. Exception: a target held as `CustomTarget` (`MiniSimDescription`) with no `mTarget`. `Sim.Dispose` clears `CreatedSim` first (239786),
   so `TargetObject` is null when the event comes, nothing is suspended, and the opportunity can be marked as target deleted, which
   cancels it (690514, 2641724) [inferred from the order, not run].
4. Lost while suspended:
   - target: `TargetObject` is null; name and `TargetSimDescription` still answer from `mSuspendedSim` [verified].
   - listeners that name the Sim: taken out and kept in `mSuspendedListeners` [verified].
   - map tag: one fixed tag per category that reads the target live, so normally no target and no tag; it comes back by itself after the
     resume [read; the redraw was not followed].
   - interactions: `SetupInteractions` (2648931) adds none to a Sim for the target types it handles (1, 5, 13, 14); the tag builds the
     delivery interaction at the click (1382059-1382103) [the code verified, the meaning of the type numbers inferred].
   - timer: NOT stopped. Suspend does not touch the timeout and loss listeners [verified], so the opportunity can run out while the player
     cannot reach the target [inferred].
5. Give-back: `SimDescription.Instantiate` sends `kSimInstantiated` (0x137) near its end (2728841), and `SimCreated` calls
   `TryResumeOpportunity(Sim)` (690770) [verified]. All our body makes seen in `UnloadDesim.cs` and `FarSimRebuild.cs` call `Instantiate`.
   Fallback: `TryResumeOpportunity` is public, checks the description itself, and answers false for any other Sim. Its own body has no
   sleep or yield; the subscribers of `FireOpportunitiesChanged` and `AddListener` were not opened, so "cannot sleep" is [inferred].
   Call it on the sim thread, after `Instantiate` has returned.
6. Save and load in between: `mSuspendedSim`, `mSuspendedListeners` and `mSimCreatedListener` carry no "do not save" mark
   [verified], so they are saved [inferred]. `PostLoadFixup` calls `ReAddListeners` (689397): it leaves suspended listeners out and adds the
   "created" listener again [verified]. NOT read: whether a body made during the load comes before `PostLoadFixup`; then the event is missed
   and only the fallback of 5 resumes it.
7. The source has no such path in the code read: `mSource` is not cleared or restored. A source stays held.

Decision: the lot stays loaded, `tie:opportunity` stays, for target and source, pregnant or not. EA's suspend keeps the
opportunity alive but not usable: no tag, no target, and the clock runs. That is a loss for the household Sim. So there is NO
`tied.opportunity` name in the hold list. EA's suspend is only the safety net for a Sim who has no body already.

Build list:
1. `CloudedOtherSimsTied.cs:37` (`OsTie`), `UnloadDesim.cs:49` (`UdOdd`), `FarSimShadow.cs:559`: keep `FqOppTie`. First check, by reading,
   that every path that clouds a lot or takes a body asks one of them. `CloudedRecloudNpcCancel.cs:55` and `UdTieWhy` (`FarSimRebuild.cs:152`)
   do not name `FqOppTie`; see whether their callers do. Add it where it is missing.
2. `FarSimSearch.cs:323` `FqOppTie`: it skips household members without a body. Decide "unknown = hold" for a member whose opportunities
   cannot be read. Check that `FS.Named` covers source and target (not opened).
3. New `OppResume(SimDescription d, Sim s)` beside `FqOppTie`: for each household member's opportunity with `TargetSimDescription == d` and
   `TargetObject == null`, call `TryResumeOpportunity(s)`. Call it after `UdRsInstantiate` (`UnloadDesim.cs:505`), the make at
   `FarSimRebuild.cs:238` and `DsBuild`. Each call in a try; one log line only when it answers true (EA's own event was missed).
4. `DrTick` / `DrOne` (`DesimReturn.cs`): a Sim without a body who is a suspended target comes back at once, home loaded without
   `clouddesimkeep`, as `Late` does for the pregnant NPC. Same tries limit (`DrFail`), never given up.
5. Scope: nothing is written to the household Sim except EA's own resume. The target must be an NPC (`IsPlayerDesc(d)` false) for 4; 3 is
   for any target. Unreadable scope = hold. Add the rows to householdexempt/sites.json.
6. Selftest, new `othersims-opportunity` in the form of `othersims-genie`: target holds; source holds; `CustomTarget` holds; pregnant target
   holds as `tie:opportunity` also with `tied.pregnant` released; unknown household holds; no opportunity = may leave; resume called only for
   a null target with the same description; not called for another Sim; a throw does not stop the make. Mutate each. Existing pins:
   othersims-mover/run.ts:34 and :46, belongings/run.ts:32, farsimsearch/run.ts:28, unloaddesim/run.ts:96.
7. One game case: household Sim with an accepted opportunity, target a pregnant NPC on a far lot, `kCloudedOtherSims` on, `tied.pregnant`
   released. Expect `act=hold why=tie:opportunity`, lot loaded, tag there. Then in the test only: take her body, see the target
   suspended, save under a new name, load, wait for the return, see target and tag back, complete the opportunity.

Open: 1.67 `RemoveSimReferences` was read, but not all of `OpportunityManager.Fixup`; order of load and `PostLoadFixup` (6); use of
`mSource` after acceptance; `FireOpportunitiesChanged` subscribers. Nothing here was run. docs/51 has no row yet (fold).

## Opportunity items 1-6: written 2026-12-28, NOT compiled or run
Built: UdTied asks FqOppTie (route fade, frozen page-out user, walk recheck did not ask); NPC cancel asks it; unreadable member holds
(toddlers skipped); OppResume in UdRsInstantiate, claim wake, DsAccept; early return in DrTick/DrOne/DrFail; selftest othersims-opportunity.
Open checks: compile 1.67 and 1.69; othersims-opportunity --mutate, othersims, -mover, -pregnant, -genie, householdexempt, desimrefs,
belongings, farsimsearch.

## Member without a body (2026-12-28, NOT compiled or run)
[verified, IL 1.69 and 1.67 use the same members] `OpportunityManager` hangs on the Sim and goes with the body.
`SimDescription.OpportunityHistory.mCurrentOpportunities` (read by public `GetCurrentOpportunities()`) stays on the description:
`AcceptOpportunity` adds (source and target SimDescriptionId), cancel, fail and update remove. [inferred] no other path empties it
while a member is away; pets above toddler get a manager.
Rule in `FqOppTie`: live list when readable; else the history (no body, or a body without a list: one log line per sim-hour, toddlers
silent); it holds only the Sims named there. A throw from the live list: history. A throw from the history: every Sim asked is held,
with a log line. Object targets and sources are not held (no change).

## Lot clouds, player's opportunity stays usable (not built)
Workable, [inferred] from the EA read above, nothing tried. Needs: the history read above (who is named, no body required); a tag of
our own at the lot, since EA's tag is on the Sim; a wake on click, travel or call (page in, Instantiate) before EA's
`SetupInteractions`, then `TryResumeOpportunity` (`OppResume`). The timer keeps running: pausing it is a household write, not allowed.
Main risk: a missed wake path or a slow or failed page-in, and the opportunity runs out or is marked target deleted while the player
cannot act. Object targets need their own wake.

## Next
0. Compile 1.67 and 1.69 at the final head (stopped 2026-12-28 for a quiet window): `tools/setup/build-fixes.ts` with
   `TS3_REF_DIR=<main>/game-copy/assemblies` and `assemblies-ea169`, `TS3_BUILD_DIR` outside the repo.
1. Opportunity target: the build list above. Game job for the pregnant NPC (list above).
2. Game job for the genie: remove body, save under a new name, load, body back, state equal, second load.
3. householdexempt selftest: the row for `CloudedOtherSimsGenie.cs` is added, the result was not seen (slow).

## Opportunity targets, step 2 (2026-12-28): FqOppTie, hot table, OppWaits behind `clouddesimopp` (default off)

Nothing compiled or run (quiet window). Step 3 is not started.

**Is the hold in FqOppTie the only one? No.** `RcHouseLots` (CloudedRecloud.cs:857) starts at the household, its Sims and
descriptions, depth 6. A member Sim -> OpportunityManager -> list -> Opportunity -> `mTarget` is about 5 steps [inferred: the
manager's field layout was not read]. `RcReacher.Step` (CloudedRecloud.cs:660-668) marks the current lot of any reached GameObject, and a
Sim is one. So while the target has a body on his home lot, `SimRefers` is yes and `DesimClear` is no (CloudedRecloud.cs:553-560): the lot
job refuses. Only a path that takes the Sim alone gets past it; after that `mTarget` is empty, the walk stops at the description
(SimDescription is not expanded) and the lot can cloud. Which per-Sim path takes him first was not followed [inferred: far-Sim and other-Sims movers].

**The narrow exception in the walk: not built.** It would be: in `RcReacher.Step`, household walks only, when the node is an
`Opportunity`, drop `mTarget` from the children (without marking it seen) if `OppMayLeave` says so and it is not also `mSource` or
`CustomTarget`. Every other path to the Sim still enqueues him and holds. It is not certain to be enough: the opportunity's target-deleted
and completion listeners may name the Sim again within depth 6 (a hold stays, safe direction), and `HwIdLot` (CloudedRecloud.cs:615) marks
the lot of a `SourceOrTargetInfo.ObjectId`, which may name the target Sim too. Read both before building. The same walk feeds the save-time
`hwLots` (CloudedSaveLoad.cs:576).

**Built:** `OppMayLeave` / `OppNarrow` / hot table (64 entries, 3 sim-hours, cleared in `DrReset`) / `OppWaits` (hot or home loaded), all
in FarSimSearch.cs. `OppNarrow()` is `sOppHooks && ShortcutOn("clouddesimopp")`; `sOppHooks` is false until step 3.

**Step 3 needs:** `CloudedOppTarget.cs` with the four hooks; set `sOppHooks = true` only when all four patched (pin 'hooks off by default'
stays true: the declaration does not change); the two click hooks call `OppMarkHot(d.SimDescriptionId)` before the wake; the walk exception
above; compile 1.67 and 1.69.

**Checks, in run order:** `node tools/selftest/othersims-opportunity/run.ts`, then `--mutate`; then othersims-mover, belongings,
farsimsearch, unloaddesim, othersims-pregnant, othersims, householdexempt; one compile 1.67 and 1.69.

**Risks:** (1) EA may resume on `kSimInstantiated` before our `OppResume`, which then resumes nothing and marks nothing: a Sim woken by
phone, invite or claim is not hot. (2) "Home loaded" brings him back while the lot is in; if a per-Sim mover takes him again while it
stays in, he can go and return repeatedly. Watch both in the live test. (3) Not folded yet, so no PLAN.md switch row; the type stays held
by name until its game job passes.

## Opportunity targets, step 3 (2026-12-28): hooks, resume mark, guard. NOT compiled or run
- `CloudedOppTarget.cs`, installed from `EaFixes.cs` after `ApplyFarSimSearch`: `OpportunityMapTag.get_Target`, `.get_OpportunityTarget`,
  `.ClickedOn`, `OpportunityTrackerModel.TriggerInteraction(int)`, `Opportunity.TryResumeOpportunity(Sim)`; `sOppHooks` = all five in.
  Names and signatures read in 1.67 IL; in 1.69 the method names were seen (TryResume and TriggerInteraction headers too).
- Resume hook is the shared hot mark (EA's `SimCreated` and our `OppResume`).
- Guard: narrowed `OppWaits` is hot only (design said "hot or home loaded"; dropped, it looped with the movers).
- **Walk exception (RcHouseLots): NOT built, so while the target has a body his lot stays held.** Missing: (a) whether the opportunity's
  target-deleted / completion listeners name the Sim again within depth 6 of the household walk (their classes and fields not read);
  (b) whether `HwIdLot` (CloudedRecloud.cs:615) marks his lot from `SourceOrTargetInfo.ObjectId`; (c) the field path
  manager -> list -> Opportunity (`mTarget`) not read. Until then only a per-Sim mover that takes him first lets the lot go.
- Join: `EaFixes.cs` one line; one row in householdexempt/sites.json.
- Unchecked: the map tag is redrawn after EA's suspend (`FireOpportunitiesChanged` not followed); `Ft4Wake` from a UI click has brought
  him back before EA reads `Target`; `Patch` may refuse a method EA inlines (then none is active, log line says which).

Game job (switch `clouddesimopp` on, active Sim with an accepted "deliver to Sim" opportunity, NPC target with a home on a far unseen
lot). A run that never saw "lot out AND body gone AND suspended" is VOID.
- A: tag at his home, name right, tag click shows Deliver, complete, reward. B panel click. C phone turn-in. D travel only.
- E save under a new name while out, load, complete. F let it run out, same sim-time as H.
- **G control, must FAIL:** `FqOppTie` narrowed on, hooks and wake off (test-only: patches skipped, `sOppHooks` forced true; needs a
  test switch, not built). Expect lot out, suspended, no tag, no Deliver. If G passes the tag/Deliver check, the check proves nothing.
- H switch off: lot loaded, `tie:opportunity`.

Checks, in run order: compile 1.67 and 1.69; othersims-opportunity, then `--mutate`; othersims, -mover, -pregnant, belongings,
farsimsearch, unloaddesim, householdexempt.

## Step 4 (2026-12-28): bucket-chain fix and walk exception. NOT compiled or run
- Commit 17601684e (cherry-picks onto d810eef5f, `git merge-tree` clean): `RecloudCore.Enqueue` queues a `Dictionary`2+Slot.Next` chain at
  its head's depth. `CiWalkHits` (depth 4) and `RcDangling` (diagnostic) have their own loops, not changed or checked for the same hole.
- More nodes [inferred]: about +10-35% in the dictionary-reached part, not measured. The route walk's cap is 5000 (depth 5): more walks may
  end incomplete (refuse). Read `rcwalk-house` nodes live.
- Commit 6d5d32ebd: `OppWalkDrop` (FarSimSearch.cs), household walks (`!lotObjects`), off in the save's walk (`sOppWalkKeep`,
  CloudedSaveLoad.cs): there it would drop the lot from the save's load list. Its tests are in the commit after it.
- Section 7's "points 5 and 6" were not in the notes file; the tests were written from its condition.
- Unread / inferred: that the propagate info holds the target Sim's id (writer not read); when `OpportunityHistory` export info is filled
  (if at accept and it shares or copies the id, `HwIdLot` still marks his lot and the exception does nothing); which Sims
  `Relationship.AddMapTags` tags (a tag holds); 1.69 `Slot` class not compared; `Slot.Next` seen in 1.67 mscorlib IL only; collision rate.
- Checks, in run order: compile 1.67 and 1.69; recloud, keepkinds, recloudtrigger; othersims-opportunity, then `--mutate`; othersims,
  -mover, -pregnant, belongings, farsimsearch, unloaddesim, householdexempt.
