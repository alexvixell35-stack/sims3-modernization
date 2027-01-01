# 2816. EA's go-to-work push is asked again until the shift counts as skipped (workpushretry, 2026-12-22)

Status: forced repro passed in game (2026-12-23 and 2026-12-25, older test form); the one-call test below NOT RUN yet. Switch `workpushretry` (tuning `kWorkPushRetry`), default **ON**: EA-plausible
quality of life. It only calls EA's own push again under EA's own conditions, never over a player's order or cancel, and
moves no Sim. Source `mods/ts3fixes/src/WorkPushRetry.cs`, check `Fixes.WorkPushRetryCheck run|result`
(`WorkPushRetryChecks.cs`).

## How EA does it

- [verified, decompiled `Occupation`] Two hours before the start of a work day, `RegularWorkDayTwoHourBeforeStartAlarmHandler`
  calls `CreateGoToWorkHandle()` for every Sim that is not selectable or has no carpool (`ProSports` passes through to it on
  non-game days). `CreateGoToWorkHandle` adds one `AlwaysPersisted` alarm at `(StartTime - hour + 24) % 24 -
  AverageTimeToReachWork` hours (at least 0).
- [verified, decompiled `Career`] That alarm's `RegularWorkDayGoToWorkHandle` queues the work interaction once: the Sim is
  instantiated, autonomy level Two or an NPC, not the host of an NPC party, no work interaction queued yet; then
  `InteractionQueue.Add(CreateWorkInteractionInstance())`, whose result is ignored. `Add` runs the entry's `Test` at insert
  (`WorkInRabbitHole.Definition.Test`: `IsAllowedToWork()` or `ShouldBeAtWork()`; `IsAllowedToWork` reads the cached
  `HoursUntilWork` against `NumHoursEarlyCanShowUpForWork`, 2).
- [verified] Nothing asks again. `WorkInRabbitHole` has no autonomy commodity, so autonomy never picks work; for a Sim
  without a carpool this alarm is the only sender. When the one entry fails its `Test`, is cancelled by script, fails its
  route or is pushed out by a higher-priority entry, the Sim stays home; `Career.kSimMinutesToConsiderSkippingWork` (30)
  after the start it counts as a skipped day (performance loss).

## The change

- After EA's `CreateGoToWorkHandle` (a body swap with an original stub, installed only when the switch is on at load), one
  `NeverPersisted` alarm per Sim watches from EA's push time until `StartTime + kSimMinutesToConsiderSkippingWork`.
- Its first fire, 1 sim-minute after EA's push, only looks (and remembers the queued work interaction). Then every 15
  sim-minutes, when all of these hold, it calls EA's own push again (`Career.RegularWorkDayGoToWorkHandle` by reflection,
  so EA's conditions and the `gotoworkstale` guard apply):
  - the Sim is instantiated, the career is still the owner's job and has a level and a location;
  - the Sim is not at work (`IsAtWork`), the day is not off (`IsDayOff`), the window is still open;
  - no work interaction is queued or running;
  - he is no guest at a party (see below);
  - the queue holds no player-ordered entry (a selectable Sim's non-autonomous entry);
  - the work interaction's own test would pass (`IsAllowedToWork()` or `ShouldBeAtWork()`).
- Repair (1 Jan 2027, proven in game, run solo-1443r): a guest at a party is not asked, only looked at again; when the party ends inside the window he is
  asked then. EA's push first shows the notice that he has to leave and only then makes the entry, whose `Test` refuses a guest who is not
  selectable (`Party.IsGuestAtAParty`) [verified, decompiled]. Without this rule every re-ask showed the notice again, up to five times per
  guest at a party on the active household's lot. EA's own single notice stays.
- The watch ends when the Sim reaches work, the career changes, the Sim is gone, the day is off, the window closes, or the
  player clicked the work interaction away on the queue on screen: a player's cancel is never overridden. `UserCanceled` is
  no sign of it: EA's own `CancelAllInteractions` (lightning, a meteor, roles, parties) leaves the same reason [verified,
  decompiled], and until 2026-12-23 this fix gave up after such a cancel. The click is noted in `HudModel`
  (`PlayerClick.cs`: `CancelInteraction`, `CancelSocializing`, `CancelPosture`), also one made between two looks. The notes
  are numbers only, at most 256 (our own number), and are cleared at a load. A cancel that does not go through the queue on
  screen (free will switched off, a reset) is not seen as the player's.
- Nothing is cancelled, no Sim is moved, no EA tuning value changes. At most 10 fires per Sim per work day (2.5 h / 15 min).
- No leak: the alarm is `NeverPersisted` (nothing in the save), owned by the SimDescription; a newer watch of the same Sim
  replaces the older one; every arm prunes watches of another alarm manager (world change) or a past window; every fire
  checks that it is still the Sim's current watch; a world quit (`UserDiag.DiagWorldQuit`) clears them all.
