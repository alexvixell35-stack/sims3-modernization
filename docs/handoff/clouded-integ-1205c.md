# Handoff: clouded integ set c1205c (2026-12-05)

Branch `gaps/clouded-integ-1205c` (worktree `.claude/worktrees/clouded-integ-1205c`), from `gaps/clouded-integ-1205b` ad537aaa3
(menu-settle a517a0883, vacant-row 8edf71123 and the b3 repin are in). Not on master (harness changes go to master only between
game runs). NOT RUN, queue not armed.

## Merged
- master 04d92d663 (registry block 6000-6999, `kCounterSlots` 7000)
- gaps/lane-a-lastlots-1205 19fab4ff9: time portals, `kCloudedTimePortal` (docs/370 §77)
- gaps/lane-b-recloud-1205 a449180ce: rc1k 0/1-based seed fix, houseboat picker (§78)
- gaps/lane-b3-houseboat-1205 da71e76e7: `kCloudedRecloudUnits`, counters 6000-6002 (§78.2). `CloudedRecloud.cs` merged without a
  conflict against lane B's picker; lane E's wish cancel sits after B3's hull check (`RcHullsOut` fails first, then `HpCancelWishes`).
- gaps/lane-c-rabbitholes-1205 aa4406ed2: `kCloudedRhAway` (§79)
- gaps/lane-d-alarms-1205 d3c8b4c69: `kCloudedAlarmPark` + generic-cloud GC-1..3 `kCloudedGenericClass` (docs/376 §11.6, §11.7)
- gaps/lane-e-household-1205 e75068114: `kCloudedHouseholdPlan`, native op 0x20000 memory gate (docs/376 §11.8)
- bugfix/clouded-npchome-row-1205 91ed656a7 (§80)
- feature/clouded-sweep-rewind-1205 45595e2e2 (contains 8200f91d9, feature/clouded-sweep-1205, feature/rewind-player-baseline-1205; §81)
- feature/venue-from-logs-1205 e874bb1ff (§43.7)
- bugfix/worktree-heal-1205 7d062020a
- feature/venue-hangout-1205: not on dev (nothing to merge).

