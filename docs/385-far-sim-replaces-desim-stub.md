# 385. Far-Sim replaces the unload de-instantiation stub (design, built §8)

2026-12-07. Design; built 2026-12-07 on `feature/fardesim-swap-1207` (§8, switch `unloaddesimfar` default off, NOT RUN). Branch `import/dalexlol-1207` (Dalexlol PR #977 far stack
imported on `merge/clouded-1207`). Decision: Rodney 2026-12-07, "the farsim should trigger first (de instantiate sim)
before the lot is paged out". Rules it builds on: docs/370 §42 (Sim-blocked unload, the stub), docs/900 (FX-1 far call
surface), docs/340 / 345 / 355 (far-Sim state machine, go-far and go-live), FarSimT4.cs (FS-16, T4 placeholder).

## 1. Short answer

Every unload path already goes through one module, `UnloadDesim.cs`. Its `ClearArea(lot, reason, clouded, out refs)`
decides per Sim and starts the stub (`UdStart`: EA cancel, walk off-screen, EA fade-and-destroy). The swap keeps that
module and its two entry points (`ClearArea`, `BeforeEnter`) and changes one step inside `ClearArea`:

1. For each non-household Sim the stub would touch, ask far-Sim first: `FarSurface.TakeForUnload` (new, FX-1 version 2).
2. Far-Sim de-instantiates the Sim into the far model (SimDescription and household kept, far record written, Sim
   object destroyed with no placeholder on the unloading lot).
3. `ClearArea` answers "may unload" only when far-Sim confirms every Sim it took (`FarSurface.UnloadConfirmed`) and
   every stub fallback has finished. Until then it answers "keep loaded" ("far in flight"), and the scan retries on its
   next pass (once a second today).
4. A Sim far-Sim refuses goes to the stub as today (§5). Household, selected and unknown-scope Sims are never offered to
   far-Sim and never touched; they keep the lot loaded (unchanged stub rule, `UnloadDesimCore.Classify` kKeep).

## 2. Call sites (all through the shared module)

| Path | Call site (on `merge/clouded-1207` 47e887574 + import) | Today | After the swap |
|---|---|---|---|
| Born clouding (live scan of an NPC-home refusal) | `CloudedBorn.cs:1346` -> `UdLive` `UnloadDesim.cs:258` -> `ClearArea(lot, "born", true, ..)` `:264` | stub | far first, stub fallback |
| Born houseboat units | `CloudedHouseboats.cs:96` `HbDesim` -> `UdLive` (by reflection) | stub | same as born |
| Re-cloud | `CloudedRecloud.cs:1031` `ClearArea(lot, "recloud", false, ..)`; `:1032` re-checks "desim in flight" | stub | far first; `:1032` also waits on `UnloadConfirmed` |
| Street cloud (docs/372) | not built; must call `ClearArea(lot, "street", ..)` per lot of the street | - | same |
| Layered tile page-out / Atlas paging (Atlas docs/071) | not built; must call `ClearArea` per lot of the tile | - | same |
| Destination rule (a Sim is made for, or sent home to, a clouded lot) | `BeforeEnter` `UnloadDesim.cs:270`, hooks `:289` Instantiate(Lot), `:295` InstantiateOffScreen, `:303` Instantiate(Vector3), `:315` MakeSimGoHome | pages the lot in | unchanged; also covers far go-live (§4) |
| Per-frame driver | `UdTick` `UnloadDesim.cs:239` from `CloudedBorn.cs:1391` | polls walk-offs | also polls far pendings (timeout §5) |
| World reset | `UdReset` `UnloadDesim.cs:267` from `CloudedBorn.cs:297` | clears stub state | also `FarSurface.UnloadCancelled` for every lot in flight |

The swap is one new private method in `UnloadDesim.cs`, `UdHandOff(Sim s, Lot lot, string reason)`, called in place of
`UdStart(s, lot)` in the `foreach (Sim s in touch)` loop of `ClearArea` (`UnloadDesim.cs` ~line 98), plus the confirm
check next to the existing "desim in flight" count. No caller changes. Future unload paths only call `ClearArea`.

## 3. Interface: FX-1 version 2 additions

