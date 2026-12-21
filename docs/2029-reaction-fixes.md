# 2029: seven EA reaction and behaviour defects

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped tuning XML
(`GameplayData.package`, read-only). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one pair per fix: `vampiredangeronenter`, `shycountfilter`, `evilfirelaugh`, `dancetargetexit`,
`interviewanims`, `mournguard`, `heartbrokentravel`, each with an `...hh` switch. All default on except
`vampiredangeronenter` (section 1) and `shycountfilter` (section 2), with their `hh` switches. The base switch never acts when a household, selected or
unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path).
Code: `mods/ts3fixes/src/Reactions.cs`, rules in `ReactionsCore.cs`, self-check `tools/selftest/reactions` (34 rows),
repro `reactions-check`, status op `ReactionsCheck`. No counters, nothing saved, no new alarms.

Shipped tuning used below: `kFeelingShySimCount` 1, `kAmongFriendsDistance` 7, `kAmongFriendsSimCount` 2,
Interview `kInteractionLength` 30 and `kAskQuestionTimeStart` / `End` 5 / 15; broadcasters: fight (`SocialInteractionA.
kReactToFightBroadcaster`) radius 10, room only, `PulseRepeatTime` 2, `ReactToMultiplePulses` True; Repoman 7 / 10 /
True; vampire (`kVampireReactionParams`) radius 3, room only, repeat 5, `TimeDuration` -1; Daredevil "Watch this"
(`kDaredevilTraitWatchThisBroadcaster`) repeat 5, `TimeDuration` 45.

## 1. `vampiredangeronenter`: the danger reaction fires on leaving a vampire [code verified; intent unclear]

- `OccultVampire` builds an always-on broadcaster on the vampire (`VampireOnEnterCallback`, `VampireOnExitCallback`).
  Enter adds `Hunted` to a Sim that is not Brave, Daredevil, Evil, a vampire, in a blizzard, or a friend / partner.
- Exit removes `Hunted` and then calls `TraitFunctions.TraitReactionToDanger(s, Immediate)`: a freak-out (or Hot-Headed
  anger) and "Sim in danger" reactions from Sims in the same room. So the Sim panics when the vampire is gone.
  `ReactionBroadcaster.Dispose` calls the exit callback for every Sim it saw, so they all react at once then.
- Fix: the enter hook runs EA's callback and, when `Hunted` was not there before and is now, calls EA's
  `TraitReactionToDanger(s, Immediate)`. The exit hook runs EA's callback without that call.
- Scope: the reacting Sim or the vampire.
- **Default OFF** (both switches): EA may mean a reaction once the danger has passed. Not clear enough for an ON default.

## 2. `shycountfilter`: Feeling Shy counts babies and Sims in other rooms [verified; intent inferred]

- `SimUpdate.CalculateSimEnvironmentBuffs`, Shy branch: every non-pet within `kAmongFriendsDistance` (7 m, a sphere,
  so floors above and below too) that is not a friend or partner counts. One such Sim (`kFeelingShySimCount` 1) gives
  Feeling Shy, unless two friends are near (Among Friends).
- The Loner test just above it (Too Many People) counts a Sim only when child or older, human, in the same room.
- Effect [inferred]: a Shy parent is shy beside the own baby or toddler; a Shy Sim is shy through a wall or a floor.
- Fix: before EA's method, the Shy loop runs once more with the Loner filter on the non-friend count. When EA would add
  Feeling Shy and the filtered count misses the threshold, EA's method runs with `kFeelingShySimCount` at
  `int.MaxValue` (put back in `finally`), so EA's own else branch removes Feeling Shy and Among Friends. The friend
  count and Among Friends are untouched. Only Shy Sims pay the second query (every 2 sim-minutes).
- Scope: the Shy Sim and the Sims the fix stops counting.
- **[inferred]** EA's comment on the unused `kFeelingShyDistance` reads "Everyone around a sim that are below friend
  status and within this distance will contribute", which supports the unfiltered count. The filter is EA's Loner rule
  applied by analogy; the case for it is babies / toddlers (never a friend group) and walls.
