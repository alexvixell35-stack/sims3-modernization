# 1060. A save never pages a clouded lot in

Status (2026-12-31): design (section 11 wins over older text). Built: the offline merge tool `tools/save-page-merge.ts` and the test-only op `saveguard-nopagein`, run once (2026-12-27, a real save with one lot out). One real page merged offline (11.16); the output was never loaded by the game. No step of section 7 is in the game code, and nothing in the game merges anything.
Rule (Rodney 2026-12-24, decided): a save pages no clouded Sim or lot in; our save hook adds the missing data during the write.
Nothing of ours goes in the save; household, selected Sims and unknown scope stay exempt.
Marks: [verified] = read in the code at 0a2614b4f or in the named log; [inferred] = not proven. No community-reported claims are used.
Files are in `mods/ts3fixes/src/` unless a path is given.

## 0. Short answer

- **There is no clean-lot writer to reuse** [verified]. A lot that is out when EA writes is written empty, plus a row in our sidecar
  manifest (at the base defaults only a travel save can get there: a normal save pages in or is refused, section 10.2); its content stays in the world file or in our page file (`ClManifestPrepare`, `native/ts3native/clouded.cpp`). Without
  our mod that lot loads empty (docs/370 §75.3).
- The only code that puts an out lot's content into the save is the carry writer (docs/1001). It takes save-load deferred lots only
  and is off: `CarrySaveArmed=0` in `ts3native.ini` [verified].
- **Design:** extend the carry writer to page files. A lot may leave only if its fresh page passed the carry check, so a save never
  finds a lot that it cannot write.

## 1. Every page-in at a save today

The settle pass is `SbPass` (CloudedSaveBarrier.cs). It runs until nothing is left to do [verified].

| Step | Condition | Where | Marker |
|---|---|---|---|
| Sliced drop or page-in in flight | a slice is open: it is finished | `RcSliceFlushAny`, `SpiFlushAll` in `SbPass` | verified (call), body not read |
| Save-load deferred lot | every deferred lot that carry did not take; with `CarrySaveArmed=0` that is all | `CslPageInDeferred`, CloudedSaveLoad.cs:531 | verified (call and log text), body not read |
| Re-clouded lot | the row has the page flag, **or** a kill list is pending (`FpoKillPending`), **or** its replayed check still waits | `RcSaveLoad`, CloudedRecloud.cs:2767 | verified |
| Any lot still out, born ones included | `kCloudedSaveComplete` and `cloudedborn` on, and not carried | `ScPageInAll`, CloudedSaveAll.cs:59 | verified |
| Retry of lots still out | `SgOut` not empty; up to 10 s, travel 30 s (docs/370 §225) | `SgRetry`, CloudedSaveGuard.cs:519 | verified |
| Last try beside standing objects | a deferred lot on a travel or town-move save, or after a refusal the player answered | `SgLastTry`, same file | verified |
| Redo after our carry write broke | the save is written again with every lot in | `SbRunTwice`, CloudedSaveBarrier.cs | verified |
| Far NPC without a Sim | a Sim is made for each held NPC (`held 13 made 13`) | `DsBeforeSave`, DesimSave.cs:619 | verified (log); body not read |

- `kCloudedSaveComplete`, `kCloudedRecloud`, `kCloudedRecloudAuto`, `kCloudedFrozenPageOut` and `kCloudedCarrySave` are all `true`
  in the base source (Instantiator.cs:1099-1189) [verified]. So removing only the `RcSaveLoad` page-in is not enough: `ScPageInAll`
  and then `SgRetry` page the same lot in.
- `RcSaveLoad` tests the page flag, not "dirty". `ClIcPagedState` returns the raw row flags. An unchanged lot that still has a page
  row would page in too until a save turns it into a born row (`ClSaveRow`) [inferred: which rows a clean page-out writes was not traced].
- Evidence run (rt-homes-save-visit, rerun8-1225, ts3native.log): five page-ins, 82 to 259 objects each, `carried=0 pagedin=5
  sims=64>77 r=0` [verified]. The five `ms` values (2981 to 3308) overlap because the lots wait together; do not add them up.

### Why a dirty lot needs it

A clean lot can be read again from the world file. A dirty lot's state exists only in our page file. The page has EA's per-lot
record, but it is a package with its own script stream. What is missing for the save [verified in docs/1001 §8, docs/51 V-827-8,
not read again in the exe]:

1. Script records whose numbers fit **this** save: object, class, resource-key, group and task-state indexes are per save.
2. An offset-table entry for each added record, written inside `PersistWriter.End`.
3. The lot record's group index and each object's script index, and the lot's key table (carry v1 already patches these).
4. What we keep outside the page: kept objects, the graves' dead Sims and carried alarms (`RcSaveLoad` comment, docs/370 §226, §231).

## 2. Design

Main switch `kCloudedCarryPaged` (ts3fixes; all switches in section 7), default **off** until the save matrix passes; it also needs `CarrySaveArmed=1`.
With it off, everything works as today.

1. **At page-out.** The page is already written from the live lot and is never changed later: each page-out makes a new
   generation (docs/370 §75.3). So the page data is fresh when the lot leaves; no refresh is needed. New: right after `OutWrite`,
   before any object is dropped, walk the page's script records and store the place of every per-save number in a sidecar
   `page.<id>.<gen>.map` beside the `.hdr`, with a CRC.
2. **Gate.** If the walk does not cover every byte, or a reference has no known target, the lot **does not leave**
   (`recloud: stays in why=not-carryable`). It stays loaded, so the save needs nothing from us.
3. **At the save.** `RcSaveLoad` answers "carried" instead of paging in, and `ScPageInAll`, `SgOut` and `SgRetry` skip the lot
   through `sCarry` (three of these already honour it). The carry thunk writes the lot record; a hook at `PersistWriter.End` adds
   the relocated script records.
4. **Kept data.** Kept objects are live, so EA writes them; the page's twin of a kept object is left out and references go to the live
   one. Dead Sims and alarms are attached before the write and taken off after it, as the barrier does for deferred alarms
   (`CslAlarmBackRaw`, `CslAlarmRepark`).
5. **After the save.** The lot stays out with the same page.

| Data | Source | If it cannot be supplied |
|---|---|---|
| Lot record, key table | page `.pkg` | file missing or bad CRC: a page-in could not restore it either. Refuse |
| Script records | page `.pkg` + `.map`, relocated | refuse |
| Class and key numbers | the open save session (`GetPersistedClassRef`, `GetResourceKeyIndex`) | refuse |
| References to live objects | object id to this save's index | target destroyed since page-out: write what EA writes for a destroyed object, and log it. Target alive but not in the session: refuse |
| Kept objects, dead Sims, alarms | live game and our held lists | refuse |

**Fallback, never silent.**
- *Normal save:* refuse before EA writes, at most twice for the same lot, with a notice that names it (section 11.2).
- *Failure after the write began:* the `SbRunTwice` redo pages every lot in, so it may not run for these lots. The save is reported
  as failed. Whether the old file is whole then depends on the native check that exists (`PageInCost(101)`).
- *Travel and town-move saves:* no page-in and no fallback. The data is prepared before the trip starts (section 11.1).

**Rejected**
- *Keep the page row and write the lot empty.* About one line, and it works while our mod is installed. Without the mod or the
  page file the lot is empty. It undoes docs/370 §225.
- *Append the page's script bytes as they are.* Every index would be wrong (V-827-8).
- *Read the page into objects without a world and give them to EA's writer.* Found not feasible (V-827-10).

**Not covered by this step**
- Born lots under save-complete: same writer, but the source is the world file, so the map must be made at first use (step 7).
- Deferred lots: carry v1, built, waits for its own queues (docs/1001 §7).
- NPC Sims: `kDirectSimSave` (docs/1004) is the existing design that makes no Sim; default off [verified].

The rule holds in full only when all four are on.

## 3. The 13th Sim

`DsResumeTick` (DesimSave.cs) sends a Sim away again only if `SaveResume` allows it (UnloadDesimCore.cs:349): the Sim is the one we
made, not the player's, not seen, and it was far before **or** its home is still out. Any other Sim is skipped without a log line, and
an exception is swallowed as well [verified]. The log names the 12 that left, not the 13th or its reason [verified].

