# 973: Expansion-pack careers: stuck stage, NPC performer left without autonomy

2026-12-04. Logs + decompiled EA code (local `game-copy/decompiled`), built, default off, **not yet run in game**.
Scope: Late Night film / celebrity / paparazzi, University, Showtime gigs and venues, Into the Future bot arena, Island
Paradise lifeguard / resort, Pets racing, Generations daycare. Two bugs built (both Showtime), the rest are leads (§5).
Code: `mods/ts3fixes/src/ShowStageRelease.cs`, `ShowtimeLogic.cs` (npcshowautonomy), rule `EpCareerCore.cs`.

## 1. Evidence from the runs

| source | rows | in these systems |
|---|---|---|
| ErrorTrap script-error files (`phase-*/scripterrors`, 33 files) | docs/970: 11 buckets | 0 with a career / gig / celebrity / resort frame |
| `invariants.jsonl` (6,266 rows) | stuck / route_still | 0 on a gig, show, lifeguard, resort or bot arena interaction |
| `invariants.jsonl` dead_listener_target | 26 rows, 26 runs | `PerformanceCareer.OnJobMissed` (already `perfjobmissedlistener`, docs/654) |
| ts3native logs, 392 runs 11-25..12-04 | `PerformTheShow` / `SetupStage` | 0 rows: no run staged a show |
| same | tip performers / watchers / AutonomouslyAttendShow / FollowCelebrity | at least 73 + 20 + 60 + 120 actdelay rows (timing probe), 20 routefail rows for WatchPerformForTips (exempt, own Sim target) |

The test runs do not play these careers, so the logs neither show nor rule out the bugs below. Both fixes come from the
code alone.

## 2. `showstagerelease` / `showstagereleasehh` (7000-7006, `ShowStageReleaseCheck`) [verified, decompiled]

**Bug.** `ShowStage.SetupStage.StartTheShow` sets `mPerformingSim = performer` and queues `PerformTheShow`
(`PerformTheShowAsDJ` for a DJ). The stage is handed back (`CleanUpStage`: props to the inventory,
`mPerformingSim = null`) only by statements inside `Run`: at its end and on its failed-route exit.
`PerformTheShow.Cleanup` resets the career's stage and the sounds, not the stage; the DJ's `Cleanup` is empty. `Run`
enters with `StandardEntry(addToUseList: false)`, so resetting the performer does not reset the stage. When `Run` never
starts or is cut short (performer reset, script error, the queued show cancelled):

- `ShowInProgress` (`mPerformingSim != null`) stays true for the rest of the save, and `SetupStage` refuses every
  performer (`!target.ShowInProgress` in all three setup tests). The venue never takes another show.
- The props stay on the stage, the lot lights stay off (set user-controlled), the performance meter stays up.
- Only a reset of the stage object clears it (`ShowStage.DoReset` does that clean-up).

Second leak in the same place: `mSimToKillAfterShow` (the Box of Danger death, a saved field) is read at the end of `Run`
and never cleared, so the end of every later show on that stage kills the same Sim again (a household ghost, a
resurrected Sim). And a show cut short before that step leaves the "dead" performer as EA staged it: ghost look,
`ShowSocialsOnSim = false`, autonomy switched off, never killed.

