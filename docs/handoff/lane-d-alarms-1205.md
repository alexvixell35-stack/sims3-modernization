# Handoff: lane D, GC-9 alarm end or park + catch-up set (2026-12-05)

Branch `gaps/lane-d-alarms-1205` on top of `gaps/generic-cloud-1205` (3e4a0c96c, GC-1..GC-3), worktree
`.claude/worktrees/lane-d-alarms-1205`. Design and as-built: docs/376 §11.2 and §11.7; docs/370 §54.4; ledger docs/51 §671.

## Done
- `kCloudedAlarmPark` (Instantiator, default off, sub-switch of cloudedcatchup; build-fixes.ts tuning False).
- `CloudedAlarmPark.cs`: `ApOn`, `ApReach` (cached static reach verdict per callback method; `cloudedalarm:` line),
  `ApTargetLocal` (object / component / same-lot object, never a Sim), `ApOnce` (catch-up hook), IL reader `ApRefs`.
- `CloudedCore`: `ReachOf` / `ReachWalk` (fail closed), `AlarmRead` (callbacks read in the decompile), `MonoClassInit`,
  `CatchUpAlarm.Once` + once mode in `CatchUpRun`, `BehaviourFacts.ParkOn` (TIMED-LOCAL clouds with `why=park`).
- `CloudedCatchUp.CxRun`: lot-local alarms not on the replay list fire once (`mechanisms=once:<Type.Method>:n`).
- `CloudedGeneric.GnFacts`: alarm Local/Out now uses `ApTargetLocal` + `ApReach`; `ParkOn` set. M4 static scan reads a static
  only when its class init has run (`GnClassInit`); unreadable init state = every re-cloud static check pins.
- Selftest `tools/selftest/cloudedcensus`: once scheduling (4 cases), park bucket, reach rules and walk (cycle, unreadable, caps),
  read verdicts, class-init fake memory (7 cases), source checks (gate, catch-up wiring, Sim target, init before GetValue),
  7 new mutants (76/76 killed).
- Build `ts3fixes.lane-d-alarms-1205` (generic-cloud-1205 set + kCloudedAlarmPark), staged as
  `game-copy/ts3fixes.package.lane-d-alarms-1205`; registered in builds.json.
- Queue `tools/harness/queues/lane-d-alarms-1205.json` (MH smoke first, BP, SV two days out; dry-run clean). NOT ARMED.
  Arm after `generic-cloud-1205` (same native + agent package).

## Next
1. Run the queue; read every `cloudedalarm:` line. Each `verdict=local` of a callback not in the §11.7 table needs one look at
   its code (I-671-1); each `verdict=out why=walk cap` is a candidate for the read table.
2. GalleryShop D3: confirm the daily sale callback's verdict on MH. If out, read the store assembly
   (`tools/extract-assemblies.ts`, scratch) and add it to `AlarmRead` if it really stays on the lot.
3. I-671-3: one log of `GnClassInit` for a type with a known-run cctor (cheap live check of the Mono offsets).
4. Rules 3/4 (NPC use in progress, Sim target) still pin: wire GC-12's de-sim path, then park.

## Risks
- `MonoClassInit` reads Mono memory with `Marshal.ReadInt32`; pointers are range-checked but a wrong offset could fault.
  Runs only under kCloudedGenericClass on re-cloud.
- The IL leaf list is inferred: a leaf type that reaches outside the lot would park an alarm that should pin.
- Once-fires are random-equal, not vanilla's sequence.
- No counters added (log lines `cloudedalarm:` and `mechanisms=once:` carry the evidence); the 6000-6999 block is live on master if a later round wants counts (bring the kCounterSlots 7000 line).
