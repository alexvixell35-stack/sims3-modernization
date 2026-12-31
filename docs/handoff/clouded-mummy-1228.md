# Handoff: clouded other Sims, package MU (tomb mummy)

Branch `feature/clouded-mummy-1228` from `9f2184928`. State: reads only, no code yet. Answers 1, 2, 3, 4 and 6 done, **5 partly (section 8 is the newest state)**; the build list at the end says per step whether it can start.
Design: `clouded-movers-design-1228.md` section 3. S = 1.69 `Sims3GameplaySystems.il`, O = 1.69 `Sims3GameplayObjects.il`.
[read] = instructions opened; [name] = judged only from the method name or a call list; [open] = not read.

## Gate 3.5-1: who picks or purges the body-less description (NOT finished)
No picker or purger found so far. The gate is not passed until the [open] rows are read.

Purge:
- `SimDescription.OnWorldLoadFinished` (S:2061193) disposes a loaded description only with no household and no death type, or when its
  household does not list it. A mummy listed in the NPC household stays [read].
- `SimDescription.PostLoadFixUp` (S:2062120): goes over household members and disposes one only when its `Fixup()` throws [read to S:2062215].
- `PostWorldLoadCleanUpSupernatural` (S:2063431): vampire, werewolf, witch, fairy lose the occult state, Bonehilda is disposed; the mummy
  type is not tested [read].
- `Service.DestroyAllServiceSimsBeforeSwitchingWorlds` (S:403173): bodies with a service only [read].
- `Household.Cleanup` (S:7455): start and S:7815-7865 read; there a member goes only on a household mismatch. The rest is [open].
- `GameStates` travel (`ImportTravellingHousehold` S:2975299, `PostTravelingFixUp` S:2976306, `SwitchWorlds` S:2973929),
  `RemoveSimFromPool` (S:402545), `FakeMetaAutonomy.ProcessDisposeQueue` (S:2269132), `MiniSimDescription.PackSim` (S:908407) [open].
  Travel matters most: tombs are in vacation worlds.
- `CharacterImportOnGameLoad` (S:2948464) disposes "cruft"; world import by its name [name, open].

Pick:
- Role fill, in-world: `Role.IsSimValidForAnyRole` (S:655608) refuses special households except tourist and servobot. The NPC household
  counts as special [inferred: `get_IsSpecialHousehold` not opened]. The foreign role path (S:2623256) works on mini descriptions [open].
- Performer show (`GetRandomNPC` S:1236918) needs a body and a performer career [read].
- Party random guest (S:2552888) needs a celebrity level [read].
- `Household.FindSuitableServiceAndTownieAccomodations` (S:6625) gives every NPC-household member a virtual home. It does the same with a
  body present, so it is not new [read].
- Time traveller requests pass the NPC household to `RequestTimeTravelerSimDesc` [open]. Move in with partner excludes it (S:2235171) [read].
- [open]: `AllSimsLivingInWorld` (S:5925, does it skip special households), story progression `SelectRandomSimDescription` (S:1116333) and
  `KillSim` (S:1121704), phone callees (O:667153), online dating (S:1240506), boss and coworker choice (S:42879, S:23497), sports and spar
  opponents (S:634770, S:793162), alien visit (S:2509235), private eye (S:761992, S:2202616).

## Other gates
- Gate 3: `TombMummyDestroy` (O:1180387) does, in order: `TombMummyRemoveBroadcaster`, remove the description from the NPC household,
  `FadeOut`, `mTombMummy = null`, `mTombMummysTarget = null`. **It does not touch `mMummySleepFXAlarm`**: design 3.2 step 2 is wrong there.
  Read `CommonCleanup` (O:1179543) for the alarm.
- `TombMummyCreate` (O:1180235): `CreateMummyDescription` and the not-contactable flag come before `Instantiate`; if the push is refused it
  calls `TombMummyDestroy`, which removes the description. Our give-back must not use that ending while tries are left.
- Not in the design: EA calls `AddOccultType` after `Instantiate`. On the second body the description has the type already; see
  answer 3: leave that step out.
- Gate 2 (`LookInside.Cleanup`) and gate 4 (wander and return interactions): [open].
- Gate 5, 1.67 against 1.69, method text compared by script: SAME for `TombMummyCreate`, `TombMummyDestroy`, `CreateMummyDescription`,
  `TombMummyPushExitSarcophagus`, `TombMummyRemoveBroadcaster`, `CommonCleanup`, `Sim.DoInteraction`, `OnWorldLoadFinished`,
  `IsSimGoodForRoleCommonTest`. 1.67 lines: O:678198, 678350, 678102, 678399, 678381, 677506, S:238876, 2719923, 397680.

## Wiring notes
- `CbTombAfter` (`CloudedTomb.cs:89`) is called at `CloudedReplay.cs:213`, `CbTombWb` at `:635`, inside the world-builder window. [open]: does
  either run for a lot that was clouded again in play, or only for a lot clouded since world start? Settled: answer 2 below.
- `OsType` (`CloudedOtherSims.cs`) has no mummy type and `sTypes` in the core is fixed at 14 entries: a new type, or a sub-type, plus an entry
  in `kCloudedOtherSimsHold`, touches shared files (list for the join).
- `OsAskBody` asks `OsTiedAsk` first, and `OsInSlot` already covers the slot rule.
- Sidecar: not `FarSidecar.cs`. See answer 6.

## Answers, second session (12-28)
Marks: [verified] = IL opened; [inferred] = not opened or only concluded. S and O as above, s and o = the 1.67 files.

