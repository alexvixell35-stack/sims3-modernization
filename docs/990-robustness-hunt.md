# 990. Robustness hunt: unchecked derefs, swallowed errors, stale references, subscriptions and growth

2026-12-04. Static hunt with new Roslyn and CodeQL tools over EA gameplay code (decompiled, outside the repo) and our own
code (`mods/ts3fixes`, `mods/ts3agent`, `native/ts3native`), ranked by the hotness of docs/958. Loop shapes are docs/958's;
none are repeated here. Built: one EA bug fix (`placeleak`, default off) and one fix of our own leak (StairFlow, no switch).

Marks: [verified] = read in the ilspycmd decompile (`game-copy/decompiled`) or our source where a tool pointed;
[measured] = tool counts or game runs of this session; [inferred] = concluded from that code, not seen in game.

## 1. Classes and tools (committed under `tools/static/`, our own rules, no EA code)

| Class | What it flags | Roslyn `robust-walker` | CodeQL `codeql-robust` |
|---|---|---|---|
| ASNODEREF | local from an `as` cast dereferenced with no null test in the method; `(x as T).M` | yes | - |
| NULLPROP | deref of a value EA returns null in normal play (`CreatedSim`, `LotHome`, `Occupation`, `School`, `Partner`, `CurrentInteraction`, `Household` of a description or lot, `GetElement`/`GetSkill`/`GetHeadInteraction`/`SimDescription.Find`, `Relationship.Get(.., false)`) with no null test of the same expression or its local | yes | - |
| FIRSTEMPTY | `First/Single/Last/ElementAt/Max/Min` (Enumerable) or `[0]` / `[Count-1]` on a list with no Count/Length/Any of the receiver | yes | - |
| DICTMISS | `Dictionary<K,V>` indexer read with no ContainsKey/TryGetValue of the receiver, outside its own foreach and a try | yes (typed) | `DictIndexerNoKeyCheck` |
| SWALLOW / SWALLOW-HALF | catch-all with no rethrow; HALF = the try sets state (field = true, Reserve, AddToUseList, AddAlarm, listeners, routes, SetPosition...) and no finally or catch undoes it | yes | - |
| STALESTATIC | static field holding a Sim / GameObject / Lot / SimDescription / Household / interaction (or a collection of them), written outside its initializer, never nulled, cleared or replaced | yes | `StaticGameObjectNeverCleared` |
| GROWONLY (-INST) | collection field only ever added to (no Remove/Clear/reassign, never passed on, not count-capped, key not a Type/enum/bool) | yes | - |
| SUBNOREMOVE | `+=` on a static event/delegate or another object's, with no `-=` of the same handler symbol anywhere (lambdas cannot be removed) | yes | `SubscribeNoUnsubscribe` |
| HOOK-NOCATCH | our hook body (a `Patch(...)` replacement) dereferences an EA object outside any try, so a throw aborts EA's method too (receivers that cannot be null are left out: `this` casts, our statics, `new`, null-tested values) | `--ours` | - |
| HOOK-LINQ / HOOK-ALLOC | LINQ, lambdas or new collections in a hook body or a same-assembly helper it calls (depth 2), outside diagnostic branches | `--ours` | - |
| native GROWONLY / UNLOCKED | file-scope STL container never shrunk; a variable-index write to a file-scope array in a thread-starting file with no lock or interlocked op in the function | `native-robust-scan.py` | - |

- `robust-walker` builds one Roslyn compilation per source folder against `game-copy/assemblies` (the folder's own DLL left
  out), so receivers are typed: a `Dictionary` indexer is not a `Hashtable` one, a field's element type is known, a Patch's
  `typeof(Hook)` resolves to the hook method. 95,066 EA methods in 57 s; ts3fixes 9,860 methods in 20 s.
- `robust-rank.py` maps every hit to its method, scores hotness x severity (+1 when CodeQL agrees), marks `patched` (a
  `Patch` target in `docs/data/swap-stack-audit.csv`). Our hooks inherit the hotness of the EA method they replace (the
  walker writes `<out>.hooks`). Severity is cut to 0.3x for a `Definition.Test` that returns false for autonomy first
  (`[player-only]`: only the pie menu runs it) and for nulls that only happen outside live mode (`ActiveHousehold`,
  `ActiveActor`, `SelectedActor`), 0.5x inside a try.
