# v0.3.5 / v0.3.6 seat route frames (oldsave-third-rerun1-1224 FAIL)

Cause: 8e10bc8adb (third fold only; not in v0.3.5, v0.3.6, master) changed ScChairHook/ScStoolHook.RouteHook and waived the
hookbodies row, so a released save's walking frame was dropped: EA cancels that one action. Fix: released bodies kept as
RouteHook_v035, waiver rows removed. Harness: make restores autonomy before saving (else "did something new: NONE" is forced),
load logs `savedstack hooks` (remapped N), oldsave-verdict has a kept-frame PASS path (self-check cases).

Not done:
- Rerun never run. Queue: tools/harness/queues/oldsave-third-rerun2-1224.json. Verdict: `node tools/harness/oldsave-verdict.ts oldsave-third-rerun2-1224`.
- Reload 267 to 271: 4 new adults on community lots (wellness center, overlook, cemetery, library), unique ids and names.
  Role fill on load is inferred, no control run. The count check is unchanged, so the rerun may FAIL on it again.
- ScriptError xml of make and load: no exception line matched, not analysed.

## Waiver check (2026-12-24): NOT finished, branch not ready for the gate
- VenuePick: released v0.3.5 bodies kept (PickHook_v035, FindHook_v035); frames of both releases land; waivers removed.
- 19 waiver rows now say "cannot sleep" with the proof (call graph on the built DLLs). Six more hooks land by checksum
  (FtaHook AdultTest/Bring/Carpool, RouteBackoffHook AsyncKindStart/UbwPreSim, SteadyGigHook.MissedHook); row texts not touched.
- Open: the hooks below still drop a released frame that can (or may) be in a save. Each needs its released body kept
  (v0.3.5 and v0.3.6 bodies if they differ), then oldframes to catch checksum twins (MountHook, HbwHook cases), or a
  proof by hand that the call-graph path never sleeps (it over-approximates). The rows' waivers are not accepted.
  "can sleep" is the call graph's answer, not a run-time proof; local savability not checked per method.
- Dropped from v0.3.5 + v0.3.6, can sleep (62): BDlHook.RemoveHook, BDvHook.DisposeHook, BSpAcquireHook.AcquireHook, RouteBackoffHook.BtStart, BfxSingedHook.AddHook, CbEpVenueHook.RequiredHook, CbLotHook.MoveInHook, CbLotHook.MoveOutHook, CbHooks.WbCompleteHook, MtShellHooks.NameHook, MtShellHooks.AddrHook, MtShellHooks.HoursHook, MtHooks.ResetHook, MtHooks.TargetHook, MtHooks.AddrHook, MtHooks.IconHook, MtHooks.IconsHook, MtHooks.WinHook, RhHook.FixHook, RhHhSchoolHook.AssignHook, RhHhOfficeHook.OfficeHook, RhHhSimHook.LocHook, RhHhSimHook.WorklotHook, RhHhSimHook.GradHook, RhHhStaticHooks.GradHook, RhHhOppHook.ReqHook, RhHhOppMgrHook.SetupHook, RhHhOppMgrHook.TargetHook, RhHhOppMgrHook.DoneHook, RhHhCostHook.CostHook, RhHhCareerHook.HolidayHook, RhHhCareerHook.LeaveHook, RhHhSchoolLeaveHook.LeaveHook, RhHhManagerHook.JobHook, RhHhManagerHook.SchoolHook, RhHhCarMenuHook.AddHook, RhLiveQueryHook.GetObjectsHook, RhLiveLocHook.LocHook, RhqHelperHook.OfTypeHook, VnRun.RunningHook, VnImmediate.EnteredHook, VnQueue.InsertHook, VnService.CreateHook, VnSim.SetLotHook, CbStoneHook.SpawnHook, CwtHook.PassHook, DrPlDestroyHook.DestroyHook, DoorGenHouseholdHook.AddHook, EtdHook.PerformHook, FoLotHook.ReactHook, FoLotHook.DoorHook, IpSimHook.CreHook, IpSimHook.StartHook, LeaveJobDisposeHook.LeaveHook, PlayHooks.PlayExistingHook, PlayHooks.PlayBinHook, QwAddHook.AddedHook, WildflowerTaskHook.GrowHook, SeasonImposterHook.RegenHook, SpawnFixHook.TrySpawnHook, UdDescHook.PosHook, UdHooks.GoHomeHook
- Dropped from v0.3.5, can sleep (19): RouteBackoffHook.BtmPre, RouteBackoffHook.UrxBegin, RouteBackoffHook.UblRefused, RouteBackoffHook.UfPlanBody, HbwHook.WaitHook, PrHook.RouteHook, PaPlanHook.PlanHook, RmFireHook.PlanHook, ShFryerHook.GotHook, ShFbHook.AddHook, SraHook.ResetHook, HjJumpHook.CleanupHook, RhxSkipHook.SkipHook, TneLoopHook.LoopHook, TofPutHook.PutHook, UnseenParkHook.AddHook, RideRunHook.MountHook, VenueIntensityHook.IntensityHook, WrmHook.PlanHook
- Dropped from v0.3.5 + v0.3.6, sleep unknown (7): RouteBackoffHook.AsyncEligible, CdHooks.CreateHook, CdHooks.CloneHook, MtShellHooks.GlowHook, MtHooks.AddSupHook, MtHooks.AlwaysHook, RhHhCarpoolHook.EndHook
- Dropped from v0.3.6, can sleep (7): RouteBackoffHook.UfPre, RouteBackoffHook.UfArrive, RouteBackoffHook.UfGhostCut, SpkPlaceHook.PlaceHook, LsfGhostHook.GhostHook, OccWolfRevertHook.RevertHook, PfLazyHook.AddHook
- Dropped from v0.3.5, sleep unknown (3): PoolNoLaneHook.TestHook, PoolNoLaneHook.DTestHook, TofTestHook.TestHook
- Queue pin moved to build ts3fixes.package.vpickv035-steam167 (source c0ee3285f2).