- Likely link: the save paged five homes in, so "home is still out" is false for their Sims. None of the 12 has a paged-in home [verified
  from the lot ids]. That fits this cause but does not prove it [inferred]. "Seen" is equally possible, and then staying is correct.
- Separate defect: the silent skip. Add one line per skipped Sim with the failed condition. If the cause is the page-in, this design
  removes it; if not, it is a bug of its own.

## 4. Risks and what shows each

"New" lines do not exist yet.

| Risk | Handling | Shown by |
|---|---|---|
| Save during a running re-cloud | the barrier finishes the drop first; the map exists before the drop starts | `flushed-by=save`; new `carry paged lot= gen=` |
| Quit during a save | EA's temporary file and backup; we change no file of the save ourselves | `clouded: ERROR born manifest`; previous `.sims3` byte-equal |
| Save As | pages are keyed by game guid, not by name | load both files; new `save-nopagein: carried=` equal in both |
| Travel, town move | prepare before the trip, hold or cancel (11.1). Trips home and Edit Town: open, options in 11.1 | new `trip-prepare: ready= failed= ms=`; `trip-prepare: CANCELLED why=` |
| Objects or Sims on the lot changed since it left | live objects beside the page: EA writes them, we add the page's. The same id in both: the live one wins | new `carry paged beside= twins=` |
| Lot changed in a way the page cannot know (sold, bulldozed, moved in) | refuse; the lot pages in during play | `REFUSED why=lot-changed` |
| Household moves in or scope unknown | `CarryExempt` is checked again at the save. An exempt lot should never be out; if it is, refuse | `REFUSED why=household` |
| Reload with the mod off | the lot is whole in the save | object census against a vanilla save of the same state |
| Reload with the mod on | the lot is in the save: its page row must go, or the page loads beside it and doubles everything | new `reload: carried row dropped`; census extra = 0 |
| Race with the barrier or a second save | carry marks live for one save; all on the sim thread | `save-barrier: native net fired` = 0 |
| Page pruned while still needed | the live row keeps it (`ClPrunePages`) | `REFUSED why=page-missing` |
| Address space at the write | one lot at a time, buffers freed | `save: memory peak` (docs/1001 §9) |
| Wrong number after relocation | offline test with planted errors (11.4) | the test; byte comparison and mod-off census in game |
| Trip starts with a lot that is not ready | hold, then cancel at the boarding call (11.1) | `trip-prepare: CANCELLED why=` |
| Going home or Edit Town with a lot that is not ready | **open**, options in 11.1 | `trip-prepare: NOT READY lot= kind=` |
| Page cannot be read | read back and second copy at page-out; two refusals at most (11.2) | `REFUSED n= lot= why=` |
| Another ScriptCore (ErrorTrap) | unknown body: no page-out, feature off (11.3) | `carry paged: OFF why=scriptcore` |
| Hook runs for a cache file | only the save session's writer (11.3) | selftest with a `CacheManager` writer |
| Sidecar missing or old | mark and CRC, notice (11.5) | `sidecar: missing`, `sidecar: old` |

## 5. Releases

| | v0.3.6 (20887dead) | v0.3.7 candidate (d55edaf54) |
|---|---|---|
| Page-in path in the source | **yes**, CloudedRecloud.cs:1045 [verified] | **yes**, same line [verified] |
| Called from the save hook | yes, DisposeSpread.cs:191 [verified] | yes, same line [verified] |
| `kCloudedBorn`, `kCloudedRecloud`, `kCloudedSaveComplete` | `false` [verified] | `false` [verified] |
| `ts3native.ini` `Born` | 0 [verified] | 0 [verified] |
| Save barrier, save guard, DesimSave, carry | files not present [verified] | files not present [verified] |

With the defaults no lot is born out or re-clouded, so the path has nothing to page in [verified in the shipped files, section 10.1].
It is not a blocker for v0.3.7. A player who turns clouding on by hand does **not** get a page-in of the untouched lots: save-complete
is a separate switch, also off, so those lots are saved empty (section 10.1).

## 6. Test plan

Fail check: add `recloud save page-in` and `save-nopagein: REFUSED` to `NEVER_LOG` in
`tools/harness/queue.ts`, but only for jobs with the switch on: older arms log the first line by design. Fault jobs name their
line in `neverLogControl`. Also require `carried >= 1`, or a job without a dirty lot would pass while testing nothing.

1. Offline: walker and relocation on real pages, every byte covered; the record copy compared with `tools/carry-records.ts`.
2. Repro `rt-homes-save-visit`: no page-in line, `pagedin=0`, the dirty lot carried.
3. The carry queues (a) to (e) of docs/1001 §7 on dirty pages: round trip, mod-off load, 3-day catch-up, touched lot, forced failure.
4. New jobs: a trip of each kind with one unreadable page (cancelled, cost back), three saves in a row with an unreadable page, load without the
   sidecar and with an old one, start with a replaced ScriptCore. `save-empty-lot-1212` (save and travel during a page-out, refused save).
5. Full matrix `save-empty-lot-matrix-1212`. It must include: Save, Save As, overwrite twice, autosave, save and quit, travel out and
   home, town move, two worlds, reload with the mod on and off, a household lot next to a dirty lot.
6. Editions: Steam 1.67 and EA 1.69. The evidence is from 1.69.47, while the addresses in docs/1001 are for 1.67.

## 7. Build steps

Times are agent work. Steps 3 to 7 are switched on together or not at all.

| # | Step | Files | Time |
|---|---|---|---|
| 1 | Log the reason for each Sim not sent away again | DesimSave.cs, its selftest | 15 min |
| 2 | Walker, `.map`, relocation, independent reader, planted errors; offline (11.4). **Stop or go** | new CloudedCarryPage.cs, `clouded-carry.inl`, new selftest | 2.5-3.5 h |
| 3 | `PersistWriter.End` hook that changes nothing, writer check, body hashes, both editions (11.3) | CloudedCarry.cs, selftest | 45-60 min |
| 4 | Gate, read-back and second copy at page-out | CloudedRecloud.cs, CloudedFrozenPageOut.cs | 45-60 min |
| 5 | Relocation in the live hook; row removal at reload | CloudedCarryPage.cs, CloudedCarry.cs, `clouded.cpp` | 1-1.5 h |
| 6 | Refusal bound, notices, sidecar mark (11.2, 11.5) | CloudedSaveBarrier.cs, CloudedSaveGuard.cs, CloudedSaveAll.cs, `clouded.cpp` | 1-1.5 h |
| 7 | Trip prepare: boarding call, town move, and the option chosen for going home and Edit Town (11.1) | new CloudedTripPrepare.cs, CloudedSaveGuard.cs | 1-1.5 h |
| 8 | Switches, counters, `NEVER_LOG`, queues, selftests | Instantiator.cs, `docs/registry.md`, `tools/harness/queue.ts` | 45 min |
| 9 | Born lots as a second source | CloudedCarryPage.cs, `clouded.cpp` | 1-1.5 h |

- **Agent work:** about 9-12.5 h [inferred].
- **Game runs, separate:** about 16 jobs of 8-15 min, 2-4 h, plus the save matrix [inferred].
- **Clean nights, separate:** 1-2.

**Switches, all new ones default off**

| Switch | Does | Needs |
|---|---|---|
| `kCloudedCarryPaged` | writes paged lots from the page | `CarrySaveArmed=1` and the three below, else it stays off and says so in the log |
| `kCloudedTripPrepare` | prepare, hold, cancel before a trip | - |
| `kCloudedSaveBound` | two refusals at most, notices, second copy | - |
| `kCloudedSidecarCheck` | mark, CRC and notice at load | - |

`CarrySaveArmed` (ts3native.ini) exists and is 0. With all of them off the game behaves as today, page-ins at a save included.

## 8. Pre-mortem

