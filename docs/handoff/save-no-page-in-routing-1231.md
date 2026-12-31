# Handoff: routing cache of the merged lot (2026-12-31)

Branch `feature/save-no-page-in-1226`, not pushed. See docs/1060 §12.1. Load queue NOT RUN.

- Done: `--no-routing` (merge tool and reader), `game-copy/evidence-savemerge-1231/noroute.sims3`, job C (`save-merge-noroute-sv`), damaged-package refusal.
- Not run: gate-check, selftest-all, mutants, game.
- 07CD07EC of the lot: `full.nhd` has two real ids, `nopagein.nhd` and the merged save have zeros [measured]. The page writer must keep this 24-byte resource (not built). PLAN.md, ledger and fix-ledger rows are in.
- Reading: B = control, C = merged save without the cached routing, A = merged save with the old cached routing. GO needs B PASS, C PASS and A failing with ROUTING WRONG. B, C and A all PASS = the route check saw no fault, so C's routing is unproven: NO VERDICT. A job that is hollow, crashed or failing in any other way = NO VERDICT on routing. C failing ONLY on routes is not a STOP yet: the merged save has zeroed 07CD07EC portal ids, which might alone cause that [inferred]; retest with the real ids first. Limit: C can pass with bad indoor or upper-floor routing, since the detours may be outdoors.
