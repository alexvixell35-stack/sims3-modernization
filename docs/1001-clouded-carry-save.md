# 1001. Clouded carry-save, LAZY (docs/418 §9-10 build)

Status: PARTIAL (pure writer pieces built and selftested; the 0xAB4A06 thunk and the managed re-emit are NOT built, so every deferred lot still pages in at a save). NOT RUN. On `feature/clouded-carry-save-1211` (off dev `feature/far-clouding-1208z-1211`, with `feature/clouded-deferred-catchup-1211`
merged in at 35fc5683e). Rodney's decision 2026-12-11: LAZY carry (docs/418 §10.3).

## 1. Goal

At a normal save a clouded lot is not paged in. Its records go into the save unchanged through EA's writer, only the per-save
index fields patched. Catch-up waits for the next page-in after a load, from the lot's own T0 and EA's saved alarm times.

## 2. Scope (v1)

| Lot kind | At a save today | With CarrySave |
|---|---|---|
| Save-load deferred (F, `CL_SLDEF`) | always paged in by the barrier (`CslPageInDeferred`) | **carried** from the held .nhd copy (`lw\clouded\saveload-source.nhd`, docs/370 §10.3) |
| Born (world file) | stays out as a manifest row | unchanged (no managed objects to re-emit: `AddObject` needs the held object) |
| Re-clouded, unchanged | stays out as a keep row | unchanged |
| Re-clouded, changed | paged in (D3) | unchanged (objects disposed at page-out, no managed objects) |
| Household home, selected Sim's lot, unknown scope | never clouded | never carried (`CarryExempt` checked again) |

Born and re-clouded lots have no managed objects while out, so `PersistWriter.AddObject` cannot give them fresh indexes
[verified: docs/418 §9.4 needs the held object]. Carrying them needs a byte-level re-emit of their script blobs; out of v1.

## 3. Design

1. **Cache.** The F lot's lot resource inside the held .nhd copy: 0 bytes of address space (a ts3native file, never the save).
   Size per lot is logged at the carry (`clouded: carry lot=... bytes=...`, counter 6288 KB).
2. **Writer hook** (docs/418 §9 item 3): at the per-lot write (lot vtable +0x28 in `0xAB49C0`) for a carried lot, the cached
   record is written with the group index and each object's script and stack index patched (`ClCarryPatch`, clouded-carry.inl,
   all-or-nothing). New indexes: ts3fixes `PersistWriter.AddObject` for each held object in the writer session (map old -> new).
3. **Ids.** The F lot's held ids stay reserved: docs/418 §9.1 fill, lane `bugfix/clouded-saveload-reserve-ids-1211` (merge when it
   lands; it covers every F lot, and carried lots stay F).
4. **LAZY catch-up.** The carried lot is saved stale with its alarms at their saved absolute times (the barrier puts parked alarms
   back raw before the write, `CslAlarmBackRaw`). Its next defer row carries its T0 (8th column, `ClCarryStage`, op 5); the next
   load parks its alarms as the deferred-catchup lane does and its page-in replays from that T0, not the new save clock
   (`CloudedCarryCore.LotT0`). T0 = the clock its state froze at: the save clock of the load that first deferred it, kept through
   every carry (it never went live), so N sim days out give N steps.
5. **Fallback.** No cache, a bad patch table, a held task stack, a live object on the lot (touched), a travel save, household or
   unknown scope: the lot pages in in the barrier's settle as today; retried each pass (`kRetries` 2), then refuse
   (`CloudedCarryCore.Refuse`; the refusal itself is `CloudedCore.SaveRefuse` of feature/far-sim-takeover-1211, wired at merge).
6. **Household.** F lots are never household (`DeferListable`); the carry checks again (`CarryExempt`).
7. **Switch.** `[Clouded] CarrySave=1` (ts3native.ini) and `kCloudedCarrySave` (ts3fixes, shortcut `cloudedcarrysave`), ON with
   clouding all ON; the off arm for A/B is `cloudedcarrysave` off.

