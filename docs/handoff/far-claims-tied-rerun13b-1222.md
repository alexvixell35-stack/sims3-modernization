# far-claims-tied rerun13 handoff, third (2026-12-22)

Replaces the state, plan and counters of far-claims-tied-rerun13-1222.md (its merge facts and log facts still hold).

State: code done, compiles for EA169, unloaddesim selftest and mutants green. Not packaged for a queue, not registered, not run in game. Switch `recloudrefusalrelease`, default ON.

## Design
- `RefusalRelease` (UnloadDesimCore.cs): take -> lot. A final refusal while the lot is loaded marks its takes once; Ft4Frame wakes them, one a real second, not while their home is out. After a release no re-cloud takes that lot's Sims for 10 min (wake-loop guard, `RcBeforeTakes`).
- Retry = `(retry)` or ` in flight`. The ended 60 s wait counts as final.
- Hooks: RcOutTry (every try), RcStep (ended wait), FpoFCancel, the trigger's pre-refusal.
- The refusal line names the class and current lot of the object (RcObjText). The class of FFD200F68991EE10 is still unknown. The object check before the takes was REMOVED: it could refuse lots whose object the takes would have freed.
- Counters 9678 (releases, final and stale) and 9679 (Sims woken), row in docs/registry.md. The counter array has 10000 slots.

## Risk review [verified in code, not in game]
1. Kept takes after `(retry)`: real, also for the player-facing trigger (after its 30 s cooldown the lot can be near, seen or occupied and is then never asked; a job that throws is no refusal either). Fixed: `UhStale`, once a second from Ft4Frame, never beside a re-cloud job, gives back the takes of a lot that is still loaded 5 min after its first take. A lot that went out drops its marks, so a later page-in is not touched. Log: `refusal-release ... why=still in after 300 s (stale)`.
2. The 10 min guard: not a fault. `Holds` is read only by RcBeforeTakes, so it keeps a lot loaded and stops no wake: approach, alarm, age and home wakes do not read it. A released Sim whose home is out waits and wakes once the home is in.
- Accepted: the 5 min run in real time, so a long pause counts; the cost is that one lot stays in for 10 more min.

## Results
- EA169 build: 0 unresolved against assemblies-ea169 and against the default assemblies.
- unloaddesim: all cases pass, `--mutate` 133 killed, 0 survived.
- The earlier selftest failure was a missing `using System;` in UnloadDesimCore.cs.

## Left
1. tools/selftest/recloud/run.ts in full with mutants (never finished on this tree; text pins on the RcOutIter call sites may need RcOutTry), then recloudtrigger, householdexempt. One at a time.
2. Package, then the builds.json row `ts3fixes.package.far-claims-tied-rerun13-1222-ea169`. Build: `TS3_REF_DIR=<ABSOLUTE worktree path>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts` (a relative path fails: CS0006). The build's own refs check reads the default assemblies; for EA169 also run `node tools/static/refs-resolve-check.ts build/Ts3Fixes.dll --game game-copy/assemblies-ea169 --src mods/ts3fixes/src`.
3. Queue far-claims-tied-rerun13-1222 from rerun12 (new pin, gateBranch), dry run, test-audit. Allow for the 10 min guard: a job that asks the same lot again after a release is refused with "asked again later".
4. docs/405, docs/51 (nothing proven in game), PLAN.md, fix ledger, gate-check `--record-mutation` (133 killed).
5. selftest-all, gate, push and chain: the merger agent.

## Gate base
203c6529e is gated; 84e918d3f (faraway15) was not when the first handoff was written.

## Done 2026-12-22 (fourth pass, mechanical part)
- recloud selftest full: 203/203 mutants, wiring 44; two pins updated for RcOutTry (b25287b4c): the one-call-op regex and the queued-take-out mutation (it now replaces the LimitHit text; before, it hit the new UhRefused LimitLot call and was not caught). Same checks. recloudtrigger 184 killed, householdexempt 139/139.
- Package ts3fixes.package.far-claims-tied-rerun13-1222-ea169 sha256 eb3f2ddf73b9bd088e1e98c94e5eec8edc8dde6812f379246f74dbfe7d51de25, 0 unresolved (EA169 and default refs), builds.json row (lineage bugfix-far-claims-tied-wake-1221, not repinned).
- Queue tools/harness/queues/far-claims-tied-rerun13-1222.json (gateBranch this branch): dry run and test-audit clean; the 3 regex WARN lines (search budget) are the same as rerun12. Counters 9678/9679 and the refusal-release line are in the note as reported values only (no queue key for non-required values). Step 23 asks the tied lot again: refused for 10 min only if step 18 released takes of that lot (none expected).
- Docs: docs/405 §30, docs/51 I-871-3/4, PLAN.md, fix ledger, mutation records. In-game unproven; class FFD200F68991EE10 unknown; 5 min real-time stale rule is a known limit.
- Left: merger (selftest-all, gate --base 203c6529e, push, fold, chain). Runs alive: none. The old waitfor/monitor watchers have ended.

## Fifth pass 2026-12-22: selftest-all 3 FAIL, all outdated text pins, no mod code change
- farsimt4: the once-a-second line of Ft4Frame now also calls UhStale(us) after the evicted drop. The order check used the same old text and would have passed on a missing match; updated too.
- frozenpageout: both call sites go through RcOutTry. New pin: RcOutTry passes stepped and every step on to RcOutIter, then calls UhRefused; one mutant added, one mutant anchor updated.
- recloudtrigger: the pin now requires the RcBeforeTakes line between the hold checks and the route cancel.
- 8 source breaks by hand: each turned its check red. The 184 recloudtrigger mutants recorded above are not valid for the shape mutants (the baseline was red); rerun recloudtrigger and frozenpageout mutants at the fold.
- Package, builds.json row and queue unchanged.
