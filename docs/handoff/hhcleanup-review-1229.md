# hhcleanup-review-1229: fixes after the review of decad3ab7

Branch `bugfix/hhcleanup-review-1229` (from decad3ab7). `hhcleanupdup` stays default ON. Not run in game.

## Changed
- The cleanup never takes a Sim from a normal household (second review, decision): a Sim listed in two normal households stays in both and one line is logged. A stray home pointer is repointed, the Sim is not moved.
- Special and tourist households still give up a Sim that another household also lists; a normal household always wins it over a special one, played or not. Duplicate and null entries inside one list are removed.
- Disposal lines are never capped (repairs 40, errors 40).
- The missing Proxy is made before the other repairs.
- The tourist household never keeps a shared Sim, and is kept while any household threw.
- A failed or silently refused move-in of the heir (`lot.Household` is not the heir) restores the old owner; the household is then not disposed.
- One line at cleanup: `hhcleanup: at cleanup saveId=yes|no played=known|unknown n=<count>` (only with the switch on).

## Limits
- A Sim in two normal households stays in both: the damage is logged, not repaired.
- The lot hand-over is now reached only by the tourist household; a normal household is disposed only when it was already empty [inferred from the code].
- That `Lot.MoveIn` leaves `lot.Household` set to the heir on success was not read in decompiled code [inferred].

## Checked
- `node tools/selftest/hhcleanup/run.ts` ok; the same cases against c17b82496's Core: 10 checks fail, the partly recorded set among them (the silent refusal cannot be run there).
- The adapter in `Batch588Logic.cs` (sidecar read, lot hand-over wiring) has no offline test.