- Scope: plain `Career` subclasses (jobs, and schools when their push comes through `CreateGoToWorkHandle`); an
  `ActiveCareer` (fire fighter, university) has its own push and is left alone. All Sims: it repeats EA's own push under
  EA's own conditions (household Sims only with autonomy level Two, as EA), not a teleport, a fake or a save change
  (CLAUDE.md household rule, docs/1024).
- Default ON because the bounded re-ask is what EA's design implies (the push exists so the Sim goes to work) and it carries
  no stranding or player risk: it never outranks a player order, never cancels, never fires after the shift is skipped.

## Efficiency

None: `CreateGoToWorkHandle` and `RegularWorkDayGoToWorkHandle` hold no repeated scan or per-tick work; no efficiency
switch.

## Overlap

- `gotoworkstale` (docs/574 §9, `CareerLogic.cs`) swaps `Career.RegularWorkDayGoToWorkHandle`; this fix does not touch it
  and calls it, so a re-ask for a career the Sim left is skipped by that guard as EA's own push is.
- `carpoolmisshh` (docs/962, branch `post/career-1204`, not on upstream) covers the carpool case: a household rider whose
  carpool ride failed. Its case B calls `CreateGoToWorkHandle` when it is too early for the work test; that call starts a
  watch here too (wanted: the same push). No double push: both stop when a work interaction is queued.
- Sibling lead A4 (`fix/workleadclamp`, doc 2815): a push lead of 2 h or more makes the first push fail its `Test`. With A4
  off, this fix's re-asks pick that Sim up once the test passes (within 15 sim-minutes); A4 fixes the lead itself.
- The switch `gotoworkstale` broke this fix from 2026-12-23 (commit 91ea0c4bc) to 2026-12-25: `Fixes.BodyOn` did not recognise the
  override that the swap had changed and answered `Occupation.RegularWorkDayGoToWorkHandle`, which is empty. Every re-ask was a
  call of an empty method: job r44-new01 counted 177 asked, 177 "refused", no error. EA's own push was not affected (the test's
  direct push was queued in the same run). `BodyOn` now takes a swapped override; `WorkPushRetryCheck run` prints `own push=`.
- simler90's core mod was not checked for `CreateGoToWorkHandle`.

## Sibling leads (not fixed)

- `School.RegularWorkDayTwoHourBeforeStartAlarmHandler` has an inline copy of `CreateGoToWorkHandle` for a child or teen
  without a school bus (every NPC child). The same lost push applies, but that method is already swapped by `SeasonFix1214`
  (`SfxSnowHook`, snow day); a second swap of one method is not possible without merging the hooks. Lead: fold a watch start
  into `SfxSnowHook.BeforeHook` (after its original, when `mRegularWorkDayGoToWorkHandle` changed).
- `ActiveFireFighter.RegularWorkDayGoToWorkHandle` pushes `VisitCommunityLot` once in the same way (not checked further).

## Counters

| Slot | Meaning |
|------|---------|
| 30260 | would: runtime switch off and a re-ask would have been made (once per watch) |
| 30261 | fixed: re-asked and the work interaction is queued, NPC |
| 30262 | fixed: the same, household or selected Sim |
| 30263 | errors (the watch ends) |
| 30264 | watches started |
| 30265 | re-asks made (EA's push called) |
| 30266 | re-asks EA refused (nothing queued: EA's conditions or the test) |
| 30267 | fires skipped because a player-ordered entry was queued |
| 30268 | watches ended by the player's cancel of the work interaction |
| 30269 | watches ended (at work, career changed, Sim gone, day off, window over) |

The block 30260-30269 was taken by hand (registry ranges full) from the resorts-work-1222 block 30100-30399.
In normal play 30264 rises once per Sim and work day, 30269 about as often, and 30261 / 30262 each time a lost push was
recovered.

## Proof status

Forced repro `workpushretry-force`, queue `tools/harness/queues/force-workpushretry-1222.json` (the default package: the switch is ON at load, so the hook is in;
the off arm flips the runtime switch). Per arm the agent step `workpushretry_force` picks an NPC with a
rabbit-hole job and moves the clock whole hours to the last hour before its shift on a work day. Then, SIMULATED in one call: EA's
`CreateGoToWorkHandle` (our hook starts the watch), EA's push, EA's `CancelAllInteractions` (it leaves `UserCanceled` without a
click), and the watch's own alarm body twice (`WorkPushRetryCheck fire`). Until 2026-12-25 the test waited for these alarms. In
jobs r22-new8p and r43-old19 the push was queued and cancelled late, `would` stayed 0 and the run gave no verdict; most likely the
window (start + 30 sim-minutes) was over before the next look. The player's click is checked in the pure rows only: this test Sim
is an NPC. Off must show no work queued and `would` 30260 up; on must show the work queued again and `fixed` 30261 up; errors
30263 at 0. `WorkPushRetryCheck result` logs that line. The last step (op `guest`) runs the same watch for a guest at a house party: not asked
during the party, asked and queued when it is over.
