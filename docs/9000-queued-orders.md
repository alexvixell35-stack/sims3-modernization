# 9000. Events that wiped the queued orders (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/QueueOrders.cs`, checks in `QueueOrdersChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The rule is in one place in `QueueOrders.cs`. An order is an action with EA's own flag `UserDirected`, which the menu sets and which continuations inherit; actions that EA pushes on a household Sim do not have it. The few actions a dialog pushes for the player without the flag are cancelled as before. Around each EA method below a frame says "this is an event"; inside a frame `CancelAllInteractions` leaves the waiting orders alone and the event's own action goes in front of them. Without a frame `CancelAllInteractions` clears everything, so death, arrest, abduction, travel, age-up and resets are unchanged (one exception: a reset during a show, see `showorders`). The running action is interrupted as before and does not start again.

An event cannot get stuck behind an order: its action is put in front, with at least the priority of the orders, and EA's end times and limits are untouched. The two places where EA waits until the queue is empty (the magician's volunteer, the WooHoo text) keep EA's behaviour, because a kept order would make them wait.

### Sweep

All calls of `CancelAllInteractions`, `PurgeInteractions`, `CancelNthInteraction`, `CancelAutonomousInteractions` and `SetObjectToReset` in the EA assemblies, and all pushes at the end of the queue with a priority above an order (by script, results read one by one):