1. **The walker misses a record form** (a mod's class, an own serializer): those lots never leave and clouding gains less. Shown by the
   `not-carryable` count. Measure it in step 2, before anything else is built.
2. **A wrong index goes unnoticed:** the save loads but an object is bound to the wrong script. The worst case. Shown only by the
   byte comparison and the mod-off census, so both are gates.
3. **Everything doubles after a reload,** because a carried lot also kept its page row.
4. **Refusals pile up:** the player cannot save. Bounded in section 11.2; test three saves in a row with a page that cannot be read.
5. **The save gets slower** than paging in. Compare the barrier's `ms` in both arms.

## 9. Static review

Own review by the author. The independent review is section 10.
- Read: `RcSaveLoad` to `RcSaveFinish`, `SbRunTwice`, `SbRunOnce`, `SbPass`, `SbSnapshot`, `ScPageInAll`, `SgOut`, `SgRetry`,
  `SgLastTry`, `DsResumeTick`, the native manifest writer, and the switch defaults in three commits.
- Taken from older docs, not read again: the script stream layout and the V-827 results. Step 4 depends on them.
- Open: a safe hook at `PersistWriter.End` (callers, other mods; the EA 1.69 code is the same, section 10.3); how EA writes a reference to a destroyed
  object; whether a refused save-and-quit still quits (docs/370 §225 F8).

## 10. Independent review

2026-12-26, read-only on code, nothing built or run. **Verdict: fix first, then build.** The direction holds. Four points must change
before step 3: the travel fallback (10.5), refusals without an end (10.4), what step 2 proves (10.6), and a replaced ScriptCore (10.3).

### 10.1 Releases: the save page-in does nothing at the shipped defaults

- Source at 20887dead and d55edaf54: `kCloudedBorn`, `kCloudedRecloud`, `kCloudedSaveComplete` are `false`, ini `Born=0`; a missing
  `Born` key also reads as 0 (clouded.cpp:1874) [verified].
- Files opened [verified]. In each package all 37 `kClouded*` values are `False`:

| File | sha256 starts | Result |
|---|---|---|
| Published v0.3.6 `ts3fixes.package` (GitHub download) | 8b3f090861a4c038 | all off |
| Published v0.3.6 `ts3native.ini`, Steam and EA zips | ae207194ee9a4d15, 7907fdb40066a75b | `Born=0` |
| `ts3fixes.package.v037alarm-1225`, Steam and EA (same bytes) | 51c4d0662f564643 | all off |
| `ts3native.ini.v037-1226-ea169` | e8a360d6e3c05a20 | `Born=0` |

- The v0.3.7 Steam ini was not opened. No tag from v0.3.0 to v0.3.6 has clouding on; the switches first appear in v0.3.4 [verified, source].
- Turning it on: no in-game menu or console command was found in ts3fixes [inferred, text search only]. By hand it takes two files:
  `Born=1` in `ts3native.ini` and `kCloudedBorn=True` in the package tuning. The ini comment names both, and `mods/ts3fixes/README.md`:194
  explains the tuning edit with s3pe [verified].
- What a save then does [verified in the code at both commits]: `ScPageInAll` returns at once, because `kCloudedSaveComplete` is a third
  switch and still off. Every lot that is still out is saved empty, with a row in the sidecar. `RecloudSavePageIn` handles only re-clouded
  lots, and `RcOut` has one caller, a test command, so in normal play it has nothing to do.
- So hand-enabled clouding risks **empty lots, not page-ins**. The save guard is in neither commit.
  The ini comment says "Saves stay vanilla" and does not say that such a lot is empty without the mod or its sidecar [verified].
  `release-defaults-check.ts` stops us from shipping this mix but does not stop a player from making it.
- Not a blocker for v0.3.7. Suggested: correct that ini comment, and refuse `cloudedborn` when save-complete is off.

### 10.2 No clean-lot writer: true, and what an empty lot means

- **True** [verified]: `ClManifestPrepare` (clouded.cpp:2599) writes only rows to the sidecar; nothing there adds objects to the save. The
  carry writer is the exception; it is for deferred lots and `CarrySaveArmed=0`. That EA writes only the objects in the lot's own list is
  from docs/370 §53.1, not read again.
- What the player sees when such a save is loaded:

| Case | Result |
|---|---|
| Without our mod | the lot is empty: homes, shops and venues without objects (docs/370 §53, S4: "hard FAIL by design") |
| Mod on, sidecar folder missing or unreadable | the load logs `born pages-missing` and takes no row; the lots stay empty [verified, clouded.cpp:2822-2840]. No notice to the player was found [inferred] |
| Mod on, only an older manifest | its rows are used: a lot with no objects is filled from the world file or from that row's page, so newer changes can be missing [rows: verified; loss: inferred] |
| Mod on, page file missing | the content the player changed is gone; only the world file's lot is left [inferred] |
| Mod on, world file changed | filled from the current world file [verified] |

- The loss can be undone while the sidecar and its pages still exist: load the save with the mod again. A later save made without the mod
  keeps the lots empty in that file [inferred].
- **Possible today?** Released versions: only with clouding turned on by hand (10.1), then on every save with a lot still out.
  The base of this branch has all three switches on: a normal save pages in, retries, and is refused if a lot is still out
  (`SgOutRefuse`) [verified], so it writes no empty lot. A travel save cannot be refused: after 30 s it does (docs/370 §225).
- **Documented?** Internally yes: docs/370 §53 S4, §75.3, §225. For players no: no warning was found in README, CHANGELOG or the release
  notes [text search].

### 10.3 The two unchecked facts

- **Same layout on both editions: yes** [verified]. All 34 methods with a body of `PersistWriter` and `PersistReader` were compared between the
  local Steam 1.67 and EA 1.69 `ScriptCore.dll`: the instructions are the same after resolving tokens to names. The native side
  (`0x94F280`, the lot record) was not compared.
- **Hook site:** `PersistWriter.End` is managed, public and not virtual, 743 IL bytes in both [verified]. No patch of it was found in our
  mods [text search]. Its callers, S3SS / S3PP and the live patch itself were not checked.
- **Missed risk:** NRaas ErrorTrap comes with a replaced ScriptCore (docs/370 §227). The comparison above does not cover it. Compare the
  method body at start and leave the switch off when it is unknown.

### 10.4 Refusals: a player can get stuck

- **Yes, without a bound** [verified]. `SgOutRefuse` (CloudedSaveGuard.cs:263) refuses every normal save while a lot is out. Only short lots
  and lots without scripts get the "refuse once, then write with a notice and a full copy" path.
- The notice with a reason (CloudedSaveGuard.cs:748) counts only those two kinds. For a lot that is out the player sees EA's general error.
- "The lot is paged in during play, so the next save works" fails for a missing page, a bad CRC or a page-in that is always refused.
  Those lots block saving until the session is lost.
- Needed: a notice that names the lot and the reason at the first refusal; for a lot that can never be read, let the player choose after
  the second one, and keep a full copy of the old save. The code marks the place (`SAVE-OUT-ANSWER`, docs/370 §233).

### 10.5 Travel and town move: an alternative that keeps the rule

- The logged page-in is a page-in at a save, so it breaks the rule. Remove it.
- **Instead, check before the trip.** When the player confirms the trip, and before `SaveTravel`, stop page-outs and prepare the full write
  data of every lot that is out. If one fails, hold the trip and bring that lot in as normal play, then go on. After a time limit,
  cancel the trip with a notice. Then `SaveTravel` starts only with complete data.
- This works only if the trip can be held or cancelled before EA commits to it. That point was not looked up [inferred]; find it for each
  kind (vacation, university, future, town move) before step 5.
- A failure after `SaveTravel` has begun is still possible (disk, address space). No page-in there: keep the page and the row, log it, count it
  and tell the player.

### 10.6 Build order

- Step 2 does **not** prove the riskiest part. Covering every byte proves that the walker can read a page. The worst risk (section 8,
  no. 2) is a wrong number after relocation, and that is first built in step 4.
- Change step 2: also relocate a real page into the script stream of a real save, offline, with the offset table. Read the result back and
  compare each record's class, keys and references with the page by name, not by number. Add one planted wrong index that must fail.
- Before step 3, make a small test patch of `PersistWriter.End` that changes nothing and gives a byte-equal save.
- "Stop if coverage is not complete" conflicts with the gate, which lets such lots stay in. Set a number: which share of lots must pass.
- Steps 3 to 5 may only be switched on together. The row removal at reload (doubled objects) belongs with step 4, not after it.

Not checked: callers of `PersistWriter.End`, S3SS / S3PP, the native writer on EA 1.69, the travel start point, the "body not read" rows of
section 1, section 3, and the time estimates.

## 11. Revision after the review

2026-12-26. Read in the IL of the local EA 1.69 gameplay assemblies unless said otherwise; positions are IL offsets. Nothing built or run.

### 11.1 Travel and town move

`LoadSaveManager.SaveTravel` has three call sites in the two gameplay assemblies [verified]: two in `GameStates.SwitchWorlds` (IL_01f5 leaving
home, IL_032d going home) and one in `GameStates.EditOtherTownSwitchWorlds` (IL_0161). They are reached like this:

| Trip | Last point before EA commits | Hold or cancel | What the player sees on a cancel |
|---|---|---|---|
| Vacation | `TravelUtil.FinalBoardingCall`, called by `TriggerTravelToVacationWorld` (IL_0031) | **yes**: it returns a bool, and `false` skips `GameStates.TravelToVacationWorld` [verified] | no trip, the cost comes back (docs/2052 §6); notice text not read |
| University | the same call in the van's trigger (IL_0030) | **yes** [verified] | EA's notice on the Sim [verified]; tuition comes back (docs/2052 §6) |
| Future | the same call in `TimePortal.TravelToFuture` (IL_0010) | **yes** [verified] | EA's notice on the Sim [verified] |
| Town move | the same call in `TriggerMoveToNewWorld` (IL_0031) | **yes** for the trip [verified], but it is too late for the save, see below | EA's text `ForceMoveCancel`; the move request is cleared [verified] |
| Going home, every kind | `GameStates.ReturnFromVacationWorld` | **no cancel**, see below | nothing exists |
| Edit another town, and back | `GameStates.EditWorld` | **no cancel inside it**, see below | nothing exists |

**Trips that leave home: the design.**
1. Hook the one `FinalBoardingCall` overload that does the check; the other two only forward to it [verified]. Ask EA first. If EA says no, do nothing.
2. If EA says yes: stop new page-outs, finish a running one, and prepare every lot that is out: page and map read, CRC checked, class and key
   names resolvable, references resolved. The result stays in memory or in our own files.
3. A lot that fails is paged in as normal play, while the trip is held. This is before any save exists, so the rule holds.
4. All ready: return EA's yes. Page-outs stay stopped until the travel save has returned.
5. Still not ready after 30 s, or a lot that cannot be read: return `false`. EA then runs its own refusal path. Add our notice with the lot and
   the reason, because EA's text names another cause.

- Side effects: this is EA's own refusal path, before `StopOperationsThatCannotTravel`, so no service Sims or role bots are gone yet [verified order].
  The Sims have already driven off, and stand at the edge of the town or at the portal during the hold [inferred].
- The hook may sleep only when `Simulator.CheckYieldingContext` allows it. The callers are interactions, so it should [inferred]. If it does not:
  prepare without a wait and return `false` when a lot fails.
- **docs/370 §225 (written empty after 30 s):** that lot was in the middle of a page-out when the travel save began. Steps 2 and 4 remove this for trips
  that leave home: nothing is in flight when `SaveTravel` starts. The 30 s is now a wait before the trip and ends in a cancel, not in an empty lot.
- After the check EA still resets the household's Sims (outbound) before it writes [verified]. A live target that is gone by then is written as EA
  writes a destroyed object; it does not make the lot fail. A disk or memory failure inside `SaveTravel` stays possible: no page-in; keep the page and
  the row, count it and tell the player.

**NRaas Traveler goes around this hook** [verified in its source]. It has its own boarding check (`TravelUtilEx.cs`:45), used by its car trip, van, portal and
town-move versions, and its own two `SaveTravel` calls (`GameStatesEx.cs`:1599, 1716). With Traveler installed, EA's check is not asked on those
paths [inferred: whether its version still calls EA's was not read]. So step 7 must hook Traveler's check too, found by name at start. If it is
present but cannot be hooked, no lot is paged out in that session, as for an unknown ScriptCore (11.3).

**Town move.** It makes no travel save: `GameStates.MoveToWorld` calls no `SaveTravel` [verified]. Its save is a normal one,
`MovingWorldUtil.SaveGameForWorldMove`, which calls `OptionsModel.SaveGame` [verified] and carries the result into the car trip
(`mMovingWorldSaved`), so it comes before the boarding call [inferred: the caller was not traced]. So prepare at the start of `SaveGameForWorldMove`. If it fails,
do not save and do not start the move; keep `FinalBoardingCall` as the second lock. Older text says EA ignores a refused town-move save
(docs/370 §233), so refusing the save alone is not enough.

**Going home: why it cannot be cancelled** [verified].
- `ReturnFromVacationWorld` returns nothing and asks no boarding check. Its first action is the loading screen.
- It is called when the last day is over (`OneDayPassedVacationUpdates`, `OneDayPassedUniversityUpdates`), by `GrimReaperSituation` and early
  departure, and by the portal and the van. No caller has a "trip refused" answer.
- After the last day no state exists for "still on vacation" [inferred], so a cancel would leave the household in a trip that EA has ended.
- A *delay* looks possible: a hook before the first action starts our own task, prepares, then calls EA's method. The callers go on meanwhile,
  and what they do in that time was not checked [inferred].

**Edit another town: why it cannot be cancelled there** [verified]. `EditWorld` returns nothing, fills its state object and queues the switch. Its two callers
are `EditTownModel.ExitEditTown` and `EditTownModel.EditOtherWorld`. `ExitEditTown` can stop for a full clipboard, so a stop before `EditWorld` may work
there; how the screen recovers was not read. Paging a lot in while Edit Town is open was not checked either.

**Remaining options for these two. Not chosen; Rodney decides.**

| Option | Gain | Price |
|---|---|---|
| A. Delay, prepare, then go. No cancel | most failures are repaired before the save | a lot that cannot be read is still written empty, with its page and row kept |
| B. Check all lots that are out during play, all the time, and bring a failing one in at once | a trip almost never meets a bad lot | steady disk work; damage in the last minutes is missed |
| C. No page-out in a visited world, and all lots in before Edit Town opens | the save needs nothing from us | no clouding gain in visited worlds; a wait before Edit Town |
| D. Keep today's behaviour there | no work | breaks the rule |

Option D is listed only for completeness: it is an exception, and none has been granted. A and B can be combined.
Until this is decided, `kCloudedCarryPaged` must not be switched on by default.

### 11.2 Refused normal saves: a bound and a way out

**Prevent.** Before the first object is dropped at page-out, read the page and the map back from disk and compare the CRC. Write a second copy and keep it until
a later good save has carried the lot. If either step fails, the lot stays in. An unreadable page then needs damage to two files.

| Save | What happens | Player sees |
|---|---|---|
| Lot not ready | all lots are checked before EA writes. The save is refused once **for all bad lots together**. They are paged in at once during play, from the page, then from the second copy, and stay in for the session | "The game was not saved. [lot] was not ready ([reason]). It is being loaded now. Your old save is unchanged. Please save again in a moment." |
| Lots are in | a second notice; the next save needs nothing from us for them | "[lot] is ready. You can save now." |
| Second save, lot cannot be read from either copy | refused a second time, with a choice | "[lot] cannot be read. Keep playing, or save under a new name without the latest changes to this lot?" |
| Player chooses the new name | everything else is saved. The lot comes from the last good save if that has it, else from the world file. The old save and both page files are kept and never pruned | names of the new save and of the kept old one |

- **Bound:** two refusals per lot and session. After that a save always goes ahead if the player chose the new name. Autosave never makes that choice: it
  skips and shows the notice once.
- **Nothing is deleted:** the old save, the page and its second copy all stay. The new save does lack the latest changes to that lot; that is said
  before the choice, not after it.
- The page-in after a refusal is during play. It is started by a refusal, not done by a save: the save has ended when it starts.
- Save and quit: a refused save must also stop the quit. `InWorldState.PromptedQuit` gets a bool from `SaveGame` [verified]; what it does with it
  was not read (docs/370 §225 F8). Read it before step 5.
- Taking a lot's record from the last good save uses the same walker and relocation as a page [inferred]; it is not proven before step 2.
- This replaces the endless refusal at `SAVE-OUT-ANSWER` (CloudedSaveGuard.cs) only with the switch on.

### 11.3 Callers of `PersistWriter.End`, and a replaced ScriptCore

Two callers in ScriptCore and SimIFace of EA 1.69 [verified, IL scan of both assemblies; other assemblies and the native side were not scanned]:

| Caller | Use | Our hook |
|---|---|---|
| `LoadSaveManager.EndSaveObjects(uint)` | the game save; the writer is made in `BeginSaveObjects(uint)` | adds our records |
| `CacheManager.Serialize` | writes one cached object with its own writer | must do nothing |

- **Safe with one condition** [inferred]: act only if the instance is the writer that `BeginSaveObjects` stored (`CloudedCarry.cs` already reads it) **and** a carry is
  open for this group. Otherwise call EA's body and return. Without this check cache files would get lot records.
- Our own byte test makes a third writer (CachedReflection.cs:88) [verified]; the same check covers it.
- Neither edition's method is virtual, so a body swap catches both callers. S3SS and S3PP were not checked for this method.

**NRaas ErrorTrap** brings its own ScriptCore (docs/370 §227), whose `End` was not compared with EA's.
- *Detect,* at start and before the first page-out: hash the IL of `End`, `BeginSaveObjects` and `EndSaveObjects` in the loaded assembly and compare with a list of
  known hashes. A test for the type `ExceptionTrap`, which EA's ScriptCore lacks [verified, docs/370 §227], only improves the log text. Whether the
  game's Mono gives the IL bytes to managed code is [inferred]; else the native side reads them.
- *Known hash:* the feature works. The list starts with EA's body; an ErrorTrap version is added only after an offline compare and the step 2 test on it.
- *Unknown hash:* the feature is off for the session **and no lot is paged out**, because a save could not supply it. Clouding gains nothing then,
  and nothing is lost. One log line and one notice: "Clouding is off: another mod replaces the game's save code."
- The hook never replaces a body it does not know.

### 11.4 Step 2: the stop-or-go test

Offline, on copies of real pages and a real save of each edition. No game run.
1. **Walk:** every byte of each page's script stream is covered.
2. **Relocate:** put the page's records into the script stream of the save, with new class, key, group, task-state and object numbers and the offset table.
3. **Read back** with an independent reader (not the walker's code). Compare each record with the page **by name**: object id, class name, resource key, and
   the object id behind each reference. Never compare number with number.
4. **Untouched part:** every record that was in the save before reads the same as before.
5. **Planted errors**, one per run. Each must fail and name the record:

| Planted error | Why this one |
|---|---|
| class number + 1, still in range | the stream stays readable, the object gets another class |
| key number + 1, still in range | wrong resource, no read error |
| reference to another object of the **same class** | the hardest: class and layout fit, only the id differs |
| offset-table entry of the neighbour record | right bytes, wrong object |
| one number left at its page value | the relocation missed a place |

**Go** only if all of these hold: every relocated record is equal by name, every planted error is caught, and at least 90% of the pages pass the walk. The 90% is our
own number. The other pages are lots that stay in, which is safe but saves nothing. **One wrong number that is not caught is a stop**, whatever the share.

### 11.5 Missing or out-of-date sidecar at load

The save holds no mark of ours, so the test compares from our side: the sidecar stores the size and content mark of the `.nhd` it belongs to (`ClFileMark`, docs/370 §233
does this for the defer list) and a CRC of itself. It is written after EA's save has succeeded.

| At load | Detected by | What we do | Player is told |
|---|---|---|---|
| Fits | mark and CRC equal | use the rows | nothing |
| Older, or of another save | mark differs | use no row on a lot that has objects. An empty lot is offered its page only if the row's generation is the newest known | notice below, only if a lot is empty |
| Missing or damaged | no file, or bad CRC. Today only the log line `born pages-missing` (clouded.cpp:2823, 2839) [verified] | use no row; page nothing out until the next good save has written a new sidecar | notice below, only if a lot is empty |
| Page file missing | the row names a file that is not there | the lot stays as the save has it; the row is kept | notice below |

- With this design a carried lot is whole in the save, so a lost sidecar costs nothing for it. The notice is for saves made before it, with empty lots.
- "Empty" = no objects in the save, but objects in the world file. A lot the player bulldozed looks the same, so the text says "may":
  "The clouding data for this save is missing or old. These lots may be empty: [lots]. Do not save over this file. Put the folder back or load an older save."
- Rows are never applied to a lot that has objects: that would double everything.
- Not readable from our side: a save opened on another PC without the folder. It is the "missing" case.

### 11.6 Not checked

- What `PromptedQuit` does after a refused save; who calls `SaveGameForWorldMove`; the notice text of a refused vacation.
- What the callers of `ReturnFromVacationWorld` do during a delay; page-in while Edit Town is open.
- ErrorTrap's own `End` body; S3SS and S3PP on this method; assemblies other than ScriptCore and SimIFace as callers of `End`; the native writer on EA 1.69.
- NRaas Traveler: see 11.1; how to hook its check was not designed.
- No entry was added to docs/51 for this revision.

### 11.7 Step 2: started, not finished (2026-12-26)

No relocation, reader or planted-error check exists yet. **No GO or STOP decision.** Findings from a read-only look at copies of 4964 local
pages and one save (`Baseline-BP`, edition not checked); state and next steps in `docs/handoff/save-no-page-in-step2-1226.md`.

- Walk with the existing `tools/save-objs.ts` parser: 4963 of 4964 pages parse, 2 bad records (both `external` Sim) of 75,925,273
  [verified]. This is record parsing only; class table and key table ends are checked by `openObjs`.
- Most page records are `Ts3Fixes.RcToken` externals (live objects). In one page: 12940 of 13155, with only 363 references in all
  records, so most tokens are seeds that nothing refers to [verified count; "seeds" inferred].
- The page holds a `ScriptCore.TaskStateCollection` record that `save-objs.ts` skips whole (`p = end`). 124 sampled pages have 71 different
  starts and lengths, 69 to 961 bytes seen [verified]. The save has its own collection record, so the page's task states probably need a
  merge; the format was not read. **Possible blocker for relocation** [inferred].
- None of the 124 sampled pages has a resource key in its script stream [verified], so the planted key error needs synthetic data.
- Object ids are in the lot record (`0x4D1A5589`), next to each object's script and stack index, not in the script stream [layout
  from `tools/harness/carry-diff.ts`]. A reader that names records by object id must relocate and read the lot record too.
- In the save, no parsed record refers to its `TaskStateCollection` (record 10891 of 302642) [verified].

### 11.8 `TaskStateCollection` format and merge (2026-12-26)

Read in `ScriptCore.dll` (Steam 1.67 copy) IL: `TaskStateCollection.Write` / `WriteTask` / `GetMethodId` (writer), `Read` / `ReadTask` / `TakeState` (reader).

- Payload header, five u32: version 257, task count, offset of the task offsets (20), method count, offset of the method table. All offsets count from the
  start of the payload, so moving the record needs no change to them [verified].
- One i32 per task: offset of its body, 0 = saving failed, -1 = the task was not asleep [verified].
- A task's number is its position (`AddTaskState` returns count - 1), and the reader takes it by that number (`TakeState`) [verified].
- Method table: {reference to a `MethodInfo` record, u32 IL checksum}. A frame names its method by position in this table [verified].
- The EA 1.69 copy gave a different IL dump for these 16 methods; the difference was not looked at, so this section holds for Steam 1.67 only.

Task body, in order [verified, `WriteTask` and `ReadTask` agree]. "cu" / "ci" = compressed unsigned / signed, high 7 bits first:

| Part | Encoding |
|---|---|
| sleep ticks | ci |
| yield callback | i32 reference |
| native yield object | ci, -1 = none; a number from `TaskControl_SaveNativeYieldObject` |
| yielded method | i32 reference |
| frame count | cu |
| per frame: method number, then IP, SP, VTSP, return value and argument offsets | 6 cu |
| per frame: `this` | typed field (code byte, then the value) |
| per frame: field count, fields | cu, typed fields |
| per frame: eval stack count, values | cu, typed fields |

**Is a merge needed?** Yes [verified]: `BeginLoadObjects` takes one collection with `GetObjectByType`, which returns the first record of that type. The tasks of a
second collection would never be read. This replaces the "probably" in 11.7.

**What a merge must change** (from the format, not tested):

| Number | Change |
|---|---|
| task number | page number + tasks already in the save's collection |
| task offsets, method table offset | recompute: the offset list grows by 4 bytes per task, and compressed numbers can change length; keep 0 and -1 |
| method number of each frame | + methods already in the table. Duplicate methods are harmless: `Read` fills only the list, by position [verified] |
| references (callback, yielded method, method table, typed fields) | same rule as every other record; a token must become the live object's record |
| class numbers inside typed fields | same rule as every other record |
| native yield number | **open**: it points into native data outside this record |
| task and method counts | sums |

Task numbers are also stored outside the collection: `ScriptObjectGroup.PreSave` puts them as boxed Int32 in `mStackIndices`, and `PostLoad` passes them to
`LoadObjectStack` [verified]. In the stream these look like any other Int32 record, so the relocation must reach them through the group [inferred]. The lot record
also has a stack index per object (11.7).

**Decision: UNKNOWN, leaning yes.** The managed part can be merged with numbers we can compute. The native yield number is not solved: which resource holds that data,
whether a page has it, and how it is numbered were not read. A task with -1 there does not have this problem.

Not checked: the format was **not** run against the page copies (0 records parsed); the native bodies of `TaskControl_SaveNativeYieldObject` and
`TaskControl_LoadNativeYieldObject`; the edition of `Baseline-BP`; whether a boxed `TaskFieldReference` (frame and field number) is always relative to its own task.

### 11.9 Task states parsed on real data (2026-12-26)

`node tools/save-objs.ts --tasks <folder>` (parser in `parseRecord`; bytes must be covered exactly, no gap or overlap). Offline, over local copies of
4964 lot pages and one save (`saveload-source.nhd`). The edition that wrote them is unknown.

| Set | Collections parsed exactly / failed | Tasks | Saving failed | Not asleep | Asleep | Asleep with a native yield number |
|---|---|---|---|---|---|---|
| pages | 4964 / 0 | 668063 | 0 | 668063 | 0 | 0 |
| save | 1 / 0 | 11282 | 0 | 11163 | 119 | 0 |

[verified, counted]

- No asleep task in these pages: their collections hold only -1 entries, so task bodies and frames were exercised by the one save only (119 bodies).
- No native yield number other than -1 appears, so the open point of 11.8 falls away **for these pages**. The two native bodies were not read.
- A page taken while a task sleeps is not excluded by this data [inferred]. The merge can leave such a lot in (refuse) if its number is not -1.

**Decision: go on to the relocation tool** (11.4) for the managed part. It must handle task bodies, checked on synthetic data and the save, and refuse a
native yield number other than -1.

Not checked: the other importers of `parseRecord` were not rerun with the new sites (`save-merge-real.ts`, `save-lot-records.ts`, `carry-records.ts`,
`harness/lot-check.ts`); EA 1.69 format; `mStackIndices` (I-1060-4).

### 11.10 Offline relocation: importers checked, page lot record read, tool not written (2026-12-26)

**Importers of `save-objs.ts` with the new `TaskStateCollection` sites** (self-checks and code read; `save-merge-real.ts`'s real run was not done, it needs
the test exe):
- `save-lot-records.ts`, `harness/lot-check.ts`: import `openObjs`, not `parseRecord`. `carry-records.ts`: same, loaded at run time; it has no self-check.
- `save-merge-real.ts`: a record that a task refers to now has a referrer that stays, so it is no longer counted as the lot's own, and classes used in task
  states count as kept. Both are more careful than before [verified in code]. No change needed.
- Found on the way: it wrote at `x.L.groupAt`, which `readLot` never returned, so two writes went to offset 0. `readLot` returns it now.

**Page lot records are not in the save layout** (4964 pages) [verified, counted]:
- Where the save form has u32 0, u32 0, a page record has u32 offset, u32 length of a trailing section starting `NOBJ`; offset + length = record length.
  `readLot`, `patchFields` and native `lotLayout` refuse such a record. That real in-game merges refuse for this reason is [inferred].
- 3279 pages: the section is the 28-byte empty one (`NOBJ`, version 257, count 0). With the two fields zeroed and the section cut off, all 3279 parse with
  `readLot`; every one has group -1, no `ScriptObjectGroup` record in the stream and no live native handle.
- 1685 pages: a longer section (132 to 9500 bytes and more). Not read. It may hold numbers [inferred], so a relocation must refuse these pages. That is 34% of
  the pages, so **the 90% bar of 11.4 is not reachable until `NOBJ` is read.**

No GO or STOP. The relocation tool and its self-check do not exist yet; design and next steps in `docs/handoff/save-no-page-in-step2-1226.md`.

### 11.11 Offline merge tool built (2026-12-26)

`tools/save-page-merge.ts <save.nhd> <page.pkg...> --out <dir>` (self-check `--self-check`, synthetic data). Writes `objs.bin` and `lot-<page>-<id>.bin`, not
a package; on any refusal it writes nothing. What it does: page records after the save's; one task collection (method entries listed once when the new
reference and the IL checksum match); class and key tables; `mTaskIndices` of page object groups (inline or boxed Int32) + the save's task count; lot record
script number, stack index, group; output reparsed with record, reference and task counts.

- The group field is `mTaskIndices` in the save's `ScriptObjectGroupData` (IL name `mStackIndices` in 11.8) [verified on the save; that they are task numbers
  is from 11.8]. Real pages passed have no group record, so that path ran on synthetic data only.
