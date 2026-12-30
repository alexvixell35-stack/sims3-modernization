# selftest-select-1230 handoff (2026-12-30)

Done: fix, self-checks, docs/1015 entry, PLAN.md line, ledger row; pushed to dev on bugfix/selftest-select-1230 (base dev/master 6465db8bd5).
Not run: selftest-all, gate-check, the 68 newly selected checks. Needs fold.
Open: fold conflicts only if Duet's selftest-all.ts changes merge (they already conflict with dev/master); traced checks in carrySelect not audited.
No background runs alive.

Round 2 (rule review): SCANS for every script (NO_SCAN groups), --no-renames, wider SCAN_CALL and IMPORT. selftest-lock self-check ok, 7/7 manual mutants killed. ts3fixes one-file change: 101 selected. Limits: a second scan added to a file with an entry is not noticed; NO_SCAN classification was judged from the scan lines, not every code path. selftest-all not run.
