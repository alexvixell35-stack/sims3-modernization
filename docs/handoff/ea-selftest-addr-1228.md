# EA selftest: Steam address literals in tests (2026-12-28)

Branch `bugfix/ea-selftest-addr-1228`. Test code only, no shipped code changed, nothing run in game, not merged.

The EA build of the native selftest (`/DTS3A_TABLE`) compared or corrupted literal Steam addresses while the code uses
`TS3A(...)`. Wrapped in `TS3A`: `arenatail-test.h` (pad patch and header writer sites; offsets written as row plus or
minus n), `memdiag-test.h` (manager and cache vtables), `selftest.cpp` (the same vtables, RG site 15, owner slots, probe keys).

Result (selftest exe only, each build compiled by hand, not `build.cmd`):
- Steam: `selftest ok`. The first run failed the timing assert at `p5b-test.h:432`; the rerun passed.
- EA 1.69 (the exe holds "EA app 1.69.47"): still FAILS, at `selftest.cpp:6671` (`TestXformGuard`). Stopped there after the
  five fix rounds allowed.

Next: `selftest.cpp:6656` sets `parent[0]` to the literal `0x01042CA8`; `crashfx.cpp:141` compares `TS3A(0x01042CA8)`
(EA 0x0108DCD0). Wrap it (and any `0x0107396C` there), rebuild EA, continue. Test literal, not shipped code [verified by reading].
The rest of the EA run is unknown.

## Sweep (2026-12-28, second pass)

Bulk wrap of test literals that have a moved EA row and are used by shipped code as `TS3A(...)`. Left: literals with no
table row (350 hits, not checked one by one) and literals inside message strings. Reverted where the consumer is a Steam
value: `heapcall-test.h` (invented register value), `allocsites-test.h` (raw Steam owner table).

Result (same hand compile; `probe-out/scratch/build.cmd ea|st`, ignored by git):
- Steam: `selftest ok`. The first run failed the timing assert at `p5b-test.h:466`; the rerun passed.
- EA: still FAILS, at `apex-test.h:67` (`g_apexStood == st1 + 4`). Not analysed: fix-round limit reached. The rest of the
  EA run is unknown. `saveslim-test.h:208` failed once and passed on the rerun (cause not checked).

Shipped finding, not changed [verified by reading]: `allocsites.cpp:993-998` stands the Steam owner ranges
(`allocsites-owners.h`) down only under `TS3A_RETAIL`, so on EA 1.69 `[MemDiag] AllocSitesOwners=1` labels owners from
Steam ranges. Default 0; diagnostic labels only, patches nothing.

## Third pass (2026-12-28)

EA and Steam selftests run to the end (`selftest ok`). All stops were test faults; see docs/232, last section.
