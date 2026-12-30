# 1041. Far take for children and beeper careers, lazy values, one wake entry per Sim (design, 2026-12-21)

Design only. Nothing built, nothing run. Asked by Rodney on 2026-12-21 (two messages: safe far take for child NPCs and
for Medical / LawEnforcement NPCs with un-far hooks; then: minimal CPU, values as snapshot + timestamp, catch-up only
at a lookup, one time-ordered wake entry per Sim, no polling).

Branch `feature/far-take-child-beeper-design-1221` off `bugfix/far-claims-tied-wake-1221` @ `0ccaaf3c5`. The parallel
lane `feature/far-take-teen-elder-1221` adds teens and elders. Corrected by §15 R4: the child term goes into that
lane's `FarTakeAge.cs` / `FarSimT4Core.AgeTake`, so this lane rebases on it.

Markers: **[verified]** = read on this laptop in the IL of the EA 1.69 `Sims3GameplaySystems.dll` (ildasm 8.0.0 dump
in the git-ignored `game-copy/il-ea169`, never committed), or read in our own source with `file:line`;
**[verified 1.67]** = read in the Steam 1.67 decompile by docs/349 and not re-read here; **[inferred]** = follows from
verified rows, not read end to end (ledger docs/51 §874); **[community]** = none used.

Scope rule (docs/1024): household Sims, the selected Sim and Sims of unknown scope are never far-taken. Everything
below is for non-household NPC residents. The new sites that write NPC state (§3 B1, B6) carry the explicit
`IsPlayerDesc` exemption in code. NRaas source (commit 2f57186) was read for the risk check, §15; it corrects L1,
§3.3 item 3, §6.1 P4 and §2.

## 0. Short answer