## 4. Pure parts and tests

- native `ClCarryPatch` / `ClCarryRowT0` / defer row t0 column: `TestClCarry` (clouded-carry-test.h).
- managed `CloudedCarryCore`: tools/selftest/cloudedcarry.

## 5. Pre-mortem

- Patch table wrong (offset off by a field): EA reads an object with a wrong script index; a mod-off load binds the wrong logic.
  Mitigation: the table is checked whole (stack index must be -1, every old index must map), byte-diff gate in queue (a).
- A live object placed on the lot while it is F (spawner, Sim drop): carried bytes would drop it. Mitigation: touched = any live
  object on the lot, then page in.
- T0 lost (mod-off save in between): the row has no t0, T0 = the load's save clock: fewer steps (plausible), never more.

- Script chain found in the wrong place (a component body that looks like one): two chains refuse; a lone false chain when the
  real one is absent cannot happen (every object must have one, I-827-2), census in queue (a) counts -4 refusals.
- Key-table handles differ after replay (I-827-1): a carried object points at the wrong resource. Mitigation: byte-diff of the
  0x05ED1226 resource in the round trip job.
- v2 raw appends tempting as a shortcut: refused, records carry per-save indexes (V-827-8).
- A failure after the pick (emit, patch or key replay): the live lot is empty, EA's own write would drop its objects. The thunk
  sets ctx+0x14 = 0: EA aborts the whole save, keeps the previous save and leaves `<name>.sims3.bad` (I-827-5, verified to
  0xAB1375); the player sees a save error. Other lots are still written before the abort (full save time). Proof: queue (e).
- The held group's `ObjectGroupSaving` event is fired by reflection in `CarryEmit`: a listener that touches world state could
  misbehave on a held group. Watch: queue (a)/(b) script errors 0.
- 0xB125533A (lot+0x2D0 data) is written by 0xC6DA40 from the live lot before our call (V-827-1): the round-trip diff of
  queue (a) must cover it.
- Key-table bucket order (I-827-4): byte-equal only with the same local=1 inserts; the replay redoes them. Round-trip diff.
- Untested code live: closed by `[Clouded] CarrySaveArmed` (default 0 everywhere): without it no thunk and op 0 answers 0.

Added 2026-12-11 (seventh / eighth agent):
- Save-complete (`kCloudedSaveComplete`, ON) pages every out lot in at every save and would cancel the carry: fixed in §9, the
  five queues forbid `clouded carry: carried lot paged in`.
- A lot that pages in after the pick by any path must not be written from its old record: `SbPagedNote` drops the managed mark and
  native `ClCarryWrite` honours a mark only while the lot is still in the out set.
- Round trip after a carry save: the carried lots stay out, so "pending 0" can only hold after a save without carry (b2).

Added 2026-12-12 (save retry, real records):
- A failed save is redone once (`SbRun`, `CloudedCarryCore.Redo` / `RedoWrite`): the whole barrier runs again with carry off and every lot
  paged in. It is redone only when native saw neither EA's backup nor its copy step (12-22: past them the old save is not whole, the
  copy step deletes before it copies). Still a lot out, or the second write fails: EA's own "save failed, error code 12" dialog; before the backup step the old save stays (EA replaces
  it after a full success, V-827-11). A failed carried write sets `g_clCarryBroken`, so no later save carries either.
  Since §10 (2026-12-22): redone only when native says OUR carry write broke (Carry op 18), never on EA's own failure.
  Test-only `CarryFailTest=1` (first write fails, the retry must succeed) and `=2` (both fail, old save byte-identical, `.bad` present); both
  default 0 and absent from every ini. Proof: queue (e) and repro `clouded-carrysave-e2-bp`. Not run yet.
