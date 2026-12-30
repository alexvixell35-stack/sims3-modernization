# Save stack group G part 4 (2026-12-20), branch feature/save-stack-g4-1220 (from feature/save-stack-g3-1220 b2125439b7, merged feature/save-stack-f2-1220 767bda69ec)
Pattern: save-stack-g3-1220.md (SaveHold token in the sleeping frame, lookup in non-sleeping helpers, record gone = quiet fall back).

## Done
- Watchdog CheckIdle (RouteFixes.cs, was :469/:495): QUALIFIES [verified in code]. The loop runs in StuckWatchdog.Simulate (a task that sleeps: Simulator.Sleep(wait), Sleep(0) after each check) and SpvRun sleeps on the A1 job when `watchdogasync` routes the check (wdA1). Switches ON in v0.3.6: watchdog, watchdogidle, watchdogasync (kWatchdogAsync=true). Now: new `Fixes.SpvHoldFor(sim, lot, out cached)` (no sleep) puts Verdicts(lot) + ProfileOf(sim) into one SpotHold and computes `cached`; the frame holds only `long sh`; `SpotVerdictH(s, lot, sh, ...)`; Drop in finally and on the lock-skip break. Record gone after a load: no verdict (null), the next pass checks again. Same objects, order and counters; ProfileOf still runs once per check.
- UfHold ghost line (UnseenFallback.cs; extra scope from the coordinator): `unseenfbghost` default ON (kUnseenFallbackGhost = true). UfHold(sim, dest, minutes, long gh) holds a SaveHold number of the UfGhostLine; the per-check body is the non-sleeping UfGhostTick (0 keep, 1 "seen or moved", 2 record gone = why "hold lost", hold ends false, caller takes the game's path). Callers UfPre (was :1446), UfArrive (:1635), UfGhostCut (:1831) hold `long gl` (UfGhostLineHold puts the line), drop after the hold. UfGhostCut removed from known-offenders.txt.
- Merged feature/save-stack-f2-1220 first (conflicts only in docs/handoff/save-stack-check-1220.md, savestacka/run.ts, waiting-hooks.txt; resolved as union, F2/HEAD side of run.ts).

## Not changed
- UrRepairSim (UnseenFallback.cs:889): does NOT qualify [inferred from code]. Its SpotVerdict call can sleep only through spotasync (needs sSpotCtx for the task, set only inside SafeSpot) or the watchdog A1 (needs sWdA1Task); the sweep task and UfPlanBody have neither, so the check is sync (waits natively, no script Sleep). Frame still holds v/prof; harmless unless a future change adds a sleep. Switch unseenroute path.

## Other SpotVerdict / SafeSpotBody callers (listed, not fixed)
- UfVerdict (UnseenFallback.cs:735): mayCheck=false, never reaches SpvRun, never sleeps. OK (ufplan, ON).
- SafeSpot callers (Fixes.cs 4035 gohome, 4099 homeshell, 4247 gohomespot2, 4945 rabbithole, 4982; EventRouteRetry.cs:373 ceremony; PetLongHome.cs:124; UnseenVisitTrip.cs:203 visitwalkfinish): SafeSpotBody is G3-fixed; their own frames hold other locals, not checked here (SpotVerdicts/RouteProfile are not in them). Group owners as before.
- FewerPlans.cs:54 / RouteBackoff.cs: comments and hooks, no SpotVerdict frame.
- UfFill (sUfFill static, holds RouteProfile): a static, not a frame; fine.
- StuckWatchdog.Simulate frame still has `this` (a Task of ours) and the CheckIdle frame has `Still st` structs and `mStill`: NOT in this group; open, ON. Needs a decision whether the watchdog task is saved at all.

## Tests (run directly)
build-fixes.ts OK (build/ only), refs-resolve-check 0/0/0/0. PASS: hookbodies (3 hooks allowed with #locals in allow.txt: UfPre, UfArrive, UfGhostCut), savehold, savestackglue, savestackmap, waitinglocals (stale display-class allows fixed in waiting-hooks.txt). NOT run: selftest-all, gate-check, mutants, game job, unseenfb* selftests (not asked).

## Merge notes
Files: Fixes.cs (SpvHoldFor), RouteFixes.cs (CheckIdle), UnseenFallback.cs (UfHold, UfGhostTick, 3 callers), hookbodies/allow.txt, waitinglocals known-offenders.txt + waiting-hooks.txt. Needs fold; merge after F2 and G3. PLAN.md not edited.

## Risks
- Hold table cleared (4096) mid-sleep: watchdog skips that check (retries next pass), ghost hold ends early (game path).
- allow.txt reviews state a v0.3.5 sleeper restarts once; those frames were the fault.
