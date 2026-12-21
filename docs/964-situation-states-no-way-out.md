# 964. Situation states with no way out: the stuck-state watch (wwagonexit, burglarreact, copbreakleave, timetravelleave)

Status: built 2026-12-04 from the decompiled code plus existing run logs, **not yet run in game**. All four switches are
default off. ts3fixes `SituWatch.cs` / `SituWatchCore.cs`, counters 6380-6391 (6392-6419 spare), offline self-check
`tools/selftest/situwatch`, sibling scan `tools/static/situ-stuck-scan.py` + `tools/static/situ-stuck.astgrep.yml`.
Leads and the rest of the scan: docs/965.

## 1. The bug shape

An EA situation is a root situation with one current child state (`Situation.SetState`). Many states push a
situation-specific interaction (`ForceSituationSpecificInteraction(target, sim, definition, onStart, onDone, onFail)`)
and set no alarm of their own, so they move on only from that interaction's callbacks. [verified, decompiled]
`InteractionQueue` calls the failure callback when the push fails its test at insert (`InsertInteraction` →
`CallCallbackOnFailure`), when it is cancelled or ends with a failure, and when its Sim is reset or destroyed
(`OnReset` → `ImmediatelyStopInteraction` → `RemoveInteraction(stopImmediately: true)` → failure). When that failure
callback is `null` or an empty method, the state stays current for good: no alarm, no callback, nothing else looks at it.

The sibling scan (§4) finds 128 callback-only states in the decompiled gameplay code; 5 have a null or empty failure
callback next to a success callback that moves the state on; of the 13 states with a callback-less push, 5 have no other
handler, and a hand read of those adds the two police party-break states. Four of those families are fixed here (§3); the rest are leads (docs/965).

## 2. Evidence

- **Welcome wagon, [inferred from logs]:** 100 runs since 2026-11-18 (every Sunset Valley `.world` load in phase runs,
  0 of the Bridgeport ones) log three `etderef: destroyed Door* ... held by WelcomeWagonSituation+Prepare.mFrontDoor`
  lines at load, i.e. three `Prepare` states are saved in the shipped world (docs/918 §6 counts 303 such lines). A
  `Prepare` that finished would have moved to `Wait` and exited within 2 sim-hours; `WelcomeWagonSituation.Create` exits
  only the first old wagon it finds, so stuck ones pile up. NRaas ErrorTrap reports the same doors in saves
  ("Destroyed Object Found: Door", 97 + 78 + 43 lines; its `DerefWelcomeWagonSituationPrepare` exits the situation when
  it performs).
- **Is the destroyed `mFrontDoor` the cause? No [verified, IL].** In this game build the only IL touching
  `Prepare::mFrontDoor` is one `ldflda` in `CreateWelcomeWagonInteractionInstance` (passes it by ref to
  `Lot.RouteToFrontDoor`), and that method has no caller in Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects or
  UI. Nothing reads the field, so a dead door there cannot block anything; it is a leftover of the build that saved those
  states (when the leader-with-followers route was still live). What keeps them in `Prepare` is the missing exit (§3.1),
  plus a second gap for saved ones: `PostLoad` drops null wagoners, and if none is left EA's own empty-Wagon `Exit`
  (`OnParticipantDeleted`) never runs, because nobody is deleted after the load.
- **The other three:** code only. No run of ours had a burglar alarm, a guard pet, a teen-party / juice-kegger police
  call or a time traveler in it. The run-end invariant rows (docs/918, 1,105 runs) show no situation state among the
  stuck heads: the stuck Sim in these states has an empty queue, which the head-age rule does not report.

## 3. The fixes

One shared watch: the hooked `Init` runs EA's body, then, if the state is still current, arms a `NeverPersisted` alarm
owned by the root situation every 3 sim-minutes (EA's `Situation.CleanUp` → `AlarmManager.OnDispose` removes it on
exit). World load arms the same watch for every saved situation already in one of these states. Each tick
(`SituWatchCore.Decide`): stop if the root exited, the state is no longer current or the key Sims are gone (EA's
`OnParticipantDeleted` owns that); wait while any situation interaction of the state is still queued or running; after
two idle ticks in a row run EA's own next step. Nothing is skipped, cut or teleported; the watch only reads queues, so a
direct player order is never touched. Only NPC service Sims and NPC neighbours are acted on (no household Sim is
moved), so there is no `hh` variant.

