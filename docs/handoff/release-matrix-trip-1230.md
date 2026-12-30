# Release matrix: page-in proof on every trip save (2026-12-30)

- `tools/harness/save-matrix.ts`: with `--recloud-first` a lot is re-clouded before the identical `on`, `travel-start`,
  `travel-away` and `travel-home` saves (the first save already had one). That save must log its own
  `recloud save page-in lot=<that lot>` line; a lot coming home by itself fails. A refused re-cloud fails the job with
  the product's reasons. [verified: self-check, each new line mutated once and killed]
- Trip job in `release-1-matrix-ea.json` now counts 5 saves (control, identical on, start, away, home).
- Smoke first: `tools/harness/queues/release-0-trip-smoke-ea.json` (est 14 min), pinned to the EA set of `matrix-pagein-count-1230-ea` (game PASS 2026-12-30); the final release build gets its own pins later, as does release-1.
- Not run in the game. [inferred] the away world (France) has a lot the re-cloud accepts; if not, the smoke job FAILs
  naming every refusal. No world gate on re-cloud was found in `CloudedRecloud.cs`.
- Risk: the clock runs while a lot is put out, so the identical bracket sees a slightly moved world (it fails only when
  `on` differs from both `off` saves, so this can report `world-moved-while-off` more often).

## Trip smoke, chain187 (2026-12-30 14:34 PHT)

HOLLOW, not a product result. France passed: 1 lot out (objects=2) and loaded back by the away save. The failure was back in the home world (82 lots): 5 lots asked, all refused (household cancel on CBEAE40 after 3 "walk stale" refusals, a Sim refers to the lot, 2x a Sim on the lot, near a household Sim). Proven with a lot out and loaded back: travel-start and travel-away; travel-home was not taken. The two game travel saves had no lot out (carried=0 pagedin=0), so they prove no page-in. The harness now asks every candidate lot in rounds for 360 s (commit 1a34ec5852); the final matrix queue uses the same code.
