# 6400. Fairy tag and tutoring pairs (fairytaglink, tagjigleak, tutorjigleak, tutorjigspot, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyTag.cs`, checks in `FairyTagChecks.cs`. Each fix has its
own switch, all default ON (EA bug fixes). A swap is installed, with an original stub, only when its switch is on at load. No
tuning value changes. They apply to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `fairytaglink` | `kFairyTagLink` | 53000 / 53001 / 53002 |
| `tagjigleak` | `kTagJigLeak` | 53003 / 53004 / 53005 |
| `tutorjigleak` | `kTutorJigLeak` | 53006 / 53007 / 53008 |
| `tutorjigspot` | `kTutorJigSpot` | 53009 / 53010 / 53011 |

53012-53019 are spare. Code claims are [verified, decompiled] unless marked.

## fairytaglink

`Sim.FairyWerewolfPlayTag` is one class for both Sims. The fairy's half makes the jig, walks to it, queues the werewolf's half with
`AddNext` and waits until both are in place. EA never sets `LinkedInteractionInstance` and makes the werewolf's half not
cancellable.

- **Endless wait.** When the fairy's half gets an exit reason first, EA only adds Canceled to the werewolf. That ends whatever he
  does at that moment. The queued half stays, walks in later and runs `DoLoop(ExitReason.Default)`, waiting for a Finished that
  nobody sends. `InteractionQueue.CleanupInteraction` cancels a partner only through the link.
- **Tag with nobody.** When the werewolf's own route fails, his half leaves the queue and EA's wait ends as if he were ready. The
  fairy then plays the two-Sim animation alone.

Fix: the halves are linked, as EA links Tutoring. The hook sits on the `RoutingCompleted` getter. EA reads it in one place only,
the fairy's wait, and first in the same tick as the `AddNext`. So the link is there before either half can end. From then on, the
end of one half cancels the other, on a failed route, a cancel, a reset or a higher-priority push.

Player cancel: both halves can be cancelled while a Sim is still on the way. When both stand in place they become not cancellable,
as in EA's code, because the animation moves both Sims and cannot be cut.

### Other pairs of this shape

Scan: every `while (... InteractionQueue.HasInteraction(half) ...)` in the gameplay, object and store assemblies (23 sites).

| Site | State |
|---|---|
| `OccultWerewolf.PracticeFight` | handled in the werewolf work |
| Tutoring, `SpellcastingDuel`, `ThrowAtSim`, ping pong, hacky sack, hypnotizer, box of mystery (2), Bonehilda's coffin, show stage bar, baby dragon, bed | linked: clean |
| Seesaw, `DeliverInteraction`, interior designer | no link, but the queued half is cancelled by reference: clean |
| Magician stage tricks (2) | no link; the volunteer's half only walks and then returns, it has no wait: clean |
| Box stall in / out | no link; the horse's half has no wait. The human's wait is docs work of its own (`BoxStallWait.cs`) |
| Hospital, pregnancy, daycare drop-off | a placeholder on a baby that ends by itself: clean |

## tagjigleak, tutorjigleak

Both classes create a `SocialJigTwoPerson` at opacity 0 and add it to the world. Neither `Cleanup` destroys it. Every game of tag
and every tutoring session leaves one invisible object, which is saved with the lot.

Fix: in `Cleanup`, which runs on every end, the half that ends last destroys the jig. While the other half is still queued or
running, the jig stays, because that half routes to it.

Jigs already left in a save are not swept. A jig without a user looks the same as one that another interaction has just made, so
it cannot be told apart with certainty.

## tutorjigspot

`Tutoring.Run` calls `FindGoodLocationNearby(Target, ...)` and places the jig at the result. The search tests the footprint of the
object it gets, here one Sim, so the two-Sim jig can land where only one Sim fits and the route to it fails. The tag, with the same
kind of jig, passes the jig.

Fix: the one search of a starting lesson gets the jig. The hook on `GlobalFunctions.FindGoodLocationNearby` (the overload with
strategies and a temporary flag) costs one static null test for all other callers. It chains with the hooks on the overload below
it (`FglInBound.cs`, `ActDelay.cs`).

## Works with

- `savedstacks`: the swaps on `Tutoring.Run` and the two `Cleanup` methods yield and have stubs.
- No other fix swaps these methods.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`. All four use two NPCs. The
second one is on a long Go Here, so its half waits in the queue. A script ends the first half as soon as the second is queued.

| Repro | Off (BROKEN) | On (FIXED) |
|---|---|---|
| `fairytaglink-force` | the second half is still there, the first is gone | both halves are gone |
| `tagjigleak-force`, `tutorjigleak-force` | both halves gone, the jig is still in the world | the jig is destroyed |
| `tutorjigspot-force` | the search got the Sim (counter) | the search got the jig (counter) |

The second NPC in the tag repros is no werewolf: the interaction never asks. `undo` takes everything back.

Repro built, not yet run in game.
