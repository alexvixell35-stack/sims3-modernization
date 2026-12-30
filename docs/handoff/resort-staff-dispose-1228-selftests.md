# Release selftest prep, handoff (2026-12-29)

Branch bugfix/resort-staff-dispose-1228, fast-forwarded to 6e5dbf01f, plus redemptor/release-precheck-tests-1228 and the lost-Sim list fix (acd7b6f2e).

Test pins and stubs updated, product unchanged: cloudedidentity, cloudedmovein, cloudedtwinslot, modguard, farsimshells, tpgate, savestackglue, cloudedcensus, savestacka, savekept.

Results (2026-12-29):
- savekept: 29/29, mutants 20/20.
- cloudedcensus: green, 9 min 7 s.
- native `build.cmd`: selftest ok, rc 0, 848 s (allow more than 570 s).
- Passing already: cloudinggates, tokenprune, playpick, hookbodies, waitinglocals.

Release head check (merge/clouding-release-1228 at 6e5dbf01f):
- Fade fixes a0b098567 and 9a136a475: in.
- Lost-Sim list fix acd7b6f2e: NOT in; take it from this branch.
- farsimshadow: off (no default case, no tunable, not in verified-switches).

Not run: full selftest-all (merger only), gate-check, game runs.

Assisted with AI
