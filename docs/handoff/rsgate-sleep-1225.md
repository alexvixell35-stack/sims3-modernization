# RsGateId save risk (2026-12-25)

Branch merge/follow-up-fold-1224. RsGateId is fixed (docs/1016 19.2); the branch is NOT mergeable while the checks below are red.

## Checks
- PASS: recskipensure (mutants 50/50, wiring 67/67), saveaudit, savebarrier.
- `waitinglocals` FAIL: planted cases pass and no RsGate frame is listed; the other helpers below stay red, not allowlisted.
- `householdexempt` FAIL: five CloudedTravelHold.cs scope sites unlisted or changed (that file is not touched by this fix).

## Not done
- No game run, package rebuild, repin, selftest-all, gate or push. Save and load mid-wait is not reproduced live.
- Sleeps inside game methods are not seen by the audit.

## Still red (rows per method)
```
1 Ts3Fixes.Fixes+<>c__DisplayClass1f3::<SbRunOnce>b__1e8
1 Ts3Fixes.Fixes+<>c__DisplayClass32b::<DsShortRepair>b__323
1 Ts3Fixes.Fixes+<>c__DisplayClass3d1::<ErrorTrapSpreadNow>b__3d0
1 Ts3Fixes.Fixes+<>c__DisplayClass5ac::<PwStart>b__5ab
1 Ts3Fixes.Fixes+B12CnHook+<>c__DisplayClass764::<SingHook>b__763
1 Ts3Fixes.Fixes+B12CnHook+<>c__DisplayClass767::<BandHook>b__766
1 Ts3Fixes.Fixes+BCsHook::CsRun
1 Ts3Fixes.Fixes+CbSaveHook+<>c__DisplayClass78d::<SaveGameHook>b__78c
1 Ts3Fixes.Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a5::<CheckHook_v035>b__7a4
1 Ts3Fixes.Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a8::<EtStart>b__7a7
1 Ts3Fixes.Fixes+GoHomeHook::Stage
1 Ts3Fixes.Fixes+PlayHooks+<>c__DisplayClass7c9::<PlayExistingHook>b__7c8
2 Ts3Fixes.Fixes+ReachAssist::TryResolve
1 Ts3Fixes.Fixes+SwAbuseWaitHook+<>c__DisplayClass7e9::<InitHook>b__7e7
1 Ts3Fixes.Fixes+SwAdoptWaitHook+<>c__DisplayClass7ed::<InitHook>b__7eb
1 Ts3Fixes.Fixes+SwPetAdoptWaitHook+<>c__DisplayClass7f1::<InitHook>b__7ef
1 Ts3Fixes.Fixes+SwPutUpWaitHook+<>c__DisplayClass7f5::<InitHook>b__7f3
1 Ts3Fixes.Fixes::BuApproach
1 Ts3Fixes.Fixes::CastFillRun
1 Ts3Fixes.Fixes::CompactGo
1 Ts3Fixes.Fixes::CpRhIn
10 Ts3Fixes.Fixes::DsBeforeSave
1 Ts3Fixes.Fixes::DsPetTick
2 Ts3Fixes.Fixes::DsRepair
6 Ts3Fixes.Fixes::DsResumeTick
3 Ts3Fixes.Fixes::DsShortRepair
4 Ts3Fixes.Fixes::DsShortSave
1 Ts3Fixes.Fixes::EtSleep
1 Ts3Fixes.Fixes::EvrStepAside
2 Ts3Fixes.Fixes::FhsDue
2 Ts3Fixes.Fixes::FpChecks
1 Ts3Fixes.Fixes::FpIdle
1 Ts3Fixes.Fixes::FpInline
1 Ts3Fixes.Fixes::FpRestore
1 Ts3Fixes.Fixes::FpSleep
2 Ts3Fixes.Fixes::LfsWait
1 Ts3Fixes.Fixes::OjsRhWaitLoop
1 Ts3Fixes.Fixes::OwInventoryPass
1 Ts3Fixes.Fixes::PenWait
1 Ts3Fixes.Fixes::PwBody
3 Ts3Fixes.Fixes::RcSaveWait
1 Ts3Fixes.Fixes::RcSliceStep
8 Ts3Fixes.Fixes::SbRunOnce
1 Ts3Fixes.Fixes::SjcBegin
1 Ts3Fixes.Fixes::SrGrace
1 Ts3Fixes.Fixes::StageNear
1 Ts3Fixes.Fixes::TagLap
2 Ts3Fixes.Fixes::ThHold
1 Ts3Fixes.Fixes::ThWait
1 Ts3Fixes.Fixes::UdTick
1 Ts3Fixes.Fixes::UfFinishPlace
1 Ts3Fixes.Fixes::UfGhostSnap
1 Ts3Fixes.Fixes::UfGhostStep
1 Ts3Fixes.Fixes::UfGhostTick
1 Ts3Fixes.Fixes::UfHold
1 Ts3Fixes.Fixes::VpFindBefore
1 Ts3Fixes.Fixes::VpYield
1 Ts3Fixes.Fixes::WaitWhileFrozen
```
