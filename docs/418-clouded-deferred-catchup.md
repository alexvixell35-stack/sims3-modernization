# 418: clouded deferred catch-up (save-load deferred lots)
Merge note: docs/418 is `418-save-without-pagein.md` on `docs/save-without-pagein-1211`; this file is its §4.1 (fold it in there at merge, then drop this file and fix the index line).

Status 2026-12-11: built (ts3fixes `ts3fixes.package.clouded-deferred-catchup-1211`), selftest `tools/selftest/csldeferredcatchup`, queue
`clouded-deferred-catchup-1211` dry-run green, NOT RUN in game. Branch `feature/clouded-deferred-catchup-1211`. Rides `cloudedsaveload`
(`kCloudedSaveLoad`, ON in the 1208z tuning); no new switch. Slots: counters 6074-6077 (cloudedsaveload).

## 4.1 Held objects' alarms and the catch-up T0 of a save-load deferred lot

### Answers (the §8 open item)
- (a) Save-load deferred (CL_SLDEF) lots do run `CxCatchUp`: CbPageIn's csl path adds the check like any page-in (CloudedBorn.cs CbPageIn, rc 0/-21),
  and CbFinish calls CbDayReplay + CxCatchUp (CloudedBorn.cs, the "§54: then the objects' own missed alarms" line) [verified].
- (b) Their T0 was WRONG: CbBornSince gives `3 * tph` (day 0, 3:00) on a save load because sCbBornT0 is set only for a new game
  (CbWorldLoaded `n > 0 && GameStates.IsNewGame`) or a mark [verified]. The day replay and season step used the same clock. The save clock
  is SimClock.CurrentTicks at EndLoadObjects: DeferMatch requires it to equal the staged save's clock (CloudedSaveLoad.cs EndLoadHook) [verified].
  A save manifest's world-file born lots keep day 0 (their state is the world file's), so T0 is per lot, not global.
- (c) Their alarms exist while deferred (AlarmManager.Read restores the saved absolute times, AlarmManager.cs:907-941) but held objects have no
  proxy, and AlarmManager.Simulate REMOVES a due timer whose callback target has no proxy without calling it, repeating ones too
  (AlarmManager.cs:565-568) [verified]. Plant growth is set only in Plant.OnCreation (Plant.cs:2915) [verified], so a plant on a lot deferred past
  5:00 never grew again; spoil, honey, nectar alarms the same [inferred per class, same rule]. No overdue fire at page-in for dropped alarms;
  surviving ones were replayed with LeftH from now against the day-0 T0 (early, extra steps).
- (d) Re-cloud (docs/416): objects are disposed at page-out (alarms end, AlarmManager.OnDispose); kCloudedAlarmCarry restores them with the
  page-out time left and CxRecloud replays from RcLot.OutT; non-replayed ones keep their time (EA's one late fire, not replayed): no gap with
  AlarmCarry ON [verified in our code, CloudedAlarmCarry.cs header, CloudedRecloud RcFinish]. Without AlarmCarry, OnCreation alarms are lost
  (known, that switch is the fix). New-game born lots: objects made at page-in, alarms fresh at virtual 0, T0 = load / mark clock: no gap.
  NPC homes deferred by far-sim (op-4 rows, `cloudedsaveloadnpc`, feature/far-sim-takeover-1211 handoff) ride the same CslHold / CbPageIn
  csl path, so the same two gaps and the same fix apply once both branches merge [inferred: their rows are CslDeferred rows]. Held residents'
  (Sim) alarms are not touched here (global manager, Sim targets skipped).

### Fix
- Park: `CslHold` -> `CslAlarmPark` moves every lot-manager timer whose callback target is a held non-Sim object `kCslParkH` (438000 h) out
  (EA's `UpdateAlarmTime`, memory only); the handle, saved time, period, lot and deferred flag are kept (`sCslAl`).
- Back: `CbFinish` -> `CslAlarmBack(id, lot, model)` before the day replay and catch-up: model on and in scope = `CloudedCore.CslAlarmLeftH`
  from now (the replay fires every step from the save clock, nothing restored is overdue), else the saved time (EA's single late fire).
  `CatchUpT0(cslT0, bornT0)`: the save clock T0 per lot (`CslT0Note/Peek/Take`). No deferred lot: leftovers back at `CslFinish`.
- Save: `SbSnapshot` puts every parked alarm back to its saved time before the write (never written parked).
- Re-park after the write (2026-12-11): `CslAlarmBackRaw(all)` remembers what it restored (`sCslSaveBack`); the barrier's `finally` calls
  `CslAlarmRepark()` right after the write (before `ScAfterSave`), parking them again and re-listing them in `sCslAl`. Without it a save that
  goes ahead with a lot still deferred (barrier cap, counter 6077) left the alarms at their saved times after the write, and EA's `Simulate`
  deleted them (no proxy): the old gap for that lot. The park offset is exactly invertible (same float back), so the memory state after the
  save equals the one before it. A removed handle: EA's no-op (try/catch).
- Due-at-save edge: `CslDueAtT0` (whole-day alarm, vH <= 0) tags the handle (`sCslAtOff`); the snapshot sets `CatchUpAlarm.AtOff`;
  `CatchUpFirst(..., atOff)` keeps a phase landing exactly on off (fires at virtual 0); tag dropped after `CatchUpBegin`.
- Household: household lots are never deferred; the model path skips the active household's lot and an unknown scope (EA's late fire);
  Sim targets are never parked.

### Static review
Read against the code: park only after `CslIndex` held-set built; back before `CxCatchUp` (selftest wiring pin); re-park only after the
write and before the re-cloud queue (pin: `CslAlarmRepark` before `ScAfterSave`); raw back is the exact inverse of the park; model move only
when `model && dtH > 0`. Selftest: N=1..5 steps for plant/spoil/honey/nectar, the edge, 216-case grid vs vanilla, 12 mutants killed (9 core
+ 3 wiring: no re-park after save, re-park not re-listed, no restored list kept).

### Pre-mortem
- A not-settled save (cap, counter 6077) leaves a lot deferred: the alarms are restored for the write, re-parked after it; if the process
  dies between write and re-park the file is correct anyway (written at saved times).
- Alarm handle reuse: the AtOff tag is lot-scoped and dropped after Begin; a handle removed by EA between park and back is a no-op.
- Re-park after a failed write (r != 0): same path (finally), state restored either way.
- Repro cannot force an unsettled save (the barrier settles every lot): the re-park is proven by the selftest wiring and mutants, the repro
  checks that a settled save leaves nothing parked and that the N steps stay caught up 24 sim h after the save.
- Hang/cost: one list walk, no allocation beyond the restored list.

**Gate rebuild (2026-12-12):** the lane merged `bugfix/clouded-1208z-fixes-1212` (3-way; queue.ts, selftest-all, selftest-pure and savebarrier taken from the target, registry rows from the target plus the lane slot rows, repros by id with the sweep block last). Managed source only, so only a fixes package was rebuilt: `ts3fixes.package.clouded-deferred-catchup-1212` (build-fixes default tuning); asi, ini and agent are the registered `clouded-1208z-fix-1212` set. Queue `clouded-deferred-catchup-1211` repinned to it, dry-run ok.