- The empty `NOBJ` section is `NOBJ`, then u32 257, 0, 28, 0, 28, 28 (183 sampled) [verified]. Any other section is refused.
- Pages screened one by one against a two-record synthetic save: 3279 of 4964 accepted; 1646 refused for a live native handle
  (`StateMachineClient`, numbers 0 and up in a 150-page sample) and 39 for a non-empty `NOBJ` [verified, counted]. The handle check runs first, so these
  two counts overlap. The 90% bar of 11.4 is not met.
- With the save `saveload-source.nhd` (134 lot records, 12505 object ids; an earlier count of 596 was wrong, unread lots were silently skipped) one
  merge of real data passed: of the 3279 accepted pages 2065 share an object id with the save and 900 with a page already taken (left out by a runner
  outside the repo, not by the tool), 314 were merged. Records 273106 + 4551159 (pages) gave 4823951 written, 1433911 references, 48721 tasks, 80
  methods, 138380191 bytes; the output reparsed, all consumed, counts match; 32 s [verified, counted].
- The earlier refusal "object id twice" (page lot 7787005353193071120) was a page that is another snapshot of a lot the save already holds: the save
  record of that lot has the same object id, and the runner had not read the save's ids, so it did not leave the page out [verified].
- Of the 314 lot records 21 took their group from the save; 293 lot ids are not in the save (group unknown). Whether the pages belong to this save is
  unknown (they come from several worlds), so this shows the format path, not a correct save. The output was not loaded by the game.
