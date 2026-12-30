# Save stack group G part 2 (2026-12-20), branch feature/save-stack-g2-1220 (from feature/save-stack-g-1220 f541d3e1e1)
Scope: LfsWait + RouteBackoffHook::LfsAfterPlan, and ShareLanes.cs LdsQueueHook::WaitHook (LswWait). Pattern: docs/handoff/save-stack-g-1220.md.

## Done (build-fixes.ts OK incl. refs-resolve-check 0/0/0/0; hookbodies, savehold, savestackglue, savestackmap, waitinglocals PASS)
- LfsWait / LfsAfterPlan (ladderfootshoo + ladderfootshoohh ON): the LfsCase goes into SaveHold in the non-sleeping LfsBegin; the sleeping frames keep only the long token. New LfsWait(long h, ...) polls through LfsWaitStep(h, ...) (index loop, no enumerator); LfsEnd(h, kind, tail) writes the closing line. A record gone after a load: LfsWaitStep answers kWaitCanceled, LfsEnd writes nothing, the planner returns the first plan result quietly. Counters and lines otherwise as before. [verified in code]
- LdsQueueHook::WaitHook (ShareLanes.cs): it CAN sleep (WaitOrig = SimQueue.WaitForTurn) and lineswitch (Instantiator kLineSwitch=true) is ON in the release, LswBegin returns a record for toilet/sink/shower/bath/AIO lines. Frame now keeps `long lsw` from LswBeginHeld; LswEndHeld(sim, h) calls LswEnd, or, with the record gone, removes the Sim's sLswWaits entry (a Sim has one wait at a time). The `foreach` over SimsInQueue is an index loop (the enumerator local was a waitinglocals offender).
- hookbodies: the live bodies differ from v0.3.5, so the released bodies stay as `LdsQueueHook.WaitHook_v035`, `RouteBackoffHook.LfsAfterPlan_v035` (same text, SsRemap lands old frames there) and the old overload `LfsWait(LfsCase, float, out float)` (only the frozen one calls it). Three allow lines (frozen, never live) in tools/selftest/waitinglocals/waiting-hooks.txt; two lines removed from known-offenders.txt.

## Not run
selftest-all, gate-check, mutants, game job, builds.json entry (per brief; merger does them). No new selftest case: new helpers use game types (cannot load offline); SaveHold model covered by `savehold`.

## Merge notes
Files: LadderFoot.cs, LineSwitch.cs, ShareLanes.cs, waiting-hooks.txt, known-offenders.txt. Merge after feature/save-stack-g-1220. Other known-offenders lines near it (UfArrive, UfGhostCut, UfPre) are F2 / not this lane. Still open from G: SafeSpotBody, FcpFallback, FireReachResolve (another agent).

## Risks
Frozen v0.3.5 LfsAfterPlan_v035 / WaitHook_v035 still hold our objects: only reachable by old saved frames (as for the other _v035 bodies). A save made during the line wait of a v0.3.5 save and resumed keeps the old behaviour.
