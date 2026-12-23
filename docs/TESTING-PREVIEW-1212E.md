# Testing the preview branch `preview/clouding-1212e`

Unfinished work, not a release. "Clouding" means: lots far away are unloaded, and loaded again when they are needed. These tests check that a lot comes back the same.

**Update of 2026-12-13.** New since the first push of this branch (`30fbb0a5a`). All of it is compiled and passes the offline tests. None of it has been run in the game yet, so treat it as untested.
- **Graves:** a dead Sim keeps one grave while its lot is unloaded. A search for that grave loads the lot and returns the real one.
- **Family links:** when the body of a Sim is taken away for a while, the father of a pregnancy and the giver of a reward are no longer forgotten. They are linked again when the Sim is back.
- **Household wishes and work:** a lot that a wish, an opportunity or a job of your household points at stays loaded. A household Sim is sent to work or school also when that lot is unloaded.
- **School:** children and teens without a school bus are sent to school again. Our releases since v0.3.0 stopped that by mistake.
- **Re-cloud reasons:** when a visited lot is not unloaded again, the log now gives a summary of the reasons (`recloud-auto: sum ...`), at most one line per 10 minutes.
- **Test setup** (thanks to a tester's report): a game that does not show "Mod Scripts Found" no longer fails the first step, which then takes about 2.5 minutes. The save and load queue starts without our internal build gate. A missing world message names `TS3_BIN`.
- **The five tests themselves** had faults that a tester's run showed. They are fixed, but the new versions have not run in the game either. The sweep now also tests a lot that the game loaded before its turn, so a sweep can now say `FAIL` where it said `SKIP` before. It waits while the game unloads a houseboat by itself, switches off the part that keeps near lots loaded, and loads the lots that are left at the end. The Bridgeport test pauses sooner after the load; it can still find `0 of 0`.

**Update your clone and build again**
1. `git status` shows the files you changed. Put back ours: `git restore docs/data/builds.json tools/harness/repros.json` (this drops your own rows and edits in these two files; keep a copy if you need them).
2. `git pull --ff-only`
3. Build all four files again, copy them to `game-copy/` and add the four rows again, as below. Use a new name, for example `mytest1212e2`: the version of the native file changed.
4. Make the queue copies new and pin them to that name.

**Before you start**
- Windows 10 or 11, the only tested setup (Wine / Proton: see below). Steam 1.67 only. Our build has no clouding on retail 1.67.
- Use only copies of saves, never a save you want to keep. Back up first: `node tools/harness/backup-docs.ts`.
- Far Sims off: do not turn on any `kFarSim...` switch.
- We test on Apex Radiance with its RTX Remix bridge. Use your own Apex install. You need the expansion pack of the world you test. Start with few mods. Your Apex install must already run in `Game\Bin`. The queue copies in only our four files (put back at the end); it does not install Apex. If your Steam library is not `C:\Program Files (x86)\Steam`, set `TS3_BIN` to your `Game\Bin` folder first (docs/TESTING.md), also for the pin step below.

**Build:** follow [BUILD.md](BUILD.md), then run `native\ts3native\build.cmd` (needs Visual Studio C++ tools, about 5 min), `node tools/setup/build-fixes.ts`, `node tools/harness/build-agent.ts` and `tools\harness\rewind\build.cmd` (the queues refuse to start without `tools/harness/rewind/out/rewind-spike.exe`). The two C# builds need the game assemblies from BUILD.md "Game script DLLs" in `game-copy/assemblies/` (or `TS3_REF_DIR` pointing at them). A normal build has the clouding switches these tests need.

**Register your builds.** Our rows in `docs/data/builds.json` name files that only we have. Copy your four files into `game-copy/` and add a row for each. Use one name everywhere, here `mytest1212e`:

| Your file | Copy to |
|---|---|
| `native/ts3native/out/ts3native.asi` | `game-copy/ts3native.asi.mytest1212e` |
| `native/ts3native/out/ts3native.ini` | `game-copy/ts3native.ini.mytest1212e` |
| `build/ts3fixes.package` | `game-copy/ts3fixes.package.mytest1212e` |
| `build/ts3agent.package` | `game-copy/ts3agent.package.mytest1212e` |

`node tools/builds.ts add game-copy/ts3native.asi.mytest1212e --name ts3native.asi.mytest1212e --commit <your commit> --lineage preview` (the same for the other three)

**Pin a queue.** Copy the queue file in `tools/harness/queues/` to the new name below, then run it once for each of the four copies (`my-sv-smoke`, `my-sweeps`, `my-saveload`, `my-houseboat`; replace `my-sweeps` in the command). Each run must end with `1 OK, 0 skip, 0 fail` and can take a few minutes:

`node tools/harness/repin.ts mytest1212e --queues my-sweeps --include-pinned`

**Start a test:** `node tools/harness/queue.ts tools/harness/queues/<your copy>.json --only <job>`. Add `--dry-run` to check it without the game: it must print no `preflight: FAIL` and no `a real run would refuse to start`. The lines `Bin ApexRadiance.asi ... (NOT the fork build)` are normal for you. The backup step copies to `D:\Sims3-backup` when a D: drive exists, else next to your Documents folder. All tests start from the main menu and need no save from us.

| Test | Your copy: copy of | Job | Time limit |
|---|---|---|---|
| `clouded-sweep-sv-smoke` (3 lots, start here) | `my-sv-smoke`: `clouded-sweep-allworlds-1208x3`, with `run.repro` of the job changed to `clouded-sweep-sv-smoke` | `sv-clouded-sweep-1208x3` | 90 min |
| `clouded-sweep-ip` | `my-sweeps`: `clouded-sweep-allworlds-1208x3` | `ip-clouded-sweep-1208x3` | 90 min |
| `clouded-sweep-ap` | `my-sweeps` | `ap-clouded-sweep-1208x3` | 90 min |
| `clouded-saveload-bp` | `my-saveload`: `clouded-1208z-harness-rerun1-1212f` | `sm-bp-saveload` | 75 min |
| `recloud-ip-houseboat` | `my-houseboat`: `recloud-orphan-fx-rerun1-1206` | `ip-recloud-houseboat-laneb-rr2-1206` | 60 min |

We only dry-ran these queues from this branch; we have not run them in the game from it. A contributor ran all five on the first push of this branch: every lot that was unloaded and loaded again in the three sweeps came back equal. Some jobs still ended with `FAIL` for reasons in the test itself, for example `household deferred 0 of 0` (the save and load test found no lot to measure). Send those too.

**Wine / Proton:** the guide's steps are written for Windows and were only dry-run there; we have not tried them under Wine. Dalexlol's earlier results (Steam Deck, Wine + DXVK, forced repros, off arm then on arm; see docs/902 and docs/data/results/2026-11-23-dalexlol-*) were run with his own runner, so Wine is not ruled out. As the scripts stand, these are Windows-only: `build.cmd`, `csc.exe` and MSVC builds, `queue.ts`, `cycle.ts`, `status.ts`, `apex-run.ts` (PowerShell, `taskkill`, `tasklist`, `TS3W.exe` handling) and the Frida probe. `verdict.ts`, `backup-docs.ts` and `stuck-scan.ts` use no Windows-only commands, but we have not run them on Linux. If you have your own runner, use the repro steps in docs/TESTING.md section 2 (`tools/harness/repros.json`, the in-game agent on `127.0.0.1:47891`; `repro.ts` also calls Windows process tools, so it may need changes) and send the evidence as before. A run on Wine that fails in these scripts is a finding, not your mistake: please tell us where.

**Good:** the job says `PASS`; in a sweep every `sweep 0x...` line says `PASS census=equal`.
**Bad:** `FAIL`, a crash, a freeze, a script error, or a lot that comes back empty or with objects missing.
**No answer:** `N/A` or `VOID`. The test measured nothing; send it anyway.

**Send back:** the results file in `docs/data/results/`, and for a failure the job's logs from `probe-out/queue/`. Add your commit, Apex version, packs, mod list and PC. Remove your user name from paths. Do not post saves, dumps or EA files.

**Known gaps**
- Unloaded homes look empty in Edit Town when the save has no active household.
- Travel is not finished. Do not travel with this build.
- Far Sims are not ready. Leave them off.
- When a home is unloaded while its toddler or baby is home alone (the game shows a placeholder then), the child may not come back, and saving keeps that state. This is not fixed in this update; the fix follows in the next one. If a toddler or baby is missing, tell us the household name.