- Not done: the independent reader; entries in the save groups' own object, id and task lists for the arriving objects (not known whether needed); the key
  table resource `0x05ED1226`; anything inside `NOBJ`; EA 1.69; records that stand in for live objects (`RcToken`) are copied as they are.

### 11.12 Stand-in tokens stop the offline merge (2026-12-26)

A second reading of the tool found four faults. Fixed: numbers that do not move keep their bytes (class 83 is `80 53`; `53` reads negative); a second page for one lot is refused; a page for a lot the save still holds objects in is refused; a page holding a `Ts3Fixes.RcToken` record is refused. The "merge passed" in 11.11 predates this: its output held token records and is not a usable save.

Measured over the 4964 page copies [verified]: every page holds tokens of all eight kinds. So **0 pages can be merged**.

| kind | records | distinct targets | what would name the real record offline |
|---|---|---|---|
| object 1 | 60026080 | 2601306 | object id, through lot records of the save and the pages [inferred, not built] |
| description 4, household 5, sim 6, lot 7 | 1638753 | 51300 | the id field of the record [inferred, not built] |
| static 2, static key 3, static path 8 | 6075966 | 1225 (115 referenced) | nothing: a type, field and key of the running game |

For kinds 2, 3 and 8 the save has no record to point at: it holds no token, and none of the field names sampled (`kSchoolTuning`, `mPassengerSlots`, `kRoutingSlots`, `mDictionary`, `kBoobyTrapTuning`, `kTuning`) is among its 176 `PersistVariable` names [verified]. The other 1219 targets were not looked up [inferred to be the same].