- **Default OFF** (with `shycountfilterhh`): EA's comment backs the unfiltered count, so the filter waits for the
  maintainer's call.

## 3. `evilfirelaugh`: Evil Sims laugh at a fire, then panic a pulse later [verified]

- `FireSource.ShouldReactToFire` (fire broadcaster and Torched buff): an Evil Sim away from home without Fiendishly
  Delighted laughs, gets the buff and returns false. On the next pulse the buff test fails, the Sim falls through and
  gets `ReactToFire` (the panic).
- Fix: an Evil Sim away from home who has Fiendishly Delighted gets false before EA's method (EA's first test's
  answer). At home, without the buff, or not Evil: EA's method.
- Scope: the reacting Sim.

## 4. `dancetargetexit`: one musician stopping ends dances to other instruments [verified]

- `MusicalInstrument.RemoveEnjoyingMusicCallback` (exit callback of the musician's sound broadcaster, also run for
  every Sim it saw when `StopBroadcast` disposes it) ends any `DanceBase` dance: `DanceBase` dances target any
  instrument. The line above it tests Enjoying Music for `DanceTogetherA`; this one has no test at all.
- Fix: when the Sim's dance targets another instrument, EA's callback runs without its last test (the Enjoying Music
  of this instrument is still removed, `DanceTogetherA` handled as EA does). A dance to this instrument: EA's callback.
- Scope: the dancer or the musician.

## 5. `interviewanims`: Interview's question animations play only on cancel [verified; order inferred]

- `Sim.Interview.LoopDel`: when `WaitForExitReason` times out (not interrupted) a random trait is learned with
  `playAnimations: false`; the `AskQuestion` join animation and the two loop states run only in the branch reached
  when an exit reason is set (a cancel). The second `mLifeTime > kInteractionLength` test is unreachable.
- Fix: after EA's `LoopDel`, when the journalist has no exit reason (only the not-interrupted branch leaves none:
  the first branch sets Finished, the last one runs with an exit reason set), the same three EA calls run:
  `AnimateJoinSims("AskQuestion")`, `AnimateNoYield("x", "interviewee")`, `Animate("y", "interviewer")`. They are
  EA's own calls in EA's own state machine and loop, the sequence EA's cancel branch plays; the calls are public on
  `InteractionInstance`.
