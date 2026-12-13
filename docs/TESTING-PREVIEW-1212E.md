# Testing the preview branch `preview/clouding-1212e`

Unfinished work, not a release. "Clouding" means: lots far away are unloaded, and loaded again when they are needed. These tests check that a lot comes back the same.

**Before you start**
- Steam 1.67 only. Our build has no clouding on retail 1.67.
- Work on a copy of a save. Back up first: `node tools/harness/backup-docs.ts`.
- Far Sims off: do not turn on any `kFarSim...` switch.
- We test on Apex Radiance with its RTX Remix bridge. Use your own Apex install. You need the expansion pack of the world you test. Start with few mods.

**Build:** follow [BUILD.md](BUILD.md), then run `native\ts3native\build.cmd`, `node tools/setup/build-fixes.ts` and `node tools/harness/build-agent.ts`. A normal build has the clouding switches these tests need.

**Register your builds.** Our rows in `docs/data/builds.json` name files that only we have. Copy your four files into `game-copy/` and add a row for each. Use one name everywhere, here `mytest1212e`:

| Your file | Copy to |
|---|---|
| `native/ts3native/out/ts3native.asi` | `game-copy/ts3native.asi.mytest1212e` |
| `native/ts3native/out/ts3native.ini` | `game-copy/ts3native.ini.mytest1212e` |
| `build/ts3fixes.package` | `game-copy/ts3fixes.package.mytest1212e` |
| `build/ts3agent.package` | `game-copy/ts3agent.package.mytest1212e` |

`node tools/builds.ts add game-copy/ts3native.asi.mytest1212e --name ts3native.asi.mytest1212e --commit <your commit> --lineage preview` (the same for the other three)

**Pin a queue.** Copy the queue file in `tools/harness/queues/` to the new name below, then run this for each copy. It must end with `1 OK, 0 skip, 0 fail` and can take a few minutes:

`node tools/harness/repin.ts mytest1212e --queues my-sweeps --include-pinned`

**Start a test:** `node tools/harness/queue.ts tools/harness/queues/<your copy>.json --only <job>`. Add `--dry-run` to check it without the game. All tests start from the main menu and need no save from us.

| Test | Your copy: copy of | Job | Time limit |
|---|---|---|---|
| `clouded-sweep-sv-smoke` (3 lots, start here) | `my-sv-smoke`: `clouded-sweep-allworlds-1208x3`, with `run.repro` of the job changed to `clouded-sweep-sv-smoke` | `sv-clouded-sweep-1208x3` | 90 min |
| `clouded-sweep-ip` | `my-sweeps`: `clouded-sweep-allworlds-1208x3` | `ip-clouded-sweep-1208x3` | 90 min |
| `clouded-sweep-ap` | `my-sweeps` | `ap-clouded-sweep-1208x3` | 90 min |
| `clouded-saveload-bp` | `my-saveload`: `clouded-1208z-harness-rerun1-1212f` | `sm-bp-saveload` | 75 min |
| `recloud-ip-houseboat` | `my-houseboat`: `recloud-orphan-fx-rerun1-1206` | `ip-recloud-houseboat-laneb-rr2-1206` | 60 min |

We only dry-ran these queues from this branch; we have not run them in the game from it.

**Good:** the job says `PASS`; in a sweep every `sweep 0x...` line says `PASS census=equal`.
**Bad:** `FAIL`, a crash, a freeze, a script error, or a lot that comes back empty or with objects missing.
**No answer:** `N/A` or `VOID`. The test measured nothing; send it anyway.

**Send back:** the results file in `docs/data/results/`, and for a failure the job's logs from `probe-out/queue/`. Add your commit, Apex version, packs, mod list and PC. Remove your user name from paths. Do not post saves, dumps or EA files.

**Known gaps**
- Unloaded homes look empty in Edit Town when the save has no active household.
- Travel is not finished. Do not travel with this build.
- Far Sims stop themselves. Leave them off.
- When a home is unloaded while its toddler or baby is home alone (the game shows a placeholder then), the child may not come back, and saving keeps that state. Never use this build on a save you want to keep. If a toddler or baby is missing, tell us the household name.