What is missing: for each static target, the record bytes EA's writer would have produced for that object (with everything it references), written at page-out into the sidecar file. Only the running game can produce them. Then the tool would append one copy per target and merge and remap the rest by id. Whether the game accepts such a copy in place of its own shared one is unknown. Without that, the design of 11 cannot produce a save from files; the page has to be paged in before saving.

Also checked on real data [verified]: rebuilding the save alone gives a byte-identical stream. Lot ids repeat in the test input because one folder of page copies holds several pages per lot (168 pages, 8 lots, in the largest).

**Correction (2026-12-26).** The page-out adds a token for every live outside object and every static, used or not. Records refer to only 115 of the 1225 static targets [verified, counted over the 4964 pages]. So "0 pages can be merged" describes the tool as it is, not a limit of the design. The ceiling is 3279 of 4964 pages (66%): the rest hold a live native handle or a non-empty `NOBJ` section.

### 11.13 References from the rest of the save into a paged lot (2026-12-26)

One save and its 18 pages of the same game (Steam 1.67, 255084 records, all parsed). Counted: references from records outside a lot to an object of its page. A planted reference was found; the other rows did not change.

| holder | references | lots | when the lot is out |
|---|---|---|---|
| `Inventory.Owner`, reached from a book or toy that stays live (`BookItemComponent.InventoryParent` 188, `ItemComponent.InventoryParent` 4) | 26 | 13 | the page-out empties the old inventory and destroys its owner; the page lists the items by object token. The merge must set `InventoryParent` of each item to the page's inventory [inferred, not built] |
| `Sim.ReservedVehicle` and `InventoryItem.mObject`, a car on lot 6c11001cbe301160 | 2 | 1 | no object id beside the reference; no way to restore it was found |