### 1. Travel: the body-less description stays, once, in the vacation world's own save. No change of design needed
- `GameStates.SwitchWorlds` (S:2973615, s:1520702) saves the world that is left with `LoadSaveManager.SaveTravel`, going out (S:2973844) and
  coming home (S:2973970) [verified]. `SetupLoadFileName` (S:2975053) then maps the destination to one file per world, and `GetLoadFileName`
  (S:2975155) uses that file when it is a valid save, else the new world [verified]. So a second trip loads the tomb world as it was saved.
- The NPC household is a persistable static of that world's save (`sNpcHousehold`, S:2490) [verified]. It is not taken along: travel calls
  `Bin.ExportHouseholdForTravel` (S:2973921) [call verified] for the travelling household only [inferred: body not opened].
- Coming home, `SwitchWorlds` resets only Sims from `AllSimsLivingInWorld` (S:2973929), which leaves out special households
  (`GetHouseholdsLivingInWorld` S:6309); the NPC household is special (`get_IsSpecialHousehold` S:8351) [verified]. This closes the [inferred]
  mark in the "Pick" list above.
- `ImportTravellingHousehold` (S:2975222) moves out only descriptions with a mini description from another home world that claim this world as
  home, in state StartVacation (S:2975359-2975376) [verified]. The mummy's mini is made from its own description (`UpdateMiniSim` S:906096), so
  both home worlds are equal and it stays [inferred: `SetMemberFields` not opened].
- `PostTravelingFixUp` (S:2976241) merges mini data into every description that has a mini (S:2976306-2976341) and creates no body for the NPC
  household; its body code is for the active household and for children who need a mother [verified, except S:2976966-2976990, not read].
- `AddMiniSims` (S:905697) makes a mini for every description of every household except the previous-traveller one, body or not [verified]. EA
  does the same for a mummy with a body, so this is not new. No duplicate comes from it, as a mini is unpacked only on request
  [inferred: the callers of `MiniSimDescription.UnpackSim` were not listed].
- 1.67 against 1.69: SAME for all methods named here.
- Consequence for the sidecar: the row must be keyed by save AND world, because the same save holds several worlds.

### 2. Does `CbTombAfter` run for a lot clouded again in play? YES, but it is the wrong place for the join
C = `mods/ts3fixes/src/`.
- Chain: `CbPageIn` (C`CloudedBorn.cs:1677`) queues a `CbCheck` for every page-in that worked (`:1783`); the check pass runs `CbWorldStartReplay`
  (`:2048`), whose "tomb" step calls `CbTombAfter` (C`CloudedReplay.cs:211-214`). No test there of how the lot was clouded [verified].
- `CbTombWb` (C`CloudedReplay.cs:635`) is different: it sits in the world-builder step, which `WbdReplayDue` (C`CloudedCore.cs:267`) skips for a re-cloud
  page row (`kFlagPaged`). So it runs only for lots clouded since world start [verified].
- `CbTombAfter` misses two kinds of page-in [verified]:
  - a re-clouded lot paged in by a save: `RcSaveLoad` (C`CloudedRecloud.cs:2847`) and `RcSaveFinish` (`:2887-2890`) take the check out and finish it with
    no replay, and the lot stays in (`RcFinish` drops its record, `:2360`). This is a normal case for the mummy, as every such lot whose row is
    a page is paged in at a save;
  - a lot paged in before EA's world start (`PreStart`, C`CloudedBorn.cs:498`, `:2048`).
- `MpQueue` is no better: it is skipped for the save page-in (`s.Ends` false) [verified].
- The call that follows every finished check is `SmLateRun(k.Id, "finish")`: C`CloudedBorn.cs:2064`, `:2415` (late judge), C`CloudedRecloud.cs:2890`
  [verified, all callers listed]. It also runs with id 0 once a second (`CloudedBorn.cs:2858`).
- **Join:** beside those three calls set a flag only (`MuDue`), and set it at world load too. Do the give-back later from `CbStep`
  (C`CloudedBorn.cs:2799`, next to `OsStep` at `:2820`), not while `sSaveBarrier` or `SaveInProgress()`. Reasons: `RcSaveFinish` runs inside the save, and after
  a reload the lot can already be whole, so no page-in tells us about the row [inferred].
  Not inside `OsStep`: that returns when `kCloudedOtherSims` is off (C`CloudedOtherSims.cs:153`), and a waiting mummy must still come back.

### 3. Second `AddOccultType` on a description that has the type: works and returns true, but is NOT needed
1.67 SAME for every occult method named here.
- `VerifyOccultList` (S:2345272) removes the old entry of the same type from the list first. Then `CanAdd` (mummy S:2347875, base S:546652) lets the own type
  through; it refuses robot, pregnant, vampire, imaginary friend, alien, a stylist's target and one role type. Then `OnAddition` (S:2347908) and the
  new entry; result true [verified].
- Trap: the old entry is removed before `CanAdd`; if that refuses, the entry is lost and the result is false [verified].
- A second call would also lay the uniform over the outfits again and send the "became an occult" event again [verified]. The hidden trait is
  tested first and not added twice [verified].
- `SimDescription.Instantiate` (S:2069922) calls `OccultManager.SetupForInstantiatedSim` (S:2070093) for every new body [verified]. That sets the occult's
  owning Sim (`FixUpOccult` S:2348069) and runs `OccultMummy.SetupInstantiatedSim` (S:2347979), which for an NPC-household Sim sets the mummy walk style and
  the talk topic [verified]. `Sim.Destroy` and `Sim.Dispose` do not take the type off [verified by their direct calls only].
- **So the give-back leaves `AddOccultType` out.** One thing of `OnAddition` is not repeated by `Instantiate`: `SwitchToOutfitWithoutSpin` to everyday
  (S:2347908, IL_0052). Call it after `Instantiate`: the uniform is stored on the description, but whether its default outfit key names it was not read [open].

