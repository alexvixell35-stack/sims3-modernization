# Release queues for the clouding release (branch `feature/release-queues-1230`, 2026-12-30, NOT RUN)

Base: `merge/clouding-final-1229` @ 9d798dd773. No product code, builds or game runs.

## Queues (`tools/harness/queues/`)
| File | Jobs | Est. min |
|---|---|---|
| `release-1-matrix-ea` | BP matrix reload smoke, full trip | 35 |
| `release-2-famswitch-ea` | yes-save, et-yes | 20 |
| `release-3-lotrepair-ea` | lot-repair-older, lot-repair-save-mid, page-copy-save | 45 |
| `release-4-saveown-ea` | safespot-asleep-save, save-own a, b, c | 34 |
| `release-4b-saveown-control-ea` | only if a, b or c is unclear | 12 |
| `release-5-misc-ea` | trip-wait-stuck, marker-last, hhcleanup keep (3) | about 60 |
| `release-resortstaff-ea` | smoke, keep | 22 |

## Pins and repin
Placeholders are the present EA builds: `ts3native.asi.clouding-final-1229-ea169`, `ts3fixes.package.clouding-final-1229b-ea169`, `ts3agent.package.clouding-final-1229b-ea169` (both older than 9d798dd773; resort staff keeps its `-ea169` fixes). The repair, safespot, save-own, marker-last and famswitch queues lost their lane fixes pins: the final build must contain those fixes. `iniBase` values are the source jobs' own. Group 1 had a `ts3native 0.36.379-clrel1228` log requirement; removed.

For the final set, per queue file:
`node tools/harness/repin.ts <final-build-set> --queues "release-*" --include-pinned --dry-run`, then without `--dry-run`.
Not tried: check the dry-run output lists asi, fixes and agent for every job.

## Before running
- Group 1: harness fixes of `matrix-lot-compare-1230` are taken (e03710b6a6); `--recloud-first` now asks lots without a household first. No merge needed.
- Group 1 `carried` answer: it counts save-load deferred lots that the barrier carries unpaged (`sCarry`, `CloudedCarry.cs:170-195`). Carry needs native `[Clouded] CarrySaveArmed=1` (`clouded.cpp:5145-5148`); the shipped ini has 0, so with shipped defaults NO lot stays out during a save [verified in source, not in game]: deferred lots page in (`CloudedSaveLoad.cs:531-547`), the rest via save-complete (`CloudedSaveBarrier.cs:780-782`). The queue now proves the page-in path and requires `carried=0 ... r=0`. PLAN.md already lists CarrySaveArmed under "Clouding switched off, to fix".
- Group 1 jobs now set `Clouded.SaveLoad=1` and `CarrySave=1` (shipped ini values; the iniBase has neither, so native read 0). OPEN: the iniBase `[Clouded]` section (Born=0, RecordSkip=0, KeepScriptState=0) is not the shipped one; other release queues use it too. Compare with `native/ts3native/ts3native.ini` [Clouded] before running.
- Group 3: the re-cloud slot wait (180 s, hollow before) was NOT lengthened; do that in the repros before running.
- Resort staff: can run now (asi/fixes/agent exist, dry run exit 0) if `CloudedResortStaff.cs` is unchanged in the final build.
- savefail-safespot-release-ea: known issue, deliberately not a release job. No SV/IP matrix queue.

## Missing-grave job: NOT written
Fix: urn save-through, `docs/1061-separate-save.md` section 10 (`.keep-<time>` copy).
Findings (read in source):
- `CloudedBornCheck` ops `urnbreak`/`urnmend` leave one parked NPC urn unattached; need `reflect_set` `Instantiator.kCloudedUrnTestOps` true.
- With release defaults (`kCloudedUrnTripDestroy` on) such an urn is destroyed, with no copy. The keep path for this repro needs that tunable set false in the job (test only, read per call).
- Loading the keep copy needs a new harness step: copy `<save>.sims3.keep-<UTC>` to a new, unused save name. None exists.
Job shape: recloud a lot with an NPC urn; `urnsref`; urnbreak; save under a new name; require `save keep: full copy of the old save made` (first save must already exist, else "no old file"); load the copy; `urns` must say equal; fail if urnbreak says `none parked`.

## Audit
`test-audit.ts --at write`: 0 V, 0 J on all seven; all dry runs exit 0. P lines: repro-sim-wait (save-own make repros), estimate drift (group 5), resort staff foldable.

## Scratch
`C:\ts3wt\release-queues-1230-gen.js` and `-audit-*.log`, `-dry-*.log` (outside the repo).

## Not done in the second session (context cap)
- Group 3 re-cloud slot wait (180 s) not lengthened; needs a progress guard.
- Missing-grave job not written; the source question (can a shipped player path reach it, which Sims) is not answered beyond the findings above: `kCloudedUrnTripDestroy` on destroys the unattached urn with no copy.
- Final test-audit, dry runs and gate docs rows for groups 2-5 not redone; no PLAN.md, fix-ledger or docs rows added.

## Third session (2026-12-30): shipped settings
- EA "shipped ini" = `tools/ea-ini.ts` output `ts3native-ea169-rc.ini`, not the repo ini. Every job (except ourMods:false save-own-c) uses `iniBase game-copy/ts3native.ini.release-queues-1230-ea169` (that output for this branch, registered in builds.json) and `releaseDefaults: true` (no dogfood, no Light/PkgLock overlay). `job.ini` holds harness keys only (`UserDiag.LinesPerPrefix`, `DxDiagCache` at the shipped 0).
- FINAL SET: regenerate that ini from the final source (`node tools/ea-ini.ts --out <dir>`), register, and repin `iniBase` with asi/fixes/agent.
- Lot repair now runs with shipped `PageCopy=1`: new step `page_files damage part "copy"` flips the second copy too. Re-cloud slot waits 180 s -> 900 s (progress guard 150 s kept).
- Checks: seven dry runs exit 0, test-audit 0 V, page-files self-test ok. Not run: save-matrix.ts self-check, gate-check.
- Gate-ready NO: PLAN.md, fix-ledger and docs/index rows not added.
- Background runs alive: none.

## Fourth session (2026-12-30): gate needs
- Exit 0: `save-matrix --self-check`, `queue --self-check` (prints "self-check ok" at the end; slow), `test-audit --at gate` (0 V), dry runs of the seven release queues.
- The 76 self-checks `selftest-all --list --changed` names, run one by one: all pass except `cleanup.ts --self-check` ("game running: apply refused", a game job was up; not in this diff). `selftest-all --self-check` passed on rerun without a time limit.
- PLAN.md, fix ledger, docs/index, docs/1020 (static review, pre-mortem) and the ini builds.json row added. Not run: gate-check.
- Read of the diff: no job passes without its scenario, no non-shipped product setting, no personal paths. Before a run, make sure no `SvOwnQ-1230` save exists.

Page-in fix (2026-12-30): merged merge/clouding-final-1229 @ ecb1860a09; release-1-matrix-ea now counts `recloud in ... census=equal` (smoke 2, trip 1). Not done: the trip job proves one save only, save-matrix.ts does not re-cloud before the identical or trip saves.