- 5 lots have no such reference, 12 only the inventory kind, 1 also the car. So this does not stop the design for most lots.
- Limits: this save was written with all 18 lots in. What EA writes for an `InventoryParent` whose container is destroyed was not measured: `GetObjectIndex` gives 0 only for a class that is not persistable or an object whose group is not saved, so a destroyed `GameObject` is likely written as a full dead record [inferred]. The merge would have to drop or redirect it.
- The page-out walk refuses most other holders beforehand, so these 18 lots are a selected set. It does not enter `Sim` fields.
- `Career.mCareerLoc` is written as null, with the id kept in `mCareerLocOwnerGuid` (`CiRelease`); no lot here has such a reference.
- Objects are also named by id in other resources of the save (2563 places outside lot records, mostly type `046A7235`). An id survives; what those resources need when the lot is out was not checked.
- Parser fix: the record that did not parse was one `TaskStateCollection`, counted twice. A `System.IntPtr` in a task frame has no value bytes. Its 86 sleeping tasks now parse, and none refers to an object of the 18 lots.

### 11.14 Merge tool, step 2: tokens, kept items, outside references (2026-12-26)

`tools/save-page-merge.ts` now drops tokens nothing refers to, remaps object and lot tokens by id (exactly one match), points `InventoryParent` of each kept item at
the page's inventory, and refuses a lot whose object something live still refers to. Statics stay refused, named in the message. Every branch has a self-check on
synthetic data.

No save written with a lot out exists. The count used a **model** made from the save of 11.13, one lot out at a time: lot record and object group emptied, records
only they reached removed, whatever else still refers to a page object left as a dead record. What EA really writes is not known.

| result, 18 pages [measured on the model] | pages |
|---|---|
| merged | 0 |
| refused only because of statics (merges when each reference to a static is set to null) | 6 |
| refused for another reason too: live native handle | 6 |
| refused for another reason too: a live `WelcomeWagonSituation+Prepare.mFrontDoor` names a dead door | 6 |

- The six door refusals are probably false [inferred]: the door records are in no lot record in the original save either, so they are not known page objects.
  A dead object is matched to a page by class only, because the record holds no object id.
