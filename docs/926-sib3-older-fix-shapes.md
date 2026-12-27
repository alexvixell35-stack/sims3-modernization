# 926. Siblings of older fixes, third sweep: eight more bug shapes over the whole game (2026-12-05)

The question: which further bug shapes behind older fixes repeat elsewhere in EA's code? Shapes already swept were left
out: docs/905, docs/958, docs/967, docs/982 and docs/986 (and the EMPTYPICK / alarm-teardown hit lists other agents work
on now). This branch (`post/sib3-1205`) builds on `post/oldsib-1205` (PR #945) and its Roslyn walker.

`tools/static/sib-shapes/Sib3Shapes.cs` adds eight rules. Fixes: `gypsyfishpick`, `relicregalarm`, `crowdendalarm`,
`bowlcosmicalarm`, all default off, **built from code, not yet run in game**. Counters 7560-7599 (7560-7571 used).

## 1. Shapes chosen and where they come from

| Shape (rule) | Older fixes (seeds) | Effect |
|---|---|---|
| Collection field created lazily, nulled by a clean-up, read elsewhere with no null test (`LAZYNULL`) | bribeguard (ON by default, proven) | NullReferenceException in a callback after the clean-up |
| Dictionary indexer read with no key test (`DICTINDEX`); the game's Mono throws KeyNotFound even through `IDictionary` | relremovesafe, dreamcleanup | throw in a teardown leaves a half-removed object |
| Tuning table indexed by a computed value with no Length test (`TABLEINDEX`, tags `minus1`, `cast`) | termlenguard, eavacation | IndexOutOfRange in Simulate: Sim reset |
| Integer division in a float context (`INTDIV`) | taochance, 582e belly, photostars, 589c idle weights | fraction lost (wrong odds or values) |
| `RandomUtil.GetInt(X.Count)` (inclusive) used as an index of X (`RANDINCL`; docs/559 swept it by grep + semgrep, which miss `do/while` bodies and locals) | geniebanish | ArgumentOutOfRange / IndexOutOfRange 1 in Count+1 |
| Division or modulo by a Count / Length never tested (`ZERODIV`) | alarmzeroperiod (load path) | DivideByZero (int) or NaN (float) |
| foreach over a field whose body calls a same-type method that changes it (`FOREACHCALL`; the direct form was docs/958) | viproomrefresh, dancefloorlistdiag | "Collection was modified" |
| Alarm removed through the wrong alarm manager (`ALARMWRONGMGR`) | new, found by this sweep (cousin of the docs/986 alarm rules) | alarm never removed: runs on a deleted owner, or duplicates pile up |

Background for `ALARMWRONGMGR` [verified, decompiled]: `GameObject.AddAlarm*` uses the lot's `AlarmManager` for an
object on a lot and `AlarmManager.Global` for a Sim or an object with no lot; `GameObject.RemoveAlarm` removes from the
lot's manager for any non-Sim object (nothing with no lot). `AlarmHandle` is (lot id, counter), so removing a handle
through another manager is a silent no-op.

## 2. Rules and coverage [measured]

Roslyn parses 9778 / 9778 decompiled files (0 with a parse error) and 868 / 868 `mods/` files: every rule covers every file.

| Rule | Hits EA / mods | Seed recall | Confirmed new |
|---|---|---|---|
| `LAZYNULL` | 220 / 4 (95 tagged `lazy`) | VelvetRopes.ChargeSimForBribe (bribeguard) | 0 (hand-checked the 35 in callbacks: guarded by a helper, the owner's listener removed first, or the field is non-null on every caller path) |
| `DICTINDEX` | 439 / 108 | Relationship.RemoveSimDescriptionRelationships (relremovesafe) | 0 fixed; leads §4 |
| `TABLEINDEX` | 1021 / 130 (38 `minus1`) | Motive.UpdateMotiveWithDecay, AcademicCourse x2 (termlenguard) | 0 (CelebrityManager, Wardrobe portal, HayStack, NectarBottle checked: guarded by the caller) |
| `INTDIV` | 7 / 5 | TalkAboutOccupation (taochance) | 0 (others intended floors); the 5 in mods are EA reproductions in our pure rules |
| `RANDINCL` | 13 / 0 | OccultGenie.RemoveSim (geniebanish) | **GypsyCaravan.GetRandomItem** (fixed, §3.1); FVShoppingRegister lead |
| `ZERODIV` | 30 / 7 | (alarmzeroperiod divides by a period, not a count: not matched) | 0 fixed; leads §4 |
| `FOREACHCALL` | 8 / 0 | n/a (seeds are the direct form) | 0 (EA breaks or returns right after the call in all 3 gameplay hits; 5 UI) |
| `ALARMWRONGMGR` | 8 / 0 | new | **RelicStoreRegister, CrowdMonster, BowlingLane** (fixed, §3.2-3.4); 4 leads |

Our own `mods/` hits were all checked: none is a bug (EA reproductions in pure rules, or guarded by the caller).

## 3. Confirmed siblings, fixed (default off, built from code, not yet run in game)

### 3.1 `gypsyfishpick` (RANDINCL, sibling of geniebanish)

[verified, decompiled] `GypsyCaravan.GetRandomItem(Sim)` (the item given during "Have Fortune Told", from the item
alarm) picks a fish with `kFishTypes[RandomUtil.GetInt(0, kFishTypes.Length)]`: 1 fish pick in 21 throws
IndexOutOfRangeException in the alarm callback, before it re-arms the item alarm, so the Sim gets no more items for the
rest of the visit (script error). Fix: when EA's pick runs past the table (it has made nothing yet), a fish of the table is
given instead, as EA's next lines give it, so every fish has chance 1/20. Counters: [7560] picks past the table answered,
[7561] errors. The first version (v0.3.4 to v0.3.7) made the table one entry longer during the call. EA reads the length of
that longer table, so the pick still ran past it: 5 of 200 in game (2026-12-27), as without it (8 of 200).

### 3.2 `relicregalarm` (ALARMWRONGMGR)

[verified, decompiled] `RelicStoreRegister.OnStartup` arms the daily "RelicRegister.DayPassed" alarm on
`AlarmManager.Global` with no owner; `Dispose` removes it with `GameObject.RemoveAlarm` (the lot's manager: no-op) and,
with no owner, nothing purges it. After a relic register is deleted, `UpdateRegisterItems` runs every day on the disposed
register (`mStoreObjectList` null: NullReferenceException), saved with the game (AlwaysPersisted). Fix: `Dispose` first
removes the handle from `AlarmManager.Global`. Counters: [7563] removed, [7564] seen with the switch off, [7565] errors.
Alarms already orphaned in a save are not swept.

### 3.3 `crowdendalarm` (ALARMWRONGMGR)

[verified, decompiled] `CrowdMonster.ProcessEvent(kShowEnd)` arms a one-hour "DestroyCrowd" alarm on `AlarmManager.Global`
and first removes the previous one through `GameObject.RemoveAlarm` (no-op). Two show ends within an hour leave two
alarms: the first runs `CleanUpCrowd` on the next show's crowd (it vanishes mid-show), the second runs it with
`mCrowdMonster` null (NullReferenceException). Fix: the held handle is removed from `AlarmManager.Global` before EA
re-arms it. Counters: [7566] removed, [7567] seen with the switch off, [7568] errors.

### 3.4 `bowlcosmicalarm` (ALARMWRONGMGR, reverse)

[verified, decompiled] `BowlingLane.StartTimers` (arcade lots) arms the daily cosmic on/off alarms with the lane's own
`AddAlarmDay` (the lot's manager); `StopTimers` removes them from `AlarmManager.Global` (no-op). `DoReset` calls
`StopTimers` then `StartTimers`: every lane reset adds another daily pair (AlwaysPersisted) for the life of the lane.
Fix: `StopTimers` first removes both handles through the lane's own `RemoveAlarm`; EA's Global removal still runs (a lane
that armed them with no lot). Counters: [7569] removed, [7570] seen with the switch off, [7571] errors.

All four are object or item fixes with no Sim choice involved, so no household split. Offline proof:
`tools/selftest/sib3fix1205` (49 checks of `Sib3Fix1205Core`: the extended table keeps every pick in range and every
fish equally likely for 1, 2, 7 and 20 entries; removal only when on and a handle is held), local build of ts3fixes with
Roslyn on Linux (native code unchanged). Harness check `Sib3Fix1205Check <switch> run|result` (repro
`sib3fix1205-check`): the rule over the live fish table, and an owner-less Global alarm armed and removed; spool job
`s2500-sib3-check` dropped, not yet run.

## 4. Leads (not fixed)

| Rule | Where (decompiled) | Why not fixed |
|---|---|---|
| RANDINCL | `FVShoppingRegister.cs:945` `AutonomousBuyItem` | `GetInt(Count) - 1` then `if (num2 > 0)`: item 0 is never bought autonomously and a one-item stand never sells; no throw; needs the whole method copied |
| DICTINDEX | `Relationship.cs:1593-1594` `RemoveRelationship` | same indexer as relremovesafe's seed; KeyNotFound when one side has no table; callers not traced |
| DICTINDEX | `DaycareWorkdaySituation.cs:435` `RemovePerson`, `SimDescriptionCore.cs:1399-1405` `RemoveSpecialOutfit`, `Service.cs:685` `OnAssignmentFinished` | throw only on a double remove / a Sim never created; no log evidence |
| ZERODIV | `Posture.cs:350` `FindAveragePosition` (Shoo) | NaN turn target on an empty list; callers pass non-empty lists as far as traced |
| ZERODIV | `BowlingLane.cs:1063` `EndBowlerTurn` | `% Count` on an emptied bowler list; bowlinglane already guards ghost bowlers |
| TABLEINDEX | `Telescope.cs:1432` `GetReacionIndex` | returns a chance value as an index when the tuned chances sum to under 100 (tuning-dependent) |
| LAZYNULL | `AcademicCareer.cs:1480` `SetNewProfessor`, `GroupingSituation.cs:937` `OnParticpantAdded` | field nulled when its last entry leaves; a caller with the list null not shown |
| ALARMWRONGMGR | `PushableStatue.cs:860,868`, `RecycleBinOutdoor.cs:60`, `RabbitHolePartnershipDeed.cs:211`, `Theatre.cs` (matched manager, not a bug) | owner is the object: purged at Dispose; deeds live in inventories (Global, so EA's Global removal is right) |

## 5. Rerun

```
cd tools/static/sib-shapes && dotnet run -c Release -- /tmp/hits.tsv <game-copy>/decompiled
dotnet run -c Release -- /tmp/hits-mods.tsv ../../../mods
grep -E '^(LAZYNULL|DICTINDEX|TABLEINDEX|INTDIV|RANDINCL|ZERODIV|FOREACHCALL|ALARMWRONGMGR)' /tmp/hits.tsv
```