| Group | Where |
|---|---|
| must clear | death and ghosts (Grim Reaper, `Urnstone`, travel sickness), fire (`FirefighterEmergencySituation.Panic`, `FireSource`, `BuffOnFire`), frozen solid, meteors, arrest (`CaughtSituation`), abduction (`CarUFO`), the social worker, age up and down, travel, moving, Passport, a robot that is sold, a genie or an imaginary friend who changes, edit town, tutorial, debug |
| NPC only | all roles and services, bartenders, paparazzi, resort staff and weddings, tomb mummies, `FieldTripSituation`, `MedicalEmergencySituation`, `RentScheduler`, `PushWatchTheShowOntoSim`, daycare children |
| babies and toddlers | playpen and walker: no orders |
| household Sims, no reason | fixed here, in #1736 and #1686, or listed under "Looked at and left alone" |

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ordersfirst` | on | 77000 / 77001 / 77002 | a reaction or an urgent action goes in front of the orders in the queue, it does not throw them out |
| `protestorders` | on | 77003 / 77004 / 77005 | a protest that starts, is broken up or ends keeps the orders the player gave |
| `venueorders` | on | 77006 / 77007 / 77008 | a bar or venue that closes only cancels what the Sim was going to do there |
| `guestorders` | on | 77009 / 77010 / 77011 | a guest whose host has left, or who may not be in a resort room keeps his orders for elsewhere |
| `showorders` | on | 77012 / 77013 / 77014 | a performer keeps what the player queued for after the show |
| `bandorders` | on | 77015 / 77016 / 77017 | a Sim who is asked to a jam session or a gig, or a robot who is called to the arena, keeps the orders |
| `thieforders` | on | 77018 / 77019 / 77020 | a Sim who catches a laundry thief deals with him first and then goes on with his orders |
| `mishaporders` | on | 77021 / 77022 / 77023 | lightning, a short circuit, an explosion next to him or a daze interrupt a Sim, but he keeps his orders |
| `petcallorders` | on | 77024 / 77025 / 77026 | a pet that is called to its bowl or shooed from food goes on with its orders afterwards |
| `jetpackorders` | on | 77027 / 77028 / 77029 | a flight with the jetpack keeps the orders the player queued for after it |
| `filmorders` | on | 77030 / 77031 / 77032 | a Sim who is sent out of a film shot steps aside first and then goes on with his orders |
| `emergencyorders` | on | 77033 / 77034 / 77035 | the end of a fire or earthquake call keeps the orders the player gave |
| `experimentstation` | on | 77036 / 77037 / 77038 | an insect, herb, plant or seed is taken to a research station that works and is free |
| `capturephone` | on | 77039 / 77040 / 77041 | the smartphone of a Sim who is reset while he takes a picture is removed |
| `ropesresume` | on | 77042 / 77043 / 77044 | a Sim who was stopped at the velvet ropes does what he was told as soon as he is inside |

77045-77059 are spare.

Correction (2026-12-25): the rule took the first entry of the queue for running even when its action had not begun, because EA's `IsRunning(entry, true)` says yes to any first entry. An event that came just before a Sim began his first order cancelled that order, came after the remaining ones or threw them out. Now EA's own lock on the first entry decides. The test runs of 2026-12-24 and 2026-12-25 showed it for `bandorders`, `thieforders` and `filmorders`.

Save (2026-12-26): a hook that waits inside an event holds only the number of its frame (`SaveHold`), so a save made meanwhile can write the action. After a load the frame is unknown and the rest of the event runs as in EA.

## ordersfirst

- Cause: InteractionQueue.RemoveLowerPriorityInteractions cancels everything in front of a new entry with a higher priority. An action added with AddNext stands in front, so only the running one stops; the same action added with Add stands at the end, so the whole queue goes. EA uses Add for most reactions.
- When: A ghost passes, a bar fight breaks out, someone goes into labour, a birthday cake is lit, a burglar comes, a Sim is shooed out of a room: everything the player had queued for that Sim is gone.
- Fix: an action with a priority of High, Privacy, CriticalNPCBehavior or RequiredNPCBehavior that would throw out a waiting order is put in front of the first such order. That is where EA's AddNext puts it. The running action stops as before. Several actions of one event keep their order. Fire, birth, aging, death and travel (the levels Fire, Pregnancy, Aging, MaxDeath, ESRB), an arrest, a child sent home because of the curfew, and the player's own actions go EA's way. The reaction to a contraction has the level Pregnancy but only concerns bystanders, so it is included.
- Repair: the orders of a child whom EA sends home, or to a grown-up, in the curfew hours are cleared as in EA. They used to stay, and each one would have led the child out of the house again, to be turned back. (1 Jan 2027, proven in game, run solo-1824r)

## protestorders

- Cause: the start, the victory, the police, the end and the clean-up of a protest each call CancelAllInteractions on the organiser or on every protester.
- When: Queue something for a protesting Sim, or for the organiser before the start: it is gone at the next step of the protest.
- Fix: only actions of the protest and autonomous ones are cancelled. At the start, at the victory and when the police come, the event's action goes first. When the protest ends or a protester is one too many, an unrelated order that is running goes on.

## venueorders

- Cause: the closing of a venue (VenueFlowUtility and BartendingVenueHelper) and the way back out through the velvet ropes cancel every action of every Sim inside.
- When: It is closing time and the Sim has "go home, then sleep" or a visit elsewhere queued: the orders are gone and he stands in the street.
- Fix: orders whose target is on that lot are cancelled, also a running one; orders for elsewhere, for the Sim himself or for something in his pocket stay. EA's reminder still sends him outside first (with `ordersfirst` off, that reminder clears the queue as before).
- At the velvet ropes (one rule with `ropesresume`, added 2026-12-22): orders for elsewhere stay in the queue. Orders for the place inside leave the queue, since they would only lead to the ropes again, but they are not dropped any more: `ropesresume` gives them again when the Sim is in.

## ropesresume

- Cause: `OnApproachingPortalObject` of the ropes cancels the order that led the Sim there, and `EmergencyExit.Run` the rest of the queue. After a bribe, a pass or sneaking in, `GoThroughRopes` only takes him one step past the door.
- When: The player orders a dance or a drink, the bouncer stops the Sim, the player pays the bribe, and then has to give the same order again.
- Fix: these orders are put aside for this Sim and these ropes, also through the bouncer's refusal, and are given again when he stands behind the ropes. When one member of a group gets in, the others may enter (EA's rule), so theirs are given again too. EA's Test decides for each order; "visit this lot" is done by then. A new order of the player that is not for the bouncer or the ropes forgets them, and so do two hours without getting in (EA's own `kTimeToWaitForInstructions`, shipped 2). They are not in the visible queue and not kept in a save.

## guestorders

- Cause: GuestLeftAlone.AddInteractionToGoOutside (when the guest is indoors in a home that is not his household's and his running action belongs to that lot), ResortManager.ForceSimToLeaveInaccessibleRoom and ShooNeighborPet cancel everything before they send the Sim or pet away.
- When: The host goes to work while the guest of the player has a next stop queued: the guest forgets it and goes home. In a resort: a VIP room is given to someone else. A neighbour turns the household's pet away.
- Fix: for the guest and the shooed pet the running action is cancelled as before, and with it the orders for this lot. Orders for other lots stay and take him away; EA's own "go home" waits behind them, with the low priority EA gives it for household Sims. In the resort the way out goes first. Not covered: leaving a group. GroupingSituation.ScoreNPCParticipant returns before its cancel for every Sim of the household (`IsNPC` is `!IsSelectable`), so no order of the player is lost there; an earlier version hooked it for nothing.

## showorders

- Cause: SetupStage.StartTheShow cancels everything and then puts the performance in front. EA has a reason: the show itself reads the queue. PerformTheShow.PerformLoop runs the next entry, whatever it is, as a part of the show and without a Test; a song ends as soon as any entry follows it; the performer acts on his own only when nothing else is in the queue; and the end of the gig is added with a priority that throws every order out.
- When: Queue "go home" while the stage is set up: after the show the Sim stands there.
- Fix: the performance goes first and the orders wait at the end of EA's own queue, visible and cancellable. The show does not see them: only what EA marks as usable during a show (acts, stage controls, "finish the show") and what EA pushes itself (a birthday) can run in it. New acts and the end of the gig go in front of the orders. The orders run after the show, in their order; also when the show is cut off, when the performer is reset during it, and after a save and load (they are in EA's saved queue all the time). They count for the 8 places a player has in the queue.
- The DJ show plays through one inner action that does not read the queue, so there the orders simply wait; they too survive a reset.
- How: `OrdWaits` tells an order from an act; hooks on `InteractionQueue.GetNextInteraction`, `PerformTheShow.QueueAutonomousStageInteraction`, `PerformSong.AnimationFinishedCallback` and `InteractionQueue.OnReset`, and a rule in `AddInteraction`. No state of our own: everything is read from the queue. If one of the hooks cannot go in, `StartTheShow` is not hooked either and EA clears the queue as before.
- Correction (2026-12-22): the first version kept the orders but let the show run them, which took the performer off the stage.

The actions that go first in the other switches were read for the same fault (`GetNextInteraction`, `InteractionList`, `Count` and the `IsInteractionQueueEmpty` family in all EA code): the jam, the gig and the arena, the insult or fight of the thief's victim, the accidents, the meal and the growl, the flight, stepping out of a shot, the protest and the way out of a VIP room do not run or judge what waits behind them. A conversation ends as always when something waits in the queue.

## bandorders

- Cause: JoinJammingSession.PushJamInteraction and TurnInAtRabbitHole.PushFollowersToRabbitHole cancel everything of each band member, and OnScoutTributeFriendlyCompleted everything of the robot.
- When: One Sim starts a jam or goes to a gig: the queues of the other band members in the household are emptied.
- Fix: the jam, the gig or the trip to the arena goes first, the orders follow.

## thieforders

- Cause: StealCleanLaundry and TossClothesOnFloor cancel everything of the owner before he insults or fights the thief.
- When: In the laundromat: someone takes the clothes of the player's Sim, and his queue is gone.
- Fix: the insult or fight goes first, the orders follow.

## mishaporders

- Cause: ten accidents (lightning, short circuit, empty battery, daze, herb nausea, a failed group experiment, an explosion nearby, a ghost hunter's fight, a cowardly Sim at the time portal, the end of being a werewolf) cancel everything although their own action goes first anyway.
- When: A SimBot short-circuits, a robot runs out of power, a storm hits a Sim: he recovers and has forgotten everything the player told him.
- Fix: the accident goes first, the orders follow. A Plumbot whose battery was empty charges before he takes them up again, as long as he has EA's moodlet for a low battery (-30 and below in the shipped tuning): at the nearest free charging station of the lot, else with what EA's own search finds there. If one of the orders is to charge, he just follows them. When a werewolf is cured, his running action is cancelled as before and the orders stay.

## petcallorders

- Cause: FeedPet cancels everything of a hungry pet, because the meal is pushed with a lower priority than an order; ShooFromFood does it for a growl that goes first anyway.
- When: One Sim fills the bowl while the pet has orders: all of them are gone.
- Fix: the meal (with the priority of an order) or the growl goes first, the orders follow.

## jetpackorders

- Cause: Jetpack.FlyToLot cancels everything before it pushes the flight as its own continuation.
- When: "Fly to the park", then "fish": the Sim lands and does nothing.
- Fix: the flight is a continuation and goes first, the orders follow.

## filmorders

- Cause: ShootBRoll.LoopUpdate cancels everything of each Sim in the picture.
- When: A film career Sim shoots a scene and family members stand in the picture: their queues are emptied, again and again.
- Fix: stepping aside goes first, the orders follow.

## emergencyorders

- Cause: FirefighterEmergencySituation.CleanUp cancels everything of everyone who was on the lot; this includes Sims of the player who came by.
- When: A household Sim walks onto the lot of a call; the player orders him to leave; the call ends and he stops.
- Fix: only autonomous actions and those of the emergency are cancelled. During a fire the queue is cleared as before.

## experimentstation

- Cause: ScienceExperiment.RunFromInventory makes a list of the stations that work, tests that it is not empty, and then takes the first of all stations; the same mistake as in the sample actions (docs/8502, `samplestation`).
- When: With two stations on the lot, a broken or busy first one is used, or the action ends there, while the second stands idle.
- Fix: just before such an action begins, the first station that works and is free is set on it; if all are busy, the first that works. Started at a station itself, it stays there. EA's method is in a generic class, which cannot be swapped, so this happens one step earlier.

## capturephone

- Cause: CaptureTheMoment keeps the phone it makes for the hand in a local variable and destroys it at the normal end only.
- When: A Sim is reset while he takes a picture: the extra phone is not removed. EA's reset takes it out of the hand and puts it into the pocket of the Sim, where a second phone stays, or in a safe place; it is destroyed only if neither works. (Corrected 2026-12-25: the first text said that it always floats in the world.)
- Fix: the phone made for the hand is remembered while the action runs. When the action does not reach its end, the phone is removed.
- Not forced in the game: read in EA's code (`Phone.CaptureTheMoment.Run`, `GameObject.ResetParentingHierarchy`). A test with an NPC showed no phone left after the reset, and the test must not use a Sim of the player's household. The counters 77039-77041 show it in play.

## Overlap

- #1736 (`lecturequeue`) and #1686 (`ufocrowdonce`) handle their own events; nothing is hooked twice.
- `cancelindexguard` (open PR) also swaps `CancelAllInteractions`. The two stack: with a frame this one cancels through `CancelNthInteraction`, without one the call is handed on.
- `samplestation` (docs/8502, open PR) is the same fix for samples; it swaps other methods.
- simler90's core mod (version 242) replaces `ImprovedProtestSituation.CleanUp`, `VisitSituation.GuestLeftAlone.AddInteractionToGoOutside`, `VelvetRopes.EmergencyExit.Run` and `Phone.CaptureTheMoment.Run` (docs/data/mod-method-diff.csv). The hooks only stand around these methods and call whatever is installed.

## Looked at and left alone

- `BandInstrument.PerfomrGigWithGenre<T>` cancels everything of the other band members when a gig is played on instruments. It is a method of a generic class, which our hook tool does not swap. Follow-up.
- `EmceeAwardCeremony` and the first meeting with the time traveller (`TimePortal.Arrive`): the Sim must stand still until the other one reaches him; a kept order would let him walk away.
- `BarAdvanced.Tend`: whoever takes over the bar clears the queue of the Sim behind it, also of a household Sim. The method runs for the whole shift, so the frame would stay open that long. Follow-up.
- `MagicianStageTricks` and the WooHoo text wait until the queue is empty or no action runs. With kept orders they would wait for all of them.
- `Restaurant`: guests change clothes first (High) and their meal is added later at the end of the queue. With kept orders they would walk away from the table, so `ClothesSpin` goes EA's way.
- Answering a phone cancels only the running action, not the queue.
- `TurnToFaceAndAskToLeave.CancelTargetsInteraction` is never set, so its blanket cancel never runs.
- The baby dragon (Store object) cancels the queue of the Sim it is summoned on. Store content is left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
