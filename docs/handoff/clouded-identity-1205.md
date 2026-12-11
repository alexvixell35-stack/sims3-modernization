# Handoff: clouded stable ids + central reattach list (2026-12-05)

Branch `gaps/clouded-identity-1205`, worktree `.claude/worktrees/clouded-identity-1205`. Design and status: docs/370 §58
(renumbered from §56; §56/§57 belong to gaps/rh-live-1205). Two agents so far; the second stopped at the context limit.

## Done
- Agent 1: `CloudedIdentityCore.cs` + `CloudedIdentity.cs`, switch `kCloudedStableIds` (off), hooks in CloudedBorn /
  CloudedHouseboats, selftest `cloudedidentity`.
- Agent 2: merged `gaps/f2-recloud-desim-1205` (commit b076ebf3a; row layout fix §58.6: `CL_PAGED` bit 23, `CL_SAME` in
  defer, paged rows 7 columns; native + managed selftests updated, census/recloud/unloaddesim/identity selftests pass).
  `CiOutGate` (CloudedIdentity.cs) wired into `RcOut` before `OutBegin`; reattach on every untouched failure. Collision
  remap core (`Collisions`, `Remap`, `RemapLine`) + 3 mutations (11/11 killed). Static results in §58.7 (urn) and §58.8
  (allocator), docs/51 V-660-58c, I-660-58d/e.

- Agent 3: urnstone release built (§58.9, `CloudedIdentityUrn.cs`, selftest 16/16 mutations); re-cloud urn pin lifted under
  `kCloudedStableIds`; mark pin kept on purpose (born cemetery has no live descriptions; decision for Rodney). Stopped at the
  context limit before the native work.

- Agent 4: build `ts3fixes.clouded-ids-1205` registered (read-back x7); harness ops `deadrel[:<id>]` + `recloud-kind:<kind>`;
  repros `clouded-ids-sv` / `clouded-ids-bp` + queue `clouded-ids-1205.json` (NOT ARMED); native reserve + page-in remap in
  clouded.cpp behind `[Clouded] ReserveIds=0` + native selftest (2 mutations killed). `native.clouded-ids-1205` built in a job gap
  (sha256 c8a12cc5cb98, commit ec9c3e117, full native selftest ok) and registered; managed rebuilt at ec9c3e117 (sha256 5c93b62c77de).
  Queue dry-run clean. Details docs/370 §58.10.

- Agent 5: ghost rule, reserve/remap managed wiring, static-holder check + pins, houseboat unit refusal (docs/370 §58.11);
  build `ts3fixes.clouded-ids-1205b` registered (sha256 6cdeac86777d, commit 1add85fbe; native unchanged, `native.clouded-ids-1205`); queue repinned with
  `Clouded.ReserveIds=1` and the SV ghost step; dry-run clean. NOT ARMED.

## Next (in order)
1. Arm `clouded-ids-1205` when the integration lane says so (correctness; SV ~60+ min with the ghost step, BP ~60 min).
2. Fold at merge with `gaps/rh-live-1205`: call `RhRecloudRefusal` / `RhRecloudDetach` in `RcOut` next to `CiOutGate`, carry
   `RhRecloudRowBits`, lift `pinned: rabbit hole`; rh-live hold / reader proxies into `CiLiveCustom`; cross-link rh-live's §56.
3. Houseboat ext word through re-cloud: native `OutWrite` writes ext 0; a paged-row `MarkExt` would let units re-cloud (now refused).
4. Statics: one collection level only; a run that logs `static dangling` names the field to catalogue (release or pin).
5. Decision for Rodney: born cemeteries (mark pin H7 kept, §58.9).
6. selftest-all notes: `rewind-smoke`, `offload3-closure`, `pr-preflight` time out under load, pass alone.