| § | switch | state | EA gap | next step the watch runs |
|---|---|---|---|---|
| 3.1 | `wwagonexit` | `WelcomeWagonSituation+Prepare` | `OnRouteFailure` empty; if every wagoner's `WelcomeWagonVisitLot` fails (route, `LotCurrent != Target`, reset) the 2-3 neighbours keep `AllowedToRunMetaAutonomy = false` (saved with them): they never go out on their own again. A saved Prepare with no wagoner left never gets EA's empty-Wagon Exit | EA's `Situation.Exit` (its `CleanUp` gives meta autonomy back) after two idle ticks; with no wagoner left, at the first tick (EA's `OnParticipantDeleted` rule, `SituWatchCore.Decide` `goneExits`). Gone wagoners are dropped from `Wagon` first, as `OnParticipantDeleted` does, so `CleanUp` touches only live Sims |
| 3.2 | `burglarreact` | `BurglarSituation+ReactToAlarm`, `+ReactToPet` | `FreakOutAboutAlarm` / `ReactToGuardPet` pushed with a null failure; alarm sold or deleted, pet gone or reset, burglar reset: the burglar (autonomy off for the visit) stands in the house | alarm: EA's `SetToLeave` (what `FreakOutFinished` does; `LeaveUnsuccessful` if defeated). pet: EA's `Stealing` state (Init's own "did not freak out" branch), never a random roll |
| 3.3 | `copbreakleave` | `PoliceBreakTeenPartySituation+TalkToTeen`, `PoliceBreakJuiceKeggerPartySituation+TalkToStudent` | `RouteTo*AndComplain` pushed with no callbacks at all (EA's `BreakUpPartyFinished` exists and is never wired); its `Run` returns false when nobody is found (party over, teen not home, empty lot) | EA's `BreakUpPartyFinished` (`RideOffIntoTheSunset`); the scold / chat `SocialInteractionA` continuation carries its own callbacks and counts as pending |
| 3.4 | `timetravelleave` | `TimeTravelerSituation+TriggerLeave` | `TimeTravelerLeave` pushed with a null failure, nothing pushed when `Lot` is null; a cancelled or reset leave keeps the traveler on the lot, motives frozen, meta autonomy off | EA's `TeleportAway` (the fallback `TimeTravelerLeave.Run` itself uses when the portal route fails) |

`TimeTravelerSituation+WaitToRoute` has the same null failure, but its unsummoned branch is moved on by the player's
time portal (`TimePortal` calls `OnAppearComplete`), so it is left alone (docs/965).

Counters: [6380] wagons exited, [6381] burglar alarm left, [6382] burglar pet back to stealing, [6383] cop left (teen),
[6384] cop left (kegger), [6385] watches armed, [6386] armed at world load, [6387] idle ticks, [6388] errors,
[6389] time traveler teleported away, [6390] of the wagons exited: no wagoner left, [6391] of the wagons exited: holding a
destroyed `mFrontDoor` (diagnostic; ties the exit to the ErrorTrap lines). `ag patches` names them `situwatch_*`. Log `situwatch: ...` (10 a minute).

## 4. Siblings rule

`tools/static/situ-stuck.astgrep.yml`: rule 1 `situ-callback-only-state` (a `ChildSituation<>` state that pushes
situation interactions and calls no `AddAlarm*`), rule 2 `situ-empty-failure-callback` (a method named *fail* / *cancel*
with an empty body). `tools/static/situ-stuck-scan.py <dir>` runs rule 1 and classifies each push's failure callback
(nullfail / emptyfail / real handler / pre-built instance); `--self-check` runs a fixture.

| tree | rule 1 states | candidates (null/empty failure + named success) | rule 2 hits |
|---|---|---|---|
| decompiled gameplay (Sims3GameplaySystems/Objects/Store) | 128 | 5: WelcomeWagon Prepare, Burglar ReactToAlarm / ReactToPet, TimeTraveler WaitToRoute / TriggerLeave | 36 (1 in a situation: WelcomeWagon `OnRouteFailure`) |
| `mods/` | 0 | 0 | 1, `RouteFailLog.ApplyRouteFailLog` (a retired switch's empty apply, not a callback) |

## 5. Proof

- Offline: `node tools/selftest/situwatch/run.ts` (every exit of `Decide`, idle ticks must be in a row, a success
  callback stops the watch, 16-case mask) ok; `situ-stuck-scan.py --self-check` ok; ts3fixes and ts3agent build with
  Roslyn; fix-repro-check, proven-fixes, swap-stack-audit gates ok.
- Game: not yet run. Spool job `s1820-situ-wwagon` (Sunset Valley world load, the four switches on from the menu, read
  `patches` after 4 min): expect `situwatch_armed_load` >= 1 and `situwatch_wagons_exited` >= 1 for the three saved
  `Prepare` states (`situwatch_wagons_dead_door` = how many held a destroyed door, `situwatch_wagons_empty` = how many had
  no wagoner left), 0 errors. NRaas ErrorTrap may exit them first when it performs its dereference; then the counters
  stay 0 and the job says nothing either way (run it once without ErrorTrap, or read ErrorTrap's mode). Forced repros for 3.2-3.4 need agent steps that do not exist yet (fix-repro-check EXEMPT).

## Row 7 (2026-12-21): medicalstuck

A medical emergency stuck in `MedicalEmergencySituation+StartPanic` (push dropped or victim reset; the static
`sEmergencyInProgress` then blocks every later emergency) is the watch's row 7, default ON, counter 13540. See docs/2564.
