# rc1219d FpIdle restore (2026-12-19)

Fault: merge 401741db5 left the live `LoopIdleHook.IdleHook` without `FpIdle(me)` and put the call into the frozen `IdleHook_v034`
(auto-merge matched the identical tail). Far parking never ran on the rc1219d line (and preview/clouding-1219 @228ebdae0f).
[verified] source at 52f2eff161 and 228ebdae0f; IL of `ts3fixes.package.rc1219d-fold-1219-steam167` (live IdleHook ends at QwIdleAfter, IdleHook_v034 calls FpIdle).

Fix on this branch (base 52f2eff161, same mods/native source as the build commit 849ea55a79):
- live IdleHook calls FpIdle after QwIdleAfter; IdleHook_v034 back to the v0.3.4 body; frozen IdleHook_v035 added (released body, hookbodies PASS).
- tools/selftest/unloaddesim/run.ts: source pins (live calls FpIdle, v034 does not) with mutants. Same pin lines as Lenovo's e271d3961, so the fold converges.
- Lenovo's own fix: bugfix/gapb-farwake-occult-1219 e271d3961 + 0919b52f3 (package gapb-rerun2-1219-ea169, ea169 only, base is master).

Open: build ts3fixes under a new name (recipe of the rc1219d-fold package: tuning --on list not recorded in builds.json), register, gate, swap queue pins.
Not done: selftest-all incremental, gate-check, build, swap. Tonight stays on rc1219d-fold-1219.

## Build done 2026-12-19 night (set rc1219d2-fpidle-1219-steam167)
- Recipe [verified]: `TS3_BUILD_DIR=<abs>/build/rc1219d2 node tools/setup/build-fixes.ts --tag rc1219d2-fpidle-1219` from 6d84d8ee06, plain build, no `--on`: the TUNING_XML of the branch equals the rc1219d package tuning (XML diff = only the `<!-- build ... -->` tag line); builds.json tuning maps of rc1219d-fold and rc1219d2 are identical, tuningDigest differs by the tag only. TUNING_XML did not change between 849ea55a79 and this branch.
- Files: `game-copy/ts3fixes.package.rc1219d2-fpidle-1219-steam167` (sha256 d648f84dd900...); asi, ini, map, agent copied byte-identical from rc1219d-fold-1219-steam167 (shas equal). Registered (4 rows, lineage integration, --no-repin; no queue repinned, nothing of rc1219d touched).
- IL proof [verified]: per-method token-less IL checksum diff (tools/il-checksum.ts methodSums), 19389 vs 19390 methods: CHANGED LoopIdleHook::IdleHook, CHANGED IdleHook_v034, ADDED IdleHook_v035; full ilspy IL diff after normalising offsets and the PrivateImplementationDetails GUID: hunks only inside the LoopIdleHook block plus the static data blob order. Live IdleHook: code size 99 -> 105, `ldloc.0; call Fixes::FpIdle(Sim)` after QwIdleAfter.
- Open: queue (repro `farsim-fs10-force` in tools/harness/repros.json already picks up to 4 NPCs at run time and `parked expect fixed` throws unless one parked; add a short clouding smoke from the clouded-smoke repros), regexCases, dry run + queueGate, gate-check vs bugfix/cl-night-grave-1219 (52f2eff161), arm `TS3_PROPAGATE=0 chain rc1219d2-fpidle-1219 --after meteor-lot-rerun1-1219`, one commit incl. queue, nothing after.