FX-1 version 1 (docs/900 §3) has no call that makes a Sim far: `FarParkLot` / `FarReleaseLot` answer "not available",
and FS-7 parks only at its own park point (`FpIdle`, `FarSimPark.cs:126`) on the Sim's own task. Version 2 adds
(owner: Dalexlol, review: us, docs/900 §15 rules: static, never throws, "not available" answer when off):

```csharp
public enum FarTake { NotAvailable = 0, Taken = 1, Pending = 2, Refused = 3 }

// Ask far-Sim to take Sim s off the lot areaLotId before that lot unloads. reason: 1 born, 2 recloud, 3 street, 4 tile.
// Taken  = the Sim object is already gone (T4, no object), its far record holds place and next block.
// Pending = accepted; far-Sim parks and demotes it on its own task within the take window (§5).
// Refused = refuse says why (scope, FsExcl reason, age, career, pregnant, situation, ties, busy); the caller falls back.
public static FarTake TakeForUnload(Sim s, ulong areaLotId, int reason, out int refuse);

// True when no Sim taken for areaLotId still has an object on that lot or a pending take. pending = Sims still in flight.
public static bool UnloadConfirmed(ulong areaLotId, out int pending);

// The unload was dropped (lot stays, switch off, world reset): pending takes for that lot are cancelled; Sims already
// far stay far (normal go-live rules bring them back).
public static void UnloadCancelled(ulong areaLotId);
```

What far-Sim does on `Taken` / `Pending` (inside the far stack, not in the stub module):

- Scope gate first: `ScopeOfSim(s)` must be `Other`. `Household`, `Selected`, `Unknown` -> `Refused` with refuse =
  scope. This repeats the stub's own `UdPlayer` check (a Sim of unknown scope counts as household).
