# Lane A: last held lots (2026-12-05)

Branch `gaps/lane-a-lastlots-1205` (worktree `.claude/worktrees/lane-a-lastlots-1205`), off `gaps/clouded-integ-1205b` (9196a2430).
Pushed to remote `dev` only. Design and evidence: docs/370 §77. Rule: docs/376 §11.

## Per target
- **Time portals (GPE8_Future, Oasis Landing base camp):** the travel arrival already pages the vacation home in through the
  `Lot.MoveIn` pre-hook before EA reads its portal; the real gap was a page-in that lags a frame. New `kCloudedTimePortal` (default
  off): TimePortal pin -> RP, page-in replays EA's `PostWorldInit` body and one missed `RestartPortal`, arrival waits for the home
  lot (ceiling 600 frames). `mods/ts3fixes/src/CloudedTimePortal.cs`.
- **Bridgeport PublicRoomMarker lot:** offline-only gap. Live `HasVirtualResidentialSlots` (residential + PublicRoomMarker) makes it a
  B2 apartment unit, already lifted. Scan fixed (`aptByMarker`).
- **Roaring Heights tomb marker lot:** already lifted by kCloudedTombs (+keys, treasure, ownables). Offline next rule is the kHangout
  venue class (docs/375 G3), live-decided. Nothing built.

## Builds
- `ts3fixes.lane-a-lastlots-1205`: `game-copy/ts3fixes.package.lane-a-lastlots-1205`, sha256 acb1dfe39429, tuning bcfbcc542b10
  (integ 1205b2 switch set + kCloudedTimePortal). Native and agent unchanged: `native.clouded-integ-1205b`, `ts3agent.package.clouded-integ-1205b`.

## Queue
`tools/harness/queues/lane-a-lastlots-1205.json`: 2 jobs, correctness only, dry-run OK, NOT ARMED.
1. `ol-timeportal-lastlots-1205` (smoke, stopQueueOnFail): requires `time portal replay lot=0x37020058F6654360 portals=[1-9]`.
2. `bp-publicroom-lastlots-1205`: requires `apartment-replay lot=0xF5900033BA9E8B40`.

Arm (from the main checkout, after the running clouded chains):

    TS3_NIGHT=1 node tools/harness/chain.ts start lane-a-lastlots-1205 --after clouded-integ-1205b .claude/worktrees/lane-a-lastlots-1205:tools/harness/queues/lane-a-lastlots-1205.json

## Open
- No repro travels into Oasis Landing by portal with born lots: the arrival wait (I-660-93) has no live job. Needs a repro: home
  world save with a placed portal (agent `portal_prepare`), travel, check `cloudedborn: travel arrival ... paged` and the household
  standing at the portal.
- Counters: none added. The 6000-6999 maintainer block is not in `tools/registry.ts` yet (allocator says "ask Rodney for a new
  maintainer block"); log lines only.
- Re-cloud: `RecloudCore` does not lift TimePortal; a re-clouded portal lot keeps its old behaviour.
- Scratch `rhgame` folder (junctions into the Steam install and InstalledWorlds) is in the session scratchpad; remove only with
  `cmd /c rmdir` per junction (never a recursive delete).
