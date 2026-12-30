# Handoff: route-frames-e-1228 (branch bugfix/route-frames-e-1228, base 5b295e701)

Leftovers of the route-frames fix (groups A and B). Not run in game, not merged; needs a fold with A and B.

1. `LiveMeta` (AutLive.cs): fixed. The frame holds a `SaveHold` number (token on the pooled `LiveSearch`, no wrapper object) across
   `Simulator.Sleep(0)` and the game's B13 (`MetaOrig`, which also yields). Helpers that never sleep read the record; `finally` drops the
   token on every exit. `BestScores` and the dry snapshot moved to fields of `LiveSearch`. Record gone (a load) = the game's own search.
   `waitinglocals` strict list now has `::LiveMeta`; the old body fails it (locals `LiveSearch`, `Request`, `AutLiveCore.Heap`) [verified].
2. `CsHonk`, `CsSkip` (Batch589Logic.cs:407-408): no change. They only call `DoCarpoolPickupAndDropoff::Honk` (sound start) and
   `CheckIfSimShouldSkipCarpool` (land-connection checks through `StreetParking::ParkingIsOnSamePieceOfLand` and
   `Terrain::ArePointsConnectedByLand`); no `Simulator.Sleep` or route plan in those (EA 1.69 IL, Sims3GameplaySystems.il) [verified in
   IL; that the engine call `World::ArePointsConnectedByLand` does not yield is inferred]. So no frame of ours is on a saved stack there.
3. `SemRoutable(RoutableCacheHook, ...)`: kept. Its only callers are `RoutableCacheHook.RoutableCheck` (FewerPlans.cs:89-96) with `this`,
   so the saved stack already names the class as that caller's method class: another parameter type removes no name from a save. It would
   also change the method's signature for older saves. The value is the game's `Sim`. Same for `LiveMeta(AutMetaHook h, ...)`: the class is
   already the class of `MetaHook` below it, and `MetaOrig` needs that type.

hookbodies: PASS with no new allow.txt line (LiveMeta is not a compared hook body) [verified].
Tests (singly): build 1.67 and EA 1.69 refs, waitinglocals, hookbodies, saveaudit, householdexempt, autlive, autshadow, autqueue,
autonomyfix, savehold PASS. oldframes: the `FarthestHook` closure rows (`b__374@v0.3.5`, `b__3a4@v0.3.6`) did come from this branch line (76437a375 moved
the lambda into `FarthestSorted`). Fixed: a released save CAN hold that frame, so the body of v0.3.5 to v0.3.7 is kept verbatim as
`FarthestHook_v036` (it replaces `FarthestSorted`), no allow line. Why it can [verified in the managed code, not in a save]: the
closure is the only compiler class of `FarthestLotHook`, which `PersistedClass.Init` accepts (docs/1016 §18, docs/51 I-873-4), and
the `Entry` local is still null on a cache miss, so no value refuses the task. It needs the default-off `kFarthestLotSorted` on.
The kept body is on the waitinglocals ratchet again (known-offenders.txt), as the release had it under its old name.
The two "restart once" lines of `FarthestHook` left hookbodies/allow.txt.
Left in oldframes: `CbTask.Simulate@v0.3.5` and `@v0.3.6` (from the base; allow lines are on merge/clouding-release-1228, lines
31-33) and two unused allow lines, `Fixes.LiveMeta@v0.3.5` (item 1 rewrote that body, so its v0.3.5 frame now drops [inferred]) and
`RouteBackoffHook.AsyncKindStart@v0.3.5` (source not touched after the base); both open.
Merge note (review): in tools/selftest/waitinglocals/run.ts near line 151, against D4 and D1, keep this branch's
`'Ts3Fixes.Fixes' + n` form and prefix the other branches' unprefixed names with `+`; else the names match nothing.
No selftest-all, gate or game run.
