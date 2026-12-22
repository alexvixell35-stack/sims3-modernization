# 2902. Wishes whose trigger EA never delivers (wishdeadtriggers, 2026-12-22)

Status: built from code. Two game loads (2026-12-22) reached only the `wishresurrect` off arm, and its hook was not in (section 2, install time); no arm has a verdict. Three switches, all default ON because each restores what EA's own wish data and the
code next to it say: `wishresurrect` (`kWishResurrect`), `wishbetrayer` (`kWishBetrayer`), `wisharenawin` (`kWishArenaWin`). The
`DoScoring` hook goes in only when its switch is on at load (ApplyTuned); the two feedback hooks always go in from Apply and only
pass through while their switch is off at load. Source `mods/ts3fixes/src/WishDeadTriggers.cs`, check
`Fixes.WishDeadTriggersCheck run|result <switch>` (`WishDeadTriggersChecks.cs`). Found by the 2026-12-22 deep wish sweep (feedback
functions that read an event field no sender fills, trigger events no code sends). Docs 2900-2929 and counter slots 30400-30799
are the wishes/traits 12-22 wave's; this doc uses slots 30420-30459.

## 1. EA's code

| Switch | Wish (primitive) | What EA's code does | Effect |
|---|---|---|---|
| `wishresurrect` | "Resurrect $sim" (861743731, base game, SatisfiableByThirdParty) | `ResurrectSimFeedbackFunction` completes only when `e.TargetObject` is the subject. `Urnstone+ResurrectSim.Run` (Ambrosia, the resurrection machine) sends `SendEvent(kResurrectedSim, Actor)`: the resurrected ghost as actor, no target. Only `OccultGenie.PostMakeWishProcessing` sends actor and target. | The visible wish (Someone Died, Is Genie, ServoBot Sentience branches) is fulfilled only by a Genie wish; Ambrosia leaves it until it times out. |
| `wishbetrayer` | hidden gate "Is $Sim being cheated on" (1877159280, 2 nodes in the Socialization tree under "Be friends with $sim") | Triggers on `kSimHeartbeat`, sent by `Autonomy` as `SendEvent(kSimHeartbeat, mActor)` (the owner's heartbeat, no target). The feedback is `SimMatchesSubject(e.TargetObject as Sim)`: always null. The check function tests no romance state. | The gate never completes, so its visible child "Tell About Betrayer's Other Relationship" (1877159278) is never offered; the gate runs on every heartbeat for nothing. |
| `wisharenawin` | "Win an Arena Match (snowball)" (202590078, `kWinSnowballFight`) and "(water balloon)" (202590079, `kWinWaterBalloonFight`), EP8 tree "Snowball and Waterballoon Fight" | No code sends either event. `SnowWaterFightArena.DoScoring` sends `kHaveSnowballFight`/`kHaveWaterBalloonFight` and `kWinArenaMatch` to each selectable winner when a game ends. | Both gates wait for ever; their visible children "Win $n Arena Matches" are never offered. |

The gate in `wishbetrayer` inherits the friend as its subject (`InheritSubject` true, parent "Be friends with $sim"), so the
listener is the owner's (not third party) and the only event it can get is the owner's own heartbeat. Matching the event's actor
(the lead's first idea) would match only the owner: the test must be on the subject.

## 2. Fix

- `wishresurrect`: before EA's `ResurrectSimFeedbackFunction`, an event with no target and a Sim actor is read with that actor as
  the target, and EA's own body decides (subject id match). The Genie path (actor + target) is untouched.
- `wishbetrayer`: before EA's `SimIsBeingCheatedOnFeedbackFunction`, on a heartbeat with no target, the subject's Sim is tested with
  EA's `RomanceVisibilityState.TryGetBetrayer` (the test EA's own "Tell about betrayer" social uses,
  `SocialTest.CanActorTellTargetAboutTargetsIgnoranceOfBetrayal`); when the friend is being cheated on, EA's body runs with the
  friend as the target (`SimMatchesSubject`, true). Otherwise EA's answer (false) stands. The visible child keeps EA's own social
  check (the betrayer himself cannot tell).
- `wisharenawin`: around EA's `DoScoring`, when that call ends the game (`mIsGameOver` false before, true after), each selectable
  winner (the scorer and the team mate at slot + 2, as EA reads them) also gets `kWinSnowballFight` or `kWinWaterBalloonFight` by
  `CurrBallFightType`, next to EA's `kWinArenaMatch` (same actor, same selectable rule). Dew fights (EP11) have no win wish:
  nothing is sent.

All Sims: these restore EA's results; nothing is skipped, faked, teleported or saved. No EA tuning value changes.

Cost: the resurrect and arena hooks run on rare events. The betrayer hook runs on each heartbeat of a Sim holding the gate (at most
2 nodes per friend in one tree): one subject lookup and EA's `TryGetBetrayer` (the Sim's romance list) only when the event has no
target, which is always for this gate.

