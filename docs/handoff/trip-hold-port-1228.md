# trip-hold-port-1228 handoff (2026-12-28, review fixes)

State: port built (1.67 and EA 1.69 at 496e6fc83), then six review findings fixed on top and a behaviour selftest added
(tools/selftest/travelhold/TravelerStubs.cs). Nothing run in the game, nothing pushed or merged. The registered builds
do NOT contain the review fixes: rebuild and register before any queue or fold.

## Left for the next agent

- Queue: version read-back and Traveler switch read-back.
- A Traveler game job (household switch during the outbound and the home hold).
- Verified/inferred marks in docs/1001 section 11. Not verified: that Traveler ReturnFromVacationWorld does nothing for
  another active household, and that selecting a Sim again is enough for its trip.
- docs/index.md line.
- Town moves that can still be cancelled: traced by someone else, not here.
- ThHomeAsk without a hold calls the trip home directly: a throw there leaves the request set (not changed).
- The C# after the review fixes was compiled only against model types; no real build (build-fixes.ts). Rebuild first.
- Rebuild, register, gate-check, selftest-all, push.

---

## Earlier port notes (historical, written before the port)


Worktree C:\ts3wt\trip-hold-port-1228, branch feature/trip-hold-port-1228 off 9d072bd64. Source bd60cac91.
State: analysis only. No code ported, no tests, no builds, nothing run or pushed. Free disk 72.8 GB, gate ok.
All notes below are from static reading (git show / grep), not run.
Paths: mods/ts3fixes/src unless said.

## Line today
ThHold / ThWaitTry / ThWait never refuse (always true); a stuck hold runs BuUnmark + ThLotNotice (MoveNotice) and goes.
Hooks are all or nothing (`sThIn = ok`). No ThHookState, ThFallback, HomeAsk in CloudedTravelHold.cs.

## Port plan, one commit each
1. Traveler. Add CloudedTravelHoldTraveler.cs from bd60cac91, without refusals:
   - ThTrHold never returns false for "household changed" / "traveller left" (log only).
   - Drop ThTrOff, ThTrTrip, ThPay-on-refusal, ThMapBack: they only undo a refusal. GoHook = ThWaitTry("travel", 0-fare watcher),
     SaveFreeze, GoOrig; on throw also CloudedCore.TripWait = false (this line has the short page-in wait).
   - Keep BoardHook, HomeHook, ThFallback/ThFallStart (only for a missing Traveler hook; EA hooks can stay all or nothing).
   - Needs: sThTrDone/sThBoarded/sThFall/sThAsked, ThHookState + ThPut (for "Traveler ..." names), `if (why == "travel") sThAsked = true;`
     in ThWait, HomeHook split into ThHomeAsk(bool traveler) + ThHomeGo, ThReset resets sThFall/sThBoarded.
   - CompatResolve.cs: `ThTraveler(names, asms)` at the end of ApplyCompatPrecedence, switch read-back line in CompatPrecedenceLog.
   - CloudedBorn.cs: `ThFallback();` per frame (see the call site in bd60cac91).
   - Instantiator.cs: `[Tunable] kCloudedTravelHoldTraveler = true`; tools/setup/build-fixes.ts tuning XML next to kCloudedTravelHold (line ~568).
   - DescWriterScan / CompatResolveCore already know NRaasTraveler.
2. Quit flag clear: field sThHomeHolding (set around ThHomeHold in ThHomeTask, try/finally);
   ThReset starts with `if (sThBusy || sThHomeHolding) TravelUtil.PlayerMadeTravelRequest = false;`.
3. c9c838037 (port, no hold): two task methods ThHomeTask / ThHomeTrTask -> ThHomeRun(bool); a saved task keeps its method, a static
   is lost over a load. Only meaningful with part 1.
4. 98a22ce50 (mostly leave out): it makes SgOutRefuse count every out lot for a hold / stoppable move and SgTripOk refuse on each
   throw: both are refusals. On this line SgTripCheck already warns once (kTripCheckThrew, warn text). Re-read its CloudedSaveGuard.cs
   diff for a warning-only part before closing.
5. Loss texts (8b70368b6). This line's kTripCheckThrew and MoveNotice are already warnings. Missing: a warning before the trip for
   proven-short lots (in but objects gone: ThAttempt succeeds, so no notice today) and for lots without scripts (sSgNoScript).
   Add SgShortProven (SgEntry here has `Unproven`, no `Written`; use SgProven && Kept == null) and warning versions of
   LostTripNotice / NoScriptTripNotice, shown from ThHold after the loop. The Written mark only served the hold; needed here only
   to not repeat the warning.
   Full copy: the trip's own travel save already arms a whole copy (SgKeepWrite, Carry 12 after KeepFrom(SgTripSave())) before
   writing. Verify that this covers proven-short lots; else SgCopyLoaded("trip") in the warn path.

## Leave out (hold / refusal / wait)
ThGaveUp and its texts "The trip or move is held"; ThHomeHold rounds (HomeAgain/HomeWaitMs waits); per-hook refusals; board/go
refusals on stuck lot, check threw, lot without scripts, household/traveller changed; ThTrOff fare refund and map view restore;
"a hold that died counts as stuck".