**Fix.** After EA's `Cleanup` of either show interaction:
- a stage still held by that interaction's own performer (and no other show interaction of that Sim running) gets EA's
  `DoReset` clean-up (`kShowErrorReset` to the stage's slaves, meter hidden, `CleanUpStage(performer)`), the end-of-show
  lights step, and the gig's timeout delegate to the dead interaction is dropped;
- a kill reference EA has used is cleared; after a cut-short show the owed death is carried out one sim-minute later
  with EA's own `Kill(DeathStyle)` call (not inside `Cleanup`: a reset is emptying the queue then), and the reference
  cleared.

Scope: `showstagerelease` NPC performers, `showstagereleasehh` household / selected performers. No Sim is moved or
redirected. The two `Cleanup` swaps are installed only when one of the switches is True in the package.

## 3. `npcshowautonomy` / `npcshowautonomyhh` (7010-7017, `NpcShowAutonomyCheck`) [verified, decompiled]

**Bug.** The daily 1:00 `NPCShowManager.CreateNPCShow` books an NPC performer, pushes `GoToLot` and calls
`Autonomy.IncrementAutonomyDisabled()` on it. The count is saved with the Sim. EA keeps no reference to the Sim; the one
matching decrement is in `PerformanceCareer.ForceStartGig`'s NPC branch, which is skipped when `GetTodaysGig()` is null
(a household booking replaced the NPC gig, it was cancelled), the Sim is not in the world at the start, or the Sim is
selectable by then (`IsNPCGig` false). That townie then runs no local or meta autonomy again, in the session and in the
save. docs/571 §10 (`npcshowstuck`) fixed the stuck show flag and left this open.

**Fix.** In the `CreateNPCShow` hook that is already installed (nothing new is swapped):
- after EA books a show (`isNPCShowScheduled` false to true), the booked Sim is found from its gig (venue lot + start
  time, autonomy off; exactly one match) and remembered for the session;
- at a later 1:00 pass, more than 2 sim hours after that show's start: `isNPCShowScheduled` still set means the NPC
  branch never ran (it is the only EA code that clears the flag, and the check runs before `npcshowstuck` clears it), so
  the Sim gets the one decrement EA owed. A cleared flag means EA released the Sim: the record is dropped, never a
  second decrement.

Limit: a leak from an earlier session whose gig is already gone cannot be traced to a Sim and stays. Also seen, not
changed: `ForceStartGig` decrements twice for an NPC on the venue lot (the count is clamped at 0, so it only matters
while another system holds a disable).

## 4. Siblings

`tools/static/ep-career-siblings.py` (regex rules, `--self-check`), run over the decompiled gameplay, objects and store
assemblies and over `mods/ts3fixes/src`:

| rule | EA hits | ours | result |
|---|---|---|---|
| claim-not-released (`Target.<field> = Actor`, field absent from every Cleanup / reset body) | 10 | 0 | none confirmed as a stuck state; leads: `Sink.mSimUsingSink` (stale Sim after a reset, read by one social test), `BarAdvanced.mBartender` (cleared by the bartender posture), `PortableMp3Player.mCurrentListener`, `KissingBooth.mSelectableSimAttendingBooth` (docs/571 parked), `IceCreamMaker.mCurrentSim`, `StinkJuicePotion.mPrankster`, `DeepFryerVegas.mCookingSim`, `AppleBobbingContestTank.mWinner`, `VoodooDoll.mDollOwner`, `ShowStage.mSimThatSetupStage` (cleared by this fix's CleanUpStage) |
| autonomy-unpaired (increment and decrement counts differ in a file) | 30 files | 1 (this fix's decrement) | `NPCShowManager` fixed here; `BoxOfDanger` covered by §2's owed death; leads, not read: `CityHall.mNPCMayor` (Sim is destroyed), `SculptingStation`, `ServoBotPedestal`, `Sarcophagus`, `BonehildaCoffin`, `CaughtSituation`, `SocialWorker*Situation`, `BurglarSituation` (3 / 1), `Urnstone` (3 / 2), `CarpoolManager`, `NpcDriversManager`, `TravelUtil`, `Phone` |
| handle-not-removed (alarm / listener handle field never removed) | 179 | 7 (session statics of our own) | on-topic hits read: gig alarms are removed in `Gig.ShutDown`; `SingerCareer` listeners are one static set, cleared at shutdown; venue show alarms belong to their rabbit hole; none confirmed |

## 5. Leads (not built)

| lead | state |
|---|---|
| `Gig.ShowGigReminderTns` / `ShowGigLateTns` / `ForceStartGig` read `OwnerSim.LotCurrent.LotId` with no null check; in `ShowGigLateTns` the throw also skips the DJ booths' `CancelShowInteractions` | verified code, needs a Sim with no lot at that minute; low |
| `Gig.OnJobTimeout` skips `Cleanup` while a show runs and drops its timeout handle; the gig then ends only through `FinishTheShow` | path after the show not read |
| `CelebrityManager.OnStartup` adds two daily alarms each call and never removes them (`mPaparazziCallOverAlarmHandle`) | duplicate calls not shown |
| `PerformanceCareer.mSteadyNotifier.mSteadyGigAlarm` never removed (docs/571 parked) | low |
| Film career (`FilmCareerSituation`, `FilmJob`), bot arena, equestrian races, social groups, daycare listeners | tool hits only, nothing confirmed |

## 6. Proof status and checks

| fix | status |
|---|---|
| `showstagerelease`, `showstagereleasehh` | built from code, not yet run in game |
| `npcshowautonomy`, `npcshowautonomyhh` | built from code, not yet run in game |

- Offline: `node tools/selftest/epcareer/run.ts` (the three rules' truth tables) passes; ts3fixes builds (Roslyn).
- In game (repros `showstagerelease`, `npcshowautonomy`): `ShowStageReleaseCheck` / `NpcShowAutonomyCheck` `run` print
  BROKEN off, FIXED on (rule + controls + members found); `ShowStageReleaseCheck stages` lists stages held by a Sim with
  no show interaction in the loaded save.
- Still to do in game: reset a performer mid-show (off: stage stays "in progress"; on: 7000 / 7001 +1 and the stage
  takes a new setup); book a household gig over the newspaper's NPC show and read 7011 after the next 1:00.