### 4. Sarcophagus clean-up paths (1.67 SAME for all of them)
- `LookInside.Cleanup` (O:1175331, o:673294): when its own `mCreateMummy` is set it calls `TombMummyCreate`; no test of `mTombMummy` or of the
  chance [verified]. So the create guard (design 3.3 b) is needed, not optional.
- `CommonCleanup` (O:1179543) is called only by `Dispose` (O:1179507) and `DoReset` (O:1179519) [verified]. Order: broadcaster, destroy the
  `mTombMummy` body, `mMummySleepFXAlarm` (global alarm manager), `mSleepFX`. It does NOT remove the description from the NPC household
  [verified]. So EA itself leaves a body-less mummy description after a sarcophagus reset or dispose: the state we make is one EA already makes.
- The alarm is set only in `CreateSleepFX` (O:1180996, field at O:1181033), called only by `MummyReturnToSarcophagus.Cleanup` (O:1177841)
  [verified]. It belongs to the sarcophagus after a mummy went back, not to a walking mummy. **Design 3.2 step 2 correction: do not touch the
  alarm**; the page-out's dispose handles it if it calls `Dispose` [inferred].
- `MummyWander.Run` (O:1177294) writes `mTombMummysTarget`, replaces `mTombMummyBroadcaster` and loops; its `Cleanup` (O:1177453) is only the base
  call [verified]. Cancelling it is harmless for the description. `LoopDel` (O:1177375) not opened.
- `MummyReturnToSarcophagus` (O:1177763, clean-up O:1177823): `mDestroyMummy` is set at the end of `Run` or when the route fails; clean-up then
  calls `TombMummyDestroy` [verified]. That does nothing when `mTombMummy` is null (O:1180393) [verified]. Two traps follow:
  field still set while the queue is cleared can lose the description; field nulled first turns a mummy that was ending into one that comes back.
  So: hold the take while a return interaction is current or queued, else null the field BEFORE the body is destroyed.
- `MummyExitSarcophagus.Run` (O:1176941) pushes the wander itself at its end (O:1177029) when the Sim is in the NPC household; its clean-up
  (O:1177041) handles its own broadcaster and thought-balloon blocker [verified]. `MummyFollow` (O:1177684) and `MummyDisintegrate` (O:1177960)
  clean-ups not opened: hold the take on both.
- `TombMummyPushExitSarcophagus` cancels the whole queue before it adds the exit (O:1180457) [verified].

### 5. Rest of gate 1: PARTLY
- `AllSimsLivingInWorld` (S:5914) skips special households, the NPC household included [verified, s:1688100 SAME]. Row closed.
- `Household.Cleanup` (S:7432): 1.67 SAME (s:1689618); the unread part is still unread. It reads the NPC household at S:7492.
- Not read: story progression `SelectRandomSimDescription` (whether it uses `AllSimsLivingInWorld`), phone, dating, coworker, opponent, alien visit,
  private eye, foreign role path.
- All 63 methods in S that name the NPC household were listed. New ones to open, not in the lists above: `Sim.OnLoad` (S:288842, S:289282),
  `TimeTraveler.FindSimForAssignment` (S:2096112), `TimeTravelerRole.GetTimeTravelerSimDescription` (S:1776765), `PlayDateManager` (S:736375),
  `TimeStatueRecordData.CreateRandomRecordHolderIfNecessary` (S:2407615), `SocialNetworkingSkill` mail (S:2418144),
  `GameStates.CleanupEarlyDepatures` (S:2972399). O was not listed.