## Household rule
The travel hold only pages lots in and warns: no teleport, fake or save-changing path, so no new exemption expected. Run the
householdexempt selftest (new file may add scope sites).

## Tests to adapt
tools/selftest/travelhold/run.ts (shape checks; source has more for Traveler, including model-type install tests) and TravelHoldTest.cs.
Related: saveaudit, savebarrier, saveguard, householdexempt. Run with cwd = worktree.

## Missing after the port
Fixes build 1.67 + EA 1.69 with refs-resolve on both, registered builds, EA queue with a trip (and a Traveler trip), design doc
(docs/1001 section 11), PLAN.md, fix ledger, index.

## Risk
Without refusals a Traveler trip started while the active household changes during the hold goes to whoever is active then.

## State after the second agent (2026-12-28, stopped on the context limit)
- A done (95c6311ac). B committed (the commit after it). C not started.
- B tests: travelhold, saveguard, householdexempt (136/136 mutants), savebarrier, compatresolve pass. saveaudit: harness
  adapted to ThHomeAsk, rerun needed (`node tools/selftest/saveaudit/run.ts`, over 3 min).
- B decision: active household changed during a Traveler hold -> warn (ThWarnChanged) and go; Traveler's
  GameStatesEx.TravelToVacationWorld takes no household, so the original one cannot be forced. The line's EA trips do
  nothing special (EA's call gets the original household and sims).
- Next: C: replace static sThHomeTr by ThHomeTask / ThHomeTrTask -> ThHomeRun(bool) (c9c838037), add a travelhold shape
  check; adapt the f3-trip and vd harnesses in saveaudit and PROCESS_WIDE in savebarrier.
- Then: build fixes 1.67 and EA 1.69 with refs-resolve on both. Nothing built yet. Then 98a22ce50 and loss texts.
- saveaudit rerun result: exit 1, 'mutant anchor missing: sThHeld = sThNow;' (run.ts vd harness, the line is now followed by 'sThHomeTr = traveler;'). Fix the anchor, rerun; C changes the same harness.

## State after the third agent (2026-12-28, stopped on the context limit)
- C done (55b168eaf): ThHomeTask / ThHomeTrTask -> ThHomeRun(bool). travelhold, householdexempt, saveaudit (exit 0, 287 PASS), savebarrier (84/84) passed on it. Anchor `sThHeld = sThNow;` matches again, mutant killed.
- D committed (the commit holding this note): SgTripLoss() after the hold's attempts shows LostTripNotice (short, proven, not yet copied) and NoScriptTripNotice; log lines `save-guard: notice: <text>`. travelhold and saveguard 439/439 passed before the three mutant lines were added. Rerun of householdexempt, saveaudit, savebarrier, saveguard was running: results in C:\ts3wt\d.log (ALLDONE = finished).
- Full copy for proven-short at the trip's save: already there (read only): SgRefuseShort does not refuse a travel save and puts the lot in sSgKeepShort, SgKeepWrite arms KeepFrom(SgTripSave()) + Carry(12). No change.
- 98a22ce50 left out entirely: only refusals. Its one warning-only side effect (kTripCheckThrew at every trip while the check keeps throwing, instead of once) not taken.
- Limit: a lot whose check is still pending when the hold ends is not named before the trip.
- Missing: E (builds 1.67 + EA 1.69, refs-resolve, builds.json), F (docs/1001, PLAN.md, fix ledger, queues).

## State after the fourth agent (2026-12-28)
- Step D selftests: householdexempt, saveaudit, savebarrier (8/8, 36/36), saveguard (439/439) all exit 0.
- B/C never compiled: CloudedTravelHoldTraveler.cs lacked `using Sims3.Gameplay.Visa;`. Fixed (51ff79f05); travelhold 21/21 ok.
- E done: Steam 1.67 and EA 1.69 build, refs-resolve 0 unresolved on both; builds.json ts3fixes.package.trip-hold-port-1228[-ea169].
  refs-resolve is skipped inside the build in a worktree: run it with --game.
- F done: docs/1001 section 11, PLAN.md, fix ledger, index, queue tools/harness/queues/trip-hold-port-1228.json (EA; dry run ok;
  asi, ini, agent not pinned; no Traveler job). queue.ts --dry-run creates a game-copy junction in the worktree: unlink it.

## Warning lines a trip queue must look for (ts3native.log; cut at 470 characters, match the start)
```
save-guard: notice: Objects are missing from these lots: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible.
save-guard: notice: These lots loaded without their saved scripts: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost.
save-guard: notice: These lots could not be loaded back: <names>. The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost.
save-guard: notice: One of the mod's save checks failed. The trip or move goes ahead; the save is copied first where possible, unless that was done before.
```
Regex: `^save-guard: notice: (Objects are missing from these lots|These lots loaded without their saved scripts|These lots could not be loaded back|One of the mod's save checks failed)`
