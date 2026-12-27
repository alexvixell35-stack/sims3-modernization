# Handoff: clouded load P2 managed half, queue, P3 (2026-12-04, third agent)

Branch `feature/clouded-load-1204`. Built in this lane: native core `native/ts3native/clouded.cpp` (`[Clouded] Born=0`,
`Verbose=0`), selftest `clouded-test.h` (`selftest.exe --clouded` runs it alone; 2 mutation proofs: active-lot refusal,
reload plan), build `native.clouded-p2-1204` (sha256 a1cb1d942528...). Atlas switch-over note:
`docs/handoff/clouded-atlas-switch-1204.md`. Counters reserved: ts3fixes 1980-1987 (`fixes-1980`), ledger docs/51 §660.

NOT built (next lane, in order): ts3fixes `cloudedborn`, the queue, P3. Native Born=1 does nothing on its own: without
the managed mark no skip list exists, so the native build is inert even when switched on.

## 1. ts3fixes `CloudedBorn.cs` (switch `cloudedborn`, tuning `kCloudedBorn` false; vacant rows only with `kCloudedVacant` false)

Native API (`Ts3Fixes.CloudedNative`, `[MethodImpl(InternalCall)]`, u64 as `uint lo, uint hi`): `int Version()`,
`int Count()` (-1 not live), `ulong Id(int i)`, `uint Expect(lo, hi, int what)` (0 count, 1 census, 2 worth, 3 flags),
`int PageIn(lo, hi)` (0 ok, -1..-8 refused, -7 foreign objects, -20/-21 partial), `int Done(lo, hi, int rc, int censusOk)`,
`int Mark(int op, lo, hi, uint count, uint census, uint worth, uint flags)` (0 begin, 1 add, 2 write, 4 clean),
`void Clock(gLo, gHi, tLo, tHi)`, `int Open(string world, gLo, gHi, tLo, tHi)`, `int Quit()`, `int LotCount(lo, hi)`,
`void Log(string)`. Call none of them before viewer code 38 answers 1 (`ViewerSend(38, 0)`, as UnseenTable code 25).

- World load finished: `Clock` then `Open(GameUtils.GetCurrentWorld().ToString(), guid, SimClock.CurrentTicks)`.
- Every tick (one-shot alarm or the existing poll): `Clock(guid, ticks)` (the save hook reads them), then for each born lot
  build live facts with `CldFacts` (CloudedCensus.cs) and page in at once when `CloudedCore.Decide(f, vacantLater)` is not
  cloudable (household home / property / near / referred / Sims on it / unknown scope). Rule 2 (no active household) =
  page in (unknown counts as household); measure what this costs on a new game before relaxing it.
- Otherwise page in nearest first (`CloudedCore.RectDist` to the camera), at most one lot per tick in P2 (P3 budgets it).
- After `PageIn`: census check (count via `LotCount`, class census as Atlas `Born.ClassCensus`, worth via
  `World.GetLotWorth`), then `Done(id, rc, ok)`; rows with flag 4 (refill) pass with counts recorded anew.
- Mark: after a first-visit load (new game) with no skip list, `Mark(0, anyLot)`; for each lot with
  `Decide(staticFacts, vacant)` cloudable, where static facts set household-near / camera-near / active / home to No
  (they are re-decided live at load), `Mark(1, id, count, census, worth, vacant ? 2 : 0)`; `Mark(2)`.
- Vacant homes (flag 2, only with `kCloudedVacant`): page in all vacant born lots while `GameStates.IsEditTownState`;
  `EventTracker` listener `kMovedIntoLot` (sent inside `Lot.MoveIn` after `mHousehold` is set) pages that lot in
  synchronously; `kBoughtProperty` pages the bought lot in; live facts cover occupied / owned next tick. Gap: real estate
  pricing before a buy and `LotManager.SelectRandomLotForNPCMoveIn` have no pre-hook ([inferred]: vacant lots with a
  mailbox are already pinned by rule 16, `Mailbox` is a pin class, so only lots without one can be vacant-later).
- Counters 1980-1987: marks, page-ins ok, page-ins failed, refills, vacant forced loads, manifests read, unknown-scope
  page-ins, census differs. World quit: `Quit()`.

## 2. Queue `tools/harness/queues/clouded-p2-1204.json` (SV + BP, Bin state apex, BP 10 min)

New game from the menu (`save: "menu"`, `run.profile.loadWorld: "<world>.world"`), twice per world (first load marks,
second load is born). Read-back `[Clouded] Born=1` (`clouded: born version 1 Born=1`) and `kCloudedBorn`;
`scriptErrorsMax 0`; household untouched. Jobs: born load + must-load lots present (`clouded: born list ... lots=N`,
census lines); fill-in (`born pagein-native ... census=ok`, `left=0`); save mid-fill then reload (`manifest-written`,
`manifest-read`); vacant move-in forced load (forced repro); world-file-changed refill: MANUAL (no queue key swaps a
world file; the refill path is covered by `ClReloadPlan` in the selftest). Dry-run must show 0 WARN.

## 3. P3 (progressive load under `CloudedBudgetMs`)

Port Atlas `loadera.inl` (decode-ahead worker + per-tick init budget) into `clouded.cpp`. A multi-tick page-in needs the
save gate: `ClSavePre` must drain or refuse while `g_clReq` is set (today a page-in is one synchronous script call, so no
save can overlap).