- Scope: journalist or interviewee.
- **[inferred]** The animation plays after the trait is learned (EA's TNS first); a question takes a few sim-minutes
  longer, so a 30-minute interview asks about one question less.

## 6. `mournguard`: the Mourn guard is never true [verified]

- `Urnstone.UrnstoneHeartBrokenReaction` starts with `sim.CurrentInteraction == Mourn.Singleton`: an interaction
  instance against an `InteractionDefinition`, never equal. A Sim mourning at the grave gets the heartbroken balloon
  and a queued HeartBroken reaction on every pulse of the grave's broadcaster.
- Fix: before EA's method, a Sim whose current interaction's definition is `Urnstone+Mourn.Singleton` (read by
  reflection, the class is private) is skipped, as the guard means.
- Scope: the mourner.

## 7. `heartbrokentravel`: the HeartBroken broadcaster sits on the wrong Sim after travel [verified]

- `SocialCallback.AddHeartBroken` builds the broadcaster on the ex (the dumper); `BuffHeartBroken.HeartBrokenReaction`
  shows the dumped Sim a balloon of the ex when near the broadcaster. Travel exports "had a broadcaster";
  `BuffHeartBroken.OnAddition` with `travelReaddition` re-creates it on `bm.Actor`, the heartbroken Sim. The broadcaster
  skips its own Sim, so the dumped Sim never reacts to the ex again, and other heartbroken Sims near the traveller get
  balloons of their own exes.
- Fix: before EA's method, on a travel re-add with `AddBroadcaster` set and no broadcaster held, the broadcaster is
  built on the ex (EA's line from `AddHeartBroken`) when the ex is instantiated here, else none is made; then
  `AddBroadcaster` is false and EA's method runs (its idle part included). Nothing is disposed; the broadcaster
  is held in EA's field, so EA's `Dispose` and the `heartbrokenbcast` fix (docs/609 §7) free it as before, once.
- Scope: the traveller or the ex. The traveller is almost always a household Sim: the base switch rarely acts.
- **[inferred]** With the ex not here, the next export writes "no broadcaster", so a later trip does not bring one
  back (EA's would come back on the wrong Sim).

## 8. Looked at, not built

- **Fight / Repoman wake sleepers, then the reaction is refused** (`SocialCallback.ReactToFight`,
  `RepomanSituation.ReactToRepomanCallback`). `PlayReaction` returns false while `IsSleeping`, true. But the shipped
  broadcasters pulse again (`ReactToMultiplePulses` True, every 2 / 10 sim-minutes) and the repeat pulse calls the same
  callback, so the woken Sim reacts on the next pulse. A same-room wake of a Heavy Sleeper matches EA's fire rule
  (which spares Heavy Sleepers only in other rooms). Not a bug worth a switch.
- **Daredevil "Watch this" broadcaster never disposed** (`SocialCallback`, `Sim.DaredevilBroadcaster`). True in code,
  but the shipped `kDaredevilTraitWatchThisBroadcaster` has `TimeDuration` 45: `Lot.UpdateReactions` ends it with the
  45-minute alarm (`CheckEndCondition`), and an overwritten one ends the same way. No effect.

## 9. Checks

- `node tools/selftest/reactions/run.ts`: 34 rows (household gate, each rule, EA's tests as mutants).
- Repro `reactions-check`: switches off, `ReactionsCheck status`, switches on, `status`. Expected: `hooks=8/8
  errors=0 not-found=none`; switches `00010101010101` then `11111111111111`. Cleanup puts the defaults back.
- `ReactionsCheck status`: per fix, how often it acted this session (`heartbrokentravel=` on the ex / none).
- Counters 22560-22599 (docs/registry.md): per fix `would` (the case seen with the switch off at runtime, EA's path ran),
  `fixed` and `errors`. `ReactionsCheck result [sw]` writes one line per fix to ts3native.log:
  `<sw> result (switch on|off): would N=, fixed N=, errors N=`.

## Proof status

Forced repros (built 2026-12-21 from code, not yet run in game), queue `tools/harness/queues/force-pr1104-1221.json`,
one job per fix, switch off then on at runtime (hh twin on too). Agent steps in `ForceReactionsHandlers.cs`:
- `vampiredangeronenter-force`: EA's enter and exit callbacks on an NPC who gets Hunted. Off: would 22560; on: fixed 22561.
- `shycountfilter-force`: an NPC made Shy whose only extra non-friends are babies, toddlers or Sims in other rooms; EA's
  `CalculateSimEnvironmentBuffs` with the threshold at EA's count. Off: Feeling Shy added, would 22563; on: not added, 22564.
- `evilfirelaugh-force`: an Evil NPC away from home with Fiendishly Delighted; EA's `ShouldReactToFire`. Off: true; on: false.
- `heartbrokentravel-force`: EA's `OnAddition` with travelReaddition true. Off: broadcaster on the heartbroken Sim; on: on the ex.
- `interviewanims-force`: EA's Interview pushed between two NPCs, polled until the first question. Off: would 22572; on: fixed 22573.

No forced repro: `dancetargetexit` needs a Sim running a DanceBase dance (routed and jigged, it loops only while music
plays) next to a second instrument whose broadcaster ends, so two placed instruments and a band; `mournguard` needs a
grave of a dead Sim and a running Mourn, and the baseline saves have neither. Both are judged by their counters in
normal play: `dancetargetexit_would` / `_fixed` (22569 / 22570) and `mournguard_would` / `_fixed` (22575 / 22576).

## 10. Still inferred

- The in-game effect of all seven fixes: nothing was run in game.
- That each hook goes in (`hooks=8/8`): the targets resolve at build time, the swap itself runs in game.
- §1 and §2 intent; §5 order and pace; §7's later trips.
- §2 relies on `CalculateSimEnvironmentBuffs` not yielding (the tunable is out of reach only during that call).