- The car of lot 6c11001cbe301160 was not reached: a live native handle refuses that page first. The rule has only its synthetic control.
- With all 18 lots out at once and one page merged, more pages are refused: shelves of the other lots have the same class.
- Independent reader on the 278-object lot 6c11001fe4606bd0 with its statics cut: STOP for two causes. 48 save records changed: all 48 differ only in
  `InventoryParent`, now a page inventory (checked with the tool's own parser). 23 `Ts3Fixes.*` classes: they were already in the save, the output adds none.
- Planted faults on that output: 3 of 5 caught (item token, page inventory owner, lot group). **Missed: a wrong `InventoryParent` and another wrong reference in the
  same item record.** The reader reports those records as changed in the clean run already. It needs its own rule for this field before any GO.

Reader rule added (2026-12-26, `feature/save-reader-1226` e147df2a9, `parentMoved`):

- A changed save record passes only if the one difference is `InventoryParent` and it now names an appended `Sims3.Gameplay.Inventory` whose
  `mItems` leads (dictionary, stack, list, array) to an `InventoryItem` with `mObject` = the record's own `mScriptObject`. The reader uses its own parser.
- Same lot, statics cut [measured]: the 48 changed records all pass. Planted faults: 5 of 5 caught, plus one extra (`InventoryParent` to another page inventory).
  The reader self-check has 4 made-up cases for the rule.
- Clean control: still STOP, for one cause only, `own class` 23. The rule for it was not changed.
- The 23 `Ts3Fixes` class entries: not a merge fault [measured] (0 added, 0 uses in appended records). They are real in the input save [measured]: 23 uses
  in save records (hook classes; `SpotCtx` has none, `RheEnterHook` has two entries). The model was made from a save that evidently had our script fix
  loaded [inferred]. That is mod data in a save, to be looked at apart from the merge. 424 merged records the parser cannot read were not scanned.
- Later, same day: own classes already in the input save (same record and item) are now a NOTE, not STOP (reader 0021303e9; docs/1016, docs/576). Rerun
  [measured]: clean control GO (48 moved records, 23 uses noted, 424 unreadable records name-searched); 5 of 5 and 3 extra planted faults caught.

### 11.15 A real save with a lot out, for the merge tool (2026-12-26, built, not run)

Test-only op `saveguard-nopagein` (`CloudedSaveGuard.cs`; default off, no ini key, cleared by `saveguard-on`). While on, the normal game save (never a trip, town move, hold or background save) skips the barrier's page-ins (deferred, re-cloud, complete mode), the retry and the out-lot refusal (refused all the same: a household or unknown-scope lot out, a lot half loaded or without scripts, guard off; short-lot and urn refusals and the full copy stay), and logs
`save-nopagein: TEST SAMPLE, ... out=N`. The urn refusal and the save manifest stay.
The pass that settles the lots before a save over an existing name (`SgCopyFirst`, added after the first run of this test) is skipped too, for a
`Repro-*` name only. Before that it paged every lot in first and the sample came out complete (`out=0`) [verified: Steam run 2026-12-31].

**Warning:** the written save lacks the contents of the lots that are out. It is a sample only: never load it for play, never copy it
to a player's Saves.

Queue `save-nopagein-sample-1226.json` (repro `clouded-save-nopagein-sample-sv`): new Sunset Valley game (no player save), writes
`Repro-MergeSample-Full-1226` (all in), re-clouds House Plan B, fails unless `RcIsOut` is true, turns the op on, writes
`Repro-MergeSample-NoPageIn-DO-NOT-PLAY`, requires `out=[1-9]` in the log and `save_lot lost=yes` in the file, does not reload it. The job fails
before it starts if the sample name is already in Saves; at its end `keep_save` copies the sample to
`probe-out/workday-repro-1213/<stamp>-Repro-MergeSample-NoPageIn-DO-NOT-PLAY/` and `delete_scratch` removes it from Saves (a job
that fails after the sample was written leaves it in Saves). A rerun overwrites `Repro-MergeSample-Full-1226`. Static review: [inferred] EA's write leaves a fully re-clouded lot's objects out (measured only for a lot
mid-drop, control `clouded-save-during-pageout-sv-off`); the queue fails if it does not. Pre-mortem: the op is one-shot (cleared when the
save it was armed for ends, also refused or failed, and at world quit), so a later save pages in again (no reload is done); the new save's sidecar has no re-cloud keep rows.

**Rule-review 2 and builds (2026-12-26, latest).** The sample is written only when the save name (`info.ID`) starts `Repro-`; any other or unreadable name is refused (`SgSampleWrite`). [verified] EA 1.69 IL, `OptionsModel.SaveGameSynchronous`: the name (current save's `ID`, or `mSaveName`) goes into `CreateLoadSaveFileInfo`, that object is passed to `LoadSaveManager.SaveGame` (the hooked method) and after r=0 its `ID` is read back as the saved file's name; no other managed caller. [inferred] that the native side writes the file under exactly that `ID`. Both queues pin `ts3fixes.package.save-no-page-in-1226d-ea169` and `ts3native.asi.save-no-page-in-1226-ea169` (both from 6629c8cfa). Not run in game.

### 11.16 First real page merged; why 11.12 found none (2026-12-31)

**State of section 7** [verified, searched `mods/` and `native/` on this branch]: steps 1-9 are not built. There is no `CloudedCarryPage.cs`,
`CloudedTripPrepare.cs` or any of the four switches; `CloudedCarry.cs` and `clouded-carry.inl` are the older carry-save of docs/1001. Step 2's "walker,
relocation" exists only as the TypeScript tool. `native/savemerge` (docs/1005 §8) and the page scan `CloudedSaveMergeMeasure.cs` exist; no game hook calls
the merger. 11.14 reported 0 of 18 pages merged, on a model of a save with a lot out: 6 refused for statics only, 12 for statics and a second cause.

**Cause of "0 mergeable".** Every page names statics, and the tool refused them on the premise that the save holds nothing to point at. That premise was
wrong [verified on the 2026-12-27 sample]: EA's writer stores the object a static names as an ordinary record, shared by every live holder
(`ScratchableRepairable.mTuning`: one record, 2312 users in the save with the lot out). It holds no token and no static name, which is why 11.12 found
nothing by name. The tool's check was too strict; it is not a format limit, and the page writer has nothing to add while such a holder is live.

**Fix** (`staticResolver`): from the page's owner of the declaring type, note the field path to the reference, walk the same path from the save's
records of the owner's class, and accept only one distinct target. Refused otherwise. Kind 2 only; kinds 3 and 8 are refused as before.

**Result** [measured]: sample save `Repro-MergeSample-NoPageIn-DO-NOT-PLAY` and its page `6c11001cbf267060` (82 objects, scratch copies): merged, 7
statics answered, 0 live native handles, output reparsed, all consumed, counts match; 228600 save + 15278 page records gave 229577. The same lookup on the
full save (all lots in) picks records of the same size that differ only in class and reference numbers for the 7 statics [measured].

**Not shown.** The game has not loaded the output. The independent reader (11.14) was not run on it. NOBJ, the save groups' own lists and resource
`0x05ED1226` are not relocated, and the tool writes `objs.bin` and the lot record, not a save package. That a path's single target is the right one is
[inferred] (docs/51). It needs a live owner of the same class in the save; a subclass is recognised by its name prefix only. How many lots pass is not
known: one page, one lot. The 11.12 ceiling of 66% (live native handle, non-empty `NOBJ`) still stands. docs/1005 §10.5 treats any referenced static as a
blocker; that rule rests on the same premise and should be revisited [inferred].

### 11.17 Second real sample, seven pages (Steam 1.67, 2026-12-31)

Queue `save-nopagein-sample-1226`, Steam copy, this branch plus the cancelled-newspaper repair: written with `out=7`, `save_lot lost=yes objects=0 of 83`.
The seven page files of that game against the sample, one at a time [measured]: **0 of 7 merged**, all refused, nothing written.

| Pages | Refusal | Meaning |
|---|---|---|
| 5 (2 objects each) | `lot ... has 0 records in the save, 1 expected` | with its objects out, nothing in the save names the `Lot`, so the save has no record of it to point at; the full save has one |
| `6c11001cbf267060` | `record 13596 holds a live native handle 0` | the known limit of 11.12; the 2026-12-27 page of the same lot had none |
| `6c1100205aee57e0` | static `FireStationAlarm.kMaintenanceTuning`: 0 candidate records | its only holder went out with the lot |

A merge at save time would have to add the missing `Lot` record. Not built.

## 12. Remaining steps to a live version (2026-12-31)

| # | Step | Agent h | Game runs | One-way risk for saves |
|---|---|---|---|---|
| 1 | Write a whole package (merged script stream, lot record, other resources as they are); run the independent reader on this sample | 2-3 | 0 | none, copies |
| 2 | Load the merged sample as a `Repro-` save and compare with the full save. **Stop or go** | 1 | 2 | none, test save |
| 3 | More samples (several lots, a house with kept items, a vehicle, a second world); count the lots that pass | 1 | 3-4 | none |
| 4 | At page-out, record whether the page can merge (handle, NOBJ, statics); add to the page only what step 3 shows missing | 1.5-2 | 2 | page format: old pages must still page in |
| 5 | Live: merger on a worker or separate process, write to a temporary file, full copy, swap; page in any lot it refuses | 3-4 | 14 (docs/1005 §10.10) | **yes**: a wrong merge loses lot contents without an error |
| 6 | Reload of a merged save: drop the re-cloud keep rows and the page of each merged lot, only after the save is known good | 1-1.5 | 2 | **yes**: double contents, or the only copy deleted |
| 7 | Going home from a trip, town move, Edit Town (11.1) | 1-1.5 | 4 | **yes**, same as 5 |

No smaller step removes a page-in today: every variant has to write into the save, so it needs steps 1, 2, 5 and 6. The smallest release is those four
with page-in as the fallback for every lot the merger refuses; step 3 says how many lots that leaves out.

### 12.1 The merged lot's routing cache (2026-12-31; NOT RUN)

The merged save keeps the empty lot's cached routing resource `046A7235`. `save-page-merge.ts --package <nhd> --no-routing` leaves it out for the merged lots only; the reader takes the same option and accepts only that. The small resource `07CD07EC` (two portal ids) stays as the save has it: zeros, while `full.nhd` has the real ids [measured], so the page writer must keep this resource. Real sample: reader GO [measured]. Queue `save-no-page-in-load-1231-ea`: order B, C, A; its note says how to read the results.

Pre-mortem: the routing built at load differs from the cached one (route check may report it); cached and uncached lots mixed misbehave; loading is slower (load times are in the job logs); EA 1.69 differs from the 1.67 static result.

Static review (2026-12-31): the audits and static checks named in `docs/handoff/save-no-page-in-merge-1231.md`, `-package-1231.md` and `-load-1231.md`, plus the 1.67 routing-cache reading (ledger §1060). The `--no-routing` code itself has self-checks and the independent reader, no separate review.