- The emitter is `CarryEmit15`: an older ts3fixes answers 0 from op 6 and every lot pages in. Op 2 refuses an unprepared lot (-3);
  `ClCarryWritePlan` never carries an unprepared lot. Native mutants for all four are recorded (real native builds, selftest kills each).
- Real lot records (V-827-12): layout read for 403 of 467, 2418 damaged records refused, 0 findings.
- OPEN: 64 of the 467 lots are "nothing scripted" (-6) and are not carried: they page in at the save (safe, slower). Such a lot is not known
  to be empty (objects without a script, its group index must still be re-emitted), so skipping it could drop content. Fix: carry it
  (`ClCarryBuild` returns 0 with n = 0, `CloudedCarryCore.Record` accepts 0 objects when the group is held, carry-diff port, carry-records
  expectation, mutants). First count objects and group >= 0 in those 64 records. Not done.

## 6. Static review

Save-complete skip (2026-12-11, read against docs/1005 §1): `CslPageInDeferred` (the pick) runs before `ScPageInAll` in every pass of
`SbPass`; the skip reads the same `sCarry` the pick fills; a lot carry refused is not in `sCarry`, so it pages in as before.
`g_clSet` loses a row only when the native page-in took (`rc == 0 || now != 0`), so the thunk's set check matches the live state.
Household, selected and unknown scope are untouched: `CarryExempt` still decides the pick, the skip only follows it.

Diff vs this doc (2026-12-11, writer built): `ClCarryWrite` matches §7 and docs/51 §827: `__fastcall(lot, edx, ctx, keytab, ioset)`
cleans 3 stack args (`ret 0xC`, EA pushes ecx, edx, edi = ioset, keytab, ctx); key replay order {instLo, instHi, type, group}
from the table's {type, group, instLo, instHi} (V-827-6); 0x4DDAB0's result taken from al (`(u8)`) and ANDed into ctx+0x14;
handles checked == index (I-827-4). Post-pick failure = EA's write + ctx+0x14 = 0 (plan 2, `TestClCarryFail`), verified abort
(I-827-5). Arm gate: `[Clouded] CarrySaveArmed=1` (default 0 in every ini; queues set it) installs the thunk and lets op 0 answer
1; `CarryFailTest=1` (test only) fails every emit after the pick. Exemption: `CarryExempt` uses `IsPlayerSim` (a save change: `HouseholdToo` never lifts it), `CldHeld` (household-owned objects), properties the household bought, household
home and unknown scope fail closed. Counters: 6285 carried, 6286 fallback page-in, 6287 refuse, 6288 carried KB (op 9).
SaveRefuse (far-sim-takeover) not merged: it refuses before the write only (V-827-9); the in-loop abort is ctx+0x14.

## 7. Writer (v1): what is built, what is left

RE: docs/51 §827 (V-827-1..8). Built (pure, `clouded-carry.inl`, `TestClCarry` / `TestClCarryBuild`):
- `ClCarryRes`: a lot resource from the held .nhd copy (DBPF index walk `ClDbpf` with location, plain or RefPack via `RefpackRef`).
- `ClCarryBuild`: patch table without a full component walk (the record has no per-component sizes, V-827-5): object section found
  at its first held object id + u32 0xA with the count field equal to the held count; group index 12 bytes before it; per object
  exactly one script chain (u32 6, u32 len, bytes, u8, script idx, stack idx) or the lot is refused (page-in).
- `ClCarryKeys`: the lot's 0x05ED1226 key-table resource parsed into handle order, for the replay into arg2 via `0x7D6E40`.
- `ClCarryPatch`: all-or-nothing index patch (unchanged).