Install time [verified, applied log of a 2026-12-22 load]: from ApplyTuned both feedback hooks were refused, `already compiled`
(`DoScoring: ok`). EA's wish table parser (`DreamsAndPromisesManager`, `Delegate.CreateDelegate` per row) binds every feedback
function at start-up, before ApplyTuned, and binding gives the method the interpreter record that `Patch` reads as compiled. The
wish hooks of docs/923 on the same class go in from Apply and were `ok` in the same log, so these two now go in there too.
Before this, `wishresurrect` and `wishbetrayer` did nothing in game. The same applies to any hook on a method that EA's data binds
to a delegate at start-up (wish and challenge feedback, check and count functions).

## 3. Not fixed, with the reason

- "See a Wild Horse Pet" (199904590, `kSeeWildHorsePet`, never sent; lead B6). The two trees that use it ("Have Nervous Pet Trait",
  "Have Brave Pet Trait") are Horse trees, but the primitive's `SpeciesAvailability` is "AllDogs,Cats". EA's
  `ActiveDreamNode.RunCheckFunction` throws a node away when the owner's species is not in the primitive's flags, and
  `ScoreChildren` runs `Test()` before a child becomes active, so the gate never becomes active for a horse whatever is sent. A
  sender alone changes nothing; making it work needs a data change whose intent EA left unclear (dogs/cats primitive, horse trees).
  "Watch a Wild Horse Pet" (199904591, `kWatchWildHorsePet`) is in no tree.
- "$Sim Is Level Two Romantic" (1877159279) shares the dead heartbeat code but is in no tree and EA's code defines no "level two"
  for it: left alone.
- The 16 other primitives whose trigger no code sends are in no tree (dead data, no effect): Carry a Lizard / Bird / Turtle / Snake /
  Rodent, Order a Juice, Fairy Gift (x2), History Lesson, Win an Egg Hunt, Clean Up Tagged Statue, Say what's wrong with the World,
  Show Gross Video, Change Gender, Visit Wasteland Store, Time Statue advice, Discover conspiracy, Learn favorite food, Forgive $Sim,
  Shoo Stray.
- "Ressurect $Sim" (203586788, Genie category) uses `SimMatchesSubjectFeedbackFunction` with an owner-bound listener: it is the
  Genie's own wish and EA's Genie path sends what it reads. Untouched.

## 4. Efficiency

No efficiency change: the only hot path opened is the cheated-on gate's heartbeat feedback, whose EA body is a null test; the fix
adds one romance-list read per heartbeat for Sims holding that gate and nothing there recomputes or rescans. The other heartbeat
primitives (lead P1) are outside the methods this doc opens.

## 5. Counters

| Slot | Meaning |
|------|---------|
| 30420 | wishresurrect: kResurrectedSim with no target read by its actor (on) |
| 30421 | wishresurrect would (runtime switch off) |
| 30422 | wishresurrect errors (EA's answer kept) |
| 30423 | wishbetrayer: cheated-on gates completed (on) |
| 30424 | wishbetrayer would (off) |
| 30425 | wishbetrayer errors |
| 30426 | wisharenawin: arena win events sent (on) |
| 30427 | wisharenawin would (off) |
| 30428 | wisharenawin errors |
| 30429-30459 | spare |

## 6. Proof status

Forced repro `wishdeadtriggers-force`, queue `tools/harness/queues/force-wishdeadtriggers-1222.json`, one job with three off/on
arms. The agent step `wishdeadtriggers_force` calls EA's own methods synchronously:

- `resurrect`: EA's `ResurrectSimFeedbackFunction` on a "Resurrect $sim" node (no listener) with the event Urnstone sends. Off:
  answer false, would 30421 up; on: true, fixed 30420 up.
- `betrayer_setup` + `betrayer`: three NPCs, EA's `ForceChangeState(RomanticInterest)` on A-B and B-C, EA's
  `EnsureRomanceVisibilityStatesForRomanticLtrs`, B-C at EA's level-two visibility, so EA's `TryGetBetrayer(A)` is true; then EA's
  `SimIsBeingCheatedOnFeedbackFunction` with the owner's heartbeat event. Off: false, would 30424 up; on: true, fixed 30423 up.
  Undo puts both LTRs back.
- `arena`: the repro buys a `SnowWaterFightArena` (buy_object by type); the active Sim in slot 0, one hit short of EA's win score;
  EA's `DoScoring` ends the game. A listener counts `kWinSnowballFight` for the Sim. Off: 0 seen, would 30427 up; on: 1 seen, fixed
  30426 up. Slots, scores and the game-over flag are put back.

Errors stay 0; `WishDeadTriggersCheck run` covers the pure rows. Each force line ends with `hook in|REFUSED`. No verdict from the game yet.
