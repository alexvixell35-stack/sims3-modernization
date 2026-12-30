# quit-reload-join-steam-1229: Steam proof of the joined freeze-on-reload/quit fix

Branch `bugfix/quit-reload-join-steam-1229`, from `bugfix/quit-reload-join-1229` 6ac8f7acc. `mods/` and `native/` are unchanged from it.

## Done (2026-12-29)
- Contains fb4e7df4f, 514b820c9, 22c8e0251 (ancestors), `PutHook_v035`, and the two `quitsimreset` lines in `proven-fixes.txt`.
- `PutHook_v035` IL checksum a4bfcc1c = `PutHook` in the published v0.3.5 (package sha 0140b3c5) and v0.3.7 (877f7833) packages; unique in the new DLL (new `PutHook` d1e4f1fa). `ssremap --tag v035`: 72 kept bodies match, 2 restart once (accepted). v0.3.6 asset not checked.
- Added repros `quit-sim-reset-travel-base`, `-menu-intact`, `-cycles-smoke/off/on` (12 `inWorld` steps) and the queue, from 36d01fc1cd. `travel` and `travel-off` stay this branch's newer versions.
- Builds `quit-reload-join-1229-steam167` (asi, ini, ts3fixes package), lineage `quit-sim-reset-1228`. Native selftest ok with a private TMP/TEMP. Agent stays 1228e.
- Queue `quit-sim-reset-proof-1229` (11 jobs, about 3 h) repinned, version regex now 0.36.379-clrel1228; dry run rc 0 (WARNs: runtime-joined lines, pending ledger rows). NOT RUN.

## Left
- **HOLD:** do not start the queue until the trip-reload lane is proven in game.
- selftest-all and gate-check were not run on this head.
- The "no lost-lots or missing-grave feature commits" check was by commit subjects and file names only.
- Temp folders `C:\ts3wt\_qrj-rel` and `C:\ts3wt\_tmp-qrj` can be deleted.

## Duet's selftest failures (comment 8183460457, on 6ac8f7acc)
Test files only; `mods/`, `native/`, builds and queue pins unchanged. Lenovo's c87b02ca4 (docs, queues, repros) fixes none of them.
- `hide-spawns --self-check` and EACCES for savebarrier, savecomplete, lostsim: `tools/selftest/mutant.ts` used `child_process` directly. It now imports `execFileSync` from `csc-shim.ts`.
- `selftest-all --self-check`: `bornreview` added to `LOCAL_ONLY` (as in d1439b045e).
- `desimrefs`: stale source pin; 4c79de256 added the `ResetException` rethrow. Pin taken from 48e1c20872.
- `hookbodies`: not a branch fault. `dev` has no `v0.3.7` tag.
- Linux and macOS not run here.
- `merge/clouding-final-1229` already has the bornreview line and both pins; it needs only the mutant.ts import line.
- `savebarrier` (hidden on Duet by EACCES): stale pin, `FAIL compaction reloads outside sSbOwnLoad`. de514cc7e3 (here, not on merge/clouding-final-1229) reloads only through the main menu; the pin now expects that. Take this pin only together with de514cc7e3.
- Run here, Windows: desimrefs, savebarrier, savecomplete, lostsim, bornreview, `hide-spawns --self-check`, `selftest-all --self-check`, all pass.