Built 2026-12-11 (writer): `ClCarryPrepare` (op 0, before the pick: record, ids, patch table, keys from the held .nhd),
ops 6-9, `ClCarryWrite` thunk (managed `CarryEmit` via mono_runtime_invoke 0xEA1090 -> patch -> key replay -> 0x7D8290 /
0x4DDAB0 / 0x7D7840), `ClCarryInstall`. Live only with `[Clouded] CarrySaveArmed=1` (default 0 in every ini until queues (a)-(e)
PASS; then ON per Rodney 2026-12-11). Queues: (a) round trip + census, (b) mod-off load, (c) 3-day catch-up, (d) fallback
(touched lot, travel save), (e) forced post-pick failure (`CarryFailTest=1`): previous .sims3 byte-identical, `.bad` left.
Gates added 2026-12-11 (fifth agent): (a) `carry_diff` after the carry save (tools/harness/carry-diff.ts, selftest + 7/7 mutants):
for every `OK   clouded: carry write` lot the new save's 0x4D1A5589 record equals the page-out cache (`saveload-source.nhd`) except
the group index and each script index (found as ClCarryIds / ClCarryBuild find them, ported), and 0x05ED1226 / 0xB125533A are
byte-equal; 0 carried lots = error (hollow). (d) touched lot: `carry-touch` places a stereo on one held, not exempt lot
(household / unknown scope refused via `CarryExempt`), save d1 must page it in (`why=touched`, logRequire), reload,
`carry-touchcheck` finds the stereo within 0.25 m (`CloudedCarryCore.Near`, 3 new mutants killed). Statics across the reload
as catchuppick [verified: clouded-alarmcarry repros].
Read-backs added 2026-12-11 (sixth agent): counters 6285-6288 through the ts3agent `patches` answer (`cloudedcarry_carried`,
`_fallback`, `_refused`, `_kb`; ts3agent .clouded-carry-save-1211b) as mustMatch steps: (a)/(b1)/(c) carried >= 1 and refused 0
after the carry save, (b2) carried 0 with the mod off, (c) refused 0 after the catch-up save, (d) fallback >= 1 and refused 0.
(c) T0 read-back: test-only op `carry-t0` (ts3fixes .clouded-carry-save-1211c) lists the deferred lots with a carried defer row,
rows whose t0 lies after this load's save clock (`CloudedCarryCore.RowT0Bad`, 2 mutants killed) and the fewest whole catch-up days
owed (`CloudedCarryCore.Days`); checked after the reload (rows >= 1, bad 0) and after the six clock jumps (mindays >= 2: six
jumps give 70-76 h depending on the start hour).

Record layout, offline (2026-12-12): `tools/carry-records.ts` runs the native reader, the `carry_diff` port and an independent reader over real
records: 467 lots, 0 differences, 403 accepted, byte-equal round trip (numbers: `docs/handoff/carry-layout-1212.md` C). Static review: the
port follows `ClCarryBuild` check by check; `carry_diff` now also fails a save whose stack numbers are not all one entry.

## 8. v2 design: carry born and re-clouded lots (cached script blobs)

Idea (main 2026-12-11): cache each object's serialized script blob at page-out (what `0x94F280` / `PersistWriter` wrote) and at
save append those raw blobs to the shared script stream (OBJS) with fresh indexes, bypassing `AddObject`.

Static verdict [verified, V-827-8]: **raw appends are not safe.** `PersistWriter.End` (ScriptCore) writes the header (1280, "OBJS",
class count, record count, three offsets), the records, a u32 offset per record, the class table and the resource-key table; no
checksum. Every record carries per-save numbers: object references (global indexes by visit order), class references (compressed
ints into the per-save `PersistedClassDB`), resource-key indexes (`mResKeyToIndexTable`), group and task-state indexes.

Needed for v2:
1. A record walker in the `PersistReader` grammar (ts3fixes or native), plus the old save's class table, key table and
   index -> object map, kept with each cached blob.
2. Relocation at save: classes via `GetPersistedClassRef`, keys via `GetResourceKeyIndex`, object references to live objects by id
   (references to other cached objects through the same old -> new map), group / task-state indexes.
