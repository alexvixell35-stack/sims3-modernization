Design doc: docs/1072-clouding-noempty-on-step4.md (finishes the list below).

# Handoff: clouding-noempty-on-step4-1228 (lane A)

Done: port of 858ce373f (kCloudedNoEmptyLot), a3eb37a76 (re-cloud pick skips marked lot), cbe82a906 clouded.cpp hunk (prune kept-page log, no version bump), release-settings cases in saveguard selftest (436/436). savecomplete: one shape check FAIL "no page-out in the save window (one barrier flag)", not yet compared with the base 64c7d9324.

Finding: the fault needs kCloudedSaveComplete=False with clouding on. Step 4 ships True (tools/setup/build-fixes.ts, release-defaults-check pins True); v0.3.5 to v0.3.7 ship Born False and SaveComplete False (clouding off, harmless).

Open: saveaudit, rhcloud, native clouded selftest, mutants for new lines (op 22 skip, prune log), compile 1.67 and EA 1.69, native asi for both, design doc (registry tool, number above 1071, pre-mortem, static review), index line, PLAN.md, fix-ledger rows.

Finished 2026-12-28 (docs/1072). Green: saveguard, saveaudit, rhcloud, savebarrier, savecomplete, native `--clouded`; managed 1.67 and EA 1.69 and both asi compile. Left: the `clouded.cpp` mutant was not run; build.cmd's full native selftest hit a 600 s timeout with a game job running (not a result).
