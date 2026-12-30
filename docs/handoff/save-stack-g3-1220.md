# Save stack group G part 3 (2026-12-20), branch feature/save-stack-g3-1220 (from feature/save-stack-g-1220 f541d3e1e1)
Pattern: docs/handoff/save-stack-g-1220.md (SaveHold token in the sleeping frame, lookup in non-sleeping helpers, record gone after a load = quiet fall back to the game's own path).

## Done
- SafeSpotBody (Fixes.cs): now a thin wrapper holding one SaveHold number for a new `SpotHold {SpotVerdicts V, RouteProfile P}`; the loop is SafeSpotLoop(sim, lot, near, h, ...) and touches v/prof only through Ss* helpers (SsAlive, SsGoodCount, SsPickGood, SsFwd, SsStoreFwd, SsNoSpotHit, SsNoSpotSet). SpotVerdict (which itself sleeps on spotasync) is split: SpvPre (cache + per-tick budget, no sleep) and SpvRun (the check, frame holds only h). SafeSpot uses SpotVerdictH(h). The old (v, p) overload stays for other callers (watchdog RouteFixes.cs:495, UnseenFallback.cs:889): it Puts a hold around SpvRun but its own frame still holds v and p as before. Not in this group; same open state as today. After a load (record gone): the loop ends false, the caller runs EA's trip.
  Behaviour of a running game: identical (same objects, same order, same counters 37/38/39, same break/continue paths). Only added: `SsAlive` checks that end the call when the record is gone.
- FcpFallback + FireReachResolve (FireClip.cs, FireReach.cs): policy lives in SaveHold (FcpPolicy builds it, FcpTakeAnswers copies out Fire/Walked/Seen/SnapRefusedSeen). FireReachResolve(actor, long hp, out step) sleeps only in DoRoute and FrGrace; the policy-using parts are FrNear (walk plan), FrFailedAt, FrSteps (the old rest, unchanged). Record gone: step kStepGone, the game's result stays.
  FIRECLIP DECISIONS: NOT changed. Same plans, same step order, same counters, same grace; only where the policy is held.

## Tests (run directly)
build-fixes.ts OK (build/ only, no builds.json entry); refs-resolve-check: 0 unresolved/ambiguous/missing/non-public. PASS: hookbodies (3272 compared, 0 changed), savehold, savestackglue, savestackmap, waitinglocals (2080 methods), fireclip 36/36, firecount, firedoorkeep, fireleftover, firenre, reachassist. No safespot-named selftest exists. No new selftest: new helpers use game types. NOT run: selftest-all, gate-check, mutants, game job.

## Merge notes
Files: Fixes.cs (SafeSpotBody, SpotVerdict region), FireClip.cs, FireReach.cs. FireReachResolve signature changed (only caller FcpFallback). PLAN.md not edited (merger). Fix reaches: needs fold. known-offenders.txt unchanged (none of these were listed).

## Risks / pre-mortem
- Hold table cleared (4096 cap) mid-sleep: SafeSpot returns false (EA trip), fire gets no clip (EA failure stays). Rare.
- SpvRun with record gone skips caching only.
- Remaining sleeping frames holding v/p: RouteFixes.cs:469 watchdog and UnseenFallback.cs:889 (call SpotVerdict(v,p) overload).