3. An offset-table entry per appended record, written inside `PersistWriter.End` (a ScriptCore hook or MonoPatcher-style patch).
4. Per-lot native record (as v1) plus its key-table resource cached at page-out.
5. References from live objects to a cached object (and back) checked: a live record must not point at an index we have not
   appended yet.

Effort: a re-serializer, not an append. ~2-3 agent days of build (walker ~1 day, relocation + End hook ~1 day, tests ~0.5 day) plus
~4-6 live jobs (round trip byte-diff, mod-off load, 3-day catch-up, census) and 1-2 clean nights. Cheaper alternative checked statically
(V-827-10): NOT feasible (no single-record `PersistReader` read, shared refs null on a dry read, `Sim.PersistGroup` without proxy).
Original idea, for the record: for born / re-clouded lots, rebuild held managed objects from the cached blob with `PersistReader` at save (a read-only dry load,
no world objects) and feed them to `AddObject` as in v1: reuses EA's own serializer for relocation; needs a proof that a
dry-deserialized object can be written without a proxy (static check of `PersistWriter.AddObject` paths).

## 9. Save-complete and the save numbers (2026-12-11, built, NOT RUN)

- Fix (docs/1005 §1): `ScPageInAll` skips a lot carry took for this save. Selftest savecomplete: 4/4 carry-skip mutants killed;
  native `TestClCarryFail`: a marked lot that paged in since gets EA's own write and the save is not failed.
- Report-only numbers, two log lines, shown in the verdict of a job with `memAtLoad: true`:
  `save-report: kind=<save|travel save> carried= pagedin= sims=A>B r= <lot:why/carry reason>` (ts3fixes) and
  `save: memory peak: free before > worst > after ...` (ts3native `[UserDiag] SaveMemPeakMs`, default 0; the queues set 250).
  `pagedin` still counts born and re-clouded lots: v1 carries only save-load deferred ones.
- Queues: (a) also overwrites a1 back to back and runs a second world (Sunset Valley); its round trip counts the carried lots as
  pending. (b) also loads the carry save with neither ts3native nor ts3fixes (b3). (d) no longer forbids a carry write at d1 (the
  untouched lots are carried there); it forbids a carry at the travel save.
- Still not covered: memory comparison by number (b1 against b2 is report only).

## 10. Redo only after our own carry write broke (2026-12-22, lane U3, not built, NOT RUN)

Branch `duet/carry-redo-1222` off `merge/clouding-fold-1221` 6fe0d3031. C# [not compiled against the game]; native [not compiled]
(no MSVC here). Finding: Alienware review of 2026-12-22, item b (code reading, verified by them; re-read here [verified in source]).

**Finding.** `SbRunTwice` redid a failed save whenever lots were carried (`Redo(travel, carried, r)` = any nonzero result). EA's own
failure after its write, its copy of the working file over the old save among them, returns the same codes as our carry failure. When
the partial save already has its `.nhd`, the second run replaces `.backup` with it; if that copy fails again, both are lost.