- Forced go-far: the FS-7 park with a new forced reason `unload` (like FS-9's forced `observed`), so GF2/GF3 (safe
  point, unseen) are still met on the Sim's own task, but the record does not wait for the T3 dwell. A seen Sim: the
  caller has already started the stub's walk-off (EA cancel + Go Here off the lot); far-Sim takes it once unseen. It
  never pops a Sim in view (2 s seen-NPC ceiling stays the stub's EA fade).
- Immediate T4 for unload: the FS-16 demote without the dwell (`T4AfterMin`) and **without a placeholder on the
  unloading lot**. The placeholder (P3, `Sim.Placeholder` on the home lot) is itself a lot object; on a lot that is
  paging out it must not exist. The far record keeps the Sim's position and home lot; go-live rebuilds through EA's
  `SimDescription.Instantiate(Vector3)` as Placeholder.Rematerialize does, which passes the destination rule (§4).
- Residents and visitors alike: a resident of the unloading lot becomes a far resident of a clouded home (docs/900 §16
  row "May the Sims who live on a clouded lot be far"); a visitor's far record takes its next block (home, work, venue).
- Never writes far state into the .sims3: the FS-7 / FS-16 save flush rebuilds every far Sim before EA's save
  (`DisposeSpread.cs` save hook: `FpSaveFlush`, `FarSaveFlush` after the clouded page-ins). A far Sim whose home is
  clouded rebuilds after the page-in step of that save hook (order already fixed in the import: page-ins, then far
  flush, then EA's save).

## 4. Go-live (the reverse direction)

- A far Sim whose next block is on a clouded lot: far-Sim rebuilds it with `SimDescription.Instantiate(Vector3)` /
  `Instantiate(Lot)`; the stub's `UdDescHook` (`UnloadDesim.cs:285-308`) runs `BeforeEnter` first and pages the lot in
  synchronously. Nothing new is needed for T4 Sims.
- An FS-7 parked Sim (hidden object, T3) is restored by unhide, not by instantiation, so it does not pass the hooks. Rule:
  `TakeForUnload` never leaves a T3-parked Sim on the unloading lot (it ends in T4 or is refused). FS-7's restore
  (`FpRestore`, `FarSimPark.cs:306`) asserts that the Sim's `LotCurrent` is not clouded (count + log, must be 0).

## 5. Fallback when far-Sim refuses or is late

| Answer | Stub action | Lot |
|---|---|---|
| `NotAvailable` (switch off, surface v1, far stack off) | today's stub for every Sim (`UdStart`) | as today |
| `Refused` (FsExcl reasons, elders, teens and younger, Medical / LawEnforcement careers, pregnant, in a situation or service, carried / carrying, role Sims) | `UdStart` for that Sim: EA cancel, walk-off if seen, EA fade-and-destroy once unseen; SimDescription and household kept | unloads after the fade, as today |
| `Refused` with refuse = scope (household, selected, unknown) | never touched; `ClearArea` already classed it kKeep | stays loaded |
| `Pending` longer than the take window (proposal: 3 sim-minutes, or 2 s real while seen) | `FarSurface.UnloadCancelled` for that Sim's take, then `UdStart` | unloads after the fade |
| Error / throw inside the far side | counted, treated as `Refused` | as `Refused` |

So the stub stays as the fallback, never as a second path that races far-Sim: one Sim is either taken by far-Sim or
handed to the stub, never both (`UdHandOff` records which, keyed by Sim id).

## 6. Switches and order of turning on

- New ts3fixes switch `unloaddesimfar` (default off): `UdHandOff` asks far-Sim only when `unloaddesimfar`,
  `unloaddesim`, `farsimt3`, `farhold`, `farsimt4` and `[Far] Surface=1` are all on; otherwise it is the stub.
- FS-16 (`farsimt4`) is pending the RX-9 sign-off (docs/922 draft, PR #978). Until signed, `unloaddesimfar` stays off
  and the stub serves every path.
- Counters: reserve a ts3fixes block for `UdHandOff` (takes taken / pending / refused by reason / timeouts to stub /
  confirms / must-be-0: a household Sim offered, a T3 Sim left on a clouded lot, both far and stub on one Sim).
- Tests (when built): the docs/370 §42 desim repros rerun with `unloaddesimfar=1`, plus three new forced repros: a
  visitor taken far and back on page-in; a resident taken far with its home clouded, rebuilt on page-in at its spot; a
  refused elder falls back to the stub fade. Household / selected Sims on the lot: lot stays loaded (logForbid on any
  touch).

## 7. Open questions for Dalexlol (FX-1 owner)

1. The forced `unload` reason in FS-7 and the no-placeholder T4 for a clouded home: one package or two?
2. The take window: 3 sim-minutes is a proposal; his FS-11 GoFarOpsPerFrame budget decides how many takes per frame.
3. Version bump: FX-1 surface version 2 with `TakeForUnload`, `UnloadConfirmed`, `UnloadCancelled`; version 1 callers
   keep working (the stub reads `Version()` and falls back below 2).

## 8. Built (2026-12-07, branch `feature/fardesim-swap-1207` on `import/dalexlol-1207`, NOT RUN)

Our side builds the FX-1 v2 calls against the #977 far stack (shared interfaces are ours), minimal: no new FS-7 park
reason, no change to FS-16's own demote. Switch `unloaddesimfar` (`kUnloadDesimFar`, default **off**, until RX-9 /
`farsimt4` is signed off). Gate (`UhOn`): `unloaddesimfar` + `unloaddesim` + `cloudedborn` + `Ft4On` (`farsimt4`,
`farsimt3`, `farhold`, `farsimshadow` off) + far driver up (`sFs`); `TakeForUnload` also needs `[Far] Surface=1`.

Interface as built (`FarSurface.cs`, surface version 2, `FarSurfaceCore.kSurfaceVersion = 2`):

```csharp
public enum FarTake { NotAvailable = 0, Taken = 1, Pending = 2, Refused = 3 }
public static FarTake TakeForUnload(Sim s, ulong areaLotId, int reason, out int refuse);  // refuse = UnloadDesimCore.kRef*
public static bool UnloadConfirmed(ulong areaLotId, out int pending);
public static void UnloadCancelled(ulong areaLotId);
```

- `TakeForUnload` (`FarTake.cs` `FxTakeForUnload`): refuse order (pure rule `UnloadDesimCore.TakeRule`, selftested):
  scope (not `FarScope.Other` or `IsPlayerSim`: household, selected, unknown) -> stub owns it (never both, must be 0)
  -> `FsExcl` -> FS-16 age / career (`Ft4AgeOk`, `Ft4CareerOk`) -> seen -> near (inside R_far + 50 m of a viewer,
  `UnloadDesimCore.HoldStays`, counted as seen: FS-16's frame poll `MustWake` KNear rebuilds such a hold at once; 1208n
  bp-clouded-desimfar took one Sim 49 times, `inflight=1`, the lot never paged out). The same rule covers the teleport
  gate trip take (`TgFarRule`) and the arrive take (`CloudedArrive`). Taken: an FS-7 park is dropped first (no T3 Sim
  left on the lot), the reserved vehicle leaves the Sim (FS-16 rule), `UdKeepState` (inventory to the family inventory,
  bed owner released), EA cancel, `SetObjectToReset`, `FadeOut(false, true)`; answer `Pending`. `Taken` is not used
  (EA's fade alarm always destroys a sim-minute later).
- Per frame (`UhTick` from `UdTick`): a gone Sim becomes an FS-16 held record **without a placeholder** (`sFt4Desc`,
  `sFt4Pos`, `sUhNoPh`, the car in `sFt4Car`, `sFt4.Held`), so FS-16's approach / scope / age / wake-first / save and
  switch-off flushes rebuild it through EA's `SimDescription.Instantiate(Vector3)` at its spot; the UnloadDesim
  `PosHook` pages a clouded lot in first (§4). Past `kTakeWindowMin` (3 sim-min) with the Sim still alive: car back,
  `UdStart` (stub), counted as a timeout. The last take of a lot logs `far-confirm`.
- `UnloadConfirmed`: pending takes of that lot = 0. `ClearArea` checks it next to "desim in flight" and answers
  "far in flight N" until then; recloud's `:1032` re-check needs no change (no Sim left on the lot after the confirm).
- `UnloadCancelled`: the lot stops waiting; Sims already fading still end far. `UdReset` (world reset) calls it for every
  lot in flight (`UhReset`).
- `UdHandOff(s, lot, reason)` replaces `UdStart` in `ClearArea`; off -> `UdStart`; a Sim the stub already walks or an urn
  ghost the stub waits on is never offered. Call sites unchanged: born (`UdLive`), houseboat units (`HbDesim` ->
  `UdLive`), re-cloud (`ClearArea(lot, "recloud")`); street cloud and tile page-out must call `ClearArea` (reason codes 3
  and 4 already mapped in `UnloadDesimCore.ReasonCode`).
- Go-live: T4 rebuilds pass the existing `BeforeEnter` hooks. FS-7's `FpRestore` now calls `UhRestoreCheck`: a parked
  Sim restored on a clouded lot pages it in first and counts must-be-0.
- Order rule check: each take records whether its lot was already out; a recloud take that becomes held after its lot
  went out logs `far-order-bad` (must be 0), otherwise counts `ordered`.

Shortcuts (code comments name the upgrade): a seen Sim is refused (the stub walks it off and fades it) instead of far
taking it once unseen (needs FS-7's forced `unload` reason, §7 Q1); a taken visitor rebuilds at its spot on the lot, not
at its next far block; FS-16's `Demotes` counter includes unload takes (our counter `held` separates them);
`FarSimT4Check held` expects a placeholder for every held record, so it must not run in the same world as an unload take.

Counters [6052-6063]: offered, pending, held far, refused scope / excl / age-career / seen, timeouts to stub, cancels,
confirms, must-be-0, errors. Log lines (`UdLog`, capped 200): `clouded-desim: far-take`, `far-held`, `far-confirm`,
`far-cancel`, `far-fallback ... why=<refuse|timeout>`, `far-order-bad`. Harness ops (`CloudedBornCheck`): `farstate`,
`farnpc` (picks via `RcPickNpc`, which ranks NPC homes past R_far + 50 m first; answers `near` when none is, never a hollow hand-off).

Queue `clouded-desimfar-1207` (correctness, BP, NOT RUN, NOT ARMED): repro `clouded-desimfar-bp` = clouded-desim-bp
mark + born games, far stack on (`patches`, `FarSimShadow start`), `farstate` read-back (gate open), `farnpc` (an
eligible NPC on the NPC home `recloud-npc` picks), `recloud-npc`, then `farstate` held >= 1, ordered >= 1,
order-bad 0, timeouts 0, must0 0, errors 0. logRequire: `kUnloadDesimFar` on, far-take (reason=2), far-held,
far-confirm, `recloud out lot=`, `far surface v2 on`; logForbid: household-touched, far-order-bad, far surface error,
farsimt4 must-be-0. `scriptErrorsMax: 0`. The `farstack-pr-1206` queue pins `far surface v1` read-backs: repin it to
v2 if it ever runs on a build with this branch.

## 9. Far-stack step 3: FO-6 as a check-only oracle for the page-in catch-up (2026-12-11, `feature/far-fo6-oracle-1211`, NOT RUN)

docs/410 far-stack-reuse §7 item 3 / §6 L2 (that study lives on dev `docs/far-clouding-merge-1210`; its number clashes with
docs/410 clouded-test-speed on this line). Credit: the models are **Dalexlol's** FO-6 named object models (FarObjClasses.cs,
public PR #977) and the row readers his FO-7 `FaModelRow` (FarApply.cs). We only call them; no far-stack file changed.

What it does. Switch `fo6oracle` (`kFarFo6Oracle`, debug, default OFF in source, tuning XML and every set; on per test job
through `fixesOn`). In `CxRun`, after the household / unknown-scope exits and before the replay, `Fo6Pre` walks the lot's
object timers once. A timer whose callback class has an FO-6 closed form that the oracle can read back (PreparedFood
spoilage, ServingContainer dirt, TrashPile age; LitterPile, plants, spawners, fishing spots, trees left out) gives a model
row through `FaModelRow` with its due tick; `Fo6OracleCore.Far` advances a copy to the page-in clock. In `CxEnd`, after
the replay, `Fo6Post` reads EA's state (food quality stage 0-4, `IsDirty`, `TrashPileAge`) and logs
`fo6-oracle: lot=0x.. class=C obj=0x.. ours=N far=M diff=N-M` for each object that differs and one
`fo6-oracle: lot=0x.. rows= equal= differ= refused=` per lot. An object the catch-up destroyed or that cannot be read
counts as refused.

Check only [verified, code + selftest wiring]: no alarm, field or object is written; the FO-6 edge trace
(`FarObjClasses.Hash` / `Edges`) is put back after each model call. Household rule: it never runs on the active household's
lot or with no active household (`CxRun` returns first), and an object held by a player Sim (`GcHeldByPlayer`) is skipped
as refused. `HouseholdToo` is not read.

What a diff means. Not a bug by itself. The catch-up's policies differ from EA's full timeline on purpose: GC-9 once-fire
gives one spoil stage where FO-6 gives two or more, the docs/403 end-state items set a damped state, the 3:00 venue cleanup
(G6) throws food and dishes out (refused, not differ). The oracle makes those deltas visible per class so the G2/G3 lanes can
judge them against EA's model instead of hand-written numbers. docs/410 §6 L2 planned this as "selftest only" against the
G2 decay lane; G2 is not built and its classes (terrarium, fountain, ice cream, egg, vomit, crystal plant) have no FO-6
model, so the oracle compares with what is built: `CxRun`'s results at page-in.

Counters: none. The maintainer counter blocks are full (`registry.ts reserve fixes 4`: "0-1999, 6000-6999 are full"); the
summary line carries the counts. A block is Rodney's decision.

Offline proof: `tools/selftest/fo6oracle` (unit cases: agree, the once-fire delta `ours=1 far=2 diff=-1`, dish left clean,
trash Old / Ancient boundary, litter and unchecked classes refused, trace restored; wiring: switch off, XML False, hook
after the scope exits and before the replay, post in `CxEnd`, the runtime file contains no write; 8 core mutants killed).

Queue `ea-fo6-oracle-1211` (correctness, EA laptop, NOT RUN, NOT ARMED): Moonlight Falls full clouded sweep
(`clouded-sweep-mf`, an EA-half world) on the EA set `far-fo6-oracle-1211-ea169` with `fixesOn: fo6oracle`; requires the
fo6oracle summary line at least once and the version read-back, forbids `fo6-oracle: ... pre threw` and the household /
script-error lines of the base sweep. `scriptErrorsMax: 0`. Diff lines are logged, not forbidden.

Shortcut: a sweep's page-ins follow short clouded spans, so few timers are overdue; a long-dt job (sleep a sim day with
lots clouded) is the upgrade once the first run shows rows > 0.

EA set `far-fo6-oracle-1211-ea169` (built against the EA 1.69 assemblies, registered in docs/data/builds.json): asi
e0b76451ffde (ts3native 0.36.341-cc1208y, native unchanged from 1208y), ts3fixes 53dac0bbfa16 (fo6oracle off), ts3fixes
`-fo6on` dfbd9833bf23 (kFarFo6Oracle on, test job only), ini b422624a6bba, agent f9d40b51958b (`fo6oracle` in the patch
names list).
## 9. Takeover S3/S4/S6 + NPC homes built (2026-12-11, branch `feature/far-sim-takeover-1211`, NOT RUN)
Design docs/410 far-stack-reuse §4.1, §4.4, §6 S3/S4/S6. Counters 6275-6278, ledger docs/51 §815. Builds
`ts3fixes.package.far-sim-takeover-1211` (sha 1c1d0617), `ts3agent.package.far-sim-takeover-1211` (95c49eb8), native
`clouded-cost-1208y-hb1`.
- **S3 wake radius** (`unloaddesimfarwake`, ON, inert while the far gate is closed): `UnloadDesimCore.WakeCm` wakes a held
  no-placeholder take on the clouding radius (`kCldFarM` 250 m) instead of R_far; used by `UhHoldStays`, `TgHoldStays`, the
  re-cloud far NPC pick and `Ft4Frame` (FarSimT4.cs, Dalexlol's FS-16 file, 4 lines, for his review). Counter 6275.
- **S4 visitors held at home** (`unloaddesimfarblock`, **OFF**: S4 needs a liveness check (docs/1002 G4); the liveness audit inferred it cuts NPC-lot visits short, so it ships off until it passes `world-liveness-s4-1211`; the farfirst repros turn it on): `HoldAtHome` holds a taken visitor at `LotHome.EntryPoint()`;
  a later TG visit moves the hold to `TgVisit.Dest`. Counter 6276.
- **NPC homes on save** (`cloudedsaveloadnpc`, ON, needs `unloaddesim` + the far gate): `NpcHomeLift` lists an NPC home as an
  op-4 row in the defer sidecar (household home / property / active lot never; any unknown fact refuses). Counter 6277; mark
  line `; npc-homes=N` at the end. At load `UdReinstate` sends clouded-home residents to `UhHoldAtLoad` (T4 record, no
  placeholder, at home); count line ` far-held=N`. Counter 6278.
- **S6 `farfirst`** (OFF): defaults farsim, farsimt3, farsimt4, farhold, farsimoneinst ON; still needs ts3native `[Far] Surface=1`,
  Dalexlol's RX-9 sign-off and the S5 runs.
- **Save barrier** (docs/370 §10.2): retry, then refuse. A normal save retries a lot that did not page in synchronously
  (`CloudedCore.SaveRetry`, 10 s ceiling) and is refused (EA's save-failed message, old file kept, one log line naming the lots)
  only if it is still out; travel saves unchanged.
Household: every new rule goes through `HhExempt` / `Fixes.HouseholdExempt`; household, selected and unknown-scope Sims are
never taken, held or listed; household homes are never on the NPC-home list.
Tests: unloaddesim selftest 58/58 mutants killed; householdexempt 72/72 (save retry: retry succeeds -> saved, retry fails ->
refused, travel -> saved). Queues (dry-run, not armed): `clouded-far-gate-fst1211`, `clouded-desim-save-fst1211`,
`clouded-savematrix-fst1211` (8 jobs; `sm-{bp,sv}-saveload-npc-equal-fst` and the `farfirst` variant need RX-9 sign-off;
`bp-sm-oldsave-fst` needs the `Baseline-BP` harness save back in Saves/ on this machine).
**Static review** (diff vs docs/410 §6): S3 radius only shortens the wake distance for no-placeholder holds (placeholders keep
R_far); S4 changes only flush / story wakes; NPC-home rows ride the existing op-4 sidecar path (no save-format change); save
retry adds wall time only to a normal save that would otherwise be refused. FarSimT4Core.cs unchanged.
**Pre-mortem:**
- More takes accepted at 250 m: the held Sim rebuilt at 250 m pages its lot in at the clouding radius (no extra churn) [inferred, I-815-1].
- A deferred NPC home not in the born index at the reinstate pass: residents stay de-simmed as today [verified read, I-815-3].
- `farfirst` read before tuning applies: farsim/t3/t4/farhold/oneinst are read at world load / per switch gen [verified read, I-815-4].
- A lot that still fails after 10 s: the save is refused, the player sees EA's message and can save again; no loss [I-815-6].
- The retry spins the main thread for up to 10 s during the save (the save blocks anyway) [inferred].
