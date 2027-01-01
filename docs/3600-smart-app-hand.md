# 3600: smartapphand, a smartphone app reset or saved mid-use leaves the phone busy

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `smartapphand` (tuning `kSmartAppHand`), **default ON**: an EA bug fix (a stuck state with no way out), every Sim. Counters 35200-35203.

## The bug [verified, decompiled]
- `PhoneSmart.CreateHandObject` sets `HandsetPickedUp`. Only `PhoneSmart.RemoveHandObject` clears it.
- The smartphone apps call `RemoveHandObject` only at the end of `Run`. None of their `Cleanup` methods does. `Sim.ShowVideos.Cleanup` is the one app that does, which shows EA's intent.
- The 19 apps that take the hand object out:
  - `Phone.cs`: BrowseTheWeb, StreamVideo, UploadResume, BlogApp, RepairPhone, Transmorgrifier, SimFinder, AskFollowersForHelpWithSchool, AskFollowersForMoreDonations, StudyWithPhone, LookForTestAnswersPhone, MakeCheatSheetPhone, TakeSelfPhoto.
  - `Sim.cs`: TakeSelfPhotoWithA, TakeRomanticSelfPhotoWithA, AnalyzeStatistics, NegotiateContract, GottaBlogAbout.
  - `Photograph.cs`: post a photo to the blog.
- A reset during the app (ErrorTrap, a stuck-Sim reset, a route-failure reset) runs `Cleanup` only. `InteractionQueue` calls `Cleanup` on each interaction it drops.
- A save during the app stores the hand object (`mHandObjectId`). `PhoneSmart.OnLoad` then sets `HandsetPickedUp = (HandSet != null)`, so the stuck value comes back on every load.
- From then on:
  - `Phone.GetCallValidity` answers LineBusy to every incoming call, and `PhoneService.PlaceCallInternal` aborts it as missed (boss, opportunity, party, play-date and random calls).
  - Every outgoing call fails: `PlaceCall` refuses a tied-up phone (`IsTiedUp`).
  - It heals only if the player happens to run another app to its end.
- docs/573 §1 (`phoneloadreset`) skips smartphones on purpose ("EA's OnLoad sets theirs"), but EA's OnLoad restores the stuck value.

## The fix
One shared guard for all 19 apps (and any later one), with no per-app hook:
- `CreateHandObject` remembers the interaction that took the hand object out (the owner's current interaction). `RemoveHandObject` forgets it.
- When the phone is asked whether it is free, a hand object whose interaction no longer runs or waits in the owner's queue is put away with EA's own `RemoveHandObject`:
  - `Phone.GetCallValidity` (incoming calls);
  - `PhoneCell.RouteToPhone`, the first thing `PlaceCall` asks for an outgoing call.
- A running app is saved and goes on after a load (docs/242). So at world load there are two cases (corrected 2027-01-01; this said that no interaction survives, and every hand object was put away):
  - The owner's running action uses the phone: the hand object stays, and the app is remembered again. If it ends without putting the phone away, the next call check does it.
  - No running action uses it: it is put away at once.
  - Seven actions use the phone without having it as their target; they are known by name (`kSahOther`).
- A normal call on a smartphone never makes a hand object (`PlaceCall` only sets `HandsetPickedUp`), so it is never touched. An app that is still running is never touched.
- No Sim is moved, no tuning is changed, no player order is touched.
- The hooks go in only when the switch is on at load. With the switch flipped off at run time, a left-over hand object is counted (would) and kept.

## Counters
| Slot | Meaning |
|---|---|
| 35200 | would: a left-over hand object seen with the runtime switch off |
| 35201 | put away at a call check |
| 35202 | put away at world load (only when no running app uses it) |
| 35203 | errors |

## Proof status
No verdict from the game yet: two loads (2026-12-22) stopped before the reset, because the step looked 60 s after the push and the app holds the hand object only for a short part of its run [inferred from EA's code: two pages]. The step now polls every second. Forced repro `smartapphand-force`, queue `tools/harness/queues/force-smartapphand-1222.json`:
1. A teen or older Sim with a smartphone (the step gives one if nobody has one); EA's Browse the Web is queued on it.
2. Once the hand object is out, the Sim is reset (`SetObjectToReset`).
3. The step asks the phone what `PlaceCall` asks first. Off: hand object held, phone busy, would 35200 up (BROKEN). On: put away, phone free, 35201 up (FIXED). Errors 0.

Repair of 2027-01-01 (an app that goes on after a load keeps its phone): found by reading, proven in game on 2027-01-01 (forced, run solo-1498s). Mutation run: skipped. Forced repro `smartappgoeson-force`, one command, needs University Life: two smartphones in the hand, one with EA's Stream Video running, then the world-load pass. The first must stay, also when a call comes in, and be freed once the app is gone; the second must be put away at once. Nothing is saved or loaded in it.

Not covered: an app that does not come back after a load, although it was running when the pass looked, keeps the phone busy until the next call check. That check frees it before the call is refused.

## Overlap
- `phoneloadreset` (docs/573 §1) handles calls at load, on every phone, and lifted handsets on landlines and old cell phones; this fix handles only smartphone hand objects. No method is hooked twice.
- `datecallhours` (#1456) changes the date-call alarm hours, not the busy test.
- No NRaas, zoezoe or simler90 code was read. Works the same on larger or streamed worlds (per phone, no world scan except the one load sweep over instantiated Sims).

Load of 2026-12-22: no verdict, the chosen NPC was on a trip to another lot for all 150 s. The step now takes only an idle Sim on a lot with an
empty queue, switches his autonomy off for the test, and takes another Sim when something else holds the queue for 20 polls.