### 6. The sidecar row: use `RowPut` / `RowGet` / `RowRemove` / `RowKeys` of `feature/clouded-sim-rows-1228`
Read from its handoff at 44f5d9e17. **That branch had signatures and a design only, no code**, so all store behaviour here is [inferred from the design].
- Owner `mummy`, key = the sarcophagus object id, values = description id, lot id, tries. Do not put save or world in the key: the store
  adds both itself (a row holds the save's mark and the world file name, and only rows of the current world are shown).
- The sarcophagus id is a safe key: a stream create restores the stored id at world load, lot page-in and save load (docs/370 section 65.1,
  recorded there as verified; not checked for a sarcophagus in game).
- `RowsReady()` false or `RowPut` false: hold, the lot stays loaded. Not ready is not "no row".
- Rows go to disk only with a normal save that worked, not with a travel save. That fits answer 1: a travel keeps the live rows, and the next normal
  save writes the rows of all worlds. Quit without saving: the old save still has the mummy with a body, and the old rows.
- A row whose sarcophagus already has `mTombMummy`: drop the row. A lot that is whole but has no object with this id (sold, deleted): remove the
  description from the NPC household, as `TombMummyDestroy` does, then the row; keep both while the save guard holds the lot (`SgHold`, `SgWait`).
- A backup save has no rows: its body-less description stays as an orphan. Harmless as far as answer 4 goes; no rule for it yet.

### 7. Our own fix `sarcmummynpc` touches the same state (correction to answer 4)
`SmHook.CleanupHook` (C`TreasureSpawn74.cs:158`, on by default) follows EA's `CommonCleanup`: if `mTombMummy` was set, it removes the description from
the NPC household, except on travel or shutdown [verified]. So with our mod the body-less state is not a usual one outside travel. For the take it means:
null `mTombMummy` before the body is destroyed AND before the lot pages out, else our own hook deletes the description. With the field null the
hook returns at once [verified].

### 8. Answer 5, the open rows (third session, 12-28)
Marks as above. "Body-less" = in the NPC household, no `CreatedSim`.

**8.1 `Household.Cleanup` and `Sim.OnLoad`: safe.**
- `Household.Cleanup` (S:7432-7967) read to the end [verified]. All three passes over bad households skip special households (S:7565, S:7675, S:7813), and
  `IsSpecialHousehold` (S:8351) is true for the service NPC household. What it does to that household: moves it off a home lot, gives it a
  virtual lot, removes null entries. A member of another household whose own household is the NPC one is removed from that other list only (S:7844-7868).
  No test for a body anywhere.
- `Sim.OnLoad` (S:288800) is a method of the body, so it never runs for a body-less mummy [verified]. Its two NPC-household uses move a body's description INTO
  that household (early departure S:288842, a service Sim in a wrong household S:289282).

**8.2 Story progression: never picks from the NPC household.** [verified]
- One filter pattern in every selector: skip `IsSpecialHousehold`, the active household and the travel household. Opened: `SelectRandomSimDescription`
  (S:1116309, filter S:1116347; used by `KillSim`, `KillElderSim`, `KillServoBot`, jobs, relationships, add-occult), the version by relationship
  (S:1116444), `SelectRandomHousehold` (S:1116029; emigrate, merge, split, move), `FindOccultSimDescription` (S:1116127), `AddSim` (S:1118069),
  `RemoveRoommate` (S:1125294), `KillRoommate` (S:1126046). Not opened: `AddRoommate` (S:1124669), `AddServoBot` (S:1126272), both only add a Sim.
- `Household.EverySimDescription`, `EveryHumanSimDescription` and `SimDescription.GetAll` do NOT skip special households; their users are judged one by one below.

**8.3 Phone, dating, coworker, boss, opponents: no shared filter, but each one keeps the mummy out.** [verified]

| Pick | Where | What keeps the mummy out |
|---|---|---|
| Phone callers, callees | O:666731, O:667127 | They do list the NPC household. `Call.CanCallSim` (O:666384) needs `IsContactable`, and `TombMummyCreate` sets `Contactable` false on the description (O:1180248), which stays without a body. A relationship is needed too |
| Text message | O:667534 | No contactable test. Needs a relationship with enough liking (O:667610-667638). Same with a body, so no worse than EA |
| Online dating | S:1240490 | List is `AllSimsLivingInWorld` |
| Coworker, boss, private eye coworker | S:23508, S:42890, S:762003 | Skip special households |
| Soccer, spar, chess opponent | `GetWeightedOpponents` S:2991427 | Skips special households. A missing body is allowed there |

**8.4 Remaining candidates.** The gate stays CLOSED until the [open] rows here are read (verdict at the end of 8.4).

Delete:
- `DestroyHouseholdsWithoutGuardians` (S:6841) skips special households [verified]. `CleanupEarlyDepatures` (S:2972373) works on bodies of travel guests only
  [verified]. `PurgeLifeEvents` (S:1657611) trims life events, not descriptions [verified].
- `GatherSimDescriptionsAndDisposeCruft` (S:2948452) lists every Sim, but what it disposes (S:2948516) are pets [inferred: only the pet test at S:2948509 and the
  dispose line seen].
- `Service.RemoveSimFromPool` (S:402523) disposes a Sim of a service pool; its caller is `ClearServicePool` (S:402632). See the pool row in the table.
- Fourth session (12-28), the four rows that were open. **None can delete the body-less mummy, no guard needed.**

| Row | Verdict | Why |
|---|---|---|
| `FakeMetaAutonomy` cull | Safe | `FindRemovalCandadites` (S:2268489) reads only its own pool, and takes Sims WITHOUT a body from it, so pool membership is all that protects [verified]. That pool is filled from other service pools only: `FireSim` (S:402467), `CheckIfSimsShouldBeRemovedFromPool` (S:403829), `CreateNewNPCForPool` (S:2268758) [verified]. All 6 users of `AddSimToPool` listed; none takes a Sim from the NPC household list. `Service.CreateOrUpdateServiceNpc` (S:403555) never takes the mummy, see 8.4b [verified] |
| `PackSim` (S:908366) | Safe | Two callers [verified]. `CleanUpSourceTempHousehold` (S:1622275) works only after `BuildForeignHousehold` (S:1618598), on a temporary household for a tourist. `PackUpToMiniSimDescription` (S:2080072) has 8 callers for role Sims, party guests and descendants [inferred from the caller names, bodies not opened] |
| `FillForeignRole` (S:2623181) | Safe | Takes mini descriptions, disposes only the one it unpacked itself (S:2623455) [verified]. A mini must be contactable (`IsSimValidForAnyRole` S:655673) [verified]. The copy reads the description's contactable flag at S:907196; that this sets the tested bit is [inferred] |
| `TimeKeeperRecordData` (S:2408123) | Safe | Disposes what `RequestTimeTravelerSimDesc` (S:2536344) returns. That is found by the stored time traveller id, set only there and only from `CreateTimeTravelerSim`; it never picks from the NPC household [verified] |

Age:
- The mummy is created as an ELDER (O:1180150, age 64) [verified]. `AgeTransitionWithoutCake` (S:1221179) for an elder: with a body it kills (S:1221290,
  S:1221296); without a body it only cancels the aging alarms (S:1221280-1221300) [verified]. So the body-less mummy cannot die of old age there, which is
  better than EA's case.
- The mummy does age: `SimDescription.Init` (S:2061970) switches ageing on for every Sim but the EP11 bot, and that registers it with the ageing
  manager (S:2064399) [verified]. [inferred]: `SimCreationSpec.Instantiate` uses a constructor that calls `Init` (one does, S:2061748).
- `DayPassedCallback` (S:1219440) counts the age of every registered description, body or not [verified]. So it keeps ageing while clouded, as in EA.
- Alarms restart by themselves: cancel sets the handles to invalid (S:1221143), and the next daily pass over an old enough elder adds the death alarm again,
  12 to 24 hours ahead (S:1219629-1219665) [verified]. An alarm set while body-less can fire after the give-back and then kills, as in EA with a body.
  No guard and no extra step in the give-back.

Use, closed in the fourth session:
- `RoleManagerTask.Simulate` (S:2621702): **safe, no guard.** It passes `AllSimsLivingInWorld` and `AllTownieSimDescriptions`; both skip special households
  (S:6337, S:6285), so the earlier note "the NPC household list" was wrong. Preferred Sims (S:2622919) and all other candidates (S:2623112) pass
  `IsSimValidForAnyRole` (S:655603), which refuses the NPC household and a Sim that is not contactable. Custom role Sims are deer, raccoon and time
  traveller only (S:656895) [verified].
- `TimeTraveler.FindSimForAssignment` (S:2096102), `GetTimeTravelerSimDescription` (S:1776756), `CreateRandomRecordHolderIfNecessary` (S:2408123): safe, the
  NPC household is only where the time traveller is put (S:2536402) [verified]. The base `TimeStatueRecordData` version (S:2407615) stays [open].

Use, open after the fourth session, all closed in 8.4b: `PlayDateManager` (S:736375), `CreateRandomRecordHolderIfNecessary` (S:2407615), social network mail
(S:2418144), private eye stakeout (S:2202616), `PossiblySpawnZombie` (S:2703016), `ImprovedProtestSituation` (S:2774494), `FindSimToTrap` (S:1538402),
`NpcParty` hosts (S:2551469), `ResortManager.TryHaveWedding` (S:2491716), `PushAllNpcTeensToLocationOneShot` (S:1151400), `CityHall.TryCreateNPCMayor`
(O:910356), `TimePortal` arrive (O:267984), alien visit (S:2509235). Quick test for each: `IsContactable`, `CreatedSim`, or a special-household skip.

Move household: story progression is closed (8.2).
- `GameplayMovingModel` with the NPC household as source (S:1617240): the constructor does not list the other members (S:1617391-1617414), and the disposing
  clean-up is off (see `PackSim`) [verified]. `Apply` (S:1620064) read to S:1620382 only; the rest is [open].
- `Bin.PlaceHousehold` (S:539559): read to S:539713; so far only the placed household and the lot's own household [verified to there], rest [open].

**Verdict after the fourth session (replaced by the verdict under 8.5).** The delete rows of 8.4 and the ageing question are closed, partly on the [inferred] points marked there; no guard is
needed. Steps 3 and 6 may be built but may NOT go live yet: the "still [open]" use rows, the rest of `Apply` and `PlaceHousehold`, and 8.5 are not read.
1.67 was not compared for these rows, because none needs a guard.

**8.4b Fifth session (12-28): the use and move rows that 8.4 left open.** This part is newer than the lists above and wins over them.

Group 1, use. All three safe, no guard.

| Row | Verdict | Why |
|---|---|---|
| `LunarCycleManager.PossiblySpawnZombie` (S:2702989) | Safe | Picks from `AllTownieSimDescriptions` (S:2703016), which skips special households (S:6285) [verified]. It does instantiate a Sim without a body (S:2703055), but the mummy is never in its list |
| `FireFightingJob.FindSimToTrap` (S:1538305) | Safe | First list is the household of the job's lot, bodies only. Second list is `EveryHumanSimDescription` with a special-household skip (S:1538432) and a body test (S:1538445) [verified] |
| `ImprovedProtestSituation.ScheduleTodaysprotest` (S:2774227) | Safe | Picks from `AllSimsLivingInWorld` (S:2774494) and needs a body (S:2774517) [verified] |

Group 2, move household. Both safe, no guard.
- `GameplayMovingModel.Apply` read to the end (S:1620382-1621440) [verified]. Descriptions are moved from the target list only (S:1620532), and that
  list holds only the Sims that move. Without a preselected household, the rest works on the bodies of the households. The source household gets no new name, text or funds when it
  is the NPC one (S:1620820). `UpdateHouseholdMemberInMiniSimDescription` (S:1622211) goes over all descriptions of the source and only adds or refreshes
  mini descriptions, with no body test needed.
- One branch of `Apply` stores the whole source household in the bin (S:1620972), only with the move-out flag set. All three `GameplayMovingModel` constructors
  clear it (S:1617227, S:1617499, S:1617818), and `SetMoveAway` (S:1615761) has no caller in S or O [verified]; the moving dialog may call it through its
  interface [inferred]. With the NPC household as source it would take every member, body or not, so it is no worse than EA.
- `Bin.PlaceHousehold` read to the end (S:539713-539851) [verified]. The list it clears and the household it destroys (S:539836-539840) are the one that came
  from the bin, and only after its members were moved to the household of the lot (S:539696-539713). The NPC household is not touched.

Group 4, `Service.CreateOrUpdateServiceNpc` (S:403555): **it never pools the mummy.** The [inferred] mark of the `FakeMetaAutonomy` row is gone.
- It changes the Sim it is given, and creates a new one only when it is given none (S:403566) [verified]. It has two callers: `CreateNewNPCForPool` (S:403505)
  and `SetupExistingSimForPool` (S:403518). The only caller of the second is the `TownieMaker` debug object (S:2285715) [verified].
- `TownieMaker` offers the Sims of its own lot (S:2285656), so bodies only [verified]. A body-less mummy cannot be offered there.

Group 5, use. No guard for the rows in this table.

| Row | Verdict | Why |
|---|---|---|
| `PlayDateManager.OnDailyPlayDateCheckAlarm` (S:736276) | Safe | Both passes skip a Sim of the NPC household (S:736375, S:736570) [verified] |
| Social network mail (S:2418098) | Safe | Takes a random body of the NPC household only for the name in the donation text; an empty list and a null are handled (S:2418148, S:2418154) [verified] |
| Private eye stakeout (S:2202566) | Safe | The required Sim needs a body (S:2202605); all others come from `AllSimsLivingInWorld` and need a body (S:2202616, S:2202687) [verified] |
| `ResortManager.TryHaveWedding` (S:2491657) | Safe | Couple and guests come from `AllTownieSimDescriptions` (S:2491716, S:2491766, S:2491801, S:2491859) [verified]. The partner of a picked Sim is taken without that filter (S:2491771); a mummy that is a townie's partner is the same case in EA |
| `PushAllNpcTeensToLocationOneShot` (S:1151387) | Safe | Lists every Sim and does instantiate one without a body (S:1151428), but only teens (S:1151414) [verified]. The mummy is an elder |
| `CityHall.TryCreateNPCMayor` (O:910326) | Safe | Makes a new Sim and puts it in the NPC household (O:910343-910358) [verified] |
| `TimePortal` arrive (O:267531) | Safe | The NPC household is only handed to `RequestTimeTravelerSimDesc` (O:267985), closed above [verified] |
| Alien visit (S:2509132) | Safe | Visitors come from the alien household (S:2509701); the other list is the active household [verified] |
| Base `CreateRandomRecordHolderIfNecessary` (S:2407572) | Safe | Makes a new Sim and puts it in the NPC household [verified] |

`NpcParty` hosts and guests: **safe, no guard.** `GetCandidateHosts` (S:2551442) can return every Sim, the mummy included, but `GetAllParticipants` runs
`RemoveInvalidHosts` (S:2551405) before the only call that chooses a host (S:2551418). That filter drops special households (S:2551671), Sims without a home
lot (S:2551693) and Sims without a body (S:2551702). NPC guests pass `NpcGuestTest`, which also refuses special households (S:2552648) [verified].

**8.5 Default outfit key: it does NOT name the wrapped outfit.** Step 5 has to handle it; it is no gate.
- The key is set when the description is made (`Init`, S:2061934), which is before `TombMummyCreate` adds the occult type (O:1180268) [verified].
- `OccultMummy.OnAddition` (S:2347908) adds the wrapped outfit as everyday outfit 0 through `AddOutfit` (S:546804). The add inserts (S:1637628), so the
  first outfit moves to place 1 and is not removed. It does not write the key: the 6 writers of the field and the 4 callers of `UpdateFromOutfit`
  (S:2064135) were listed, and none is on this path [verified].
- `Instantiate` with only a position uses the default key (S:2069879) [verified], so a given-back mummy would first show unwrapped.
- For step 5: use the `Instantiate` overload with a position and an outfit key (S:2069887) and pass the key of everyday outfit 0. The later switch to
  the everyday outfit then changes nothing visible and can stay as a safety net. Do not write the default key: it goes into the save.

**Verdict after the fifth session: the gate is OPEN for steps 3 and 6.** No row of answer 5 is left unread. No pick, delete or move path was found that
deletes, moves or breaks the body-less mummy in a way that is worse than EA. **No guard is needed, shared or per site.** What settles most rows: the lists
`AllSimsLivingInWorld` and `AllTownieSimDescriptions` never hold a special household, and users of the unfiltered lists test for it themselves.
- Still [inferred], from 8.4, none of them seen to be harmful: the dispose in `GatherSimDescriptionsAndDisposeCruft` is for pets only; the callers of
  `PackUpToMiniSimDescription`; the contactable bit on a mini description; the constructor that `SimCreationSpec.Instantiate` uses.
- This is static reading. The live tests of steps 3, 5, 6 and 8 still have to pass before the switch goes on by default.
- 1.67 compared with 1.69, SAME: `GetCandidateHosts`, `RemoveInvalidHosts`, `OccultMummy.OnAddition`, `OverlayUniform`, `CreateOrUpdateServiceNpc`,
  `PossiblySpawnZombie`, `GameplayMovingModel.Apply`, `Bin.PlaceHousehold`. The other rows of 8.4b were not compared.

## Build list (STOP marks removed; the gate of steps 3 and 6 is open since the fifth session, see 8.5)
Every step that reads or writes a row needs `SimRows.cs` from `feature/clouded-sim-rows-1228` to compile. Until that is merged only step 1 can be
finished; steps 2-5 can be written against its signatures.
1. **Can start.** `CloudedOtherSimsMummyCore.cs`, new: `MuTakePlan` as design 3.5, plus: a return, follow or disintegrate interaction is current or queued = hold;
   rows not ready = hold. Also the pure give-back choice: wait, drop row, give back, sarcophagus gone. Test: selftest rows with mutations, one per input.
2. **Can start, compile waits for SimRows.** Row write and read as answer 6. Test: values round trip. Two worlds in one save is the store's own test.
3. **Can start, compile waits for SimRows. Gate open, answer 5 is closed (8.5).** `CloudedOtherSimsMummy.cs`, new, take, in this order: `RowPut`; dispose `mTombMummyBroadcaster` as EA does; clear `mTombMummysTarget`; null
   `mTombMummy`; destroy the body. A throw before the destroy: put the fields back, `RowRemove`, hold. Leave alone: alarm, chance, description.
   Test: body gone, description in the NPC household, chance 3, counter 3391 (`sarcmummynpc`) unchanged after the page-out, no script error.
4. **Can start, compile waits for SimRows.** Same file, create guard: prefix on `Sarcophagus.TombMummyCreate`, returns while a row exists for this
   sarcophagus. Test: look-inside with a row present makes no second mummy.
5. **Can start, compile waits for SimRows.** Same file, give-back: `Instantiate` out of world with the key of everyday outfit 0 (8.5), set `mTombMummy`, hidden flags, switch to the everyday outfit, then the
   autonomy, motive, react, pie-menu and greet steps of `TombMummyCreate` (O:1180271-1180327), then `TombMummyPushExitSarcophagus`. No `AddOccultType`
   (answer 3), no skill or trait step (O:1180284-1180316, 1180329-1180344) [inferred: skills and traits stay on the description]. `RowRemove` only after
   the push is accepted. Push refused: null the field, destroy the body, keep the row while tries are left. Test: same description id, one mummy,
   mummy walk and wrapped outfit, hidden flags cleared.
6. **Can start after 5. Gate open, as step 3.** The join as answer 2: a flag beside the three `SmLateRun(k.Id, "finish")` calls and at world load,
   one step call in `CbStep`. Test: page-in in play, page-in by a save, reload with a row, lot clouded at load.
7. **Can start, with the join.** Shared files: new type or sub-type in `CloudedOtherSims.cs`, `sTypes` (14 entries) and `kTypes` in the core,
   `kCloudedOtherSimsHold`.
8. **After 1-7 and the real row store.** Travel test: take, travel home, save, travel back, page in: one mummy, same id, one row used.

## Next
1. Builder: step 1, then 2-5 once the row store's code exists. The reads for answer 5 are done (8.4b, 8.5).
2. Read helper used here (not committed, holds no EA code): `C:/tmp/mu/il.mjs`. `node --max-old-space-size=3500 il.mjs S k '<method regex>' <cap>
   <offset>` prints calls and fields; `c` lists users, `n` finds names, `cmp` compares 1.69 with 1.67. Python here is 32-bit and runs out of memory.
3. Core, selftest with mutations, wiring, one compile for 1.67 and 1.69.

## Build session 1 (12-28): steps 1 and 2 written, nothing compiled or run
- Step 1: `mods/ts3fixes/src/CloudedOtherSimsMummyCore.cs`: `MuTakePlan` (null = take, else the why), `MuGivePlan` (none, wait, drop, make, end; 3 tries),
  `MuCreateAllowed`, `MuPack` / `MuUnpack`. Selftest `tools/selftest/othersims-mummy/`, registered in `selftest-all.ts` and `selftest-pure.txt`.
- Step 2: `CloudedOtherSimsMummy.cs`: `MuRowPut`, `MuRowGet`. Removal and listing are the store's `RowRemove` / `RowKeys` with `kMuOwner`, called directly.
- **Join dependency:** `SimRows.cs` and `SimRowsCore.cs` from `feature/clouded-sim-rows-1228` @d6446dcc8 (`RowsReady`, `RowPut`, `RowGet`, `RowState`).
  Without them the whole mod build of this branch fails.
- Open checks (laptop was reserved): `node tools/selftest/othersims-mummy/run.ts` and `--mutate`; `othersims`, `othersims-mover`, `householdexempt`;
  compile for 1.67 and 1.69 after the join; push.
- Step 3 needs: `MuTakePlan` inputs from game state, then `MuRowPut` and the take order of the build list, household test first (`CqHousehold`, as
  `OsAsk` does), in `CloudedOtherSimsMummy.cs`. Give-back (step 5): `Instantiate(position, outfitKey)` with the key of everyday outfit 0.

## Build session 2 (12-28): steps 3 and 4 written, nothing compiled or run
- Step 3: `MuTake(sim, lot, out why)` in `CloudedOtherSimsMummy.cs`; write order and failure handling are `MuTakeRun` in the core. Household test
  first, then saving, then "no create guard", then `MuTakePlan`. Order: row put, read back, broadcaster, target, field, destroy.
  A throw before the body is gone: fields back, then row removed. Body gone, or not known: row stays. A disposed broadcaster is not made again.
- Step 4: `ApplyMuCreateGuard` (prefix `MuHook.CreateHook`). Not installed = no take. Rows not ready or a throw: EA's create runs.
- Selftest: take-order cases in `tools/selftest/othersims-mummy/MummyTest.cs`.
- Join (shared files): `ApplyMuCreateGuard()` beside `ApplySarcMummyNpc()` in `Fixes.cs`; `MuReset()` at world load and unload; step 7 calls
  `MuTake` from `OsLeave` for the mummy type, logs `why`, and counts a normal return as left.
- [inferred]: `TombMummyCreate` returns void with no parameters (a mismatch is refused by `PatchSigCheck`, then no take);
  `TombMummyRemoveBroadcaster` takes no parameters; `Sim.Destroy` does not yield, is not deferred, and `HasBeenDestroyed` reads true once the body
  is gone; the three interaction class names (matched by type name); `LeaveMin` is the chase limit (design 3.2).
- Open checks: session 1's list, unchanged, plus the compile of this session's code.
- Step 5 needs: `MuRowGet` (tries), `MuGivePlan`, `sMuMummy`, `Instantiate(position, outfitKey)` with the key of everyday outfit 0, then
  `SwitchToOutfitWithoutSpin` everyday, `TombMummyPushExitSarcophagus` by reflection, `RowPut` with tries + 1 before each try.

## Build session 3 (12-28): step 5 written, nothing compiled or run
- `MuGive(sarcId, lotWhole, saveGuard)` in `CloudedOtherSimsMummy.cs`; write order is `MuGiveRun` in the core. null = row gone or none; else the why.
- Order: row read, plan (`MuGivePlan`), row put with tries + 1, `Instantiate(OutOfWorld, everyday outfit 0 key)`, field, hidden flags, everyday
  outfit, autonomy off, motive freeze, no react, no pie menu, greet, push by reflection, row removed after the push was accepted.
- Failures (a retry is safe in all of them):
  - row state not Ok or Missing, save running, lot not whole, guard not installed, a body already there: nothing changed, row stays.
  - try not stored: nothing made. No body, push refused, or a throw after the put: body destroyed, field null, row stays with one try used.
  - that destroy fails: the sarcophagus keeps naming the body, the next call drops the row (no second body).
  - third try failed: next call ends (description out of the NPC household, row removed), logged `act=end`; EA's create can run.
  - throw in the end or the row remove: row stays, next call ends or drops.
- Sarcophagus already names a living mummy, or the description is gone or left the NPC household (household exemption): row dropped, nothing made.
- Take: a destroy that returns with the body still there now puts the fields back and keeps the row (`body stays`); give-back counts a destroyed
  body in the field as none.
- [verified] by IL (1.69 = `il-ea169`): `TombMummyCreate()` void, no parameters; `TombMummyRemoveBroadcaster()` void, no parameters;
  `TombMummyPushExitSarcophagus(Sim)` public bool, result of `AddNext`; `CanIndividualSimReact` and `DisablePieMenuOnSim` public fields;
  `get_CreatedSim` returns `mSim`; `Sim.Destroy` and `GameObject.Destroy` bodies call no `Sleep`.
- [inferred]: `ScriptObject.Destroy` (SimIFace, not dumped) does not yield; `HasBeenDestroyed` reads true at once; destroy clears `mSim` (if not,
  give-back waits until it does); `Instantiate` does not yield (a save in between would keep a body the sarcophagus does not name).
- Known gaps: a Damaged row blocks EA's create and is never dropped; a body the sarcophagus does not name makes give-back wait without end.
- Open checks, in order: `node tools/selftest/othersims-mummy/run.ts`, then `--mutate`; `othersims`, `othersims-mover`, `householdexempt`;
  compile 1.67 and 1.69 after the `SimRows` join; live test of step 5; push.
- Step 6 needs: for each `RowKeys(kMuOwner)` key, `MuRowGet` for the lot id, then `MuGive(sarcId, <lot whole>, <save guard holds lot>)` from the sim
  step behind a due flag (answer 2), inside a try; log the why once per lot and sim-hour; call again while rows are left. `ApplyMuCreateGuard` and
  `MuReset` are still to be joined.

## Build session 4 (12-28): endless states closed, step 6 written; nothing compiled or run
Section "Known gaps" of session 3 is closed:
- Damaged row: after `kDamagedMin` (120) sim minutes of damaged reads (timer per world load, a good read resets it) the row is removed, logged
  `act=drop why=row damaged`; EA's create then runs. The description it named stays body-less in the NPC household.
- Body the sarcophagus does not name: named again and row dropped (`act=named`). Certain because the row ties this sarcophagus to the description,
  the description is still in the NPC household and no other sarcophagus names the body. Sarcophagus gone, or body named by another: row only
  (`act=drop`), description and body untouched. Destroyed body still linked: counts as none, so the three tries bound it.
- [inferred]: EA's alarms take over a named-again mummy without the set-up steps; `Instantiate` over a destroyed linked body makes a new one or
  fails; an unnamed body with a damaged row cannot be found, so EA's create could add a second mummy there (two faults at once).
- Step 6: `MuStep`, `MuDue`, `MuLotWhole` in `CloudedOtherSimsMummy.cs`. Looks every 10 sim minutes while rows are left, at once after `MuDue`.
  Lot whole = not `HpClouded` and no pending check in `sCbChecks` [inferred: a lot that no longer exists counts as whole].

### Join note (shared files, not edited here), all in `mods/ts3fixes/src`
1. `Fixes.cs` line 432, after `ApplySarcMummyNpc();`: `ApplyMuCreateGuard();`
2. `CloudedOtherSims.cs` line 32, in `OsReset()` (called at `CloudedRecloud.cs:132`): `MuReset();`
3. `CloudedBorn.cs` lines 2064 and 2415, `CloudedRecloud.cs` line 2890: `MuDue();` after each `SmLateRun(k.Id, "finish");`
4. `CloudedBorn.cs` line 2820, after `OsStep();`: `MuStep();`. [inferred: `CbStep` runs while nothing is clouded; check, or the rows of a loaded save wait]
5. `CloudedOtherSims.cs` `OsLeave` (line 124), mummy type only, inside its try and after the household and slot tests:
   `ok = MuTake(s, lot, out no);` with `no` as the failed reason; true counts as left, no leave interaction is pushed.
6. The type itself: step 7 of the build list; `mummy` goes into `kCloudedOtherSimsHold` and stays there until the job below passes.

### Game job (after the join and both compiles); the shipped hold list stays
Set up: harness test save after `backup-docs.ts`; a `Sarcophagus` on a non-household, non-active lot; mummy out (`TombMummyCreate`, forced by an
agent step); no household Sim near; camera away so the lot clouds. Arm B sets the hold list without `mummy`.
Must be seen in arm B:
1. `act=left type=mummy`, no body on the lot, description still in the NPC household, `sarcmummynpc` counter unchanged.
2. `TombMummyCreate` while the lot is out: `act=hold why=create, a row waits`, no second mummy.
3. Page in: one `act=back`, one mummy, same description id, wrapped outfit, mummy walk; no row left.
4. Save while out, reload, page in: the same as 3.
5. `scriptErrorsMax: 0`, household save untouched.
Control arm A: the same queue with the shipped hold list (`mummy` held). Check 1 (`act=left type=mummy`) must FAIL there; a pass in A means the
check measures nothing.
