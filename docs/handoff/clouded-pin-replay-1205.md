# Handoff: clouded pin replay (2026-12-05)

Branch `bugfix/clouded-born-mark-1204`, worktree `.claude/worktrees/clouded-born-mark-1204`. Design and tables: docs/370 §26-§27.

Done (committed): `CloudedReplay.cs` (page-in replay), `CloudedCore.PinLifted` + `kFlagWbData`, `CldPinOf` lift during the
cloudedborn mark only, `StartupComplete` hook recording `HasData`, mark flag 8, native `clouded.cpp` keeps bit 8 (+ selftest
block in `clouded-test.h`). ts3fixes compiles with `node tools/setup/build-fixes.ts --on kCloudedBorn,kCloudedVacant`;
selftest cloudedcensus PASS, mutation 2 FAIL.

Left, in order:
1. Native build: `native/ts3native/build.cmd out-clouded-p2q` (selftest runs in it); register `native.clouded-p2q-1205` in
   docs/data/builds.json with sha256.
2. ts3fixes build `--on kCloudedBorn,kCloudedVacant`; check read-back True/True; register `ts3fixes.clouded-p2q-1205`.
3. Queue `tools/harness/queues/clouded-bp-rerun2-1205.json`: copy `clouded-bp-rerun1-1205.json`, repin both builds, both
   jobs (bp, ip) pass on `marks [1-9]` / hold left >= 1 with rerun15's round trip and save rules; add read-back regexes for
   `cloudedborn: mark replays world-builder data yes` and no `cloudedborn: replay lot=.* threw`. Dry-run.
4. Registry bug: `tools/registry.ts reserve fixes` handed out 1994, which collides with UnseenOutfitDefer's in-code slots
   1981-1999 (docs/registry.md row; the "**1994+** next free" row is wrong). Released; the replay has no counter. Fix the tool
   (it ignores that row) before the next fixes reserve.

Risks: `MooringPost.PostWorldLoadFixup` position in EA's initializer order not seen in the NRaas list [inferred: an EP10 list];
its steps are per-boat visuals/footprint, independent of the others. Spawner alarm phase starts at page-in.
