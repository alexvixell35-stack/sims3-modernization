# Proof job: kCloudedShopStock + kCloudedSmallReplays (EA 1.69)

Branch test/proof-shopstock-1231 from 890fafe4. Nothing run in game.

- Repro `clouded-shopstock-proof-sv` (tools/harness/repros.json), queue `tools/harness/queues/proof-shopstock-1231-ea.json`.
- Flow: new game, born lots drained, pedestals etc placed on the vacant lot 0x6C11001AFEEEF710, pause, save, reload, born page-in of the save-deferred lot, then a forced `recloud:0x6C11001AFEEEF710` and `recloud-in`.
- Stock: ObjectPedestal.OnCreation calls RequestNewProduct outside build mode [verified, EA 1.69 IL], so `place_objects` pedestals stock themselves. Keys are EP11 / EP03 / EP05 OBJD.
- Why the lot is deferred [verified in source, not in game]: a vacant home is listed (CloudedSaveLoad.cs:606-621, CloudedCore.cs:773) if it was not re-clouded this session (:616) and `Clouded.SaveLoad=1` (native default 0, clouded.cpp:5211; set in the queue ini). Camera, household, pin and visitor rules are live facts: a miss reads HOLLOW.

## What a PASS proves
- ShopStock: the born formula judges the deferred lot with stock on it (`cloudedborn: pagein ... random>0 ... census=equal`). Stock is left out of that census only with the switch on (CloudedSpawnerSweep.cs:125, CloudedBorn.cs:988). The re-cloud census keeps stock and proves nothing about it.
- SmallReplays: the page-in replay ran on all three classes (proof line). Its repair effect (tank contents, outfit, bird pose) is NOT proven: nothing reads them.

## Time
Normal run about 15 min (estimate, never run); job limit 30 min.

## Open
1. Build the fixes package from this branch, register `fixes.proof-shopstock-1231`, store as game-copy/ts3fixes.package.proof-shopstock-1231-ea169. Queue pins it; not built.
2. asi and agent pins are clfinal1231d-ea169; check they suit the package. Dry run and test-audit fail only on the missing package. No selftest-all. The game-copy junction exists here: remove the worktree only with cleanup.ts.
3. Lot must exist, take 6 objects, stay listable and accept re-cloud.
4. counts-diff: up to 3 lost objects at equal count reads HOLLOW (pedestal stock swap; the answer does not say which object). The last step is not HOLLOW on every run: a deferred load does not always give stock new ids.
5. The counts snapshot static survives the reload: RtReset does not clear it. The re-cloud poll step reads HOLLOW on any non-match, also on the two faults `REFUSED an earlier step left the world in an unknown state` and `REFUSED native re-cloud calls not live` (the step schema cannot exclude them: `failOn` takes a result path, not a regex).
6. Object keys not checked against EA 1.69: no script or catalogue in the repo lists them.