- docs/958's hotness code is now `tools/static/hotness.py`, shared by `loophunt-rank.py` (same scores as before
  [measured]) and `robust-rank.py`.
- ts3native builds only with MSVC, so there is no compile database for CodeQL or clang tooling here; the native scan is
  text-level.

## 2. Hit counts [measured, upstream main `c72e8c62`]

| Class | EA (hot > 0) | CodeQL rows (agree) | ts3fixes (hot > 0) | ts3agent | native |
|---|---|---|---|---|---|
| ASNODEREF | 3,740 (214) | - | 26 (4) | 2 | - |
| NULLPROP | 1,336 (112) | - | 23 (0) | 16 | - |
| FIRSTEMPTY | 198 (9) | - | 1 (0) | 6 | - |
| DICTMISS | 548 (21) | 531 (523) | 20 (3) | 128 | - |
| SWALLOW | 186 (21) | - | 1,845 (165) | 338 | - |
| SWALLOW-HALF | 14 (0) | - | 152 (8) | 20 | - |
| STALESTATIC | 6 (0) | 4 (1) | 9 | 9 | - |
| GROWONLY / -INST | 85 / 164 | - | 13 / 23 | 20 / 8 | 0 (no file-scope STL containers) |
| SUBNOREMOVE | 145 (2) | 128 (93) | 28 | 9 | - |
| HOOK-NOCATCH | - | - | 75 (17); 883 before the receiver rules | - | - |
| HOOK-LINQ / HOOK-ALLOC | - | - | 59 / 203 (23 / 47) | - | - |
| UNLOCKED | - | - | - | - | 13 (46 with unit tests) |

Hotness counts every `Definition.Test` as 4 (docs/958 roots), so most hot EA hits are pie-menu or autonomy tests.

## 3. Hand check and precision [verified]

**EA, top 30 of the first ranking (new, not patched, SWALLOW left out):** 26 false positives (guarded by an equality
with a value the code knows is set, e.g. `a.LotHome == target.LotCurrent`; `HasElement` before `GetElement`; `Count == 0 ||`;
invariants such as a roommate's home or a Sim continuing an invention knowing it; `ActiveHousehold` / `ActiveActor` in
player menus, set whenever live mode runs). 4 real throws, none harmful in play: `Lot.UpdateHouseboats` (`household.HouseholdId`
on an empty houseboat lot, but it only runs when Island Paradise is **not** installed), `Computer.ScrapCurrentComic` /
`ScrapCurrentWriting` tests (`GetSkill<Writing>` is null for a Sim without the skill: the computer pie menu throws inside
the test and hides the entry), `Phone.CallPolice` test (`a.LotHome` of a homeless caller). Precision: real shape 4/30 (13%),
harmful in play 0/30. The rules above (`[player-only]`, the weak nulls, any equality counts as a test) came from this
check; the refined top 30 holds the same 4 real throws, the rest guarded (`HasElement` first, a type test), invariant (`parameters.Actor as Sim` in a Sim-only test) or debug cheats.

Why this matters for the autonomy path [verified]: both catch sites in `Autonomy` (the loop around
`CalculateScoreAndAddToCandidates`, and the random-pick loop that calls `InteractionDefinition.Test` directly) catch the
exception and call `RemoveInteractionForObject` on the lot's (or the inventory's) commodity map, so a test that throws for one Sim takes that interaction away from every Sim on the lot.
`TraitFunctions.NeatTraitCleanHouse` (scored a lot, docs/219) would be such a case for a homeless Neat townie
(`sim.LotHome.LotId`), but its test fails for autonomy first, so it is player-only.

**EA SUBNOREMOVE, static events outside start-up methods (25):** 22 run once per process (hot-install handlers,
telemetry, Gameflow, Passport, DynamicChallengeManager). 3 real: `IPlaceableObject_Place.Run` (§5, built here),
`LotManager.PreWorldLoad`'s `World.OnPortalLockedCallback` and `LoadSaveManager.ObjectGroupSaving` (`LotManager.Shutdown`
removes every other world callback but not these two; already fixed by `lotmgrcallbacks`, docs/611, so this is recall,
not new). The store objects and `UniqueObjectSpawner` per-object subscriptions are docs/192 #2/#3 (known). Recall:
docs/192 #1 (`IPlaceableObject_Place`) and docs/611 were found again without being told.

