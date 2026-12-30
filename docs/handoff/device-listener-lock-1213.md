# Handoff: device listener lock (2026-12-13, second agent: built and tested, NOT RUN in the game, lane gate open)

Branch `bugfix/device-listener-lock-1213` off merge/integration-1212d 36529f73f. Design, review, pre-mortem and test: docs/51 §847.
Cause and proof: `docs/handoff/stale-device-listener-1213.md` on research/stale-device-listener-1213 (d8c3670da); bring that file in with the merge.

## Done
- `devlist.cpp` wired in, `[EaCrashFixes] DeviceListLock=1`, version 0.36.352-devlist1213. Counter block v237 dropped, reservation released.
- Address rows: retail filled, EA 1.69 zero (SKIP line). `ts3addr-check.ts` and `hook-sites.ts --check` pass.
- Native selftest (Steam) ok, with the two-thread race. 13 of 13 mutants killed, record written.
- Steam asi built and registered as `ts3native.asi.devlist-1213` (`out-devlist1213`). EA asi compiles and links (`/DTS3A_TABLE`).
  The EA selftest.exe does not compile: `watergrid-test.h` uses Steam-only functions. Not from this branch.
- Triage catalog entry `ea-device-listener-race`; its `when` line is the 11-02 one, no native log of the 12-13 crash was found.

## Open
1. `node tools/selftest-all.ts` (full) and `gate-check.ts --branch bugfix/device-listener-lock-1213`: not run. The ini is not registered: `builds.ts add` refuses `--kind ini`.
2. Retail compile (`/DTS3A_TABLE /DTS3A_RETAIL`): not run.
3. Live proof: no queue written. One healthy save / reload job (sv-healthy-saveload of save-empty-lot-1212) on the new build: `devlist:` line with
   adds (sim) > 0, removes on main, repairs 0. This also settles I-1213-2.
4. The fix reaches no integration build yet: needs a fold into integration-1212d or its successor.
