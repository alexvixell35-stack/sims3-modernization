# Merge: lot copy lane (6a04a82af) into lot repair follow-up 4 (2026-12-28)

State: merged on `bugfix/lot-repair-followup4-1228`; NOT compiled, no selftest, no mutant run, no gate, not pushed (freeze
measurement on the laptop). Only conflict: PLAN.md, both lines kept. `clouded.cpp` and `clouded-test.h` auto-merged.

## For the never-refuse merge (bugfix/lot-list-norefuse-1228, checked against ab4c41132)

- Its `CloudedSaveGuard.cs` version must win: `allowed = SgNewNameFollows(kind)` (its ~1218) over `RefuseAllowed(kind)` (line 1183 here),
  with its native set-aside handling after the write. Line 1218 here is the "refused once, no full copy" block, same text in ab4c41132.
- This merge changes no line of `CloudedSaveGuard.cs`, and the repair lane changed only the older-page block near line 594-606:
  nothing of either touches that spot.
- A trial `git merge-tree` of ab4c41132 conflicts in docs/index.md, CloudedSaveManifest.cs and SaveGuardTest.cs.

## Checks after the quiet window

1. Build ts3native and selftest.exe (lot copy lane: build.cmd needs CRLF line endings).
2. `selftest.exe --clouded`, then the full native selftest (lot copy lane stopped at p5b-test.h:455, a timing assert).
3. Mutants not run: the 3 orphan sweep ones (clouded.cpp, above `ClCopyOrphans`); recheck "done of another lot frees the slot" (hung).
4. saveguard selftest, `selftest-all`, gate-check.