- **Beeper careers: the refusal can go.** The only state that breaks is a page that is *running* when the Sim object
  is destroyed: its two end alarms are owned by the Sim and die with it, and the flags `mIsSpecialWorkTime` /
  `mPunishForMissingWork` stay set, so `HoursUntilWork` answers 1 or 0 for good [verified]. Fix: close the page at the
  take (the two flag writes EA's own end handler does). Everything else is already covered by code we ship: the
  work-day-end alarm is removed by `farcareer` or woken first by Hook A, and level changes and job leaves wake first.
  One new cost shows up: a daily LawEnforcement alarm that would rebuild each far cop once a day (§3 B4).
- **Children (age Child): no EA system needs the child's Sim object while nobody looks.** School alarms return at
  once with no Sim, the school bus and curfew police serve only the active household, the caregiver monitor is about
  toddlers and babies, and age-up, household moves and play dates already pass our wake-first hooks or the one
  `Instantiate` funnel [verified, §4]. Three small rules are new: a classmate-friend tie, a home rebuild spot during
  curfew, and a refusal while the active household runs a daycare.
- **Lazy values:** a far Sim has no Sim object, so motives, mood, buffs, queue and position cannot be looked up at
  all; they are produced once, at the rebuild. Of the values on the description only career (pay, performance) is
  updated by us while far, once a sim hour for every record. That becomes "settle on lookup" at five existing entry
  points. School grade gets the same closed form. Ageing and relationship decay stay EA's global daily walks.
- **Wake entry:** one min-heap entry per far Sim (earliest time the game needs it). It replaces the per-frame age /
  scope / validity tests and the hourly career pass; the approach test stays spatial but moves from "every held Sim
  every frame" to "per lot bucket".
- **RUN FIRST:** a census job (§9) decides three numbers this design leaves open: how many of the 12 Sunset Valley
  age refusals are children, what the current far loops cost in ms/s, and which description-owned alarms wake far
  Sims. Children and beepers do not depend on it; the lazy rework of existing loops does.

## 1. What the far code does today (reuse list)

Read in our source by a search agent on this branch; rows cite `mods/ts3fixes/src/`. Bodies of `FarSimLive.cs` and
`FarSimPark.cs` were not read (headers only).

| Value / mechanism | Today | Where | Class |
|---|---|---|---|
| Timed moodlets | minutes left + time stored at the take, put back as left minus elapsed | `FarBuff.cs:85-133` (`farsimbuffs`) | lazy, exact |
| Inventory, bed, reserved car | kept at the take, restored in the `Instantiate` post-hook | `UnloadDesim.cs:606-617`, `FarSimT4.cs:339-345` | lazy, exact |
| Position | stored spot, used at rebuild (`farrebuildunseen` picks an unseen spot) | `FarSimT4.cs:331`, `FarTake.cs:217` | lazy |
| Career level change while far | kept as Pending, applied at reattach through EA's setters with a Sim | `FarCareer.cs:27-29` | lazy, exact |
| Career reattach | `Sim.OnCreation` post-hook, then next frame | `FarCareer.cs:30-43, 176-200` | lazy |
| Career pay and performance | `FcTick` called every frame, settles **every** record once a sim hour | `FarCareer.cs:130-165` | **polling** |
| Due alarm of a far Sim (Hook A) | walk of the due prefix of each `AlarmManager` heap on every `Simulate`, wake first | `FarHoldSims.cs:155-186`, `FarSimT4.cs:195-208` | on fire time, but walks every call |
| Career level entries, story entries | wake first (`PromoteIfShould`, `DemoteSim`, `LevelUp`; `Household.Add/Remove`, `AcquireOccupation`, `LeaveJob`, `AgeUp.Execute`) | `FarHoldSims.cs:199-224`, `FarSimNraas.cs` | event |
| Built by another path (P4) | polled in the frame loop | `FarSimT4.cs:252-255` | **polling** |
| Approach, on screen, scope, age, invalid | every held id, every frame: `IsObjectOnScreen`, distance to each viewer, `IsPlayerDesc`, `Ft4AgeOk` | `FarSimT4.cs:247-279` | **polling** |
| Save | placeholders rebuilt before EA's save; clouding takes stay held with `unloaddesimfarsave` | `FarSimT4.cs:211-231`, `DesimSave.cs:204-232` | at save |
| Party host | `NpcParty.ChooseHostAndGuests` post-hook wakes | `Liveness.cs` (G3) | event |
| Motives, mood, skills, relationship gains, school | not modelled for a held Sim | - | frozen |

So the lazy pattern already exists for six values. The polling that is left is three loops: the frame wake pass,
`FcTick`, and Hook A's walk.

## 2. Predicate and switch shape

`FarSimT4.cs:62-66` today: `Ft4AgeOk` = `Ft4HumanAgeOk` (human, not a plumbot, young adult or adult) and
`FwOccultOk`; `Ft4CareerOk` refuses `Medical` and `LawEnforcement`. Every take, hold at load and hold at save asks
these two (13 call sites [verified, grep]), so both changes are one line each:

- `Ft4HumanAgeOk`: one more age term, `Child` when `farsimchild` is on and `FchOk(d)` (§4) holds. If the teen-elder
  lane lands an age mask or a per-age switch, child is one more bit or one more switch of the same form; the build
  lane rebases on that lane and adds nothing of its own to its files beyond that term.
- `Ft4CareerOk`: `true` for a beeper career when `farsimbeeper` is on and `FbpOk(d)` (§3) holds.
- The census reasons (`FarTake.cs:485-499`, `FarSimWho.cs` counters 9552-9574) keep `age` and `career` for "switch
  off"; the new refusals get their own reasons (§7) so the census names what still keeps a lot loaded.

A held Sim that stops passing (`Ft4AgeOk` is re-asked for held records) is rebuilt, as today.

## 3. Beeper careers (Medical, LawEnforcement)

### 3.1 EA's chain [verified, both classes read]

| Step | Method | Owner of the alarm | With no Sim |
|---|---|---|---|
| 1 | `RegularWorkDayEndAlarmHandler` (override): after the base handler, if `mBeeper != null`, a chance hits (LawEnforcement also: fewer than `kMaxBeeperEventsPerWeek` this week), arms "Beeper event" after a random delay | the work-day-end alarm itself: description | **Medical** goes through `PossiblyAddBeeperEvent`, which returns when `CreatedSim` is null. **LawEnforcement** calls `CreatedSim.AddAlarm` with no test: null reference (docs/349 C-a, confirmed on 1.69) |
| 2 | `BeeperEventHandler`: tests description, `CreatedSim`, same occupation, `mBeeper`, hours until work, not at work, no leave; arms "hour after start" and "END", sets `mIsSpecialWorkTime` and `mHourSpecialWorkTimeEnds`, pushes `WorkInRabbitHole`; notification only for a selectable Sim | Sim (`GameObject.AddAlarm`) | cannot fire: the alarm went with the Sim |
| 3 | `HourAfterBeeperEventHandler`: `mPunishForMissingWork = true` | Sim | same |
| 4 | `EndOfBeeperEventHandler`: clears both flags; Medical rolls for another page; adds an exit reason if not allowed to work | Sim | same |

`HoursUntilWork` (both overrides): 0 while `mPunishForMissingWork`, 1 while `mIsSpecialWorkTime`, else the base
value. `ShouldBeAtWork`: true while `mPunishForMissingWork` [verified].

Other Sim-bound state of the two classes [verified]:

- `mBeeper` is an object created by `SetLevel` and put in the Sim's inventory; EA only null-tests the field.
- Medical `mNewLotListener` is registered on the Sim by `SetupListener` (from `SetLevel` and `OnLoadFixup`);
  `OnLoadFixup` drops the field and registers again. Its handler `OnNewLot` acts only for a selectable owner, and only
  it arms `mMedicalEmergencyAlarm`; `OnTriggerEmergency` and `MedicalEmergencySituation.Create` also need a selectable
  doctor. So for an NPC the lot emergency chain is inert and `RemoveLotAlarm` (docs/349 C-c) finds an invalid handle,
  unless the Sim was in the active household earlier in the session.
- LawEnforcement "Reports Metric": a daily repeating alarm on `AlarmManager.Global`, owner the description, armed by
  `UpdateReportsAlarm` for levels where `CanInterview`; its callback `ReportsCallback` shifts an int array and reads no
  Sim. `LeaveJobNow` removes it.
- Service Sims (police officer, burglar response, firefighter, the social worker) come from the service pool; `FsExcl`
  refuses them as `FService` (`FarSimShadow.cs:538`) whatever their career. `Police.CurfewCheck` walks only the active
  household's Sims. Nothing changes for services.

### 3.2 What dies with the Sim today, and the design

| # | Case | Today | Design | Exactness |
|---|---|---|---|---|
| B1 | Take while a page runs (flags set) | flags stay set for good; this is the reason for the refusal | **Close the page at the take:** `mIsSpecialWorkTime = false`, `mPunishForMissingWork = false`, as step 4 does, without the re-roll and the exit reason (the Sim is leaving anyway). Scope Other only; household, selected and unknown scope never reach it (counted must-be-0). Reflection on three fields; if a field is missing, refuse with reason `beeperPage` (bounded: the page ends within `kBeeperDuration` / `kHoursToWorkWhenPaged` hours, then the take passes) | exact for the flags; the rest of the page (the NPC standing in the rabbit hole) is unseen |
| B2 | Take with step 2's alarm armed, not yet fired | the page never happens | accepted: same outcome as the chance in step 1 missing. LawEnforcement counts a page only in step 2, so its weekly counter stays right | approximated (one unseen page lost) |
| B3 | Work-day end while far | `farcareer` on: the alarm is detached, no roll, C-a not reached. `farcareer` off: Hook A rebuilds the Sim first, then EA's handler runs with a Sim | no new code. The build lane adds the missing proof: `FarCareerCore` pay uses the virtual `PayPerHourBase` (Medical overrides it) [inferred, to read] | - |
| B4 | LawEnforcement "Reports Metric" daily alarm, owner = description | not seen yet because cops are refused; Hook A would rebuild every far cop once a day at its shift end | **fire-without-Sim list** in Hook A (`farwakenosim`): a due alarm whose callback is on a short list of methods read to use no Sim is left to EA and does not wake. First entries: `LawEnforcement.ReportsCallback`, the three `School` work-day handlers (§4 C1) | exact (EA's own code runs) |
| B5 | `mBeeper` object after a round trip | inventory is kept and restored by `UdKeepState` / `UdRestore` [inferred that the beeper is among the kept items] | at rebuild: if the field is set and the object is destroyed, make it again as `SetLevel` does (create out of world, add to inventory); counted | exact |
| B6 | Medical lot listener and emergency handle | one listener object left pointing at a destroyed Sim per take [inferred: `EventTracker` not read]; handle normally invalid | at the take: call `RemoveLotListeners` and set the handle invalid when it is not (the alarm died with the Sim); EA re-registers in `OnLoadFixup` at the rebuild [verified 1.67: `Sim.OnCreation` runs `Career.OnLoadFixup`] | exact |
| B7 | Level change, job leave, story promote while far | wake first (`FhsLevel`, FS-14) | none | - |

Not chosen: a proxy alarm that keeps the page running on the description, and waking the Sim for the page. Both
keep a state nobody can see (an NPC inside a rabbit hole for a few hours) at the cost of a rebuild or a second alarm
owner. The unseen-Sim rule (no exactness guards for unseen Sims) applies.

### 3.3 Hook points

1. `Ft4CareerOk` (`FarSimT4.cs:66`): `FbpOk(d)`.
2. Both take sites, next to the existing `UdKeepState` call (`FarSimT4.cs:354` demote, `FarTake.cs:144` unload take):
   `FbpAtTake(d)` = B1 + B6.
3. `Instantiate` post-hook `PosHook` (`UnloadDesim.cs:606-617`), after `UdRestore`: `FbpBack(d)` = B5.
4. `Ft4DueNote` (`FarSimT4.cs:195-199`): skip a timer whose callback is on the fire-without-Sim list (B4). The name
   is already read there for the log (`FhsCbName`).

No new managed detour. All four are edits inside existing hooks.

## 4. Children (age Child)

Babies and toddlers are out of scope: EA has its own `ChildPlaceholder` path for them and we already repair its
alarm (`ChildPlaceholderAlarm.cs`). Teens are the parallel lane's (prom site M1 of docs/349 is theirs).

| # | Link | EA driver | With no Sim | Design | Fallback refusal (counted) |
|---|---|---|---|---|---|
| C1 | School day | three work-day alarms owned by the description (`School` is a `Career`) | two-hours-before returns at once; start handler guards its Sim part; end handler skips the Sim part and its notifications are selectable-only [verified] | on the fire-without-Sim list (B4): no wake at 06:00 / 08:00 / end of school | - |
| C2 | School bus | `School.GetChildrenForBus`, `PickUpYoungsters` | both walk only `Sim.ActiveActor.Household.Sims` [verified] | none: an NPC child never rides the bus | - |
| C3 | Carpool | scheduled only for a selectable Sim [verified 1.67, `FarCareer.cs` header; not re-read on 1.69] | - | none | - |
| C4 | Friend comes home after school | `School.FriendsAfterSchool`: for a household child, picks a classmate (`Coworkers`) with a Sim on the school lot who is a friend | a far child is not a candidate: the household child's pool shrinks | **classmate-friend tie:** a child (or teen) whose `School.Coworkers` holds an active-household description and whose relationship with it `AreFriends` is refused, like the existing `FTie` rule (which reads only `Occupation`, null for a child) | `classmateFriend` |
| C5 | Field trip | `FieldTripSituation`, static list in `School` | situation methods test `IsSelectable`; the start handler's field-trip block needs a Sim [verified; who fills the static list not read: inferred household only] | none | - |
| C6 | Caregiver supervision | `CaregiverRoutingMonitor` | subjects are `ToddlerOrBelow`, caregivers `TeenOrAbove` [verified, all age tests in the class]. A child is neither | none. When the last teen-or-older of an NPC home is taken, EA's `DematerializeChildren` puts its toddlers in `ChildPlaceholder`s itself [verified] | - |
| C7 | Age-up | ageing alarms owned by the description; `AgeUp.Execute` | EA has a no-Sim path (`AgingState.AgeTransitionWhileUninstantiated`, present on 1.69) | first build: wake first, as today (Hook A and the FS-14 `AgeUp.Execute` hook), EA's `AgeUpNpcSituation` runs on a live Sim, then `Ft4AgeOk` decides again (teen: the other lane's switch). Later option A2: let EA's no-Sim path run and skip the rebuild (school change and trait pick to be read first) | - |
| C8 | Picked up / daycare | `Daycare` active career of the household takes NPC children as customers (`DaycareChildManager` and five situations) | not read | refuse children while any active-household Sim has the `Daycare` occupation, until the selection code is read | `daycareActive` |
| C9 | Babysitter, other services on the lot | service situations | the service Sim is never far (`FService`); who the babysitter looks for was not read | refuse while `Service.IsAnySimActiveOnLot(home)`; retried at the next offer | `serviceOnLot` |
| C10 | Curfew | `Sim.EnforceChildCurfew` (instance method on live Sims, from static daily alarms); `Police.CurfewCheck` | nothing to enforce; the police check is household teens only [verified] | **rebuild spot:** between `Sim.ChildStartCurfewHour` and `ChildEndCurfewHour` a child is rebuilt at home, never at its own spot on a venue (`Ft4OwnFirst` gets one more input) | - |
| C11 | Play dates | `PlayDateManager.OnDailyPlayDateCheckAlarm` (global, daily, active household): calls `SimDescription.Instantiate(Lot)` on the guest | builds the Sim itself | existing P4: record dropped, placeholder destroyed. To prove: `Instantiate(Lot)` reaches `PosHook` [inferred] | - |
| C12 | Slumber party, trick or treat, after-school activities, scouting | situations of or around the active household | guests are live Sims; a far child is not invited | existing invite / party rules (docs/342); after-school activity tests are selectable-only [verified in `IsValidSimForSimPicker`] | - |
| C13 | Social services | `SocialWorkerChildAbuseSituation` | a far child has no motives, so it cannot be neglected [inferred: the service request's caller not read]; `MoveSimDescriptionToNewHousehold` goes through `Household.Add/Remove` (wake first) | at rebuild the child must not come back starving: EA sets timed motive defaults at instantiate [verified 1.67, docs/341]; the repro reads hunger after a long hold | - |
| C14 | Homework | object in the inventory; `FinishWorking` hands out a new one | kept with the inventory (as B5) | none | - |
| C15 | Boarding school | `BoardingSchool.RemoveCommon` builds the Sim off screen | such a child has no Sim already and is never offered | none | - |
| C16 | Parents | a child alone on a live lot while its parents are far | no EA consequence for an NPC [inferred] | the take is by lot, so the family goes together; a refused child keeps the old behaviour | - |
| C17 | School grade | `WhileWorking` / `FinishWorking` on a live Sim in the rabbit hole | stands still | lazy model, §5 | - |

`FchOk(d)` = not C4, not C8, not C9. Each refusal is retried at the next offer and counted once per episode, like
the existing ones (`sFt4Tried`).

## 5. Lazy values: snapshot, timestamp, catch-up on lookup

### 5.1 Who can look a far Sim up

A far Sim has a `SimDescription` and no `Sim`. Every reader of a Sim-object value needs the Sim, so it must first
get one, and there is exactly one way: `SimDescription.Instantiate` (docs/324 §5.5: all 110 caller files funnel into
one entry [verified 1.67]). That gives a short, closed list of lookup points:

| # | Lookup point | Hook | State | What catches up there |
|---|---|---|---|---|
| L1 | Sim rebuilt by any path (our wake, play date, household switch, moving, NRaas) | `Instantiate` post-hook `PosHook`, `FcOnCreation` | exists | buffs, inventory, position, career (settle + reattach), school grade (new), beeper object (new) |
| L2 | Save | `Ft4Flush`, `DsBeforeSave` | exists | career and school settle written into EA's own fields before EA serialises (new call); placeholders rebuilt as today |
| L3 | Career level entries | `FhsLevel` | exists | wake first, so L1 |
| L4 | Story entries (`Household.Add/Remove`, job join / leave, `AgeUp.Execute`) | `FarSimNraas.cs` | exists | wake first, so L1. A child joining the active household arrives with a current grade |
| L5 | UI | - | none needed | EA has no NPC Sim panel (docs/342). Relationship panel, pickers and phone lists read name, thumbnail and relationship from the description: no far value. Camera focus, map tag click and forced selection need a Sim: docs/342's four force-go-live paths (general FS-16 item, not this lane) |
| L6 | NPC household funds | `Household.FamilyFunds` getter | **not hooked** | pay arrives at the next L1-L4 of the earner. Until then EA story progression reads funds that lag by the unpaid shifts. Accepted as approximated (open question Q3); a getter hook would cost a test on every funds read of every household |
| L7 | `Occupation.Performance` / grade read on a description with no Sim | getters | **not hooked** | readers found so far are L3 / L4 entries. Build task: IL census of `get_Performance` callers that can run with no Sim, before `farlazy` goes on |

### 5.2 Values

| Value | Lives on | While far | Catch-up math | Exact? | Cost |
|---|---|---|---|---|---|
| Motives | Sim | nothing exists | EA's timed defaults at instantiate | EA's approximation | 0 (EA's) |
| Mood, untimed moodlets, queue, posture | Sim | nothing exists | rebuilt by EA; untimed moodlets are lost (as today) | approximated | 0 |
| Timed moodlets | Sim | snapshot | left minus elapsed (`FarBuff`) | exact | O(buffs) once |
| Position | Sim | stored spot | spot, or home (curfew C10, evicted, lot out) | rule | O(1) |
| Career pay, performance | description (`Career`) | snapshot + `takenAt` | `FarCareerCore` settle from `takenAt` to now: shifts worked from the level's schedule, holidays and days off; pay and performance per shift by EA's formula | exact for the schedule; performance approximated (no mood, no tones) | O(days far) with holidays, O(1) without. **Changed: only at L1-L4, not hourly** |
| Career level | description | Pending | applied with a Sim at reattach | exact | - |
| School grade | description (`School`) | snapshot + `takenAt` | `clamp(grade + perDay * schoolDays(takenAt, now))`; `perDay` from the census (§9), 0 until measured | approximated | O(1) |
| Skills | description | frozen | none (an NPC gains skill only in live interactions) | approximated (no gain) | 0 |
| Relationship decay | description pairs | EA's global daily `Relationship.DecayAll`, null-safe [verified 1.67] | none | exact | EA's, unchanged |
| Relationship gains | description pairs | frozen | none | approximated | 0 |
| Age | description (`AgingState`) | EA's global daily walk | none; the age-up moment is the wake entry | exact | EA's, unchanged |
| LawEnforcement report counters | description (`Career`) | EA's daily alarm fires with no Sim (B4) | none | exact | EA's |
| Beeper page | career flags | closed at the take (B1) | none | flags exact | O(1) once |

### 5.3 What stays eager, and why

- **EA's global daily walks** (ageing, relationship decay): they run over all descriptions with or without us and
  add nothing per far Sim.
- **Approach, on-screen and home page-in** tests: a place, not a time, so no time entry can replace them. They get
  cheaper (§6.2), not lazy.
- **Save:** EA must write plain Sims for placeholders (no mod data in saves), so the flush stays.
- **Hook A as a backstop:** EA can add a description-owned alarm to a far Sim at any time; the due-prefix walk is the
  only place that sees it without a hook on every alarm add.

## 6. One wake entry per Sim

### 6.1 The queue

`FarWakeCore`: a min-heap of (due tick, Sim id, kind), at most one entry per far Sim, holding the earliest tick at
which the game needs that Sim. The frame cost for all far Sims together is one comparison of the heap top with
`SimClock.CurrentTicks`.

- **Filled at the take:** the take already walks `AlarmManager.Global` for the owner (`FhsDueFor`,
  `FarHoldSims.cs:140-151`, a yes / no answer today). It returns the earliest due tick among the owner's alarms that
  are not on the fire-without-Sim list. Other inputs: the planned visit minute (`farsimvisitt4`), nothing for school,
  curfew or beeper (they need no wake).
- **Kept right:** when the entry fires, the Sim wakes (existing `Ft4Wake(d, KAlarm)`); a re-take computes a new entry.
  An alarm EA adds later for a far owner is caught by Hook A's walk (backstop, counted as `wakeLate`; a non-zero count
  names the callback and is a to-do: either the list or the take-time walk missed it).
- **Replaces:** in the frame pass the age, scope and validity tests (each has an event: `AgeUp.Execute`,
  `Household.Add/Remove`, the description's dispose); `FcTick`'s hourly settle (now L1-L4); the visit prebuild cadence.
  P4 ("built by another path") moves from the poll to `PosHook`, which already runs for every instantiate.

### 6.2 The spatial test

Held Sims are bucketed by the lot they stand on. Clouding takes (no placeholder) wake on the page-in of their lot or
home, which is an event we own (`CbIndex` changes), not a per-Sim poll. Placeholder holds keep an on-screen and
distance test, one bucket in eight per frame, so the cost is per lot near a viewer, not per held Sim.

### 6.3 Un-far triggers

| # | Trigger | Hook | State | Cost | Risk | Repro trigger action |
|---|---|---|---|---|---|---|
| U1 | Due alarm of the description / occupation | Hook A + wake entry | exists + new | heap top compare per frame; walk of the due prefix | a daily alarm rebuilds a Sim every day (seen: cal-1213p); answer: the list | agent arms a 1 sim-minute description-owned test alarm on the held Sim |
| U2 | Age-up | FS-14 `AgeUp.Execute` | exists | 1 rebuild | child becomes teen with the teen switch off: stays live (correct) | agent calls EA's age-up on the held child |
| U3 | Household add / remove, death | FS-14 | exists | 1 rebuild | none new | agent moves the held child to another NPC household |
| U4 | Career level change | `FhsLevel` | exists | 1 rebuild | `SetLevel` overrides read a Sim (docs/349 C-b): wake-first covers | agent promotes the held doctor |
| U5 | Job join / leave | FS-14 | exists | 1 rebuild | `LeaveJobNow` destroys a beeper object: needs B5 state | agent fires the held cop |
| U6 | Built by another path (play date, household switch, moving, NRaas) | `PosHook` | exists (poll today) | 0 | orphan placeholder if missed (must-be-0 counter 5549 exists) | agent calls `Instantiate(lot)` on the held child |
| U7 | Approach, on screen, home page-in | frame pass, by bucket | exists, cheaper | per near lot | a pop-in if a bucket is tested late: one-in-eight frames is under 150 ms | camera jump to the home lot |
| U8 | Save, travel, switch off | `Ft4Flush` | exists | rebuild per placeholder | none new | save with a held child and a held doctor, reload |
| U9 | Party host, invite, phone to the household | docs/342 rows, `npcpartyhost` | exists | 1 rebuild | none new | existing repros |
| U10 | Work-day end of a far cop with `farcareer` off | Hook A | exists | 1 rebuild a work day | C-a if wake-first failed: script error | agent invokes the due path on the held cop, `farcareer` 0 arm |

No trigger waits for a natural event; each repro fires its action through `ts3agent`.

## 7. Switches and counters

Feature switches default ON when the lane is folded (clouding rule); the debug switch defaults OFF.

| Switch | Default | Gates |
|---|---|---|
| `farsimchild` | ON | §4: child age in `Ft4HumanAgeOk`, `FchOk`, curfew spot |
| `farsimbeeper` | ON | §3: `FbpOk`, B1, B5, B6 |
| `farwakenosim` | ON | B4 / C1 fire-without-Sim list in Hook A |
| `farlazy` | ON | §5 settle at L1-L4 instead of hourly, §6 wake entry and buckets. Off = today's loops |
| `farcost` | OFF | debug: stopwatch time of the frame pass, `FcTick`, Hook A and settle calls |

Counters, slots 9617-9656 reserved (`fixes-9617`, docs/registry.md):

| Slot | Meaning |
|---|---|
| 9617-9620 | child: takes, rebuilds, rebuilt at home for curfew, held now |
| 9621-9624 | child refusals: `classmateFriend`, `daycareActive`, `serviceOnLot`, reflect failed |
| 9625-9631 | beeper: takes (Medical, LawEnforcement), pages closed at take, refused `beeperPage`, beeper object remade, lot listener removed, emergency handle cleared |
| 9632-9633 | must be 0: a household / selected / unknown-scope Sim reached B1, B5 or B6; errors |
| 9634-9636 | Hook A: alarms left to EA with no Sim, wakes saved by the list, `wakeLate` (backstop found an alarm the entry did not have) |
| 9637-9642 | lazy: settles at go-live, at save, at a level entry, at a story entry; shifts settled; school days settled |
| 9643-9646 | wake queue: entries pushed, fired, replaced, heap size now |
| 9647-9650 | buckets: tested, woken by bucket, woken by page-in event, held Sims per frame not touched |
| 9651-9654 | `farcost` microseconds: frame pass, `FcTick`, Hook A, settle |
| 9655-9656 | spare |

## 8. Offline selftests (pure cores, no game)

- `FarBeeperCore`: decision table for B1 (page running / hour-after passed / fields missing / scope), B5, B6.
- `FarChildCore`: `FchOk` inputs (age, switch, classmate + friend, daycare, service on lot), curfew spot choice
  across midnight.
- `FarLazyCore`: school days between two ticks (weekends, holidays, snow days as input), clamp; shifts between two
  ticks in closed form checked against a day-by-day oracle over random schedules.
- `FarWakeCore`: heap order, one entry per id, replace, remove, fire order with equal ticks, top after 10k random ops
  against a sorted-list oracle.
- Fire-without-Sim list: exact match on declaring type and method, no prefix match.
- `householdexempt/sites.json`: rows for the B1 / B6 writes with their exemption.
- Mutants run once at the fold (merger).

## 9. Repros, queues, proof of gain

Repros (entries for `tools/harness/repros.json`, each with its trigger action; none waits for an event):

| Repro | Trigger action | Expect |
|---|---|---|
| `farchild-roundtrip-sv` | recloud an NPC home with a child, then camera jump back | take counted with age child, rebuilt once, hunger above failure, homework kept, 0 script errors |
| `farchild-ageup-held` | agent age-up on the held child | rebuilt before, teen after, no orphan placeholder |
| `farchild-playdate-inst` | agent `Instantiate(lot)` on the held child | one Sim, record dropped, P4 line |
| `farchild-curfew-spot` | take at a venue, clock to 23:00, wake | rebuilt on the home lot |
| `farchild-classmate-tie` | agent makes the child a friend of a household child in the same school | refused `classmateFriend` |
| `farbeeper-page-take-sv` | agent starts a page on a live NPC doctor (level with a beeper), then recloud | page closed counted, after rebuild `HoursUntilWork` is the base value, beeper object alive |
| `farbeeper-le-dayend` | held cop, agent runs the work-day-end path, arms `farcareer` 1 and 0 | no script error; with 0 the Sim is rebuilt first |
| `farbeeper-reports-nosim` | held cop with interview level, agent makes the reports alarm due | alarm fired, no wake, counter 9634 +1 |
| `farlazy-settle-lookup` | held adult across 2 sim days, then promote | settles 0 while held, 1 at the entry, pay equals the hourly build's (oracle arm `farlazy` 0) |
| `farwake-order` | three held Sims with test alarms at t1 < t2 < t3 | woken in order, each once, `wakeLate` 0 |

Queues:

1. **RUN FIRST: `far-child-beeper-census-1221`** (census build: counters and log lines only, no behaviour change;
   Sunset Valley and Bridgeport, 10 min each): (a) refusals by age band and by the new would-be reasons, so we know
   how many lots children and beepers unlock (today: 18 offered, 12 age, 4 career in Sunset Valley); (b) grade change
   per school day of live NPC children (`perDay`); (c) `farcost` times of the three loops with today's adult takes;
   (d) description-owned alarms per far Sim per day by callback name (candidates for the list). Children and beepers
   (§3, §4) are built without waiting; `farlazy` waits for (c).
2. **Correctness: `far-child-beeper-correct-1221`** (Bridgeport 10 min + Sunset Valley, all repros above, switch
   read-back, `scriptErrorsMax: 0`, household-save-untouched check, `gateBranch` set). EA laptop.
3. **Timing: `far-lazy-ab-1221`** (ABBA `farlazy` 1 / 0 with `farsimchild` and `farsimbeeper` on in both arms, per-arm
   ms/s, smoke first; needs a quiet machine, so it runs on the Alienware).

Proof of CPU gain, two separate claims:

- *More Sims far:* sim-thread ms/s and clouded-lot count with `farsimchild` + `farsimbeeper` 1 against 0 on a world
  where refusals kept lots loaded (census (a) picks it). Counters: takes by kind, lots clouded.
- *Cheaper far Sims:* `farcost` sums with `farlazy` 1 against 0 at the same held count; counter 9650 (held Sims not
  touched per frame) should equal held minus the tested bucket. If census (c) shows the three loops under about
  0.2 ms/s together, `farlazy` is built only as far as the settle change (a few lines) and the heap is dropped.

## 10. Effort (wall-clock)

| Step | Time | Game runs |
|---|---|---|
| Census build + queue | 40 min | 2 x 10 min |
| Children + beepers + list (`farsimchild`, `farsimbeeper`, `farwakenosim`), selftests, repros, gate | 90 min | correctness 2 x 12 min |
| Lazy settle + school grade (`farlazy` part 1) | 45 min | in the same correctness queue |
| Wake heap + buckets (`farlazy` part 2), only if the census says so | 75 min | correctness 12 min; timing 4 x 10 min + smoke on the Alienware |
| Fold, mutants | 45 min | - |

## 11. Pre-mortem

1. **A page closed at the take was not ours to close:** a Sim that turns household between the test and the write.
   The write re-tests scope on the same frame; must-be-0 counter 9632.
2. **The fire-without-Sim list names a method that does touch a Sim on another patch level or with a mod override**
   (NRaas Careers replaces school handlers): the list is checked at start-up against the method's declaring assembly;
   a replaced method drops off the list (wake first again) and is logged.
3. **Classmate tie refuses most children of a small town** when the household has a popular child: the census
   counts it; if high, the tie narrows to the best friend or goes.
4. **A child is rebuilt during school hours and stands at home:** unseen until the player looks; at the rebuild we
   push EA's own work interaction when `School.ShouldBeAtWork` (one call, as `School.StartSchool` does).
5. **Lazy pay changes story progression** (an NPC family cannot afford a move it could in vanilla): Q3; counter of
   shifts settled late gives the size.
6. **Save with unsettled career:** L2 settles before EA writes; a save taken with `farlazy` on and loaded without the
   mod has EA's fields current, nothing of ours.
7. **Wake entry missed an alarm EA added later:** Hook A backstop, `wakeLate` names it.
8. **Bucket test late on a fast camera jump:** the jump itself is an event (camera hooks exist for parked Sims,
   docs/342 U1); the build wires it to test the target lot's bucket at once.
9. **Teen-elder lane lands a different predicate shape:** this lane rebases after it; the child term is one line.
10. **Beeper object not among the kept inventory items:** B5 remakes it; the repro checks.
11. **`Instantiate(Lot)` does not pass `PosHook`:** the frame poll for P4 stays until the play-date repro proves
    the hook path.
12. **Daycare or babysitter selection reads descriptions and builds the Sim** (fine, P4) **or expects a live Sim and
    skips the child** (household-visible): the two refusals C8 / C9 hold until the code is read.

## 12. Static review

Design only; no diff to review against it. For the build lane: the review checks the four edit sites of §3.3, the
one-line predicate changes of §2, that B1 / B5 / B6 test `IsPlayerDesc` first, that the list matches by exact
method, and that `farlazy` 0 restores today's loops unchanged.

## 13. Open questions for Rodney

- **Q1.** B1: close a running page at the take (recommended; two career flags of an NPC are written as EA's end
  handler would within a few hours), or refuse the take until the page ends?
- **Q2.** C4: keep the classmate-friend refusal (household children keep every "friend comes home" candidate), or
  accept a smaller candidate pool and take those children too?
- **Q3.** L6: NPC household funds lag until the earner's next lookup (no getter hook). Acceptable?
- **Q4.** Babies and toddlers stay on EA's own placeholder path, outside this lane. Acceptable?
- **Q5.** School grade of a far child holds (`perDay` 0) until the census measures the drift. Acceptable?
- **Q6.** The `farlazy` timing A/B runs on the Alienware (the EA laptop is correctness only). Acceptable?

## 14. Not read (limits of this doc)

`Daycare` child selection; who requests `SocialWorkerChildAbuse`; who fills `School.sFieldTripSimDescription`;
`EventTracker` listener removal on Sim destroy; `Occupation` carpool gate on 1.69; `AlarmManager.OnDispose` on 1.69;
`AgeUp.Execute` no-Sim branch on 1.69 (presence of the callee only); `FarCareerCore` against Medical's pay override;
`FarSimLive.cs` / `FarSimPark.cs` bodies; NRaas. Each is an [inferred] row in docs/51 §874 or a build task above.

## 15. Risk check (2026-12-21, Rodney: "check the risks, no assumptions")

Sources: NRaas source clone (commit `2f57186`, read and cited only, git-ignored `game-copy/nraas-src`, EA's `Sims3/`
folder not read), EA 1.69 IL dump, the teen-elder branch at `abc4e4430`. Ledger rows I-874-14..17.

### R1. CPU gain of `farlazy`: not measurable from existing data

No far run in `docs/data/results` or `probe-out/queue` logs a held-Sim count, an hourly settle count or a loop time
[verified: grep for far career / `FcTick` / held / settle found only 2026-10-28 far-walker logs, a different feature].
No counter exists to read: `farcost` and slots 9637-9654 are design only. So the RUN FIRST census needs a census build
first (counters + `farcost` stopwatch, no behaviour change); it was not written in this session (context cap, handoff
`docs/handoff/far-take-child-beeper-risk-1221.md`). Numbers it will give, per world, 10 min: held Sims (max, mean),
`FcTick` settles per sim hour and per real second, microseconds per frame pass / `FcTick` / Hook A walk, ms/s of the
three together. Rule of §9 stays: under ~0.2 ms/s, only the settle change is built, no heap.

### R2. NRaas overrides

| Handler the design relies on | NRaas | Overrides? (file:line, commit 2f57186) | Effect on design |
|---|---|---|---|
| `School` work-day handlers (list entries C1) | NRaasCareer | `HomeSchooling : School` (`NRaasCareer/Gameplay/Careers/HomeSchooling.cs:27`) does not override the three handlers; it adds its own daily alarm `OnHomeworkCheck` owned by the description (`:113`), which calls `RegularWorkDayStartAlarmHandler`, `HandleHomework(CreatedSim)` and `FinishWorking` (`:142-190`) | not on the list, so Hook A wakes a far home-schooled child every school day. **Change:** `FchOk` refuses a child whose `School` type is not exactly `School` (reason `schoolModded`, counted in 9624's spare range) |
| School commute | NRaasStoryProgressionCareer | `StartTwoHourCommuteScenario.Allow` returns false when `CreatedSim == null` ("Hibernating", `.../Scenarios/Careers/StartTwoHourCommuteScenario.cs:49-52`); only then does it remove EA's two school alarms (`:86-97`) | none: EA's alarms stay for a far child |
| After-school activities | NRaasStoryProgressionCareer | `AfterSchoolActivityScenario.cs:85` refuses `CreatedSim == null` | none |
| Career work-day end (B3) | NRaasCareer | `OmniCareer.RegularWorkDayEndAlarmHandler` override (`OmniCareer.cs:923-936`); copies `mIsSpecialWorkTime` (`:2317`) | OmniCareer is not `Medical` / `LawEnforcement`, so `Ft4CareerOk` is unchanged for it. Not on the list: wakes, as today |
| `LawEnforcement.ReportsCallback` (B4) | none | no override, no `AddAlarm` on it [grep] | none |
| Reports metric | NRaasStoryProgressionCareer | `WriteReportPushScenario.cs:128-130` reads `LawEnforcement` for a push | a push needs a Sim; goes through instantiate (below) |
| Beeper handlers, `mPunishForMissingWork` | none | no reference outside OmniCareer's copy [grep] | none |
| Age-up (C7, FS-14 hook on `AgeUp.Execute`) | Overwatch, StoryProgression | `AgeUpEx : AgeUp` overrides `Run`, calls `base.Run` (`NRaasOverwatch/.../AgeUpEx.cs:42-58`): player interaction on a live Sim. SP restarts a stuck age-up with `AgeUp.Execute` (`ManagerSituation.cs:482`) | covered by the existing `AgeUp.Execute` hook |
| Daycare, babysitter | GoHere, ErrorTrap | `CaregiverMonitorHelper` (GoHere), `DerefDaycare` (ErrorTrap) touch them; no override of selection found [file list only, bodies not read] | C8 / C9 refusals stay |
| **Instantiate funnel (L1, U6, §3.3 item 3)** | NRaas common | `NRaas/Helpers/Instantiation.cs:283-360` builds the Sim with `GlobalFunctions.CreateObjectWithOverrides` (`:358`), **not** `SimDescription.Instantiate`; SP `ManagerSim.cs:1126` uses it | **wrong in §5.1 / §6.1:** `PosHook` misses NRaas builds. **Change:** B5, school settle and career settle go in the `Sim.OnCreation` post-hook (`CloudedRhGate.cs:215`, already shared with `FcOnCreation`), not `PosHook`; the P4 frame poll stays (pre-mortem 11 holds for NRaas too) |

Pre-mortem 2 changes with I-874-15: a mod override of a virtual handler yields a delegate on the override, which an
exact (type, method) match already refuses; the start-up assembly check is kept only as a log line.

### R3. Daycare and babysitter: refusals stay

Scanned on 1.69 IL [verified]: `Daycare` (incl. nested classes), `DaycareChildManager`, `DaycareChildArriveSituation`,
`DaycareChildTransportSituation`, `Babysitter`, `BabysitterSituation`: no `SimDescription.Instantiate` and no
`get_CreatedSim` on a child, except `Daycare/JoysOfChildrenSuccess.MakeChild` (builds the parents for a reward baby)
and `DaycareChildManager.ChildDied` (event handler). The customer pick itself was **not located** (likely
`DaycareWorkdaySituation` / transport situations, not read). So whether an unseen child is skipped or built is not
verifiable yet: C8 and C9 stay (I-874-16). Build task: read `DaycareWorkdaySituation` and the transport situations'
child pick; drop C8 if it reads descriptions or builds via `Instantiate`.

### R4. Teen-elder lane fit (branch at `abc4e4430`, docs/1056)

Its shape [verified]: `Ft4AgeOk = Ft4HumanAgeOk && FwOccultOk` (`FarSimT4.cs:63`), `Ft4HumanAgeOk` in a new
`FarTakeAge.cs:28-31` calls `T4.AgeTake(FteAge(d), human, fartakete, hookA, ghost)`; `AgeTake` (`FarSimT4Core.cs:53-61`)
codes age 0 = child or younger or unknown, 1 teen, 2 YA/adult, 3 elder. Exact changes for 1041:

1. `FteAge`: new code 4 = Child; 0 stays baby, toddler, unknown (unknown must never be taken).
2. `AgeTake`: sixth input `child` (= `farsimchild` and `FchOk(d)`); `age == 4` passes only with `child` and `hookA`
   (Hook A wakes before the age-up alarm, as for elders), ghost rule as for teens. New mutants for both lines.
3. Census reasons: child refusals reuse its `ANo` / `ANoHook` / `AGhost` codes plus §7's own reasons.
4. This lane edits `FarTakeAge.cs` and `FarSimT4Core.cs` and rebases after 1056 folds; §2's "one line" holds.

## 16. Decisions (Rodney 2026-12-21)

His rule: fine when household Sims are unaffected, or the effect is minimal or unnoticeable through placeholders.
And, later the same day: **wherever the household will definitely need to see a far Sim, wake on demand instead of
refusing the take.**

| Q | Decision |
|---|---|
| Q1 (B1) | A page running at the take: close the page, take the Sim (B1 as designed; `beeperPage` refusal only when a field is missing). |
| Q2 (C4) | **Changed the same day:** classmate friends of household children are **taken**, with a wake on demand: when `School.FriendsAfterSchool` builds its candidate pool, far classmate friends are woken first so EA's pick sees the full pool. The `classmateFriend` refusal is dropped. |
| Q3 (L6) | NPC household funds catch up on the next read: OK. |
| Q4 | Babies and toddlers stay on EA's placeholder path, not far-tracked: OK. |
| Q5 | School grade frozen while far until the census measures the drift: OK. |
| Q6 | The `farlazy` A/B timing test runs on the Alienware. |

Risk-check results stand: B5 and settles in the `Sim.OnCreation` post-hook (NRaas bypasses `Instantiate`);
daycare and babysitter refusals stay until the pick code is read (R3).

### 16.1 Every refusal re-checked against the wake-on-demand rule

| Row | Was | Now | Why |
|---|---|---|---|
| C1 school day | fire-without-Sim list | unchanged | the household never sees the Sim there |
| C2 bus, C3 carpool | none | unchanged | household-only walks |
| C4 classmate friend | refuse | **take + wake on demand** in a `FriendsAfterSchool` pre-hook | the household needs the full pool there, and only there |
| C5 field trip | none | unchanged; to read: who fills `sFieldTripSimDescription` (if an NPC child can be listed, same wake pre-hook) | [inferred] household only |
| home-schooled (`schoolModded`) | refuse | **take**; Hook A wakes it at NRaas's daily `OnHomeworkCheck` alarm (description owner) | the wake exists already; the census counts how often it would fire (a daily rebuild could cost more than it saves) |
| C8 daycare | refuse | **stays refused** until the customer pick is read | a wake needs a hook on the pick; the pick is not located (R3), so no safe wake point exists yet |
| C9 babysitter / service on lot | refuse | **stays refused** (retried at the next offer) | the service Sim is live on that lot now, so the lot is live; nothing to save, and who the service looks for is not read |
| B1-B7 beeper | B1 close page | unchanged | no household-visible link |
| Player phone / visit invites | - | **to verify**: invites build the guest with `SimDescription.Instantiate` / `Sim.OnCreation`; the far records drop at P4 / creation hook (`FarSimT4.cs` P4, `CloudedRhGate.cs` `FcOnCreation`). Static check open (handoff). | - |

Census (RUN FIRST) counts how often each wake-on-demand hook would fire: household children with a `School`
(one `FriendsAfterSchool` per school day each) and the far-eligible classmate friends in their pools; home-schooled
candidates (one Hook A wake per school day each); due alarms of every candidate in the next 24 sim hours by callback
name, split into fire-without-Sim list and wake.

### 16.2 Fields read by reflection (Rodney 12-21: goal 0 lookups failed)

The census counts a failed lookup in slot 9624 (`reflect failed`) and logs class + field name once per field per
session. If it is above 0, the lookup is fixed in managed code (type-based search or a fallback name), never native.

| Class | Field | Visibility [verified 1.69 IL] | Used by |
|---|---|---|---|
| `Occupation` | `mIsSpecialWorkTime` | family | B1 page running / close |
| `Medical` | `mPunishForMissingWork` | private | B1 |
| `LawEnforcement` | `mPunishForMissingWork` | private | B1 |
| `Medical` | `mBeeper` (`MedicalBeeper`) | private | B5 |
| `LawEnforcement` | `mBeeper` (`LawEnforcementBeeper`) | private | B5 |
| `Medical` | emergency handle (name not read yet) | - | B6 |
| `Sim.Placeholder` | `mSimDescription` | private | existing `Ft4DescField` (`FarSimT4.cs`) |
| `AlarmManager` and its timer / queue types | queue, items, count, key, value, owner ref, cleared, callback, timers table (`sFhs*`, `FarHoldSims.cs`) | private | Hook A walk, census alarm count |

## 17. Reflected members, REA check (2026-12-21)

REA MCP failed to connect in this session, so the check used ildasm dumps of `Sims3GameplaySystems.dll` from both
copies (`game-copy/assemblies` = Steam 1.67, `game-copy/assemblies-ea169` = EA 1.69; dumps in git-ignored
`game-copy/il-steam167`, `game-copy/il-ea169`) and a member resolver that walks the `extends` chain. Every row
[verified] in both dumps; `family` = protected, `assembly` = internal. Members come from §3, §4, §5, §16.2 and the
existing far code the design reuses (`FarCareer.cs:115-121`, `FarHoldSims.cs:51-62,275`, `FarSimT4.cs:69`,
`FarSimPark.cs:66`, `FarBuff.cs:85`, `CloudedRhGate.cs:163,517`, `Liveness.cs:140,153,259,474`,
`ChildPlaceholderAlarm.cs:30`).

| # | Asked as | Declared in | Kind, visibility, static/instance, type / signature (both editions) | 1.67 vs 1.69 |
|---|---|---|---|---|
| 1 | `Occupation.mIsSpecialWorkTime` | `Occupation` | `field: family bool mIsSpecialWorkTime` | same |
| 2 | `Medical.mPunishForMissingWork` | `Medical` | `field: private bool mPunishForMissingWork` | same |
| 3 | `LawEnforcement.mPunishForMissingWork` | `LawEnforcement` | `field: private bool mPunishForMissingWork` | same |
| 4 | `Medical.mIsSpecialWorkTime` | `Occupation` (inherited) | `field: family bool mIsSpecialWorkTime` | same |
| 5 | `Medical.mBeeper` | `Medical` | `field: private MedicalBeeper mBeeper` | same |
| 6 | `LawEnforcement.mBeeper` | `LawEnforcement` | `field: private LawEnforcementBeeper mBeeper` | same |
| 7 | `Medical.mMedicalEmergencyAlarm` | `Medical` | `field: private AlarmHandle mMedicalEmergencyAlarm` | same |
| 8 | `Medical.mNewLotListener` | `Medical` | `field: private EventListener mNewLotListener` | same |
| 9 | `Medical.RemoveLotListeners` | `Medical` | `method: family instance void RemoveLotListeners()` | same |
| 10 | `Medical.RemoveLotAlarm` | `Medical` | `method: family instance void RemoveLotAlarm()` | same |
| 11 | `Medical.SetupListener` | `Medical` | `method: family instance void SetupListener(int32 level)` | same |
| 12 | `Medical.OnNewLot` | `Medical` | `method: private instance ListenerAction OnNewLot(Event e)` | same |
| 13 | `Medical.PossiblyAddBeeperEvent` | `Medical` | `method: private instance bool PossiblyAddBeeperEvent(float32 chance)` | same |
| 14 | `Medical.EndOfBeeperEventHandler` | `Medical` | `method: private instance void EndOfBeeperEventHandler()` | same |
| 15 | `Medical.PayPerHourBase` | `Medical` | `property: instance float32 PayPerHourBase()` | same |
| 16 | `Medical.kBeeperDuration` | `Medical` | `field: private static float32 kBeeperDuration` | same |
| 17 | `LawEnforcement.kHoursToWorkWhenPaged` | `LawEnforcement` | `field: private static int32 kHoursToWorkWhenPaged` | same |
| 18 | `LawEnforcement.kMaxBeeperEventsPerWeek` | `LawEnforcement` | `field: private static int32 kMaxBeeperEventsPerWeek` | same |
| 19 | `LawEnforcement.ReportsCallback` | `LawEnforcement` | `method: private instance void ReportsCallback()` | same |
| 20 | `LawEnforcement.UpdateReportsAlarm` | `LawEnforcement` | `method: private instance void UpdateReportsAlarm()` | same |
| 21 | `LawEnforcement.BeeperEventHandler` | `LawEnforcement` | `method: private instance void BeeperEventHandler()` | same |
| 22 | `LawEnforcement.EndOfBeeperEventHandler` | `LawEnforcement` | `method: private instance void EndOfBeeperEventHandler()` | same |
| 23 | `School.FriendsAfterSchool` | `School` | `method: public instance void FriendsAfterSchool()` | same |
| 24 | `School.sFieldTripSimDescription` | `School` | `field: private static List`1<SimDescription> sFieldTripSimDescription` | same |
| 25 | `School.GetChildrenForBus` | `School` | `method: public instance List`1<Sim> GetChildrenForBus(Lot startLot, Lot destLot, bool bCheckCurrentLot)` | same |
| 26 | `School.PickUpYoungsters` | `School` | `method: family instance List`1<Sim> PickUpYoungsters(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age)` | same |
| 27 | `School.RegularWorkDayEndAlarmHandler` | `School` | `method: family virtual instance void RegularWorkDayEndAlarmHandler()` | same |
| 28 | `School.OnHomeworkCheck` | **missing** | MEMBER MISSING (searched chain in this assembly) | same |
| 29 | `Sim.EnforceChildCurfew` | `Sim` | `method: assembly instance void EnforceChildCurfew()` | same |
| 30 | `Sim.mSimUpdateId` | `Sim` | `field: private ObjectGuid mSimUpdateId` | same |
| 31 | `Sim/Placeholder.mSimDescription` | `Sim/Placeholder` | `field: family SimDescription mSimDescription` | same |
| 32 | `Service.IsAnySimActiveOnLot` | `Service` | `method: public instance bool IsAnySimActiveOnLot(Lot lot)` | same |
| 33 | `AgingState.AgeTransitionWhileUninstantiated` | `AgingState` | `method: assembly instance void AgeTransitionWhileUninstantiated()` | same |
| 34 | `PlayDateManager.OnDailyPlayDateCheckAlarm` | `PlayDateManager` | `method: public static void OnDailyPlayDateCheckAlarm()` | same |
| 35 | `Career.mPerformance` | `Career` | `field: private float32 mPerformance` | same |
| 36 | `Occupation.mIsAtWork` | `Occupation` | `field: family bool mIsAtWork` | same |
| 37 | `Occupation.mRegularWorkDayEndHandle` | `Occupation` | `field: family AlarmHandle mRegularWorkDayEndHandle` | same |
| 38 | `Occupation.mRegularWorkDayGoToWorkHandle` | `Occupation` | `field: family AlarmHandle mRegularWorkDayGoToWorkHandle` | same |
| 39 | `Career.mRegularWorkDayHourAfterStartHandle` | `Career` | `field: family AlarmHandle mRegularWorkDayHourAfterStartHandle` | same |
| 40 | `Career.mRegularWorkDayFastWalkHandle` | `Career` | `field: family AlarmHandle mRegularWorkDayFastWalkHandle` | same |
| 41 | `Career.mRegularWorkDayRunHandle` | `Career` | `field: family AlarmHandle mRegularWorkDayRunHandle` | same |
| 42 | `Occupation.CleanUpAlarmHandles` | `Occupation` | `method: family instance void CleanUpAlarmHandles()` | same |
| 43 | `Occupation.OnSetupWorkDayAlarms` | `Occupation` | `method: family virtual instance void OnSetupWorkDayAlarms(bool removeJobCreationAlarms)` | same |
| 44 | `Career.LeaveJobNow` | `Career` | `method: family virtual instance void LeaveJobNow(Career/LeaveJobReason reason)` | same |
| 45 | `CareerManager.mBossOf` | `CareerManager` | `field: private Dictionary`2<Career,bool> mBossOf` | same |
| 46 | `CareerManager.mCoworkerAt` | `CareerManager` | `field: private Dictionary`2<Occupation,bool> mCoworkerAt` | same |
| 47 | `AlarmManager.mTimerQueue` | `AlarmManager` | `field: private PriorityQueue mTimerQueue` | same |
| 48 | `AlarmManager.mTimers` | `AlarmManager` | `field: private Dictionary`2<AlarmHandle,List`1<AlarmManager/Timer>> mTimers` | same |
| 49 | `AlarmManager/Timer.ObjectRef` | `AlarmManager/Timer` | `field: public IAlarmOwner ObjectRef` | same |
| 50 | `AlarmManager/Timer.CallBack` | `AlarmManager/Timer` | `field: public AlarmTimerCallback CallBack` | same |
| 51 | `AlarmManager/Timer.Cleared` | `AlarmManager/Timer` | `property: instance bool Cleared()` | same |
| 52 | `Autonomy.mLastTime` | `Autonomy` | `field: private float32 mLastTime` | same |
| 53 | `NpcParty.sNpcParty` | `NpcParty` | `field: static family NpcParty sNpcParty` | same |
| 54 | `NpcParty.ReadyNpcPartyHostAndGuests` | `NpcParty` | `method: family static bool ReadyNpcPartyHostAndGuests(Party/PartyType npcPartyType, List`1<SimDescription> hosts, Sim& host, List`1<SimDescription>& guests)` | same |
| 55 | `NpcParty.sHighestCelebrityLevelForForcedNpcParty` | `NpcParty` | `field: private static uint32 sHighestCelebrityLevelForForcedNpcParty` | same |
| 56 | `NpcParty.ChooseHostAndGuests` | `NpcParty` | `method: private static bool ChooseHostAndGuests(List`1<SimDescription> candidateHosts, Party/PartyType npcPartyType, SimDescription& host, List`1<SimDescription>& guests)` | same |
| 57 | `Lot.NumSimsGoingToOrAtThisLot` | `Lot` | `property: instance int32 NumSimsGoingToOrAtThisLot()` | same |
| 58 | `ChildPlaceholder.mAlarm` | `CaregiverRoutingMonitor/ChildPlaceholder` | `field: private AlarmHandle mAlarm` | same |
| 59 | `ChildPlaceholder.StartAlarm` | `CaregiverRoutingMonitor/ChildPlaceholder` | `method: private instance void StartAlarm()` | same |
| 60 | `ChildPlaceholder.CheckForCaregiver` | `CaregiverRoutingMonitor/ChildPlaceholder` | `method: private instance void CheckForCaregiver()` | same |
| 61 | `Relationship.AreFriends` | `Relationship` | `method: public virtual final instance bool AreFriends()` | same |
| 62 | `SimDescription.Occupation` | `SimDescription` | `property: instance Occupation Occupation()` | same |
| 63 | `School.Coworkers` | `Occupation` (inherited) | `field: public List`1<SimDescription> Coworkers` | same |
| 64 | `School.RegularWorkDayTwoHourBeforeStartAlarmHandler` | `School` | `method: family virtual instance void RegularWorkDayTwoHourBeforeStartAlarmHandler()` | same |
| 65 | `School.RegularWorkDayStartAlarmHandler` | `School` | `method: family virtual instance void RegularWorkDayStartAlarmHandler()` | same |
| 66 | `School.SimToBringOver` | `School` | `field: public Sim SimToBringOver` | same |
| 67 | `School.SimToVisit` | `School` | `field: public Sim SimToVisit` | same |
| 68 | `Sim.ChildStartCurfewHour` | `Sim` | `property: float32 ChildStartCurfewHour()` | same |
| 69 | `Sim.ChildEndCurfewHour` | `Sim` | `property: float32 ChildEndCurfewHour()` | same |
| 70 | `Sim.School` | `Sim` | `property: instance School School()` | same |
| 71 | `SimDescription.CareerManager` | `SimDescription` | `field: public CareerManager CareerManager` | same |
| 72 | `CareerManager.School` | `CareerManager` | `property: instance School School()` | same |
| 73 | `Medical.HoursUntilWork` | `Medical` | `property: instance float32 HoursUntilWork()` | same |
| 74 | `LawEnforcement.HoursUntilWork` | `LawEnforcement` | `property: instance float32 HoursUntilWork()` | same |
| 75 | `Medical.ShouldBeAtWork` | `Medical` | `method: public virtual instance bool ShouldBeAtWork()` | same |
| 76 | `Medical.RegularWorkDayEndAlarmHandler` | `Medical` | `method: family virtual instance void RegularWorkDayEndAlarmHandler()` | same |
| 77 | `LawEnforcement.RegularWorkDayEndAlarmHandler` | `LawEnforcement` | `method: family virtual instance void RegularWorkDayEndAlarmHandler()` | same |
| 78 | `Medical.BeeperEventHandler` | `Medical` | `method: private instance void BeeperEventHandler()` | same |
| 79 | `Medical.SetLevel` | `Medical` | `method: family virtual instance void SetLevel(CareerLevel level)` | same |
| 80 | `Medical.OnLoadFixup` | `Medical` | `method: public virtual instance bool OnLoadFixup(bool isQuitCareer)` | same |
| 81 | `Medical.PayPerHourBase` | `Medical` | `property: instance float32 PayPerHourBase()` | same |
| 82 | `Career.PayPerHourBase` | `Career` | `property: instance float32 PayPerHourBase()` | same |
| 83 | `Occupation.OwnerDescription` | `Occupation` | `field: public SimDescription OwnerDescription` | same |

Results:

- 83 members checked, **0 differ between 1.67 and 1.69** (declaring class, visibility, static/instance, type).
- **B6 emergency handle resolved:** `Medical.mMedicalEmergencyAlarm`, private instance `AlarmHandle`. Listener field
  `mNewLotListener` (private `EventListener`); `RemoveLotListeners()` / `RemoveLotAlarm()` are family (protected).
- **Name corrections for the doc text:** `Coworkers` is a public instance **field** of `Occupation` (inherited by
  `School`), not a property. The School work-day handlers are `RegularWorkDayTwoHourBeforeStartAlarmHandler`,
  `RegularWorkDayStartAlarmHandler`, `RegularWorkDayEndAlarmHandler` (all declared on `School`); the
  fire-without-Sim list must match these exact names. `ChildStartCurfewHour` / `ChildEndCurfewHour` are **static
  properties** of `Sim` (backing tuning `kChildStartCurfewHour` / `kChildEndCurfewHour`). `PayPerHourBase` is a
  property declared on both `Career` and `Medical` (override, so B3 virtual-pay holds) [verified].
- **Missing:** `School.OnHomeworkCheck`: not an EA member in either edition; it is the NRaas home-school alarm
  callback (§16.1), so the Hook A match must use the NRaas type, not `School`.
- **C4 wake-on-demand gap [verified 1.69, `School.FriendsAfterSchool`]:** a classmate enters the pool only with a
  `CreatedSim`, another home lot, no `SimToBringOver` / `SimToVisit` set, **and the same `LotCurrent` as the
  household child**; friend test via `Relationship.Get(Sim, Sim, false).AreFriends()`. A far classmate woken in the
  pre-hook is rebuilt at home or its spot, not on the school lot, so it still fails the lot test: the wake alone
  does not restore the pool. Either rebuild it on the household child's current lot or keep `classmateFriend`.
- **Daycare pick (§16.1 C8):** still not located; a name search of `Daycare*` call targets with Child / Kid /
  Customer found none. C8 stays refused; no safe wake hook named.

## 18. Take build, sections 3 and 4 (2026-12-22, branch `redemptor/far-take-child-beeper-build-1222`)

Built off `redemptor/far-child-beeper-census-fix-1222` @ `5fa195a4f`, only the parts of §3 and §4 that need no census
number. **Not compiled here** (no EA reference assemblies on the build agent's machine; the pure core is compiled and
tested): the ts3fixes package must be rebuilt (and compiled) before the game test. Three switches, all **default OFF** until
`far-cb-take-sv` passes (`Fixes.cs` `SwDefault`, as `savestackmap`): `farsimchild`, `farsimbeeper`, `farwakenosim`. No hh
variants: household, selected and unknown-scope Sims are never taken (every caller asks the scope first) and the two B1 / B6
writes ask it again (must-be-0 slot 9632, nothing written).

| Design point | Where | Note |
|---|---|---|
| §2 child term | `FarSimT4.cs:62` `Ft4AgeOk = (Ft4HumanAgeOk \|\| FchAgeOk) && FwOccultOk`; `FarChildBeeper.cs` `FchAgeOk` | rule `FarChildBeeperCore.ChildBase` + `ChildTies`; Hook A required and ghosts refused (§15 R4); facts cached per Sim per sim minute (asked every frame for held records) |
| §2 beeper term | `FarSimT4.cs:66` `Ft4CareerOk = FbpCareerOk(d, false)`; take sites ask `FbpCareerOk(d, true)` (`FarSimT4.cs:312`, `FarTake.cs:125`) | rule `BeeperTake`: switch, every B1 / B6 member resolved, Hook A; a running page passes only at a take site |
| B1 + B6 | `FarSimT4.cs:356`, `FarTake.cs:145` (`FbpAtTake`, next to `UdKeepState`) | rule `AtTake`; flags cleared as EA's end handler (no re-roll, no exit reason); Medical: `RemoveLotListeners()`, emergency handle invalid when valid |
| B4 / C1 list | `FarSimT4.cs:200` `Ft4DueNote` + `FwnLeave` | `FarCbCensusCore.NoSim` (exact names, School owner); counted once per timer and due hour (9634) |
| B5 | `CloudedRhGate.cs:304` `FcbOnCreation` (Sim.OnCreation post-hook, every path incl. NRaas, §15 R2) | **diagnostic only**: a beeper object destroyed while far is counted (9629) and logged, not remade (SetLevel's way of making it not read) |
| C4, C8, C9, home school | `FchAgeOk` refusals, counted once per Sim (9621-9623, 9831) | see conservative readings below |
| C10 curfew spot | `FarSimT4.cs:99` `FchCurfewSpot` (rebuild of a record with no placeholder) | rule `InCurfew` + `CurfewHome`; `Sim.ChildStartCurfewHour` / `ChildEndCurfewHour`; a placeholder already stands on the home lot (P3) |
| Census reasons | `FarSimWho.cs:31`, `FarTake.cs:487` | a passing child is not counted as `age` |
| Ops (harness) | `CloudedBorn.cs` `farcbtake`, `farcbtake-arm:child\|page` | test only, no switch, no game path; household / selected / unknown scope refused (`FcbTakeable`) |
| Agent names | `PatchHandlers.cs` names list | read-back only; the pinned agent package passes unlisted names on, so no agent rebuild is needed for the test |

Counters: 9617-9634 of the reserved block (docs/registry.md row), 9831-9832 reserved with `tools/registry.ts` (`fixes-9831`:
child refused schoolModded; child or beeper refused for no Hook A, child also ghost). 9624 is shared with the census
(`FcbField` / `FcbFail`).

Conservative readings (open for Rodney):

1. **C4 classmate friend: refused** (`classmateFriend`, 9621). §16 Q2 says take with a wake on demand, but §17 found that
   `FriendsAfterSchool` takes a classmate only on the household child's own lot, so a wake at home does not restore the
   pool; the wake-and-place answer (an NPC placed on the school lot) is a new detour and placement, not built.
2. **Home-schooled child (NRaas `School` subclass): refused** (`schoolModded`, 9831). §16.1 says take, but whether a daily
   Hook A rebuild costs more than it saves is a census number.
3. **Hook A required** for a child (age-up alarm, as the elder rule of docs/1056) and for a beeper career (LawEnforcement's
   work-day-end handler has no null test when `farcareer` is off, C-a).
4. **A running page outside a take is refused** (`beeperPage`, 9628): hold at load and hold at save have no B1 site
   (`DirectSave.cs` is not this lane's), so a description saved mid-page is not held.
5. **B5 not remade**, only counted.
6. The child term is OR-ed into `Ft4AgeOk` (one line) instead of code 4 of the teen-elder lane's `AgeTake` (§15 R4), since
   that lane is not in this base. Merging it gives one two-line conflict at `FarSimT4.cs:62-63`: keep this lane's line 62 and
   that lane's line 63 (`Ft4HumanAgeOk` moved to `FarTakeAge.cs`); the result is the same rule. Moving the term into
   `AgeTake` after both fold is optional.

Left out (needs census numbers or is outside §3-§4): §5 `farlazy` (settle on lookup, school grade `perDay`), §6 wake heap and
lot buckets, `farcost` (census build), C4 wake-and-place pre-hook, dropping C8 (daycare pick not read), pre-mortem 4 (push
EA's school work at a rebuild during school hours), pre-mortem 2 start-up log line, `householdexempt/sites.json` rows
(`FarChildBeeper.cs` is outside the sweep's file set; the scope test is in `AtTake`, mutant-tested), repros
`farchild-ageup-held`, `farchild-playdate-inst`, `farchild-curfew-spot`, `farchild-classmate-tie`, `farbeeper-le-dayend`,
`farbeeper-reports-nosim`, a save / reload repro and a Bridgeport twin.

Tests: `tools/selftest/farchildbeeper` (42 checks, PURE), 21 mutants killed by hand on temp copies. Repro `far-cb-take-sv`
(OFF arm, then a child home and a paged doctor / cop home far-taken by the test op, School alarms left to EA (soft), a camera
jump rebuild with no page flag left, must0 / errors / reflect failed 0, farcensus twice=0), queue
`far-take-child-beeper-1222` (pins copied from `far-child-beeper-census-rerun1-1222`; its `fixesPackage` must be replaced
by the rebuilt package).

Pre-mortem additions: (13) a held child can be picked by the liveness pickers through `LgT4` (`Liveness.cs`, no age filter
of its own), so it may be rebuilt unseen for the floor or a visit, as a held teen or elder can; (14) `FchAgeOk` caches per
sim minute, so a service Sim arriving on a held child's home lot rebuilds it up to one sim minute late; (15) the arm op sets
EA's page flag on a live NPC as a test and clears it again if that Sim is not taken.

Static review against §3.3 / §12: the four §3.3 edit sites are the two take sites, `Ft4CareerOk` and `Ft4DueNote`; B5 moved
to the creation hook per §15 R2; B1 / B6 test `IsPlayerDesc` and the scope first; the list matches exact names; with all
three switches off every changed line answers as before (`FbpCareerOk` off = the old career rule, `FchAgeOk` off = false,
`FwnLeave` off = false, `FchCurfewSpot` off = the stored spot).