Not included: bugfix/rewind-smoke-flake-1205 / rewind-smoke-views-1205 (their fixes are already in via master: 5af29ac67,
d713223a5, 6926a2b45); bugfix/counter-slot-audit-1205 (master-side slot fixes: FglInBound 1496-1505 and unseenoutfitdefer kOd
1981 -> 2570; belongs to a master merge, and Rodney's rule renumbers the clouded side here); bugfix/repro-speed-locked-1205 (already
in); Atlas bugfix/* (Atlas parked for cloud).

## Renumbering
- docs/370: lanes A, B, C, npchome and the sweep all wrote §77: A §77, B/B3 §78, C §79, npchome §80, sweep §81 (refs fixed in code
  comments, queues, repros, ledger, PLAN, index, handoffs; sweep code said "docs/370 sec. 77.2" -> 81.2).
- docs/376: GC-2/3 §11.6, GC-9 §11.7 (was a second §11.6), lane E §11.8 (was §11.6). docs/51: I-670-12 moved under §670; sections
  668-677 unique.
- Counters: cloudedborn 1952-1961 overlapped the unpause-watchdog-1202 reservation 1952-1965 -> 6003-6012 (`registry.ts reserve
  fixes 10`, fixes-6003). `registry.ts check` still lists 4 master-side problems (AgeUpSwap 2006-2007 without a row, the PR #669
  reservation 1943-1951 over its own rows, the stale clouded-saveload-1204 reservation 1988-1991 over kOd 1981-1999; none in the
  clouded source of this line).

## Builds (`*.clouded-integ-1205c`, registered, `builds.ts check` OK)
- `native.clouded-integ-1205c`: ts3native 0.36.312-c1205c, sha256 12b2aa613803 (`build.cmd out-c1205c`, selftest ok)
- `ts3fixes.clouded-integ-1205c`: sha256 0850e297fb3f, tuning 50ac05e3050b; `build-fixes.ts --name ts3fixes-c1205c --on` every
  kClouded* except RecordSkip / KeepObjects (41, lane switches included). Shipped tuning stays all off.
- `ts3agent.package.clouded-integ-1205c`: sha256 2f926eea2c9e (switch names list changed)
- `ini.clouded-integ-1205c`: shipped `ts3native.ini` (unchanged from c1205b), sha256 41009dd1ac44
- `ts3fixes.clouded-integ-1205c2` (2026-12-05 21:30 PHT, queue repinned to it): c1205c + npchome-hhborn (6b53d70d2),
  born-repro-1205 (9a2876c63, repros.json clouded-born-sv/-bp/-ip) and npchome-roundtrip-1205 (4341c26ae, census skips
  PlumbBob, cars/bikes + extra Spirits ruled away) cherry-picked; sha256 9191a81603fe, tuning 8a6c81e00d6a
  (`--tag clouded-integ-1205c2`, same 41 switches). native/ini/ts3agent unchanged, so the 0.36.312-c1205c read-back stays.
  preflight.ts now memoizes verdicts per pinned build (this queue's preflight took >5 min, now ~1 min).

## Queue `tools/harness/queues/clouded-integ-1205c.json` (25 jobs, dry-run clean)
Smoke `sv-smoke-c1205c` (stopQueueOnFail), lane A 2, lane C 2, lane D 3, lane B 2, lane E 1, B3 units 2, npchome 2, generic-cloud
7, then the sweep: sv-sweep-smoke (stops the queue on FAIL), sv, bp (`sweepRewind`, queue `rewind: auto`; Bin state
player-rewind). Every job: ini Born=1 ReserveIds=1 KeepScriptState=1 Verbose=0 DxDiagCache=1, version read-back
`^ts3native 0\.36\.312-c1205c `, settings-on read-backs for TimePortal, Recloud, RecloudUnits, RhAway, AlarmPark, GenericClass,
HouseholdPlan, with regexCases.

Arm (main checkout, after the npchome chain):
`node tools/harness/chain.ts start clouded-integ-1205c --after clouded-npchome-1205 .claude/worktrees/clouded-integ-1205c:tools/harness/queues/clouded-integ-1205c.json`

## Repro redesign `clouded-born-sv/bp/ip` (bugfix/born-repro-1205, no game run)
Cause of the hollow steps (sv-smoke-c1205b log, [verified] counted): with every clouded switch on, the play flow pages every
vacant row in (and since 6b53d70d2 every NPC home), the live must-loads (untagged venue type, near a household Sim, active
lot) page the rest, so no born lot is left at the save: manifest-written, the harness spawn (300 s) and `left 0` went hollow.
New flow per world: game 1 mark; game 2 `hold left [1-9]` = born at load (non-vacant born lots page in only in live);
Play; wait until the play-flow checks are done (`checks 0`, each passed check is the re-cloud baseline); `recloud:<A>`,
`recloud-in` (page-in on demand, census line), `recloud:<A>` again and `recloud:<B>` (unchanged = born rows, the save keeps
them clouded); harness spawn onto a born row (120 s, soft); hard gate `status left [1-9]` (hollow text names it); save;
reload; `manifests [1-9]` (manifest read); fill to 0; `status left 0`; roundtrip. Targets are fixed vacant lots paged in by
the play flow with rc=0 random=0 census=equal in the 1205b / createdetect logs: SV 0x6C11001AFEEEF710, 0x6C11001FE4606BD0;
BP 0x6C1100337D1DB570, 0xF5900033F6B258B0; IP 0x08F30052D7B71A60, 0x08F3005343EB3F30. Every new regex has regexCases.
Risk [inferred]: if bornscript still holds a logic at the save (KeepScriptState=1), BsSavePageIn pages every born row in
and manifest-written stays hollow; the save-flush and `bornscript: save page-in held` lines name it.

## c1205c3 (2026-12-05, after the c1205c2 smoke FAIL)
- `ts3fixes.clouded-integ-1205c3`: sha256 5f596fbc2c85, tuning a33bd61d7c0f (`--tag clouded-integ-1205c3 --name ts3fixes-c1205c3`,
  same 41 switches). docs/376 §11.9: NPC routes no longer block a re-cloud (EA cancel, retry, 2 s EA fade); household / unknown
  routes refuse and are named. `clouded-born-sv` re-cloud steps take candidate lists. All 25 jobs repinned; native/ini/ts3agent
  and the 0.36.312-c1205c read-back unchanged.

## c1205c4 (2026-12-05, after the c1205c3 smoke FAIL)
- `ts3fixes.clouded-integ-1205c4`: sha256 ed998179abb4, tuning 3901e351f861 (`--tag clouded-integ-1205c4 --name
  ts3fixes-c1205c4`, same 41 switches, tuning values equal to c1205c3). docs/376 §11.10: objects with no script proxy (vanilla
  native-only world content) page with the lot and drop by id; a pre-init proxy refuses; `recloud:<A>,<B>,...` advances on any
  refusal. All 25 jobs repinned (dry-run with preflight: 17 OK, 8 WARN, 0 fail); native/ini/ts3agent and the 0.36.312-c1205c
  read-back unchanged. Look for `recloud native-only ... product=` (names the objects) and `native-only=N ... left=0`.

## c1205c5 (2026-12-05, after the c1205c4 smoke FAIL at step 27 roundtrip)
- `ts3fixes.clouded-integ-1205c5`: sha256 7ee7550efa2e, tuning 2068d4b1cf43 (`--tag clouded-integ-1205c5 --name
  ts3fixes-c1205c5`, same 41 switches). docs/370 §82: round trip compares save vs reload for live lots, page-in after the reload
  for born-at-save lots; reloaded re-cloud rows judged by their classes at the save. All 25 jobs repinned (dry-run with preflight:
  17 OK, 8 WARN, 0 fail); native/ini/ts3agent and the 0.36.312-c1205c read-back unchanged. Look for `cloudedborn: save-snap`,
  `load-snap live N/N`, `roundtrip ... via save` and `recloud reload-in`.

## c1205c6 (2026-12-06, after the c1205c5 smoke FAIL at step 27 roundtrip)
- `ts3fixes.clouded-integ-1205c6` (same 41 switches). docs/370 §83: the +48 on 0x6C11001FE4606BD0 is 326 at the save vs 278
  after the reload (inventory books in our lot vector, not in EA's), no duplicate shown; via=save compares inventory contents
  instead of inventory-held objects; new page-in duplicate guard (`recloud: FAIL page-in created objects`). Still expected to
  differ: PhoneSmart@L0 on 4 lots (open). Look for `held N/N`, `invdiff`, `grew`.

## c1205c7 (2026-12-06, after the c1205c5 smoke FAIL at step 27 roundtrip; c1205c6 never ran)
- `ts3fixes.clouded-integ-1205c7`: sha256 6747e2677835, tuning cd73848213df (`--tag clouded-integ-1205c7 --name
  ts3fixes-c1205c7`, same 41 switches as c1205c6, tuning diff 0) from 92ed4b5fe. docs/370 §84: page-in moves container
  inventory items back to the global object manager (EA's load state); Sim inventory / Sim-carried objects (PhoneSmart) out of
  the census by EA's load rule. All 25 jobs repinned (dry-run with preflight: 17 OK, 8 WARN, 0 fail); native/ini/ts3agent and
  the 0.36.312-c1205c read-back unchanged (kUdKeyMax not raised). Look for `cloudedborn: inv-home lot=... moved=N`, `held 0/0`.

## c1205c8 (2026-12-06, after the c1205c7 smoke FAIL at step 27 roundtrip, differs 3)
- `ts3fixes.clouded-integ-1205c8` (`--tag clouded-integ-1205c8 --name ts3fixes-c1205c8`, same 41 kClouded* as c1205c7). docs/370
  §85: the round trip counts as held only the inventory items in the lot's own vector (0x6C11001FE4606BD0 278/230 fixed). New diag
  lines: `cloudedborn: oow lot=` (toys on 0x6C11001B51A4D8B0) and `cloudedborn: recloud reload-in lot=` (0x6C11001AFEEEF710,
  earlier lost to the overflow bucket), `rcrow` on the differs line. Two lots are still expected to differ until classified.

## c1205c12 (2026-12-06, after the c1205c11 smoke FAIL at step 27 roundtrip, differs 1)
- `ts3fixes.clouded-integ-1205c12` (`--tag clouded-integ-1205c12 --name ts3fixes-c1205c12`, same 41 kClouded* as c1205c11, tuning
  diff 0) from c3e00b4e0. docs/370 §87: the save round trip leaves out an object (same id) placed at one end and Sim-held at the
  other (0x6C11001ADE9027C0 NPC TrashPile, 284/284). queue clouded-integ-1205c11.json repinned (25 jobs; dry-run preflight ok).
  Look for `cloudedborn: roundtrip simheld lot=` or, if it still differs, `simheld r/s` on the roundtrip-diff line.

## c1205c12 queue: rewind (12-06)
- Why c11 never rewound: chain.ts in the main checkout recorded the player record with master's player-baseline.ts, which had no `Bin/.trex/bridge.conf` (b2e03ad1e was not on master), so `playerRewindOn()` refused. Fixed by the master merge 41eb20ac8; the 12-05 snapshot `D:/Sims3-backup/baseline-player-1205` got `Bin/.trex/bridge.conf` (read-only copy of the stock file).
- `tools/harness/queues/clouded-integ-1205c12.json` = c11 + two rewind smoke jobs first (`sv-rewind-c1205c12-a` snapshot, `-b` `rewindRequire rewind`, both stopQueueOnFail). Dry run: preflight 0 FAIL, 1 of 27 jobs from a rewind, sweep jobs keep their per-lot rewind sessions.
- Gap (needs a harness feature, not built): the 22 lane jobs start at the menu (`save: "menu"`) and their repros do their own mark game + born game `load_world`, so `rewindBlock` says "no save to share" and no per-world group forms. Consecutive repros share only steps 0-1 (the game-1 checks differ). Design for the next agent: a queue.ts menu-prefix group (key = world + the repro's steps up to the born game's `picker_play`; snapshot there; later jobs rewind and run `repro.ts` from the next step; refusal/fail = fresh start of the whole repro), plus repros reworked so jobs of one world share that prefix (move game-1-only checks after a reload or into their own job). Born state on disk (skip list under `ts3native/lw/clouded/skip`) must be the same at the rewind point.
