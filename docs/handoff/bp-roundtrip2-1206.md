# Handoff: Bridgeport round-trip lots, part 2 (2026-12-06)

Worktree `.claude/worktrees/bp-roundtrip2-1206`, branch `bugfix/bp-roundtrip2-1206` (off bugfix/bp-roundtrip-1206 98ea3146b). Edits UNCOMMITTED, not built, selftest not run.
Evidence: clouded-integ-1205c worktree `probe-out/queue/clouded-integ-1205c13-2026-12-06-bp-publicroom-lastlots-1205-c1205c-0742-ts3native.log` (lines 3304-3352) and the bp-lane-d-alarms `-0751-ts3native.log` (3514-3555).

## Findings
1. Trees: `0xF59000345CBEA780` (Maloney Tower, proxy pins=rabbit hole) `diff missing TreePlumbPurple`, `0xF5900033449658C0` (Still Water, resident vehicle) `TreeBamboo`. `objects b/a` = reload/save, so the save holds one more tree, native too (83/84). Page-in of A780 ran during the world load with `objects=83 vanilla=83 census=ok`, so the extra tree appeared AFTER the page-in check, before the save; no log line names its creator (clouded-create summary dropped=1277). Both lots are the only differing lots with `clouded-ids: first ... unpaired=1`. Cause NOT found (open): page-in twin vs EA spawn undecided.
2. `diff none`, reload +1: `0xF590003344965840` (295/294), `0xF590003344965820` (200/199, resident-vehicle). Count is the native vector count; class census equal. Two candidates: (a) a no-script native-only entry (§33/§88 kind; 5840 page-in already read `objects=293 vanilla=292 census=ok`), (b) an object listed from the global manager at the save (lot query world-lot pass, §85) that EA's load puts in the lot vector. Class still unknown.
3. piano / use-check: test miss [verified]. After the reload only 1 born lot (the re-clouded residential 58B0); no Bridgeport marked lot with a Piano is a community lot (the 10 GrandPiano lots are all residential), so `holder piano FAIL no born community piano`; use-check then read the Sim's own `SocialInteractionA`. Steps had no mustMatch.

## Edits made (uncommitted)
- `mods/ts3fixes/src/CloudedBorn.cs`: `CbLotState.Outside` + `Odd`; CbState counts listed objects whose manager is the global one (`Outside`, candidate b) and lists native vector entries with no proxy by product key (`Odd`, candidate a); round trip compares `Count + Outside` at both ends (exact for b, a real extra still differs); roundtrip-diff line gains `outside N/N odd [..]/[..]`; new `cloudedborn: roundtrip-ids lot=..` line lists save-side ids of each class the reload lacks, flagged `m` (in mark) / `r` (alive after reload) -> names whether the extra tree is the world-file id or a new one.
- `tools/harness/repros.json` clouded-holders-bp: piano/set_speed/use-check steps removed with a note (piano covered by clouded-holdersr2-1205).

## Next
1. Build (`build-fixes.ts --tag clouded-bprt2-1206`, same 41 kClouded* as ts3fixes.clouded-bprt-1206), register in builds.json; selftest-all 0 FAIL (CloudedBorn compiles? `Simulator`/`World.ObjectGetProductKey` used as in CloudedRecloud.cs).
2. Repin `tools/harness/queues/bp-publicroom-lastlots-rerun1-1206.json`, dry-run 0 fail.
3. Commit, push dev; fix-ledger row on master via propagate.ts add (uncommitted); docs/370 §93 entry.
4. Rerun reads the `roundtrip-ids` and `odd/outside` lines; then fix the tree source (if `m` id gone and new id kept: a page-in/deferred twin) and decide 2(a).