**EA leaks:** STALESTATIC 6 (`LotManager.sActiveLot` / `sFocusLot`, `Camera.sActiveLotOverride` /
`sCurrentFocusedGreetedLot`, `NpcParty.sLastPartyLot`, `ShoppingModel.sCurrentStore`): real shape (an old world's lot
stays reachable after a world change) but one object each, no growth; not worth a switch. GROWONLY 85: load-time data
tables keyed by content (books, plants, social rules, skills), bounded; 0 growing in play of the 60 read.
SWALLOW-HALF 14: travel and world-switch paths (`GameStates.*`, save/load territory, out of scope) and one-off UI paths.

**Ours (ts3fixes):**

| Class | Checked | Real | Notes |
|---|---|---|---|
| HOOK-NOCATCH | top 6 hot (`UnseenParkHook.AddHook`, `BuffRemoveHook`, `RelGetHook`, `DecayHook`, `GoHomeHook`, `VisitCommunityLotHook`) | 0 | receivers non-null by EA's contract (the hook's own `this`, EA statics, the interaction's Actor); 883 raw hits fell to 75 with the receiver rules |
| NULLPROP / ASNODEREF / DICTMISS / FIRSTEMPTY | 14 (all hot ones + the route hooks) | 0 | guarded in helpers the walker does not follow (`UfPreSim`/`UbwPreSim` test `CurrentInteraction`, `VlKindOf`, `NpSingleUse`, `FrsClean`, `GoodLive`), keys taken from the same dictionary |
| SUBNOREMOVE | 28 | 0 | once per process (`Apply*`, Instantiator), the CAS model's own events (re-subscribed only on a new model), DeadRefs' `TravelComplete` (EA clears the event with the travel data), FireActiveJob (EA's own load fix-up, replayed) |
| STALESTATIC / GROWONLY | 22 | **1** | `StairFlow.sSflUseOf` (§4). Others: check helpers' "used" lists (one entry per check call), capped logs (`kRflMaxRows`), keys bounded by content |
| HOOK-LINQ / HOOK-ALLOC | 10 hot | 0 | pooled lists (`MbTake`), diagnostic-switch paths, event-gated work (door privacy) |

ts3agent (test harness only, not shipped to players): not hand-checked beyond the counts. **Native:** 9 of 13 UNLOCKED
read, 0 real (the caller holds the lock, e.g. `MdtModOf` "Caller holds g_mdtCs"; sim-thread-only functions such as
`TskClass`; worker-only `SatbColdEnter`; fixed arrays with bounds checks). Counter slots: every native array write the
tool flagged checks its bound first.

Overall: 30 EA + 80 ours + 9 native read; 2 bugs built (one EA, one ours), 4 real EA throws with no harm in play.

## 4. Our leak: StairFlow kept every Sim's last portal action (fixed, no switch)

[verified] `StairFlow.SflBefore` (called from the DoPortal hook for stairs, ladders and spiral stairs, whatever the switch)
stores `sSflUseOf[sim.ObjectId] = new SflUse { Action = <portal action>, ... }` and nothing ever removed an entry. Each entry
holds the portal action (its route and Sim), so every Sim that ever climbed stairs in the session stayed reachable after it
was destroyed, and the map grew with every townie spawned. `sSflNoStopActions` also kept an action when a reset skipped
DoPortal's end. Fix: every 256 portal uses (and on `StairFlowCheck prune`), entries whose Sim no longer resolves or has
been destroyed are dropped, then approach flags no entry refers to. Live Sims keep their entries, so stairs behave exactly as
before. Counters 5840 (entries dropped), 5841 (flags dropped).

Proof status: built from code, not yet run in game; smoke run s1501 queued (§6).

## 5. EA bug: every placement stays on two global events (`placeleak`, default off)

[verified, decompiled `Sims3.Gameplay.Abstracts.IPlaceableObject_Place`] `Run` adds this instance's `OnGameStateChanging`
to `Responder.Instance.GameStateChanging` and `OnMapViewEnabled` to the static
`CameraController.OnCameraMapViewEnabledCallback` before it opens the hand tool; nothing in the class removes them
(`Cleanup` only destroys the fake clone). Every placement of a placeable object (sleeping bag, tent, fire pit, hopscotch,
FairyHouse, ...) stays on both events for the session: the interaction, its Sim and the item are never freed, and each
later map-view toggle or game-state change (entering buy/build, the map view) runs `Cancel` on every past placement
(`UserToolUtils.OnClose`, and `LotManager.UnlockActiveLot` again for a placement that succeeded, whose
`mbLockedActiveLot` is never cleared). Same shape as `picniccamera` (docs/566 §5). Known as docs/192 #1 (static only,
never measured); robust-walker SUBNOREMOVE and CodeQL `SubscribeNoUnsubscribe` both report it.

