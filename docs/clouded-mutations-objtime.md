# Clouded lots: object- and lot-local time mutations, study and alarm carry (lane B, 2026-12-09, built, not run)

Temporary name; the merger assigns the number. Branch `feature/clouded-mutation-catchup-objtime-1209` sits on dev
`merge/clouded-cost-1208` @ 59dc10d06 (1208m). The requested base 736211c29 was not on the dev remote on 12-09. Nothing has run: no
game run was allowed while exact page-in/out is tested. Lane A (seasons, holidays, festivals, calendar sweeps, venue changes),
careers and rabbit holes (`feature/careers-park-all-1209`) and the de-sim reinstate (`feature/desim-reinstate-1209`) are other
lanes. Mutation sites: 603 found (alarm sites in lot-object classes). Covered on a born lot: 3 replayed, 52 fire once, 537 n/a. On
a re-clouded lot (census v2, owner-aware, §2): 371 lost + 37 dropped at their fire before this lane; with `kCloudedAlarmCarry` 266
carried, with `kCloudedAlarmCarryAll` (§4.2) all 408 carried (15 of them through a helper target, refused at runtime when the helper
holds a Sim); 10 re-armed by startup, 64 never lost (Sim, situation, household or lot owner: never paged), 121 n/a (NeverPersisted).
Open: 0.

## 1. What exists (read 12-09, docs/370 §54, docs/376 GC-9)

| piece | covers | clock |
|---|---|---|
| `CxRun` born (`CbFinish` -> `CxCatchUp`) | the lot `AlarmManager` only: 15 allowed callbacks (`kCxAllow`: plant growth, fruit timeout and fade, food spoil, trash / shred / pumpkin / melted heap / wildflower ageing, honey, nectar) replayed in virtual time; spawner trigger and prune under `kCloudedSpawnerCatchUp`; any other lot-local alarm fires once under `kCloudedAlarmPark` (IL reach walk) | born clock `CbBornSince` (mark, or day 0 after 3:00 for a save list [inferred]) |
| `CxRecloud` (`RcFinish`) | the same `CxRun`, path=recloud | `RcLot.OutT`, the page-out clock (memory only) |
| `CloudedSpawnerSweep` S5/S6/S9/S21/S24 | cause-effect spawners, meteor draw, wildflower pick, pedestal stock, NPC party homes | at page-in |
| spawn gate | insects and gems cleared on cloud, no spawn until page-in | none |
| `CbCleanupReplay` (§43.6 G6) | the 3:00 `Lot.MagicallyCleanUp` | born clock |

Gaps in `CxRun` / `CxRecloud` [verified in code]: it never reads `AlarmManager.Global`; it never fires yielding or Sim-owned
alarms (yielding ones are carried since 2026-12-13, §4.4, but still never fired by the catch-up); on a re-clouded lot it only sees alarms the startup re-armed (see F1).

## 2. Static census (tools/clouded-mutation-census.ts, decompile Steam 1.67, method names only)

`node tools/clouded-mutation-census.ts --decomp <decompiled dir> [--csv out.csv]`, self-check PASS. It counts the `AddAlarm*` call sites in
lot-object classes (`Sims3.Gameplay.Objects.*`, store objects). The "set in" method is the direct enclosing method only, so
passive versus interaction is approximate [inferred].

- 603 sites in 267 classes. By manager: own lot 353, Global 113, other manager 137. By type: AlwaysPersisted 351, DeleteOnReset 130,
  NeverPersisted 121.
- Born lot: 537 sites only arm after a Sim acts (n/a on a born lot), 3 replayed by the allow list, 52 fire once if local (AlarmPark),
  11 restart at page-in (Global).
- Census v2 (12-09, step 3) reads the owner of each call [verified rules: `GameObject.AddAlarm*` puts the alarm on the object's own
  lot manager with owner = that object, or on Global when the object is a Sim (GameObject.cs AddAlarm); an `AlarmManager.AddAlarm*`
  takes the owner as its last argument; `GameObject.Dispose` clears only `mLotCurrent.AlarmManager` for a non-Sim (L3559-3566); a
  `Timer` is saved when `MyAlarmType < NeverPersisted`, so DeleteOnReset alarms survive a save too (AlarmManager.Timer.Persisted)].
  The owner's scope comes from its expression name [inferred, I-OBJT-4]. v1 had counted every "other manager" site as unaffected and
  every own-lot DeleteOnReset site as carried; both were wrong.
