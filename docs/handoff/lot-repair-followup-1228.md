# lot repair follow-up (bugfix/lot-repair-followup-1228, from 53a4a4563)

Merge after feature/lot-repair-page-1228. Only `CloudedSaveGuard.cs` and `tools/selftest/saveguard`.

| Finding (last review, verified by reading) | Commit | State |
|---|---|---|
| 1 settle lag (-7 view/destroy) counted as wait or try every frame | 9b7ff507b | fixed: marked at page-in, counted in `SgBackoff` |
| 2 locked current page dropped a repair waiting with no older-page try | 9f9d90a07 | fixed: keyed on `sSgRepairWait` |
| 3 "could not be restored" sent twice | fa67db740 | fixed: told set, cleared in `SgShortReset` |
| 4 one count shared by locked current and older page | 6004067f8 | fixed: `sSgRepairLocked` |

- Tests: saveguard 467/467, sepsave ok (1001), source shape ok (41). Each new test fails without its fix.
- Package compiles: 1.67 (`build/steam167`) and EA 1.69 (`build/ea169`); not registered, not staged.
- Not done (per brief): selftest-all, gate-check, mutants, game run, push, gate row, PLAN.md / fix ledger / docs/1074 (at merge).
- No background runs left alive.