**Rule now** (`CloudedCarryCore.Redo(travel, carried, r, broke)` / `RedoAllowed(carried, nativeCarryBroken, nativeKnown)`): redo only
when the save is not a travel save, failed (r != 0), carried at least one lot, and native answers 1 ("our carry write broke"). Native 0
(EA's own failure), -1 (older native, carry off guard, not live) or a throw: no redo. The save fails as EA reports it: EA's error
dialog, the old save and `.backup` stay. That case is counted (`RedoRefused`) and logged once per save:
`clouded carry: save failed r=<r> carried=<n> native=<ea|unknown>, not written again (...) refused-redos=<session count>`.
The redo line itself now also says `native=carry`.

**Native** (`clouded-carry.inl` `ClCarryImpl`): op 18 answers `g_clCarryBroken ? 1 : 0`, before the CarrySave-on guard (as ops 10,
12-17), so it answers with carry off too. `g_clCarryBroken` [verified in source]: set only in `ClCarryWrite`, when the key replay
gives other handles or faults (`keysOk` false) and when a marked lot's emit or patch failed (plan 2: EA wrote the live, empty lot);
never cleared in the process outside the native self-test; `ClCarryPrepare` (op 0) refuses while it is set, so a save that carried a
lot started with it 0, and a 1 read at that save's end means it broke in that save. Managed reads it in `SbRunOnce`'s finally right
after `carried = sCarry.Count` and before `CarryReset` (op 3), so a later per-save clear at op 3 would not hide it.

**Versioning.** No `CL_IC_VERSION` bump: new Carry ops are added without one (ops 12-17, savewrite.cpp), and the unknown-op answer is
the version check. Every older native answers -1 for op 18 (the switch's default and the off guard), `CloudedIc.Carry` answers -1
when not live, `CarryBroke` answers -1 below `CloudedCarryCore.kIcVersion` (15, carry itself needs it) and on a throw. Managed takes
only 0 and 1 as known (`BrokeKnown`): an older native never redoes (fail safe). The ts3native version string is left to the builder.

**Counter.** Name only, `carryRedoRefused` (`CloudedCarryCore.kSlotRedoRefused` = -1 placeholder, `SlotReal` false: never written).
The laptops pick the slot (docs/registry.md); until then the session count is on the line.

**Unchanged.** Carry stays off by default (`[Clouded] CarrySave`, `CarrySaveArmed` 0, `kCloudedCarrySave`). Household, selected and
unknown-scope lots are never carried (`CarryExempt`, untouched). Nothing of ours in the save. No hook class or method removed or
renamed; `SbRunOnce(travel, kind, write, out carried)` stays as an overload for `CloudedTravelHold`.

**Tests.** `tools/selftest/cloudedcarry`: 25 new cases (`Redo` with native 1 / 0 / -1 / 2, `RedoAllowed`, `BrokeKnown`, `RedoRefused`,
`SlotReal`, the line); on the old rule (`RedoAllowed` = `carried > 0`) 7 of them FAIL, against the base core the test does not compile
(`Redo` takes 4 arguments). Run.ts masks the core's `// mutant:` lines before its own mutants (as run-mutants.ts; the markers had been
reverted on 12-16 because run.ts replaced the first match); 45/45 list mutants and the source pins (refusal before redo, answer read
before `CarryReset`, `CarryBroke` fail-safe, counter only on a real slot) killed. Native: `TestClCarryFail` asserts op 18 = 1 after
the failed carried write and 0 after the reset; two native mutants recorded as markers (op 18 always 1 / always 0) [not run: MSVC].

**Pre-mortem.**
- Our carry write failed but the flag was not set: the record's raw write returning failure (`CL_RB(ctx + 0x14) &= ok`) does not set
  `g_clCarryBroken`. Such a save is now not redone (EA's error, old save kept), and the next save may carry again. Safe direction (no
  `.backup` risk). Answered by the Alienware (2026-12-22): that path is EA's own failure, not ours; it keeps the flag at 0 and gets its
  own log line (§10.1).
- Our write broke and the redo's own copy then fails: `.backup` can still be replaced by the partial save in that one case. Accepted
  by the finding's fix (the window is now only our own break); the CarryFailTest=2 queue (e) proves the old save stays.
- Queue (e) with `CarryFailTest=1` ("the retry must succeed") on a native without op 18 now gets no retry and FAILs: run it only on a
  ts3native built from this branch or later.
- A stale 1 from an earlier save: impossible while op 0 refuses after a break [verified in source]; if a future lane clears the flag
  per save, the read before `CarryReset` keeps the answer of this save.
- The counter writes nothing until a slot is picked: the refusal shows only on the log line.

**Static review.** Diff read against 6fe0d3031: `CloudedCarryCore.cs` (+37: pure predicates, line, placeholder slot, markers),
`CloudedCarry.cs` (+18: `CarryBroke`, `CarryRedoRefuse`), `CloudedSaveBarrier.cs` (`SbRunTwice` refuses before it redoes, `SbRunOnce`
overload with `out broke` read before `CarryReset`), `clouded-carry.inl` (+6: op 18, two markers), `clouded-carry-test.h` (+2 asserts),
`tools/selftest/cloudedcarry` (cases, masking, pins). No new wait or loop; no new switch (the rule only removes redos); travel saves,
the copy-only refusal (`carried = 0`) and `RedoWrite` unchanged; `CarryOn` still off during the redo (`sCarryRedo`). `cscdiff` 0
head-only errors.

### 10.1 EA's raw write failure has its own line (2026-12-22, lane V2, not built, NOT RUN)

Same branch, native [not compiled] (no MSVC here). Alienware review of 2026-12-22 (PR #3 comment 7954082504), two items:
(a) `ClCarryWrite` logged `OK   clouded: carry write` even when EA's stream refused our record (`ok` = 0), so a failed save showed an
OK line; (b) their answer to the §10 pre-mortem: a failed raw write (EA's stream write of our record, `CL_RB(ctx + 0x14) &= ok`) is
EA's own failure, so `g_clCarryBroken` stays 0 (no redo) and the case is logged as its own line.

**Rule** (`ClCarryWriteEnd(keysOk, rawOk)`, pure, in the part `carry-records.cpp` also compiles): 0 = written, 1 = our break (key
handles differ or a fault: save marked failed, `g_clCarryBroken` = 1, op 18 allows the redo), 2 = EA's stream refused the raw record
(EA's flag already fails the save; `g_clCarryBroken` untouched). A fault after the raw write still counts as ours (1), as before.

**Lines.** 0 and 1 keep the old line with `ok=` added after the lot id (`OK   clouded: carry write lot=0x... ok=1 objects=...` /
`FAIL clouded: carry write lot=0x... ok=<0|1> ...`), so `carry-diff.ts`' `CARRY_OK` / `CARRY_FAIL` patterns still match. 2 logs
`FAIL clouded: carry: raw write failed (EA stream) lot=0x... ok=0 objects= keys= bytes=: EA's own failure, save marked failed by EA,
no carry redo`, once per lot per save (`ClCarryLot.rawLogged`; the lot is freed at op 3, the save's end). It matches neither pattern:
the lot is not in carry-diff's carried list, and the managed `native=ea` refusal line (§10) follows for the same save.

**Tests.** `clouded-carry-test.h` `TestClCarryWriter`: one assert line over the four (keysOk, rawOk) pairs. Two `// mutant:` markers on
`ClCarryWriteEnd` (raw failure counted as our break; raw failure read as written). [not run with MSVC]; the function and the assert line
were compiled alone with g++ here: base passes, both mutants killed. The write path itself calls EA addresses and has no offline test.

**Pre-mortem.**
- A disk that refuses every write: each save fails with EA's error and the old save stays; carry is tried again next save and logs the
  raw line again (once per lot per save, not per write attempt). No redo, so no `.backup` risk.
- A raw write that reports failure but wrote the record: EA's flag fails the save anyway (unchanged); only the line text differs.
- A tool that counts `FAIL clouded: carry write` to judge a run would no longer see this case: none does besides `carry-diff.ts`
  (checked by grep), which only needs the carried lots, and this lot is not carried.
- `rawLogged` read on a lot that was freed: impossible, `c` comes from `ClCarryGet` in this same call.

**Static review.** Diff read against aee48918f: `clouded-carry.inl` (`ClCarryWriteEnd` + 2 markers; `ClCarryLot.rawLogged`; `ok`
hoisted out of the `__try` so the line can show it; the flag set only on end 1), `clouded-carry-test.h` (+2 lines). No new switch,
wait, loop or counter; carry stays off by default; household, selected and unknown-scope lots never carried (unchanged); nothing of
ours in the save.

## 11. Trips with clouded lots: never refuse (2026-12-28, built, NOT RUN)

Branch feature/trip-hold-port-1228, switches kCloudedTravelHold and kCloudedTravelHoldTraveler (both ON). A trip or move pages
every clouded lot in first and always goes through. NRaas Traveler trips get the same hold; if the player switches
households during it, a Sim of the travelling household is selected again (on the way out a failed selection warns and goes with
the active one; on the way home it ends the request, thaws saving, keeps the visa days off and says so). Before a trip, lots known to have lost objects or saved scripts are
named; the trip's own save takes a whole copy first (SgKeepWrite). No refusal, hold dialog or fare handling.

Warning lines (ts3native.log, <names> = lot names, a line is cut at 470 characters so match the start):

```
save-guard: notice: Objects are missing from these lots: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible.
save-guard: notice: These lots loaded without their saved scripts: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost.
save-guard: notice: These lots could not be loaded back: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost.
save-guard: notice: One of the mod's save checks failed. The trip or move goes ahead; the save is copied first where possible, unless that was done before.
```

Other lines: `travel-hold: STUCK <why> tries=<n> ms=<ms>` (goes anyway), `travel-hold: travel: the active household changed during the hold, goes anyway`
and `travel-hold: travel: a traveller left the household during the hold, goes anyway`.

Player notices of the Traveler part and the trip home (shown in game, not the `save-guard:` lines):

```
The trip home did not start because the travelling household could not be selected. Select one of them and go home again.
The trip home did not start. Please try to go home again.
The lots could not be checked before the trip home. The trip goes on.
```

**Static review.** No teleport, faked result or new save-changing path, so no new household exemption (householdexempt ok, 136/136).

**Pre-mortem.** A lot whose check is still pending when the hold ends is not named before the trip. A Traveler trip whose
household cannot be selected again goes, on the way out, with whoever is active then. A hook that misses on a Traveler version falls back per frame.

### 11.1 A town move is never cancelled (2026-12-28, NOT RUN)

The three "Your move did not start" notices were ours (`MoveHook`, `CloudedTravelHold.cs`). EA's move itself goes on with
`saved=false`: `SaveGameForWorldMove` returns false for its "continue without saving" button and `SitInCarToTriggerMove` passes
`mMovingWorldSaved` to `MoveToNewWorld` [verified, EA 1.69 IL]. Going on writes nothing over the old save, so nothing is lost
from it and nothing unloadable is made. Now: not saved (any reason) = one second try under a new name; it first waits for another
running save; `SepName` looks up to 9999 names; still not saved = the move goes on with one notice (`kMoveUnsaved`).
A failed safety copy on a trip was already right: the trip goes on and `kKeepFailedTrip` (or `KeepNotice` / `OutWritten`
"no copy") says so (`SgKeepWrite`, saveguard and saveaudit cover it).

Town-move notices (`CloudedSaveGuardCore.cs`; the loss notices of section 11 can show before them):

```
Your move goes ahead, but the game could not be saved first, so your earlier save does not have what you did since. If that save does not load, use its .backup copy in the Saves folder. Save your game after you arrive.
For the move, the game was saved as "<name>" and you are now playing that save. If your earlier save does not load, use its .backup copy in the Saves folder.
These Sims could not be saved completely: <names>. Your earlier save was not replaced.
Some Sims may not be saved completely. Your earlier save was not replaced.
```

Trip copy failure, by reading `SgKeepWrite` (2026-12-28): a travel write is `Written`, so never refused and `damaged` is false.
A failed armed copy shows `kKeepFailedTrip`; a copy that could not be armed shows `KeepNotice` "No copy of your save could be
made" when damage is listed. No page is deleted there. Marked broken urns are still removed before the write (`BuDestroyAtWrite`).
Static only, NOT RUN.
