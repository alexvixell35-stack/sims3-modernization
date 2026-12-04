# 900. Far call surface (FX-1): interface for review (2026-11-29)

2026-11-29 (UTC). Interface only: names, signatures, units, threading, error answers, versioning. Nothing is built.
This is step 1 of package FX-1 (maintainers' build plan, atlas prep, §7.3; rules §7.2 and §2.1). No implementation
and no caller starts before the maintainers approve this doc.

**2026-12-04: step 2 is built (surface version 1), NOT RUN in game.** It follows §15 with the review changes of 2026-12-03
folded in (§15.1; they override §15 where they differ). §4 is rewritten; lines marked "version 1" in §2, §3, §6, §9,
§10 and §11 say what was built. §16 lists what version 1 answers for the clouded-load lane.

Ledger: docs/51 §951. Issue: #795.

Marks: [verified] = read in the named file in this session (file:line, tree = public main `6ca0b4ec`);
[inferred] = concluded, not read; [community] = outside source. Lines marked **[proposal]** are this doc's own
choices and are what the review decides. Earlier design docs are AI-written; where a signature matters the code was
read, and every place where code and docs disagree is listed in §13 and not resolved here.

## 0. Short answer

- One class, `public static class FarSurface` in ts3fixes, 17 static calls (the 15 of the plan's table plus
  `Unregister`, `ReportVersionMismatch` and nothing else). It only forwards. It adds no model logic, no scope rule
  and no file format.
- Scope answers are an enum with `Unknown = 0`. "Not available" for a scope call is `Unknown`, and unknown counts as
  household, so a caller that ignores every error still never sends a household item far.
- Of the forward targets the plan names, these exist today: `FarSimModel` (version constant, plan builder, trace
  hash), the `FarHold` park calls, `IsPlayerSim` / `IsPlayerDesc`, the `simdescindex` hook. These do **not** exist on
  this tree: an object model with phases, a seed or a version constant; the `FarSave` hub; the sidecar and its world
  seed; a trace format constant; any scope generation counter; an object scope test; docs/365. [verified, §1]
- So in surface version 1 five calls can only answer "not available" until their owner package lands:
  `AdvanceObject`, `SaveOrderRegister`, `TraceFormat`, and `WorldSeed` in its persistent form; `FarIsSimHeld` is
  always false because no Sim can be held yet. The signatures below are fixed now so callers can be written.
- `FarParkLot` has a blocker the review must decide: the owner table accepts only owner tag `FO` for lots, and any
  other tag raises `ownerConflict`, a counter that must stay 0 (§6, Q5).
- 22 numbered questions in §14, each decided in §15 (2026-12-03). The biggest: a Sim with no `SimDescription`
  answers `Unknown` and is never far; the native struct reads a mirror that ts3fixes pushes each generation; the
  miss callback is dropped from version 1, so `SimDescription.Find` stays exact (docs/359).

## 1. What exists today (the forward targets)

| Target | State on this tree | Source |
|---|---|---|
| `FarSimModel.kModelVersion` | `public const int`, value 1 | [verified] `mods/ts3fixes/src/FarSimModel.cs:17` |
| Far-Sim evaluation | `BuildPlan(Cfg, IInputs, seed, id, home, ep, rev, day)` returns the day's blocks; `Machine.F(Rec, t, out state, out place, out next)` picks the block at tick `t`. No type named "snapshot" | [verified] `FarSimModel.cs:250`, `:488` |
| Recorded inputs | `FarSimModel.IInputs`, 8 methods (I5, I8, I9, I10) | [verified] `FarSimModel.cs:200-210` |
| Seed and draws | `Seed(worldSeed, id, modelVersion)`, `Draw`, `Range`, mix `M` | [verified] `FarSimModel.cs:48-60` |
| Trace hash | `HashLine`, `TraceHash(List<TraceLine>)`; five fields hashed, `Why` not | [verified] `FarSimModel.cs:105-125` |
| `FarObjModel` | lot machine for FarLight only. Its own header lists as not built: `FarParked`, `PendingLive`, `F(t)`, due queue, seed, sidecar. No version constant, no class key, no phase, no event list | [verified] `FarObjModel.cs:6-12`, whole file read (172 lines) |
| Park calls | `Fixes.FarParkLot(ulong lotId, int owner)`, `FarReleaseLot(ulong)`, `FarIsLotParked(ulong)`, `FarIsSimHeld(ulong)`; `FarHoldSim` refuses every Sim | [verified] `FarHold.cs:104-123` |
| Owner table | `FarHoldCore`, owner tags `OwnerFS = 1`, `OwnerFO = 2`, `OwnerLZ = 3`; a lot is accepted only under `OwnerFO` | [verified] `FarHoldCore.cs:14`, `:29-45` |
| Lot exemption | `Fixes.FarLotExempt(Lot)` | [verified] `FarHold.cs:85-99` |
| Sim scope | `Fixes.IsPlayerSim(Sim)`, `Fixes.IsPlayerDesc(SimDescription)`; the lifting predicate is `Fixes.HouseholdExempt(Sim)` | [verified] `PlayerSims.cs:28-38`, `:74-85`, `:55-58` |
| Pause gate | `Fixes.FarHubPaused()` | [verified] `FarHub.cs:49-52` |
| Sim-thread test | `Fixes.OnSimThread()`, through the internal call `AutShadowNative.IsSimThread` | [verified] `AutShadow.cs:1527-1532`; native `autshadow-run.cpp:512`, `:830` |
| World load / quit | `Fixes.LotHubOnWorldChange(LotHubCore.WorldFn)` | [verified] `LotHub.cs:23` |
| `Find` hook | `SdiFindHook.FindHook(ulong id)`; switches `simdescindex`, `simdescindexverify` | [verified] `SimDescIndex.cs:53`, `:304-337` |
| `FarSave` hub | no code. Design only (docs/353 §3) | [verified] grep for `FarSave`, `InSave`, `FarSidecar` over `mods/ts3fixes/src`: no hit |
| Sidecar, world seed | no code. The only seed is a per-session one made from the clock, the sim tick and the world id | [verified] `FarSimShadow.cs:110-111`; grep for `far.jsonl` in `native/ts3native`: no hit |
| `[Far]`, `[FarSim]`, `[FarObj]` ini sections, `[Diag] FarTrace` | none in `ts3native.ini` | [verified] fixed-string grep over `native/ts3native/ts3native.ini`: no hit |
| docs/365 (owners) | not on this branch. The plan cites its §3 and §4 for the private copies this surface replaces; that list could not be read | [verified] `docs/` listing |

## 2. Types and units

All types are public and live in ts3fixes next to `FarSurface`. **[proposal]**

```csharp
public enum FarScope { Unknown = 0, Household = 1, Selected = 2, Other = 3 }

public struct FarSimSnap   { public ulong Id, Home; public uint Ep, Rev; public ulong Seed; }   // Seed: version 1, §15.1 change 6
public struct FarSimAnswer { public int State; public ulong Place; public long NextTick; }
public struct FarObjEvent  { public long Tick; public int From, To, Why; }

public delegate void FarSavePre(int saveKind);            // 1 = normal save, 2 = travel save
public delegate void FarSavePost(int saveKind, bool ok);
public delegate SimDescription FarFindMiss(ulong simDescriptionId);
public interface IFarRecordedInputs : FarSimModel.IInputs { ulong RecordedSeed { get; } }  // version 1, §15.1 change 5
```

| Quantity | Type and unit | Basis |
|---|---|---|
| Sim id | `ulong`, the `SimDescription.SimDescriptionId` | [verified] the far-Sim shadow keys every record by it, `FarSimShadow.cs:437`. docs/351 §2 says "object id value" for the hold table: Q6 |
| Lot id | `ulong`, `Lot.LotId` | [verified] `FarHold.cs:73`, `:179`; `FarSimShadow.cs:309`, `:506` |
| Object id | `ulong`, the value of the object's `ObjectGuid` | [inferred]; docs/350 §8.2 uses a 64-bit `objectId`. No object-keyed far code exists yet |
| Time | `long` sim ticks (`SimClock.CurrentTicks`), never sim minutes and never wall clock | [verified] `FarSimModel.cs:12`, `:488`; `FarObjModel.cs:29` |
| Tick rate | 37.5 ticks per sim minute, kept as the fraction 75 / 2 in `Cfg.TpmNum`, `Cfg.TpmDen` | [verified] `FarSimModel.cs:187` (the comment there marks the EA value as verified in a decompile) |
| Day, minute | `int` day = `tick / Cfg.TicksPerDay`; minutes after midnight in `IInputs` | [verified] `FarSimModel.cs:194`, `:200-210`, `:490-491` |
| Place | `ulong` lot id, 0 = none | [verified] `FarSimModel.cs:222`; `FarSimShadow.cs:463`, `:662` |
| State | `int`, the ordinals `FarSimModel.Live` .. `Excluded` (0-10); they are part of the trace hash | [verified] `FarSimModel.cs:19-21` |
| Seed | `ulong` | [verified] `FarSimModel.cs:58` |

Version 1: `FarSimSnap.Seed` is the world seed the record was made under, `IFarRecordedInputs.RecordedSeed` the one a
recording of inputs was made under. `EvalSim` drops a record whose seed is not its `worldSeed` argument (§15.1).

`FarSimSnap` holds exactly the per-Sim values `BuildPlan` takes besides the inputs: `id`, `home`, `ep`, `rev`.
[verified] `FarSimModel.cs:250`

## 3. The calls

Every call is `public static` on `FarSurface`. The "n/a" column is the answer when the call is not available (§4).
No call throws (§5).

| # | Signature | Answer | n/a | Forwards to |
|---|---|---|---|---|
| 1 | `int Version(out int fs, out int fo)` | surface version (1); `fs`, `fo` = model versions | 0, `fs = fo = 0` | `FarSimModel.kModelVersion` [verified `FarSimModel.cs:17`]; `fo` has no constant today, so `fo = 0` (Q8) |
| 2 | `FarScope ScopeOfSim(ulong simId)` | §6 | `Unknown` | `Fixes.IsPlayerDesc`, `Fixes.IsPlayerSim` [verified `PlayerSims.cs:28`, `:74`] |
| 2b | `FarScope ScopeOfDesc(SimDescription desc)` (version 1) | §6 rows 2-8 for the description the caller holds (a stored or store-evicted Sim): getters only, no lookup, nothing loaded or instantiated | `Unknown` | `Fixes.IsPlayerDesc`, `Fixes.IsPlayerSim` |
| 3 | `FarScope ScopeOfLot(ulong lotId)` | §6; version 1 answers only `Household` or `Unknown` (§15.1 change 1) | `Unknown` | `Fixes.FarLotExempt` [verified `FarHold.cs:85`] |
| 4 | `FarScope ScopeOfObject(ulong objectId)` | §6 | `Unknown` | no target exists (Q3) |
| 5 | `ulong ScopeGeneration()` | value that differs whenever any scope answer may differ; never 0 when available | 0 | no target exists (Q4) |
| 6 | `bool EvalSim(ref FarSimSnap snap, ulong worldSeed, long fromTick, long toTick, FarSimModel.IInputs inputs, FarSimModel.Cfg cfg, out FarSimAnswer answer)` | true and the state, place and next block start at `toTick`. Version 1: `cfg` is the sixth parameter (Q16); seed 0 is refused, a record of another seed is dropped, and off the sim thread only recorded inputs run (§15.1 changes 5, 6) | false, `answer` zeroed | `FarSimModel.Seed`, `BuildPlan`, then the block pick of `Machine.F` [verified `FarSimModel.cs:58`, `:250`, `:488-497`] |
| 7 | `bool AdvanceObject(string classKey, int phase, long t0, long now, ulong seed, FarObjEvent[] history, out int newPhase, List<FarObjEvent> events)` | true, the new phase, and the events in (tick, order of creation) appended to `events` | false, `newPhase = phase`, `events` untouched | no target exists; false in version 1 (Q7) |
| 8 | `bool FarParkLot(ulong lotId)` | version 1: always "not available"; nothing is parked (§15.1 change 2) | false | nothing in version 1; FO-4 owns the first park |
| 9 | `bool FarReleaseLot(ulong lotId)` | version 1: always "not available"; no set of own parks is kept (§15.1 change 2) | false | nothing in version 1 |
| 10 | `bool FarIsLotParked(ulong lotId)` | read only | false | `Fixes.FarIsLotParked` [verified `FarHold.cs:119-123`] |
| 11 | `bool FarIsSimHeld(ulong simId)` | read only; false for every id today | false | `Fixes.FarIsSimHeld` [verified `FarHold.cs:106`; `FarHoldSim` refuses all, `:104`] |
| 12 | `ulong WorldSeed()` | the world seed the far models use in the loaded world | 0 | sidecar `W.seed` (docs/343 §3.2) once built; today only `FarSimShadow`'s session seed exists [verified `FarSimShadow.cs:111`] (Q10) |
| 13 | `int SaveOrderRegister(int order, FarSavePre pre, FarSavePost post)` | handle > 0 | 0 | `FarSave` hub (docs/353 §3-§5); not built, so 0 in version 1 (Q11) |
| 14 | `bool FindMissRegister(FarFindMiss fn)` | version 1: always false; `SimDescription.Find` stays the game's (Q12) | false | nothing in version 1; the owner of `Find` is open (§15.1) |
| 15 | `int TraceFormat()` | version of the trace hash and of the recorded-input file | 0 | DT-1; no constant exists, so 0 in version 1 (Q13) |
| 16 | `bool Unregister(int handle)` | true when a save registration or the miss slot (handle from call 14 = -1) was removed | false | the surface's own table. Not in the plan's table: Q14 |
| 17 | `void ReportVersionMismatch(int surface, int fs, int fo)` | none; counts and logs (§9) | does nothing | the surface's own counter |

Notes per call:

- **`EvalSim`.** `toTick` selects the answer. The state at a tick does not depend on `fromTick`: `F` reads only `t`
  [verified `FarSimModel.cs:488-497`]. `fromTick > toTick`, a negative tick, a null `inputs` or `snap.Id == 0`
  answers false (argument error, not counted as an error). The answer covers state, place and next due tick only;
  drift between the two ticks (`RelDriftDay`, `SkillSharePermille`, `FarSimModel.cs:74-102`) is not in it (Q15).
  `BuildPlan` also takes a `Cfg` (tick rate, radii, the `Work`, `Venue`, `Visit` bits) that the plan's five
  arguments do not carry [verified `FarSimModel.cs:184-196`, `:250`] (Q16).
- **`AdvanceObject`.** `classKey` is the model name of docs/350 §6.2 [inferred], `seed` is the `seedObj` of
  docs/350 §8.2, `t0` and `now` are sim ticks. docs/350 §7.1 defines the object `F` over a snapshot and inputs, not
  over a phase and a history; the argument list here is the plan's and is provisional until FO-4 names the real one.
- **Park calls.** Version 1: both answer "not available" (§15.1 change 2); the rest of this note is for the version that parks. They obey `farhold`. In shadow (`farholdshadow`) `Fixes.FarParkLot` puts the id into the table
  and answers false [verified `FarHold.cs:108-115`]; the surface passes that answer on.
- **`WorldSeed`.** A caller must not assume the value is the same in the next session until the sidecar exists.

## 4. "Not available"

A call answers its n/a value (0, false or `Unknown`), changes nothing and logs nothing when any of these holds. It
is checked in this order. Aligned with the §15 decisions and the review of 2026-12-03 (§15.1) on 2026-12-04.

| # | Condition | How it is read | Counter |
|---|---|---|---|
| 1 | `[Far] Surface=0`, the key is missing, ts3native is missing or older | asked once per session on the sim thread over the existing question channel (`HcWould`, question 16; an older ts3native answers false), at the first world load or the first sim-thread call | none (see below) |
| 2 | a sim-thread call made off the sim thread | `Fixes.OnSimThread()`; it answers false when the internal call is not there, so with that call missing every sim-thread call is n/a (Q17) | wrong-thread calls |
| 3 | a sim-thread call with no world loaded, or the world is shutting down | the surface's own world flag, set by the world load and quit handlers | calls "not available" |
| 4 | the owning switch is off (table below) | `ShortcutOn` | calls "not available" |

With `Surface=0` no counter moves and no line is written, so the log and the counters equal the build before the PR.
**Off-thread readers get 0.** A sim-thread call made on any other thread answers its n/a value and counts as a
wrong-thread call; every pointer of the native struct answers 0 on any other thread and counts nothing (§9). An
any-thread call made off the sim thread before the surface state was asked (row 1) also answers n/a.

| Call | Owning switch | Thread |
|---|---|---|
| `Version`, `TraceFormat`, `ReportVersionMismatch` | none | any thread (Q16) |
| `EvalSim` | none: `Cfg` is an argument, so it runs with `farsim` off (Q16) | any thread; off the sim thread only on recorded inputs (`IFarRecordedInputs`), never on live ones (§15.1 change 5) |
| `ScopeOfSim`, `ScopeOfDesc`, `ScopeOfLot`, `ScopeOfObject`, `ScopeGeneration` | none (they only read) | sim thread |
| `FarIsLotParked`, `FarIsSimHeld` | `farhold` | sim thread |
| `AdvanceObject` (Q7), `FarParkLot`, `FarReleaseLot` (§15.1 change 2), `WorldSeed` (Q10), `SaveOrderRegister` (Q11), `FindMissRegister` (Q12), `Unregister` | none: "not available" in version 1 whatever the switches say | sim thread |

Pause: the scope and read calls answer while the game is paused (they read, they do not work on sim state). The
native mirror is never pushed while paused, so the native struct answers 0 then, and `ScopeGeneration` returns a new
value on every paused call: the sim tick stands still in pause while scope can change, so nothing may be cached under
a paused tick. Version 1 has no call that parks, holds or registers, so no call needs a pause refusal.

## 5. Errors

- Every call body is inside one try / catch. A caught exception increments `errors` (must be 0), writes one line for
  the first 8, and returns the n/a value. Nothing is thrown to the caller.
- A bad argument (null, id 0, reversed ticks, an unknown `classKey`, `order` out of range) is not an error of ours:
  it returns the n/a value and counts as "calls not available".
- An exception thrown by the caller's own `IInputs` inside `EvalSim` is caught, returns false and is counted as an
  error **[proposal]**. This makes a caller bug fail the job; the review may prefer a separate count.
- `FarSurfaceCore` holds the version, argument and order checks with no game type, so the self-test runs offline.

## 6. Scope

`FarScope` values are append-only. A caller treats any value it does not know as `Unknown`. A caller treats
`Household`, `Selected` and `Unknown` the same for every far decision: such an item is never far, parked, held,
stripped, computed or recorded (plan §7.2). Only `Other` allows anything.

**Sims.** Checked in this order; the first row that matches is the answer.

| Row | Condition | Answer |
|---|---|---|
| 1 | n/a (§4), or any exception | `Unknown` |
| 2 | stale household table: no selected Sim or no active household | `Unknown` for every id |
| 3 | no `SimDescription` has this id | `Unknown` |
| 4 | the description has no household | `Unknown` |
| 5 | its created Sim is the selected Sim | `Selected` |
| 6 | its household is the active household, or its created Sim is selectable | `Household` |
| 7 | its created Sim exists and is destroyed | `Unknown` |
| 8 | none of the above | `Other` |

Invariant the self-test checks: the answer is `Other` exactly when `Fixes.IsPlayerDesc(d)` is false and, for a
created Sim `s`, `Fixes.IsPlayerSim(s)` is false. The rows above are those two predicates split by reason, nothing
added [verified against `PlayerSims.cs:28-38`, `:74-85`]. Managed code reads the game's own state, so "stale" has
one managed meaning: no selected Sim, hence no active household [verified `PlayerSims.cs:12-14`, `:79-80`]. The
native household table has a different stale rule, a push older than 2 s of wall clock [verified
`native/ts3native/unseen.cpp:86-90`, `:208`] (Q2).

Row 3 needs a lookup by id. It must not ask the registered miss callback (the callback's owner is the caller that
is asking), so the surface's own lookup runs with the slot masked.

**Lots.** `ScopeOfLot` answers `Unknown` for n/a, an exception, a lot that is not found or destroyed, and for every
lot while the Sim rule's row 2 holds. It answers `Household` when `Fixes.FarLotExempt(lot)` is true for a known
lot, else `Unknown`: version 1 never answers `Other` for a lot (§15.1 change 1). It does not answer `Selected` (Q18). `FarLotExempt` covers the world lot, the
active lot, the active household's home lot, the selected Sim's lot, each household Sim's current lot, and any lot
with a player-scope Sim on it [verified `FarHold.cs:85-99`]. Plan §2.1 also names a lot a household Sim routes to
and a lot the camera is showing; `FarLotExempt` has neither. The surface adds no rule, so those two cases are a gap
the review must place (Q1).

**Objects.** Plan §2.1: household scope when a household Sim owns, uses or reserves the object, or it stands on a
household-scope lot. No code answers "owns, uses or reserves" for an arbitrary object today; docs/358 §6 lists the
row (X5) as not built beyond interaction targets [verified `docs/358-farlight-farhold-build.md:181-186`].
**[proposal]** Until that test exists, `ScopeOfObject` answers `Household` when the object's lot answers `Household`,
and `Unknown` in every other case. It never answers `Other` in version 1 (Q3).

**`ScopeGeneration`.** No counter exists that moves when a scope answer may change; the far-Sim shadow polls
[verified `FarSimShadow.cs:251-253`]. A lot's scope changes when a household Sim walks onto it, so a hook-driven
counter would need hooks nobody has built. **[proposal]** Version 1 returns a value that differs for every sim
tick, every switch generation [verified `Fixes.cs:1914`] and every world load. This is exact by construction (plan
§2.1 "no gaps") and means a caller may cache a scope answer for one sim tick only (Q4).

**Version 1 (2026-12-04).** `ScopeOfSim` finds the description by walking the households in memory and never calls
`SimDescription.Find`, so no owner of `Find` can load a stored Sim back in; an id that no household in memory lists
answers `Unknown`, and a caller that holds such a description asks `ScopeOfDesc`. `ScopeGeneration` mixes the sim tick,
the managed lot-event and world generations, the switch generation, the selected Sim's id and the active household's
id; it is never 0 and is new on every call while the game is paused. Version 1 has no call that parks (§15.1 change 2),
so the next paragraph describes the later version that gets one.

**Household rule in the park call.** `FarSurface.FarParkLot` asks `ScopeOfLot` first. Anything but `Other` is
refused, counted by scope, and never reaches `FarHold`. It does not call `Fixes.HouseholdExempt` or `HhExempt`.
The existing path below it uses `IsPlayerSim` and does not read `[Experimental] HouseholdToo` [verified
`FarHold.cs:21-23`, `:95`, `:113`], so `HouseholdToo=1` changes no answer of this surface.

## 7. Callbacks

Applies to `FarSavePre`, `FarSavePost` and `FarFindMiss`.

- **Guard.** Each call of a callback is inside try / catch. After the first throw the callback is dropped for the
  session, one line is written, `callbacks dropped` goes up, and EA's save or lookup goes on as if the callback had
  never been registered. A dropped save registration drops both its `pre` and its `post`.
- **Timing.** Each call is timed in microseconds with the clock the hub already uses [verified `FarHub.cs:25`]. The
  largest time per registration goes into its quit line. A callback cannot be interrupted; a slow one is logged
  (first 8, over 50 ms **[proposal]**) and kept.
- **Never blocks.** A callback must not yield, sleep or show UI. docs/353 §4 gives the hard flush a no-yield rule
  [verified `docs/353-far-save-flush.md:159-165`]; the surface cannot enforce it, so it is a caller contract.
- **Save order.** `order` is 0 .. 999. `pre` callbacks run in ascending order, ties in registration order; `post`
  callbacks run in the reverse. Where they sit relative to the eight owner steps of docs/353 §4 is not defined by
  any doc: docs/353 has a fixed owner order and no order numbers [verified `docs/353-far-save-flush.md:144-157`].
  **[proposal]** all caller `pre` callbacks run before step 1 and all `post` callbacks after H3 (Q11).
- **Miss slot.** One slot. `fn` is asked only on the sim thread, only when the lookup's final answer would be null,
  and never from inside itself (a nested `Find` from the callback gets EA's answer). A null answer is EA's miss.
- **Removal.** `Unregister(handle)`. At world quit, at quit to the main menu and when `[Far] Surface` or the owning
  switch goes off, every registration is removed; a caller registers again after the next world load. The quit line
  reports what was left (§9).

## 8. Versions

- `kSurfaceVersion` is an `int`, starts at 1 and goes up by 1 whenever a call, an enum value, a struct field or an
  n/a rule is added. Nothing is removed or changed in meaning; a change in meaning is a new call.
- `fs` is `FarSimModel.kModelVersion`. `fo` is the same kind of constant in `FarObjModel` once it has one; 0 means
  "no object model on this build". Model versions are also the sidecar's `mv.fs`, `mv.fo` (docs/343 §3.2) and are
  mixed into every seed [verified `FarSimModel.cs:58`], so two builds with different `fs` give different answers
  for the same snapshot by design.
- Caller rule: call `Version` once per world load. Surface version 0: the surface is off, use no call. Surface
  version below what the caller needs: use only the calls of that version. `fs` or `fo` different from the version
  the caller's own records were made with: discard those records and derive them again (the rule docs/343 §4 gives
  for the sidecar), then call `ReportVersionMismatch(surface, fs, fo)` with the caller's own numbers.
- `ReportVersionMismatch` changes nothing. It counts and writes one line (first 8).

## 9. Native side

**Existing pattern.** ts3native exposes data to other modules as exported structs whose first field is a version:
`ts3native_caps = {1, CAP_N, {}}` [verified `native/ts3native/caps.h:31-32`], `ts3native_autshadow = {23}`
[verified `autshadow.cpp:382`]. It has one exported function for another module, with the lookup written above it:
`GetProcAddress(GetModuleHandleW(L"ts3native.asi"), "ts3native_mainheap")` [verified `memdiag.cpp:191-192`].
Managed code reaches native through internal calls registered at start [verified `autshadow-run.cpp:830-834`] and
through the question channel (§4). No call from native into script code was found for this purpose [inferred; not
searched to the end].

**Export [proposal].** One data export, append-only, size first as the plan asks:

<!-- docs-code: ok -->
```c
struct Ts3nFar {
    DWORD size;                                   // sizeof(Ts3nFar) of the build that made it
    DWORD version;                                // surface version; 0 = [Far] Surface=0
    int (__cdecl* ScopeOfSim)(unsigned __int64 simId);        // FarScope as int
    int (__cdecl* ScopeOfLot)(unsigned __int64 lotId);
    int (__cdecl* ScopeOfObject)(unsigned __int64 objectId);
    unsigned __int64 (__cdecl* ScopeGeneration)(void);
    int (__cdecl* IsLotParked)(unsigned __int64 lotId);       // 1 / 0
    int (__cdecl* IsSimHeld)(unsigned __int64 simId);         // 1 / 0
};
extern "C" __declspec(dllexport) Ts3nFar ts3native_far;
```

- A caller reads `size` first and uses only the pointers that lie inside it. Every pointer is non-null and answers
  the n/a value (0) when the surface is off, so a caller needs no null test.
- The struct carries scope and park **reads** only. Park, release, the two model calls, the registrations, the
  seed and the trace format are managed-only: they take managed types or change state.
- Sim thread only; off the sim thread the answer is 0 (`Unknown` / not parked).
- **How the pointers reach managed state is open (Q19).** The existing native household table is not usable as it
  is: 32 rows, keyed by object id, fresh for 2 s of wall clock [verified `unseen.cpp:85-90`, `:446-447`].

**Mirror (built 2026-12-04; Q19 a, §15.1 change 3).** Each managed scope or read answer on the sim thread is one row
(kind, id, answer) that ts3fixes sends over UserDiag op 56 (`FarSurfaceCore.Mirror`). Rows belong to a generation with
a key. ts3fixes holds the managed half: sim tick, lot-event and world generation, switch generation, selected Sim id,
household id; when any part differs from the open generation it begins a new one, and ts3native forgets every row at
once. ts3native (`far.cpp`) stamps its own half when a generation opens, the sim tick (`SimClock`'s tick static through
the script host, as `satb.cpp` reads it [inferred here: taken from that file's note, not re-read in the disassembly]),
`lhLotGen` and `lhWorldGen`, and compares them at every read. A read answers 0 unless the caller is on the sim
thread, the id is in the open generation, that half of the key is unchanged, the lot hub is installed and the game is
live (`SimLiveNow`: not paused, CAS, Build / Buy, Edit Town or travel; a state push older than 2 s is not live, which
can only turn an answer into 0, Q2). Any of these seen on the sim thread ends the generation, as does a not-live state
push, so an old row never answers again. ts3fixes never pushes while paused and drops an open generation instead.
Needs `[UserDiag] Enabled=1` (the message channel) and `[MonoThread] Enabled=1` (the script host pointer); without
them, with an older ts3native, or with the internal call missing, every read is 0 and the managed calls are unchanged.
No counter, hook or thread on the native side; the row table grows with the ids asked in one generation.
Limit: §15.1 "Same-tick changes".

**Ini.** A new section, read at game start, default 0:

```ini
[Far]
Surface=0
```

No `[Far]`, `[FarSim]` or `[FarObj]` section exists in `ts3native.ini` today [verified]. With `Surface=0` the
export exists, `version` is 0 and every pointer answers 0.

## 10. Logging and counters

Lines (prefix `ts3fixes: ` in `ts3native.log`), as plan §7.3:

| Line | When |
|---|---|
| `far surface v<n> on, models fs=<v> fo=<v>` | once per world load, only with `Surface=1` |
| `far surface: callback <kind> order <n> handle <h> registered` | once per registration |
| `far surface: <call> refused, id <hex>, scope <name>` | first 8 refusals |
| `far surface: callback <kind> handle <h> dropped after <exception type> in <call>` | first 8 dropped callbacks |
| `far surface: quit callbacks=0` | at world quit, after removal; the number is what was still registered when the quit began minus what was removed, so 0 proves no leak |

Version 1 writes the `on` line, the quit line, `far surface: error <exception type> in <call>` (first 8), `far surface:
caller reports version mismatch ...` (first 8) and the harness read-back lines `far surface: check` / `counts`. It
writes no registration or refusal line: nothing registers and nothing is parked.

Counters, 8 slots, **5142-5149** (reserved by hand 2026-12-04: free in main's source, in every row of
`docs/registry.md`, in `docs/data/registry-reservations.json` and in the open PR diffs; `kCounterSlots` stays 5320).
Agent names: `farSurfAnswered`, `farSurfNotAvail`, `farSurfParkRefused`, `farSurfCallbacks`, `farSurfCbDropped`,
`farSurfWrongThread`, `farSurfMismatch`, `farSurfErrors`. In version 1 slots 3-5 stay 0.

| # | Counter | Must be |
|---|---|---|
| 1 | calls answered | - |
| 2 | calls "not available" (conditions 3 and 4 of §4, and bad arguments) | - |
| 3 | park refusals by scope (household, selected and unknown in one slot; the split is in the log lines) | - |
| 4 | callbacks registered | - |
| 5 | callbacks dropped | - |
| 6 | wrong-thread calls | - |
| 7 | version mismatches reported by a caller | - |
| 8 | errors | 0 |

The existing must-be-0 counters stay as they are; the park path can raise `ownerConflict` (Q5). `parkedHousehold`
must stay 0 in every job.

## 11. Tests planned

- **Core self-test** `tools/selftest/farsurface/run.ts` on `FarSurfaceCore`: version and argument checks; every
  call's n/a answer for each condition of §4; scope table of §6 row by row from stub predicates; callback order
  (ascending `pre`, descending `post`), drop after a throw, removal at quit; two mutants (the scope check before a
  park removed; the try / catch around a callback removed) that must fail.
- **Golden vectors.** `EvalSim` must reproduce the far-Sim self-test's values. They exist today as literals inside
  the test source, not as a data file: `M(0)`, the seed vector, the draw vector and the trace hash example
  [verified `tools/selftest/farsim/FarSimTest.cs:81-92`], and the S and E lines [verified same file `:193-200`].
  The plan calls the vectors "committed data"; FX-1 would have to move them into one data file both tests read, and
  the evidence carries that file's hash (Q20). `tools/selftest/farobj/FarObjTest.cs` has no seed, draw or hash
  vector [verified by grep], so `AdvanceObject` has no golden vector until FO-4.
- **Stub caller.** A second assembly in the self-test registers one save pair and the miss callback, checks order,
  the drop after a throw and that both are gone after quit.
- **Queue** `fx1-farsurface-correct-<mmdd>`, 3 jobs (plan §7.3): (1) `Surface=0`: every call n/a, no line, counters
  equal the build before; (2) `Surface=1` with agent step `far_surface_check` calling every call once: scope of a
  household Sim = `Household`, of a destroyed id = `Unknown`, park of the home lot refused and counted; (3) leak
  job: `quit callbacks=0`. Plan §7.2 also asks for one job per correctness queue with `HouseholdToo=1` and the same
  counters at 0; that would be a fourth job (Q21).
- Every game job carries the standard gate: self-tests 0 FAIL, household counters 0, script errors 0.

**Built 2026-12-04 (version 1).**

- `node tools/selftest/farsurface/run.ts` (`FarSurfaceTest.cs` with `FarSurfaceCore.cs` and `FarSimModel.cs`): the golden
  vectors read out of `FarSimTest.cs` (Q20; the run prints that file's sha256), `EvalSim` equal to `Machine.F` for
  more than 20,000 (Sim, tick) pairs, the §4 gate, the §6 rows, and the review changes: lot never `Other`, mirror stale after a
  change of each key part and never pushed while paused, a stored description answered with no lookup, live inputs
  refused off the sim thread, seed 0 and other-seed records. Four mutants must fail. A static check keeps
  `FarSurface.cs` free of `SimDescription.Find`, the household-lifting predicates, `FarHoldCore` and any park call.
- Native `far-test.h` (`TestFar` in `selftest.exe`): every pointer 0 with the surface off, rows by kind, stale after
  the tick, `lhLotGen`, `lhWorldGen`, a new switch generation, selected Sim or household, a pause, another thread, no
  script host and no lot hub; table growth and generation wrap.
- Queue `tools/harness/queues/fx1-farsurface-correct-1204.json`, four jobs (Q21), repros `farsurface-check` and
  `farsurface-quit`. Dry-run: rules and regex cases pass; the pinned build files are not staged. NOT RUN.
- Not built: the stub caller assembly and the callback tests (nothing can be registered in version 1).

## 12. Must not change

- Any behaviour with `[Far] Surface=0`: no table, no task, no hook, no line, no counter movement.
- Any behaviour of this mod with `Surface=1` and no caller: the surface owns no pass and no task; it runs only
  inside a caller's call or inside the existing save and lookup hooks when a callback is registered.
- `FarSimModel.cs`, `FarObjModel.cs`: no edit. `FarHoldCore`'s conflict rule: no edit unless the review decides Q5.
- Scope: no rule that `IsPlayerSim`, `IsPlayerDesc` and `FarLotExempt` do not already have. `HhExempt` and
  `Fixes.HouseholdExempt` are not called anywhere in the surface. `[Experimental] HouseholdToo` is not read.
- What `SimDescription.Find` returns when no callback is registered, and what EA saves.
- No file format: the surface reads the seed, it writes no sidecar line. No household id leaves through a callback
  argument other than the id the game itself asked `Find` for.
- No EA content, no personal data, dates in UTC.

## 13. How this behaves on a 4x or streamed world

- The surface keeps three tables: save registrations, the miss slot, the first-8 log budgets. None grows with the
  world. All are empty after world quit and after quit to the main menu; the quit line and job 3 check it.
- No fixed-size array and no world-size constant in the managed part. The native struct has a fixed layout by
  design; it holds pointers, not rows. The existing 32-row native household table must not become its backing
  store (§9).
- Cost per call: `ScopeOfSim` is one lookup by id plus a few getters. `ScopeOfLot` walks the active household's
  Sims and the Sims on that one lot [verified `FarHold.cs:94-95`]: proportional to the household and the lot, not
  to the town. A caller that asks for every lot of a 4x world on every tick pays lots x (household + Sims on lot);
  with the one-tick generation of §6 there is no cheaper cached path in version 1 (Q4).
- Lots and Sims that stream in or out: an id that is not loaded answers `Unknown`. On a streamed world most far
  items have no EA object, so most answers are `Unknown` and nothing of the caller's can go far (Q0). This is the
  main open point for the Atlas use.
- `EvalSim` and `AdvanceObject` cost follows the one record evaluated; `BuildPlan` is at most 12 blocks per day
  [verified `FarSimModel.cs:245`].
- The miss callback runs once per missed `Find`; its cost is the caller's. It is timed (§7).

## 14. Open questions for review

Code against design docs (each decided in §15):

- **Q0. Sims with no `SimDescription`.** The plan's reason for the surface is Sims and lots "in tiers with no EA
  object". Every existing predicate answers unknown scope for such an id [verified `PlayerSims.cs:32-34`, `:78`,
  `FarHold.cs:89`], so the surface answers `Unknown` and the item may never be far. Who owns the scope answer for
  an id EA does not know?
- **Q1. Lot scope.** Plan §2.1 and §7.2 include "routes to" and "the camera is showing"; `FarLotExempt` has
  neither [verified `FarHold.cs:85-99`]. docs/350 §4.3 has rows X1-X13; the built pass covers part of them
  [verified `FarObj.cs:403-417`]. Which is the lot rule the surface forwards to?
- **Q2. "Stale household table".** Managed has no table (it reads live state); native has a 2 s wall-clock rule on
  a 32-row object-id table. Which one defines stale for the surface, and may a wall clock decide a scope answer?
- **Q5. `FarParkLot` owner.** `Fixes.FarParkLot` takes an owner tag; the plan's call has none. `FarHoldCore`
  accepts lots only under `OwnerFO` and counts anything else as `ownerConflict`, a must-be-0 counter [verified
  `FarHoldCore.cs:29-45`]. Does the surface park as `FO`, or does the table get a new tag (a rule change)?
- **Q6. Sim id type.** docs/351 §2 names a held Sim "by its object id value"; the far-Sim records use the
  `SimDescriptionId` [verified `docs/351-far-shared-api-names.md:53-54`, `FarSimShadow.cs:437`]. The held set is
  empty on this tree, so code has not decided.
- **Q7. `AdvanceObject`.** The plan forwards it to `FarObjModel`; that file has no object model, phase, seed or
  event list [verified]. Also docs/350 §2 says the machine "stores and compares no float"; `FarObjModel` stores
  floats (`ZombieOwed`, lot centre, edges) [verified `FarObjModel.cs:23`, `:31-32`].
- **Q8. `fo`.** No model version constant in `FarObjModel`. Adding one edits a model file, which FX-1 forbids.
- **Q10. `WorldSeed`.** Plan: "far sidecar header". No sidecar exists; the only seed is per session and uses
  `Environment.TickCount` [verified `FarSimShadow.cs:111`]. Return 0 until the sidecar is built, or the session
  seed? If the session seed, does the caller need to know it is not persistent?
- **Q11. Save hub.** Not built. docs/353 has no order numbers and no outside callers; docs/351 §4 says lanes
  register through `FarHubRegister`, one entry per owner tag, a second call replaces the first [verified
  `FarHubCore.cs:36-37`]. Where do numbered caller callbacks sit among steps 1-8, and may a caller `pre` yield?
- **Q12. Miss callback against docs/359.** docs/359 §1: "The answer is always the object the game's walk returns"
  [verified `docs/359-simdesc-index.md:23`]. A non-null callback answer breaks that, and the hook's own shadow
  check would see a mismatch and switch the index off for the session [verified `SimDescIndex.cs:319-331`]. With
  `simdescindex` off the hook returns the game's answer at once, so no callback runs [verified `:306`]. Is the slot
  really owned by `simdescindex`?
- **Q13. `TraceFormat`.** No constant; DT-1 and `[Diag] FarTrace` are not built [verified
  `docs/354-far-sim-shadow-build.md:135`]. Where does the constant live if the models may not change?
- **Predicate named in the specs.** docs/345 §10, docs/350 §10 and docs/351 §5 name `Fixes.HouseholdExempt` as the
  test at every entry point [verified `docs/345-far-sim-state-machine.md:536`, `docs/350-...:549`,
  `docs/351-...:117`]. The code uses `IsPlayerSim` [verified `FarSimShadow.cs:29-31`, `FarHold.cs:21-23`] and the
  plan forbids `HouseholdExempt` here. Both give the same answer with `HouseholdToo=0`; the specs' wording is the
  odd one. The plan says EP1-EP8; docs/345 §10 has EP1-EP9.

Interface choices:

- **Q3.** `ScopeOfObject` never answers `Other` in version 1. Acceptable, or is the X5 test part of FX-1?
- **Q4.** `ScopeGeneration` changing every sim tick: correct but gives callers no cache. Is a hook-driven counter
  wanted, and who builds its hooks?
- **Q9.** `FarReleaseLot` can release a lot FO parked, before FO has applied its state (docs/351 §2 order rule).
  Should the surface release only what it parked (needs its own table)?
- **Q14.** `Unregister` and `ReportVersionMismatch` are not in the plan's table. Keep?
- **Q15.** Should `EvalSim` also return drift for `fromTick .. toTick`, or is that a later call?
- **Q16.** `Cfg` for `EvalSim`: the running config (then `EvalSim` is n/a with `farsim` off and is not reproducible
  offline), or an explicit argument (sixth parameter)? Related: may `EvalSim`, `Version` and `TraceFormat` be
  called off the sim thread, since they read no game state?
- **Q17.** With the sim-thread internal call missing, every call is n/a. Is that the wanted answer for an old
  ts3native?
- **Q18.** Should `ScopeOfLot` answer `Selected` for the selected Sim's lot, or is `Selected` Sim-only?
- **Q19.** Native reach: (a) ts3fixes pushes a mirror (scope of asked ids, the parked set) per generation and
  native answers 0 when the mirror is not current; (b) native calls into script code on the sim thread; (c) the
  native struct ships with n/a answers only in version 1. No existing code does (b) for this purpose [inferred].
- **Q20.** Golden vectors as one committed data file (moves literals out of `FarSimTest.cs`, a test edit outside
  the plan's file list), or leave them as source literals and hash the test file?
- **Q21.** Three jobs (plan §7.3) or four with the `HouseholdToo=1` job (plan §7.2)?
- docs/365 is not on this branch; the list of private copies this surface replaces (plan §7.3 goal) is missing.

## 15. Decisions (2026-12-03)

Every question in §14 is decided below, so FX-1 step 2 can build against this page. Three rules guide the
decisions. FX-1 forwards to code that exists and adds no new rule. Anything not proven far-able answers as
household (`Unknown` counts as household). Where a target is missing, the call answers "not available" (0, false or
`Unknown`) instead of guessing. A maintainer can override any line here; a changed line changes only the build
step that uses it.

| Q | Decision | Why |
|---|---|---|
| Q0 | An id with no `SimDescription` answers `Unknown`, so it is never far. The surface owns that answer, through the existing predicates. A later package that makes tiers with no EA object registers its ids and their scope itself. | Unknown scope counts as household. FX-1 adds no rule. |
| Q1 | `ScopeOfLot` forwards to `FarLotExempt` as built. "Routes to", "camera is showing" and the unbuilt docs/350 §4.3 rows are listed as gaps. Adding them is FO's rule work, not FX-1's. | Forward only. A missing row keeps the lot non-exempt, so FO's own pass still decides. |
| Q2 | Managed live state defines the answer. Native's 2 s wall-clock table can only turn an answer into "not available" (0), never into a scope. | A wall clock may not decide scope. A stale mirror fails closed. |
| Q5 | The surface parks as `OwnerFO`. No new owner tag. | No rule change, and `ownerConflict` stays 0. A new tag waits for a non-FO caller. |
| Q6 | Sim ids are `SimDescriptionId` (`ulong`) everywhere, the held set included. docs/351 §2 "object id value" is read as that. | Far Sims may have no object. The far-Sim records already key on it. |
| Q7 | `AdvanceObject` answers false ("not available") in version 1. The float note on `FarObjModel` is recorded for the docs/350 owner, not changed here. | No object model exists, and FX-1 edits no model file. |
| Q8 | `Version` reports `fo = 0` until the object model has a version constant. | Same as Q7. |
| Q10 | `WorldSeed` answers 0 until the sidecar exists. The session seed is not exposed. | A per-session seed would look persistent and is not. |
| Q11 | `SaveOrderRegister` answers 0 in version 1. When the hub is built, caller steps sit after the hub's own steps 1-8 in registration order, and a caller `pre` may not yield. | The hub is not built. No yield keeps the save atomic. |
| Q12 | The miss callback is dropped from version 1: call 14 always answers false. The slot stays `simdescindex`'s, and `Find` stays the game's answer. | docs/359 §1: the answer is always the game's. A callback answer would trip the shadow check and switch the index off. |
| Q13 | `TraceFormat` answers 0 in version 1. When DT-1 is built, the constant lives in the surface file, not in a model. | DT-1 is not built, and models may not change. |
| Predicate | Entry points test `IsPlayerSim`, as the code does, over EP1-EP9 (docs/345 §10). The specs' `HouseholdExempt` wording is the odd one. | Both give the same answer with `HouseholdToo=0`. The code is what runs. |
| Q3 | `ScopeOfObject` never answers `Other` in version 1. Anything not proven gets `Unknown`. The X5 test is a later package. | Fails closed. |
| Q4 | `ScopeGeneration` changes every sim tick. No hook-driven counter in version 1. | Correct with no new hooks. Caching is a later optimisation with its own check. |
| Q9 | The surface keeps its own set of lots it parked. `FarReleaseLot` releases only those and answers false for any other lot. | Keeps the docs/351 §2 order rule: the surface cannot release a lot FO parked. |
| Q14 | Keep `Unregister` and `ReportVersionMismatch`. | Clean quit and tests need `Unregister`. The mismatch report only logs. |
| Q15 | `EvalSim` returns state only. Drift for `fromTick .. toTick` is a later call. | Smallest surface. Drift has no caller yet. |
| Q16 | `Cfg` is an explicit argument (sixth parameter). `EvalSim`, `Version` and `TraceFormat` may be called off the sim thread. | Reproducible offline and with `farsim` off. They read no game state. |
| Q17 | Yes. With the sim-thread internal call missing (old ts3native), every native call answers "not available". Managed calls are unaffected. | Fails closed. |
| Q18 | `Selected` is a Sim-only answer. The selected Sim's lot answers `Household` (exempt). | The lot is exempt either way. One meaning per answer. |
| Q19 | (a): ts3fixes pushes a mirror per generation (scope of the asked ids, the parked set). Native answers 0 when the mirror is not current. (b) is rejected, and (c) is the fallback until (a) lands. | No existing code calls script from native for this. A stale mirror fails closed (Q2). |
| Q20 | Golden vectors stay source literals in `FarSimTest.cs`. The test hashes its own file. | No test edit outside the plan's file list. |
| Q21 | Four jobs: the plan §7.3 three, plus one `HouseholdToo=1` job (plan §7.2). | The far rules ask for one `HouseholdToo=1` job per correctness queue. |
| docs/365 | The list of private copies this surface replaces is added when docs/365 reaches main. It does not block step 2. | The list names callers. It does not change the calls. |

### 15.1 Review changes (2026-12-03) and how step 2 builds them (2026-12-04)

The maintainer's FX-1 review (issue #841, 2026-12-03) asked for seven changes. They override §15 where they differ.
Version 1 is built with all of them; nothing is run in game yet.

| # | Change | Built as | Overrides |
|---|---|---|---|
| 1 | `ScopeOfLot` answers only `Household` or `Unknown`. `FarLotExempt` misses route destinations, lots near household Sims, the camera lot and owned property away from home, so "not exempt" does not prove a lot may go far | `FarSurfaceCore.LotScope`; `ScopeOfObject` follows (`ObjectScope`: `Household` on a `Household` lot, else `Unknown`) | Q1, §6 "else `Other`" |
| 2 | Park and release answer "not available"; no set of own parks. A park under FO's owner tag without FO's state freezes far timers instead of computing them, and FO and the surface could release each other's parks | `FarSurface.FarParkLot` / `FarReleaseLot` answer false and count "not available"; nothing reaches `FarHold`; `FarIsLotParked` and `FarIsSimHeld` stay reads | Q5, Q9 |
| 3 | The native mirror is keyed on the sim tick, `lhLotGen` / `lhWorldGen`, the switch generation, the selected Sim and the household, and is never pushed while paused | §9 "Mirror": `FarSurfaceCore.Mirror` / `Key` (ts3fixes), `far.cpp` (ts3native) | Q4 for the native side, Q19 |
| 4 | A scope query never loads a Sim back in; `ScopeOfDesc` for stored descriptions | `ScopeOfSim` walks the households in memory and never calls `SimDescription.Find` (another owner of `Find` could load a stored Sim); `ScopeOfDesc(SimDescription)` answers §6 rows 2-8 from getters of the description the caller holds; the self-test forbids `Find` and any instantiate call in `FarSurface.cs` | Q0 in part: a store-evicted Sim no longer always answers `Unknown` |
| 5 | `EvalSim` runs off the sim thread only on recorded inputs | inputs that implement `IFarRecordedInputs` are a recording; any other `IInputs` off the sim thread is refused before it is asked and counts as a wrong-thread call | Q16 in part |
| 6 | `EvalSim` refuses seed 0 and drops records from another seed | `worldSeed == 0` is refused (0 is `WorldSeed()`'s "not available"); a `FarSimSnap` whose `Seed`, a recording whose `RecordedSeed`, or a `Cfg` whose non-zero `WorldSeed` differs from the argument is dropped before any input is asked; a snapshot never stamped (0) is dropped | - |
| 7 | Doc fixes | §4 rewritten to §15; "off-thread readers get 0" stated in §4 and §9; the 8 counter slots reserved in §10 | - |

Left open, not decided here: whether docs/359 or Atlas MH-5 owns `SimDescription.Find`. Call 14 answers false (Q12)
and the surface never calls `Find`, so either answer fits version 1.

Readings made while building, for the next review:

- **Q17.** With the sim-thread internal call missing the surface cannot tell the thread, so every sim-thread managed
  call answers n/a as well as every native read. `Version`, `TraceFormat`, `ReportVersionMismatch` and `EvalSim` on
  recorded inputs are the managed calls that are unaffected.
- **Same-tick changes.** ts3native checks its half of the key (sim tick, `lhLotGen`, `lhWorldGen`, live state) at
  every read. The switch generation, the selected Sim and the household are checked by ts3fixes at every managed
  scope call. If one of those three changes inside one sim tick and no managed scope call follows, native keeps the
  old rows until the tick ends. Closing that needs a native read of the selected Sim or a hook on the selection.
- **New names.** `FarSimSnap.Seed`, `IFarRecordedInputs` and `ScopeOfDesc` are not in the 11-29 interface.
- **Cost.** `ScopeOfSim` walks every household's member list per call; `ScopeOfDesc` is a few getters. An index by id
  needs the `Find` owner decided first.
- **Lost counts.** The game's mscorlib has no `Interlocked`; a count made on another thread can be lost in a race.

## 16. Clouded load needs (2026-12-04)

Read from the clouded-load design (docs/370 and its P2 handoffs on branch `wip/feature/clouded-load-1204`, PR #877;
rules in `CloudedCore.Decide`). A clouded lot is a lot that is not loaded yet. `CloudedCore` decides whether a lot
may be clouded; the surface answers the Sim side of those rules. Nothing of the clouded lane is built here.

| Clouded question (docs/370 §2 rule) | Version 1 answers | Waits for |
|---|---|---|
| Is the household state known (rule 2)? | every scope call answers `Unknown` for every id while no Sim is selected | - |
| May the Sims who live on a clouded lot be far (rules 12, 13: residential, a household lives there)? | `ScopeOfDesc` per member of the lot's household, with no object and nothing instantiated: all `Other` = no household reason against clouding; any `Household`, `Selected` or `Unknown` = must-load | residents that live as far Sims with no object: FS-5 (one-instance guard), FS-6 (ownership table), FS-7 (go-far / go-live) |
| Scope of a Sim bound for a clouded lot (rule 10; P4 "household Sims' destination lots load at once") | `ScopeOfSim` / `ScopeOfDesc`: `Household`, `Selected` or `Unknown` = load the destination at once; `Other` = the NPC may wait or route around. Who is bound for the lot stays clouded's own scan (rules 10, 10b) | - |
| Where is a far Sim (no object), and when must its lot be in? | `EvalSim`: state, place (lot id) and next block start at a tick, on recorded inputs, also on a worker thread | a persistent seed: `WorldSeed()` is 0 until the sidecar exists (docs/343), so the caller brings its own non-zero seed, stamps its records with it, and they do not survive the session. Go-live of that Sim when the lot pages in: FS-7 |
| Is this lot household scope? | `ScopeOfLot`: `Household` adds a must-load reason, `Unknown` says nothing. Never `Other`: `CloudedCore` rules 3-9 stay the lot rule | FO's lot rule (docs/350 §4.3, FO-4) before a lot can answer `Other` |
| Cache key for the per-tick re-decide | `ScopeGeneration` (one sim tick; new on every paused call) | a hook-driven generation (Q4) |
| The same from native code (`clouded.cpp`) | `ts3native_far` reads of the ids ts3fixes answered in the current generation; 0 otherwise | - |
| Hold a resident while its lot is clouded; park a clouded lot's timers | not in version 1: `FarIsSimHeld` is false, park and release are "not available" | FS-8 (held alarms), FO-4 (parked lots with FO's state) |
| A Sim with no `SimDescription` in memory (tiers with no EA object) | `Unknown` (Q0) | the package that makes such tiers registers their scope: FS-16 .. FS-19 |

Short: version 1 lets the clouded lane ask "may this lot's people be far?" and "when does a far Sim need this lot?"
without creating or loading a Sim. It cannot make a Sim far. The next package that unblocks clouding an occupied
home lot is FS-5, then FS-6 and FS-7 (the first build in which a Sim without an object stays far); FO-4 follows for
parked timers.