Fix (`PlaceLeak.cs`, tuning `kPlaceLeak`, switch `placeleak`, default off): `Run` runs inside try/finally; afterwards
both handlers of this instance are removed with EA's own `-=` (same target and method). While `Run` is open they stay, so a
map-view toggle during placement still cancels it as before. No household or player-order effect (it runs after the
player's placement ends), so no hh variant. Counters 5842 (runs cleaned), 5843 (errors). Check `PlaceLeakCheck`
(`mark`, `result <runs>` throws when either event grew by the runs, `run` = rule with controls).

Forced repro `place-leak-fix` (repros.json): `place_cancel_loop` runs the game's own `IPlaceableObject_Place` from the
selected Sim's inventory 10 times (hand tool closed after 10 ticks), then `PlaceLeakCheck result 10`.

Proof status: built from code + log evidence (docs/192 #1, both static tools), not yet run in game; forced repro s1500 queued (§6).

## 5a. Siblings of the two confirmed bugs (rules under `tools/static/`)

Each confirmed shape got its own rule, run over EA code and ours [measured]:

| Shape | Rule | EA hits (raw / after filter) | Ours (raw / after filter) | Confirmed |
|---|---|---|---|---|
| §5 interaction `Run`/`Cleanup` adds a handler to a global or long-lived event, file never removes it | `semgrep-robust/run-sub-in-run.yml` + `robust-sub-sibling.py` | 18 / 3 | n/a (our hooks are covered by SUBNOREMOVE, §3: 0/28) | 2: `IPlaceableObject_Place` (placeleak) and `Trampoline+Play` (new, below) |
| §4 map keyed by an object or SimDescription id, file never removes or clears it | `semgrep-robust/objid-map-no-remove.yml` + `robust-objid-sibling.py` | 237 / 15 | 131 / 4 | 0 new: EA hits are locals or situation/stand fields freed with their owner; ours are locals and `sHrTrapped` (cleared by `HiddenRoomChecks`, check-only) |

The other §5 raw hits were `x.Points += n` arithmetic (dropped by the handler filter) or files that remove the handler
(`PicnicBasket`, already `picniccamera`; `BandInstrumentSituation`; `TreasureChest`).

**`Trampoline+Play` (`trampolineleak`, default off).** [verified, decompiled `Sims3.Gameplay.Objects.HobbiesSkills.Trampoline+Play`]
`Run` adds `TrampolineSkill_SkillLevelUpEvent` to the Sim's Trampoline skill `SkillLevelUpEvent` with `+=`; `Cleanup` never
removes it, and the skill's `callbackObjects` list (which `Skill` uses to rebuild handlers) is not used, so only a skill
`DoReset` clears it. Every trampoline play stays on the Sim's skill for the session (the interaction, the trampoline and the
released state machine are kept), and each later Trampoline level-up runs the handler of every past play
(`SetParameter` on state machines whose driver was released) before `Skill.SkillLeveledUp`. Whether that native call throws
on a released driver is not proven; the leak is. Other EA skill users (`Xylophone`, `MusicalInstrument`, `TeachToWalk`,
`PottyChair`) pair `RegisterForSkillLevelUpEvent` with `UnRegister`. Fix (`TrampolineLeak.cs`, tuning `kTrampolineLeak`):
`Cleanup` runs inside try/finally, then this instance's handler is removed with EA's own `-=`. The running play keeps its
handler, so its level-up reaction is unchanged; no household or player-order effect. Counters 5844 (removed), 5845 (errors).
Check `TrampolineLeakCheck` (`run` = rule with controls; `result` throws when the selected Sim's skill holds a handler of a
play that no longer runs). Forced repro `trampoline-leak-fix`: the active Sim plays a bought trampoline twice, each
cancelled, then `result`.

Proof status: built from code + static rule evidence, not yet run in game; queued as s1505 (§6).

## 5b. EA bug: computer Scrap tests throw for a Sim without Writing (`scraptestnull`, default off)

[verified, decompiled `Computer+ScrapCurrentWriting+Definition` / `Computer+ScrapCurrentComic+Definition`] `Test` reads
`GetSkill<Writing>(SkillNames.Writing)` and, when the computer is usable, returns `skill.CurrentWriting != null`
(`CurrentComic`) with no null test, while `AddInteractions` beside it tests `skill != null`. Every Sim without Writing throws
a NullReferenceException in each test on a usable computer; the caller catches it and the entry stays hidden. Found by
robust-walker NULLPROP (§3 hand check). Fix (`ScrapTestNull.cs`, tuning `kScrapTestNull`): a Sim without the skill answers
false before EA's `Test`; Sims with the skill run EA's `Test` unchanged. Same visible result, no throw. Counters 5846
(answered false), 5847 (errors). Check `ScrapTestNullCheck` (`run` = rule with controls). No forced repro (no visible
FAIL/PASS; fix-repro-check EXEMPT). Proof status: built from code, not yet run in game.

## 5c. EA leak: trait listeners outlive their Sim (`traitlistenerdeadsim`, default off)

Lead: docs/918 §6 (run-end invariants, 1,105 runs): `dead_listener_target: TraitListener.*` for six handlers in 25-64
runs each (312 rows). [verified, decompiled `Sims3.Gameplay.Socializing.TraitListener`, `TraitManager`, `Trait`,
`Sim.Dispose`] `AddListenersForCouchPotato` / `AntiTV` / `Evil` / `ComputerWhiz` register global listeners
(`EventTracker.AddListener(event, handler, null, null)`), whose delegate target is the `TraitListener` holding `mSim`.
`EventTracker.RemoveSimReferences` (from `Sim.Dispose`) only drops listeners keyed by that Sim, so these go only through
`TraitListener.Remove`: from `Sim.Dispose`'s loop over the traits the description has at that moment, `Trait.Fixup`, or
`TraitManager.RemoveElement`, which reads a fresh dictionary `Clone()` and never finds the listener (`traitlistenerremove`,
docs/582 B8 §4). A trait that left the description before the Sim was disposed (`RemoveElement`, or a whole `TraitManager`
replaced by `SimDescriptionCore.Set` / `SimDescription.MergeTravelInformation` with `new TraitManager(copy)`, whose
`Clone()` drops `TraitListener`) keeps its listeners for the session: the destroyed Sim stays reachable and the handlers run
for every TV or computer break, death, pass-out and bladder failure in the world. Which of these paths produced the scan's
rows is inferred (the scan does not record it). Listeners registered with the Sim as target (Loser, Athletic,
Supernatural Fan) are dropped by `RemoveSimReferences`, which fits their absence from the scan.

Fix (`TraitListenerDeadSim.cs`, tuning `kTraitListenerDeadSim`, a pass in errortrapsims' hourly alarm, reusing its gone
rule `EtSimGone`): every `TraitListener` on the tracker whose Sim is gone (destroyed, or no longer its description's Sim)
is removed with EA's `TraitListener.Remove`, and a trait of that description that still points at it is cleared (the state
`Sim.Dispose` leaves). Handlers of a gone Sim only touch that Sim object, so play does not change. Counters 5848 (removed),
5849 (trait references cleared), 5850 (of those, the description already has a newer live Sim that started while the trait
held the old listener and so got none; left as EA has it, see §7). Check `TraitListenerDeadSimCheck` (`dead now` after
`pass`). Judged by the invariants scan, no forced repro (EXEMPT). Proof status: built from code + docs/918 log evidence,
not yet run in game.

Sibling rule `semgrep-robust/global-listener-instance.yml` (global `EventTracker.AddListener` with an instance handler: not
reached by `RemoveSimReferences`): 228 hits in 92 EA files, covering the other docs/918 rows `OccultFairy` /
`OccultWerewolf.OnMoonRiseEvent`, `Occupation.OnSimCompletedOccupationTask` and `SnowAngel.OnSnowLevelChanged` (listed in §7,
not built: their owners outlive one Sim object, so removing the listener needs a per-owner re-add rule).

## 5d. The other dead-listener owners (docs/918 §6), default off

Built from the docs/918 leads and the decompiled code (verified per item), not yet run in game. Pure decisions live in
`ListenerOwnersCore.cs` and are checked offline by `tools/selftest/listenerowners` (all input combinations plus named
cases; in `selftest-all`). Counters 5851-5862, check `ListenerOwnersCheck` (`run` rules, `pass` sweep, counters).

| Switch | EA code [verified, decompiled] | Fix | Scope |
|---|---|---|---|
| `occultlistendup` / `occultlistenduphh` | `OccultFairy` / `OccultWerewolf.SetupSimHandlers` run at every instantiation and store a new `kMoonRise` listener in the occult's field with no null test and no remove (only `OnRemoval` removes). The occult outlives the Sim object, so each instantiation adds one more: the handlers run once per listener with the current Sim, and between instantiations they hold the destroyed Sim (docs/918 `OnMoonRiseEvent`). The Plumbot part (`OccultRobot`, `kLeftConversation`) is `plumbotlistenerdup` (docs/2098) since 2026-12-22 | before EA's setup, the earlier listener is removed with `EventTracker.RemoveListener` and the field cleared | duplicate reactions stop: NPCs with the base switch, household Sims only with `hh` |
| `occtasklistenhh` | `Occupation.OnSimCompletedOccupationTask` sets `mTaskEventListener = null` on a foreign or invalid event but returns `Keep`, so the listener stays while `RegisterForTaskEvents` (add when null) adds another; each later task event is handled once per listener, and `OnRemoval`/quit removes only the one in the field (docs/918 `Occupation.OnSimCompletedOccupationTask`) | when EA nulled the field and kept the listener, the field is put back | EA registers it only for a selectable owner, so household-only: `hh` switch only |
| `medicallotlisten` / `medicallotlistenhh` | `Medical.SetupListener` adds the emergency `kEventSimMovedToLot` listener, keyed to the owner's current Sim, only when `mNewLotListener` is null. `Sim.Dispose` drops the tracker entry but not the field, so the owner's next Sim object never gets a listener (no emergencies for the session) and the field holds the destroyed Sim (docs/918 `Medical.OnNewLot`) | before EA's `SetupListener`, a stored listener of a gone or other Sim is removed with EA's `RemoveLotListeners`; EA then adds one for the current Sim | household-visible: NPCs / `hh` |
| `deadlistenerowner` (hourly pass) | listeners whose delegate target is a destroyed game object (`SnowAngel.OnSnowLevelChanged`), `kEventObjectDisposed` listeners whose own object is destroyed (docs/918: 15 runs), combo rabbit-hole parts destroyed while still owning alarms (docs/918 `dead_alarm Combo*`) | `EventTracker.RemoveListener`; EA's `AlarmManager.OnDispose(owner)` for each destroyed `Combo*` owner | destroyed objects only, so play does not change |
| `traitlistenerreadd` / `traitlistenerreaddhh` | §5c counter 5850: a description whose newer Sim started while its trait still held the dead listener has no trait reactions | after `traitlistenerdeadsim` clears the dead listener, EA's `Trait.Fixup(liveSim)` adds the live Sim's listener | NPCs / `hh` |
| ours, no switch | `SteadyGigHook.MissedHook` (steadygigmiss) and `PlumbotFaceHook.LeftHook` (plumbotfacelistener) | return `ListenerAction.Remove` when the owner is gone for good (career's description disposed; Plumbot destroyed with a disposed description). `SteadyGigMissWorldLoad`'s list drops the career | counter 5862; gone owners only |

Sibling rule `semgrep-robust/listener-field-overwrite.yml` (`field = EventTracker.AddListener(...)` with no null test or
remove before it): 94 hits in 57 EA files. It finds all three occult sites. The rest are leads in §7 (e.g.
`DreamsAndPromisesManager` 9, `DeepFryerVegas` 6, `IceCreamMaker` 5, `WeddingCeremony` 4, `HudModel` 4).

Autonomy lead (one throwing test removes the interaction for the whole lot): PR #905 (`post/autonomy-1204`, docs/938)
owns that code. Its `autpairguard` hooks the shared pair scoring and keeps a throw memo that mirrors EA's local removal.
EA's lot-wide `RemoveInteractionForObject` is still there, but changing it belongs in #905's hook. To avoid a second hook
on the same method, nothing is built here; the lead is handed to that branch (§7).

## 6. Game runs

Slot spool (docs/906), Baseline-BP-Spring, one load, packages built from this branch.

| Run | Job | Result |
|---|---|---|
| s1500 | `place-leak-fix`, arms off,on,on,off (rule fix: off FAIL, on PASS) | pending |
| s1501 | `stairflow-prune-smoke` (StairFlowCheck result, prune, result) | pending |
| s1505 | `trampoline-leak-fix`, arms off,on,on,off (rule fix) | pending |

Per the build-now policy these results are not waited on: every fix here is marked "not yet run in game" until the
spool verdicts land.

### 6.1 Forced repros (2026-12-21)

Queue `tools/harness/queues/force-pr912-1221.json` runs `placeleak-force`, `trampolineleak-force` and `scraptestnull-force`. Each sets the switch off, then on, in one load.
The off arm must say `verdict: BROKEN` and raise `<sw>_would` (26120, 26121, 26122). The on arm must say `verdict: FIXED` and raise `<sw>_fixed` (5842, 5844, 5846), with errors 0.
The log line is `ts3fixes: <sw> result (switch on|off): would ..., fixed ..., errors ...`. Built from code, not yet run in game.
The listener fixes of §5c and §5d stay exempt (they need a re-instantiated occult, an EP doctor or an hourly pass). `occtasklistenhh` has a forced test since 2026-12-30: `occtasklistenhh-force`. It passed in the game on 2026-12-31 (off 2 listeners for one job, on 1). occultlistendup, occtasklistenhh and medicallotlisten now count `_would` (26123-26125) in normal play.

## 7. Leads (not built)

- Autonomy: one throwing `Definition.Test` in `ScoreInteractionsForCommodity` makes EA remove the interaction for the
  whole lot. This belongs in PR #905's `autpairguard` hook (§5d), not a second hook here.
- `Lot.UpdateHouseboats` throws on an empty houseboat lot when Island Paradise is not installed (save moved between installs).
- `listener-field-overwrite.yml` hits outside the occults (94 in 57 files; §5d), `global-listener-instance.yml`
  (228 in 92 files; §5c): each needs a per-owner check that the method can run twice.
- docs/918 listener growth (67 soaks) and alarm growth (8): not split by owner yet. Rerun the scan with §5c/§5d on to see what is left.
- `FruitVeggieStand.mConsignAttempts` (objid rule, §5a): per-stand map keyed by object id, never shrunk; bounded by the stand.

## 8. Rerun

```
dotnet build tools/static/robust-walker -c Release -o <an>/robust/bin
dotnet <an>/robust/bin/robust-walker.dll <an>/robust/ea.tsv --refs game-copy/assemblies \
  --asm Sims3GameplaySystems=<dec>/Sims3GameplaySystems --asm Sims3GameplayObjects=<dec>/Sims3GameplayObjects --asm Sims3StoreObjects=<dec>/Sims3StoreObjects
dotnet <an>/robust/bin/robust-walker.dll <an>/robust/ours.tsv --refs game-copy/assemblies --asm Ts3Fixes=mods/ts3fixes/src --ours
codeql query run --database=<db> --max-disk-cache=4000 --output=<db>/results/s3m/robust/<Query>.bqrs tools/static/codeql-robust/<Query>.ql
  (decode: codeql bqrs decode --format=csv --entities=url, file URLs cut to the decompile root, into <an>/robust/codeql-<Query>.csv)
python3 -I tools/static/native-robust-scan.py native/ts3native --out <an>/robust/native.tsv
python3 -I tools/static/robust-rank.py --an <an> --repo . --ours <an>/robust/ours.tsv --out <an>/robust/ranked.tsv
```
`<an>` is `game-copy/analysis`, `<dec>` `game-copy/decompiled`, `<db>` the docs/958 CodeQL database; outputs stay there
(they quote EA names and lines).