- **Re-clouded lot before this lane: 371 LOST** (an object owner's lot manager, persisted, set outside the startup) and 37 dropped at
  their fire (Global or owner-less, owner gone); 10 re-armed by startup; 121 n/a (NeverPersisted: a save drops them too); 64 never lost.
- `kCloudedAlarmCarry` carries 266 (AlwaysPersisted, owner or object target). `kCloudedAlarmCarryAll` carries the other 142: 127
  (Global, owner-less, DeleteOnReset) + 15 helper targets (13 own: `CrystalBall` / `Hypnotizer` functors, `BikeRack` fade helper; 2
  Global: `CarNpcManager` car helpers, which hold a car guid and a matrix only [verified] and are carried; 1 other: `EatAtTop`
  InstanceData, which holds the Actor and stays exempt as a Sim target [verified]).

### 2.1 The 174 sites step 3 was asked to cover (60 Global + 114 other managers)

| class | Global | other | total | how |
|---|---|---|---|---|
| carried by the lot capture (`kCloudedAlarmCarry`) | 0 | 41 | 41 | `Target` / jig / `mFishTank` / `PortalOwner` / `LotCurrent.AlarmManager(..., this)` owners land on the owner's lot manager [verified]; v1 missed that the shipped scan already takes them |
| carried by `kCloudedAlarmCarryAll` | 37 | 30 | 67 | Global object owners (35) and the 2 car helpers; other: DeleteOnReset alarms of object owners (30) |
| re-armed by EA at load already | 0 | 0 | 0 | the one Global startup site (`RelicStoreRegister.UpdateRegisterItems`) was never in the 60 |
| never lost (proven harmless to leave) | 23 | 41 | 64 | owner is a Sim (Actor, sim, mSim, Child, MyGhost, Bonehilda, Parent.Worker), a household, a situation or a lot: never paged, so the re-cloud never touches the timer [verified Dispose]; owner kind [inferred I-OBJT-4] |
| exempt (Sim target) | 0 | 1 | 1 | `EatAtTop.InstanceData` holds the Actor |
| open | 0 | 0 | 0 | |

No site was dropped as "harmless fx/fade": the fades and VFX on Global (`ChangingPainting`, `UnchartedIslandMarker`, `Sarcophagus`)
are carried like the rest, since a save keeps them (I-OBJT-2 closed by carrying instead of proving).
- Lost passive ones (set in OnCreation, so even an idle NPC lot has them): `Plant.EvaluatePlantGrowth`, `BeekeepingBox.ProduceHoney` /
  `UpdateState`, `JunkPile.RollForFillUp`, `ChickenCoopClassic.OnEggGoesPutrid`, `GardenStation.DoBonusGrowth` / `DoSprinklers`,
  `MinorPetTerrarium.OnIncreaseDirtiness`, `InsectJig` / `SeaLifeJig.onTimeOut`, `FairyGold.GoldHasExpiredCallback`,
  `VomitPile` / `LitterPile` ageing, `Coupon.OnExpired`, `Fire.BurstIntoFlame`, `Wildflower.OnBaseLifespanEnded`,
  `TrashcanOutside.RummageAlarmCallback`, `HotTubBase` / `HalfPipe` lights, `PvZSunFlower`, `TicketMachine`. Venue schedules
  (`Theatre`, `StellarObservatory`, `EquestrianCenter`, `MovieSet`, `ServoBotArena`) also fall in the rabbit-hole lane's overlap.
- Classes with the most lost sites: Stadium 18, Theatre 15, BabyDragon 9, CrystalBall 9, BeekeepingBox 7, EatingContestStand 6,
  EquestrianCenter 6, StellarObservatory 6, Telescope 5, AppleBobbingContestTank 5, Annex 5, Fire 5, MeteorShower 5.

## 3. Findings, ranked by likelihood x visibility

| # | mutation | trigger | how EA finds it | paged-out / born lot sees | player-visible | status | fix direction |
|---|---|---|---|---|---|---|---|
| F1 | every persisted object alarm on a re-clouded lot | own-lot `AddAlarm*` outside startup | the timer on the lot `AlarmManager` | `GameObject.Dispose` -> `AlarmManager.OnDispose` clears it; the page-in runs PostLoad (OnLoad, OnStartup), never OnCreation, so it never comes back. The save after it lacks it too, so the loss is **permanent** | NPC / community gardens never grow again, beehives stop, coop eggs never rot, food never spoils, junk piles never refill, venue shows stop | verified (`Plant.OnCreation` only arms `mDailyEvaluatePlantGrowthAlarm`, `Plant.OnLoad/OnStartup` do not; `GameObject.Dispose` L3561-3565; `AlarmManager.OnDispose`) | **built, not run**: `kCloudedAlarmCarry` (below) |
| F2 | the same alarms, replayed from the page-out clock | F1 | `CxRecloud` | only startup-armed alarms are replayed: the I-729-1 "plausible" premise misses the 371 lost sites | as F1 | verified (code) | the carry puts them back before `CxRecloud`, keeping the time left from the page-out; allowed and once alarms then replay exactly from `OutT` |
| F3 | Global-manager alarms of lot objects | `AlarmManager.Global.AddAlarm(..., this)` (37 sites with an object or no owner: fades, `ChangingPainting`, fireworks, `TimePortal`, `MagicGnome`, `GypsyCaravan`) | the Global manager | not cleared by Dispose; dropped at its fire time (`CallBack.Target` with a null proxy, AlarmManager.Simulate); never caught up | stuck fades / VFX, missed spawns and opportunities | verified (Dispose and Simulate) [impact inferred] | **built, not run**: `kCloudedAlarmCarryAll` (§4.2) |
| F4 | object state machines with persisted alarms started by a Sim (washer cycle, oven, `Annex` graduation, `FishTank` food VFX) | interaction | lot manager | re-cloud: lost (F1) | object stuck mid-cycle after a re-cloud | verified sites [state stuck inferred] | carried by F1 when the target is the owner or an object; DeleteOnReset ones, component and helper targets by `kCloudedAlarmCarryAll` (§4.2) |
| F5 | fish tanks, coops, pet feeders, shop registers, fishing spots | startup or OnCreation alarms | lot manager | born: once (AlarmPark) at best; re-cloud: OnCreation ones lost (F1) | a full or dirty tank, no eggs, unchanged stock | verified alarms (docs/370 §54.1) | F1, then add the deterministic ones to `kCxAllow` after reading the callbacks |
| F6 | yielding alarms (`YieldRequired`) | interaction tasks | lot manager | carried since 2026-12-13 (§4.4), never replayed by `CxRun` | a ChildPlaceholder (baby or toddler of a family that is out) lost its 5-minute check, so the child never got a body back [verified in code]; EA saves yielding alarms | verified (code) | §4.4 |
| F7 | spawners (fish, gems, metals, insects, seeds, shells) | `ObjectSpawner.OnStartup` | lot manager (re-armed by startup) | born and re-cloud: replayed under `kCloudedSpawnerCatchUp`; gate clears insects and gems | random-equal | verified (§54, §106) | covered |
| F8 | mail, bills, newspaper, NPC deliveries | global alarms and service situations | household | household lots never cloud | none | verified (§54.1) | none |
| F9 | Supernatural graves and urnstones (`Urnstone` 3 lost sites, `TombTrap` 4), time portal (`TimePortal` 3) | OnCreation or interaction alarms | lot manager | re-cloud: lost (F1); born: `CloudedTomb` / `CloudedUrn` / `CloudedTimePortal` replays | ghosts or traps idle after a re-cloud | sites verified [effect inferred] | F1, then check overlap with those replays (double fire is guarded by the startup check only) |
| F10 | puddles, burnt tiles, the lot fire manager | lot record | lot (not paged) | runs while out (§43.6 G6) | none | verified | covered |

Overlap with lane A: `SpringDanceFloor.CheckForLastDayOfSpring`, festival and seasonal objects (the alarm loss is F1, the calendar
meaning is lane A's), `MeteorShower` (5 lost sites; the draw is S6).

## 4. Built, not run, default off: `kCloudedAlarmCarry`

- Files: `mods/ts3fixes/src/CloudedAlarmCarry.cs`, `CloudedAlarmCarryCore.cs`. Hooks in `CloudedRecloud.cs`: `AcCapture` in RcOut just
  before the drop, `AcApply` in RcFinish just before `CxRecloud`, `AcWorldReset` at world load and quit. Tunable in `Instantiator.cs`
  and the TUNING_XML of `build-fixes.ts`.
- Rule: carry exactly what a save + load keeps (AlwaysPersisted, not cleared, non-Sim owner in the page vector; yielding ones too since 2026-12-13, §4.4: a save + load keeps them, `AlarmManager.Write` tests only Persisted). At
  page-in it re-inserts the timer under its own handle (`InternalAddAlarm`, so the object's saved handle field stays valid), with
  owner and target remapped by object id. A startup that armed the same callback on the same owner wins, so nothing fires twice.
  Replayed alarms get `ticks + (now - OutT)`, so `CxRun` replays them from the page-out moment. The rest keep their own time:
  a past one fires once at the next simulate, EA's own late fire. Memory only, nothing in the save.
- Household / selected / unknown: the active household's lot and no active household capture nothing; Sim owners and Sim targets are
  never captured.
- Counters 6085-6089 reserved (`fixes-6085`): captured, restored, skipped because the startup armed it, owner gone, target skipped.
  Lines: `clouded-alarmcarry: out lot=0x... timers=N captured=M` and `clouded-alarmcarry: in lot=0x... captured restored startup
  owner-gone target-skip replayed mechanisms=...`.
- Build `ts3fixes.clouded-alarmcarry-1209` (Steam, `--on kCloudedBorn,kCloudedVacant,kCloudedVenues,kCloudedDesimStub,kCloudedRecloud,
  kCloudedCatchUp,kCloudedAlarmCarry`), registered in builds.json. The EA 1.69 package is not built: the merger rebuilds the EA set.
- Harness: op `catchuprecloud` re-clouds the catch-up pick; op `catchupcarry` reads back the last carry line. Repros
  `clouded-alarmcarry-sv` and `clouded-alarmcarry-st` (Sunlit Tides) run as follows: mark, pick a lot with plants, page it in,
  re-cloud it, jump two days, page it in again, then require `restored>0 ... Plant.EvaluatePlantGrowth:N` and `dead=0 weeds=0`.
  regexCases are in the repros. Queues: `clouded-alarmcarry-1209.json` (Steam SV correctness) and
  `clouded-alarmcarry-store-1209-ea.json` (EA, Sunlit Tides; pin the EA package first). NOT ARMED; there is no timing queue
  because the point is correctness.
  `tools/selftest/cloudedalarmcarry` passes 21 cases plus source-order checks.
- Risks: the restored timer object is built by reflection on EA's private `Timer` (the same fields `CxRun` already reads). Owner ids
  must survive the page-in (`owner-gone` > 0 would show they do not). Callbacks that reach a Sim fire late at page-in, as a late
  save load would.

## 4.2 Built, not run, default off: `kCloudedAlarmCarryAll` (step 3, 2026-12-09)

Sibling of `kCloudedAlarmCarry` (needs it and cloudedborn); off = the §4 carry unchanged. Same file, same counters (6085-6089), no
new slot. Rule: carry everything a save keeps for the paged set, so the alarm comes back after page-in (same alarm, same handle,
same owner remapped by id), never fires twice, and nothing goes into the save (memory only, as §4).

- Capture (`AcScan`, at RcOut before the drop): the lot manager, then `AlarmManager.Global`. A timer is the page set's when its
  owner is a paged non-Sim object, or it has no owner and its callback's anchor (target object, a component's owner, a helper's
  first object field) is a paged non-Sim object. Types AlwaysPersisted and DeleteOnReset, not cleared; a yielding one is carried but never replayed (§4.4).
- Double fire: Dispose clears only the owner's lot manager, so a captured Global or owner-less timer is removed at capture
  (EA's `RemoveAlarm(handle)`, called compiled: `InternalRemoveAlarm` is swapped by AlarmKillLog) and cannot fire beside the restored one. A Global / owner-less timer whose target is not
  restorable (a Sim, an interaction) is left to EA untouched (`left=` on the out line), so the switch never takes a fire EA would
  still do. At page-in a startup that armed the same callback on the same owner (or, owner-less, the same target) wins.
- Targets: owner, static, object (as §4); an `ObjectComponent` is found again by its exact type in the new owner's `mObjComponents`;
  a helper class (closure or functor, never an object, component, interaction or delegate) is cloned (`MemberwiseClone`) with its
  object fields remapped by id. Any Sim or other reference field refuses the alarm (target-skip): the Sim-target exemption.
- Time: Global alarms keep their own time (CxRun reads the lot manager only, so they are never replayed); a past one fires once at
  the next simulate, EA's late fire.
- Exemptions as §4: the active household's lot and unknown scope capture nothing; Sim owners, Sim targets and helpers holding a
  Sim are never captured.
- Lines: out `... captured=N global=G stale-removed=R left=L`; in `... replayed=N global=G wide=W mechanisms=...` (the extra fields
  only when non-zero, so §4 regexes still match).
- Build `ts3fixes.clouded-alarmcarry-all-1209` (Steam, `--on` the §4 set + `kCloudedAlarmCarryAll`), registered in builds.json.
  Queue `tools/harness/queues/clouded-alarmcarry-all-1209.json` (Steam SV correctness, repro `clouded-alarmcarry-sv`; requires the
  out line with `global=`, forbids `owner-gone=[1-9]` and `threw=`), NOT ARMED. EA: the merger rebuilds the EA package after the
  step 2 port.
- Selftest `tools/selftest/cloudedalarmcarry`: +27 core cases (wide capture, mine, stale removal, helper fields, target kinds) and
  9 source checks (switch default off and in TUNING_XML, needs the base switch, Global only under it, stale removed, restore on its
  own manager, owner-less startup check, EA-fired timers left alone, Global never replayed).
- Risks: the Global walk is O(Global timers) once per page-out (switch off by default; read the cost line before turning it on);
  the reflected `mObjComponents` name are read on Steam 1.67, the EA 1.69 names [inferred, I-OBJT-5]; a
  closure's startup duplicate is not detected owner-less (a new closure never equals the old), a double arm would need a startup
  that arms an owner-less closure on a paged object [inferred rare].

## 4.4 Yielding alarms carried, ChildPlaceholder repaired (2026-12-13, branch bugfix/child-placeholder-1213, built, not run)

Fault [verified in code, not seen in a run]: EA puts a `ChildPlaceholder` in place of a baby or toddler whose family is out. The child is made
again only by the placeholder's own 5-minute alarm (`CheckForCaregiver`), started by `StartAlarm` as a yielding alarm (timer data bit 0x40).
The old carry left yielding alarms out (reason of 80947b4b2, 2026-12-09: "needs its Sim's task"; wrong, EA runs one in a task of its own and saves it).
A re-clouded home paged in with the placeholder but without its alarm: the child had no body until the household became active, moved, or the social worker took it.
- Carry: `Capture` / `CaptureAll` take yielding alarms; `Replays` keeps their own due time (never replayed by `CxRun`, EA fires one once when late); the 0x40 bit goes back with the timer.
- Running callback: `AcRunning` refuses the page-out (retry) while a yielding callback of a paged object is pending or running; a long sleeper holds its lot in, the log line names it.
- Repair of saves already damaged: `ChildPlaceholderAlarm.cs` at world start, re-cloud page-in and deferred page-in calls EA's `StartAlarm` for each NPC placeholder without a live timer. Household is included on purpose: it only restores what EA's own start does, no Sim is made, moved or deleted here. Needs clouding on (cloudedborn).
- Log: `clouded-alarmcarry: alarms unequal` and `childplaceholder: resident child without body and without placeholder`, both in NEVER_LOG (queue.ts). `npc_records` gives `child_placeholder`; `npc-ledger.ts` notes it instead of FAIL; no body and no placeholder stays a FAIL.
- Switches: `kCloudedAlarmCarry` and `kCloudedAlarmCarryAll` (clouding switches, ON when folded); no new switch.
- Other persisted yielding alarms (washing machine, Bonehilda's coffin, scarecrow, sprinkler, spirit, imaginary doll, magic mirror, jukebox, tattoo chair, shark, gypsy caravan, mausoleum; store: baby dragon, crystal ball, ice cream maker, sauna) come back with the carry; their startups (double arm) and player effect are not read. Repair of already damaged saves only for ChildPlaceholder. See PLAN row.

Static review (2026-12-13): scope `AcScopeOk` unchanged (active household and unknown scope capture nothing); the placeholder repair calls EA's own start only; the carry cannot fire twice (`AcArmed` same-callback check, `CxRun` skips yielding); refusal in `AcRunning` only delays a page-out (retry), never drops data.

Pre-mortem: (1) a startup that arms a yielding alarm itself: double arm; `AcArmed` covers the same callback on the same owner, others unread. (2) A callback that sleeps for long holds its lot in. (3) `StartAlarm` called on a placeholder whose lot manager is out: guarded by the live-timer check. (4) 1212d may carry the same filter [inferred, not checked]. (5) Mutants: CloudedAlarmCarryCore.cs 37 of 42 killed (5 survivors are constant off-by-one and period arithmetic), CloudedAlarmCarry.cs (shell, needs game DLLs) 1 of 12 killed: only text asserts cover it, the game run is its test; ChildPlaceholderAlarm.cs has no selftest that compiles it, no mutant run.

## 4.5 Four findings fixed (2026-12-13, branch bugfix/alarmcarry-findings-1213, not run in game)

All in `CloudedAlarmCarry.cs`; no new switch, counter or save data. Ledger: docs/51 "Alarm carry findings (2026-12-13)".

- Global timer on a live outside object (wide mode): EA fires a timer by its callback target alone, a dead owner does not stop it.
  The carry took such a timer off Global, so it fired late, when the lot came back, also on a household object or one kept on the
  lot. Now a Global timer whose target is an object, or a component of an object, outside the page set stays in Global
  (`left=`). A lot manager's timer still goes with its owner at the drop and is carried.
- Base-class private fields: `Type.GetFields` leaves them out, so a helper's inherited private field was neither checked (a Sim
  or an interaction passed) nor remapped (the copy named the dropped object). `AcFields` walks the base classes, for
  `AcClosure` and `AcAnchor`.
- No Global manager at the page-in: a static Global callback threw out of `AcApply` and the lot's remaining alarms were lost. It
  is now counted target-skip and named on the "alarms unequal" line; the others come back.
- Owner of a left timer: a timer left in Global (target a Sim, a live outside object, a helper that cannot be copied) kept the
  dropped object as owner, so EA's owner index missed it for the new object (`OnDispose` of an object off a lot,
  `MoveAlarms`). `AcReown` at the page-in sets the owner and moves the index entry; time, handle and callback are not touched
  and nothing is removed. Line `clouded-alarmcarry: in lot=0x.. left-reowned=N` (only when N > 0). A timer that fired or was
  removed meanwhile, or whose owner did not come back, stays as it is.
- Two timers after a page-in: not found. A startup that arms a persisted alarm without a guard would double it at every vanilla
  load too; one that guards by its saved handle sees the left timer as after a load.
- Selftest `tools/selftest/alarmcarryshell`: 69 cases, 241 mutants; the three cases marked KNOWN are strict.

## 4.6 "another lot" refusal for an EA Sim.Placeholder (2026-12-30, branch bugfix/placeholder-lot-1230, not run in game)

Seen: `recloud refused ... its current lot is another lot [Sim+Placeholder lot=0xFFFF...]` (chain142, EA). No "(retry)".

- [verified, EA IL] The base class is made only by `AgeUpNpcSituation.DematerializeAndAgeUp` (NPC age-up, any age). Babies and toddlers get the subclass `ChildPlaceholder`, which prints another class name.
- [verified, EA IL] The situation polls every 2 sim seconds until the Sim is destroyed, ages it up, exits, and `CleanUp` rematerialises or destroys the placeholder. `DoDematerialize` waits 60 ticks per loop while the Sim has a current interaction.
- [verified, EA IL] 0xFFFFFFFFFFFFFFFF is `kWorldLotId`; `GameObject.LotCurrent` of a non-Sim without a parent is `mLotCurrent`, set only by `InternalOnSetLotCurrent`.
- [inferred] The lot lists the new object before its managed lot is set, or the Sim stood off the lot. Either way the placeholder lasts seconds.

Fix: the refusal ends "(retry)" for the base class only, and names the Sim id, household kind (household / npc / unknown) and position. No object is moved, deleted or let out, so every household kind holds the lot as before. Existing switch (kCloudedRecloud), no new one, nothing in saves. Only what reads "(retry)" changes: the shorter trigger cooldown, the stone retry, and no release of Sims for a "final" refusal.

A `ChildPlaceholder` with a wrong current lot would stay final. Not seen in a log; it needs its own evidence.

Pre-mortem: a save in the middle of an age-up can lose the one-shot dematerialise task and leave the placeholder long [inferred, vanilla]; then "(retry)" asks more often (trigger cooldown, stone step capped at 8 tries) and the refusal line now shows which Sim and where. A description read that throws prints the exception name and stays final.

Static review: one new string tail on one refusal; `IsPlayerDesc` is used for the label only. No repro job: the fix is wording and retry.

Review follow-up (2026-12-30). [verified, code and EA IL] A placeholder with the right current lot passed every object check. `AgeUpNpcSituation.Lot` is the Sim's home lot, so `ScriptRefers` holds only that lot, not another lot where the Sim stood. v0.3.7 has the same test. [inferred] After a drop the situation keeps the old object: rematerialise runs on a destroyed one and the page-in leaves an orphan copy (the description stays with its household). Now any `Sim.Placeholder` refuses ("a placeholder Sim"); this replaces "Only what reads (retry) changes" and the wrong-lot wording above. The base class retries 8 times per lot, then gets the normal 600 s refusal. The exact type decides base or subclass. Cost: a lot with a `ChildPlaceholder` now stays loaded, so a re-cloud no longer uses the alarm carry of 4.4 for it (load-time clouding and page-in repair unchanged, not checked). Far-Sim placeholders of ours are still destroyed by `ClearArea` first.

Correction (2026-12-30): only the exact base class refuses as "a placeholder Sim". A `ChildPlaceholder` with the right current lot goes the old way again (it can stay for hours, and only household Sims may keep a far lot loaded); with a wrong current lot it keeps the final "another lot" refusal. [verified in our code, not run in game] The page-out captures its alarm (`AcCapture`, `kCloudedAlarmCarry` ON), the page-in gives it back (`AcApply`), and `CphPageIn` restarts EA's alarm if none is live (§4.4); EA's own `CheckForCaregiver` then makes the child.

Pre-mortem: another script that keeps a reference to the child placeholder is covered only by the `ScriptRefers` check; with `kCloudedAlarmCarry` or cloudedborn off neither carry nor restart runs (the re-cloud needs cloudedborn).

## 5. Next

1. Run `clouded-alarmcarry-1209.json` once exact page-in/out testing allows a game run. Rerun with kCloudedAlarmCarry off as the
   A arm (expect `clouded-alarmcarry: none` and frozen stages).
2. Run `clouded-alarmcarry-all-1209.json` after it (same lot; expect `global=` on the out line on SV lots with fades or fireworks).
   Read the F5 callbacks and add the deterministic ones to `kCxAllow`.
3. Ledger rows I-OBJT-1..5 are in docs/51 (ids at merge).
