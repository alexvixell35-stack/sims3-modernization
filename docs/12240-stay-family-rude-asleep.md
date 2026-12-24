# 12240. A relative who may stay the night, a rude guest and hosts who sleep (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StayFamily.cs`, checks in `StayFamilyChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are
[verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stayfamily` | on | 114920 / 114921 / 114922 | who may stay the night stays when the visit of a relative ends by the hour or by distress |
| `rudeasleep` | on | 114923 / 114924 / 114925 | a host who sleeps is not sent to a guest who misbehaves |

114926-114949 are spare.

## stayfamily

- Cause: "Ask to Stay Over" gives the permission to the visit of one Sim (`SocialCallback.OnStayOver`). When the visit of a relative
  ends, `VisitSituation.MakeGuestHouseholdExitToYard` sends every member of the family on the lot out at `High` priority and asks
  nobody for the permission. It is repeated every 15 minutes while somebody of them is inside.
- When: two members of a family visit and one is asked to stay. From 3:00 to 5:00 (shipped tuning) the visit of the other one is too
  late, or he is in motive distress before that. Both are sent out, the one who was asked to stay too. The same with two of your own
  Sims at a friend's house.
- Fix: for these two reasons (`TooLate`, `GuestInMotiveDistress`) a member with his own `AllowedToStayOver` for this lot is left out,
  also in EA's question whether the family is out.
- After bad manners EA's rule stays: the whole family goes. The same for every other reason.

Where the one who goes is sent. EA keeps one greeting per family (`Household.IsGreetedOnLot`), and it has to last for the one who
stays. An NPC in the yard would walk in again. So an NPC goes home, with EA's `Sim.MakeSimGoHome`, and not into the yard. This is our choice:
EA has no rule for a family that splits. A Sim of the played household goes into the yard, as before. He is still greeted, so he can walk
in again; EA's reminder then sends him out within 15 minutes. On a houseboat EA sends everybody home, and so does this.

The greeting. When a played Sim goes into the yard and nobody of his family is inside, EA takes the greeting from the whole family. The one who
stays may be in the garden or in the pool at that moment, so the greeting is kept while he is on the lot (`Sim.RemoveGreetedLotForSim`,
only during an end by the hour or by distress).

Who counts as staying: a guest whose own visit is not ending. If the one with permission was rude himself or was asked to leave, he goes.
An order to go cancels what the guest is doing, at the same priority as EA's order to go into the yard.

Children:
- A child stays alone where EA allows it: "Ask to Stay Over" is offered from child to child and asks for no parent, and `SlumberParty`
  gives each guest his own permission. So a child with his own permission stays. A child without one is sent away as before.
- A baby or toddler stays only while a teen or older of his family with permission is on the lot, which is EA's own rule in
  `AllowedToStayOver`, or while he is in daycare.
- EA lets nobody go out while a toddler of the family is inside. A toddler who stays no longer holds the others back.
- A baby or toddler who has to go is never left behind: while nobody of the family carries him, nobody is sent home and EA's method runs
  (a relative picks him up and carries him into the yard). Then the family stands in the yard as before this fix.

Pets: a pet stays while a teen or older of its family with permission is on the lot. This is our choice: the permission is per Sim, and a pet
whose owner sleeps there would be sent home alone. Without such a relative a pet with no permission of its own is sent away as before.

With `stayoveralone` (docs/12193, not in this branch: a guest with permission stays when all hosts go out): it swaps
`CheckForArrivingAndLeaving`, this one four other methods. Neither calls the other. When the hosts are out, the guest without permission gets EA's
`GuestLeftAlone`, which sends only himself home. Known gap: on that way EA's greeting rule is unchanged, so a relative who stays and is outside at
that moment can lose the greeting. With `visittoolate` (released, off by default): it works after EA's reminder
and acts only when the whole family is outside, so it does nothing while a relative stays.

## rudeasleep

Are sleeping hosts woken? Settled from the code:

| Host | Priority of "ask to behave" | Priority of what he does | Result |
|---|---|---|---|
| NPC, asleep in a bed | `High` | `UserDirected` (`BedSleep.Run` raises its own) | woken |
| NPC, nap or sleeping bag | `High` | `Autonomous` | woken |
| played, asleep in a bed | `NonCriticalNPCBehavior` | `UserDirected` | sleeps on, the order waits behind the sleep |
| played, nap or sleeping bag on his own | `NonCriticalNPCBehavior` | `Autonomous` | woken |
| played, order of the player | `NonCriticalNPCBehavior` | `UserDirected` | not interrupted |

`InteractionQueue.RemoveLowerPriorityInteractions` cancels what stands before a new entry of higher priority, with
`ExitReason.HigherPriorityNext`, and the sleep loops end on it (`ExitReason.Default` contains it).

- Cause: `GuestBehavingInappropriately.Init` asks only whether a host is on the lot. Each one gets the moodlet "Rude Guest" and the order
  to go to the guest.
- When: your Sim is a guest at a neighbour's in the evening and takes a shower without the right to. All grown hosts get up and walk
  to him, also those asleep.
- Fix: hosts with EA's own mark `Sim.IsSleeping` are taken off the list for that one call. They get no order, no moodlet, and their
  opinion of the guest does not change, because they noticed nothing. Everybody who is awake reacts as before. When all hosts sleep,
  nobody comes; the misbehaviour still counts for EA's limit, and at that limit EA asks the guest to leave.
  The visit then goes on in EA's state `Socializing`, as after a warning; without that it would hang in the state of the warning.
- Left out: a scolding with a text of its own (the customer of a job). It is for one named host and the player has to see the text.
- Left out: hosts who carry out an order of the player. EA's code does not interrupt it, so there is nothing to fix. Two orders in the queue even
  push the new one out.
- No distance and no number of ours.

simler90's core mod has its own `GuestStartingInappropriateAction`. Its body differs from EA's in one test at the top (a shared shower
does not count), and it calls EA's `Init` as before. So `rudeasleep` works with it unchanged. The other swapped methods are EA's there too.

## Siblings

- Other callers of `MakeGuestHouseholdExitToYard`: `Sim.TurnToFaceAndAskToLeave` (an NPC host asks the guest to leave) passes the
  reason on and is covered. `PrivateEyeInteractions` passes `InappropriateBehavior`: the whole family goes, EA's rule.
- `MakeSimExitToYard` from `VenueFlowUtility`, `Bartending` and `TicketMachine` is about closed venues, one Sim at a time. Not changed.
- `HouseParty` and `NpcParty` ask each guest for the permission at the end of the party. Right.
- `HouseParty` sends children home at their hour together with their parents, also a parent with permission. EA's rule for children, left.
- All hosts react: `GuestStartingInappropriateAction` for the trait Inappropriate asks for the same room and a radius. Right.
  `Socializing.Init` only gives the hosts a wish to talk and sends nobody.
- Open, not changed (another method than the one `rudeasleep` swaps): `TimeForGuestToLeave.Init` takes the first host of the list to ask a guest to leave, at `High` priority. An NPC who sleeps is woken for it
  although another host may be awake. Somebody has to do it, so which one is a question of taste.

## Repros

`stayfamily-force` and `rudeasleep-force`, queues `force-stayfamily-1223` and `force-rudeasleep-1223`. Two Sims of a neighbour family are put before the
house of another. Off: `verdict: BROKEN`, on: `verdict: FIXED`, errors 0.
The first run (2026-12-23) stopped before the test: no visit with the chosen host came about. EA makes no visit for a guest in the public hall of
a tower, and only a human can be the host it looks for; the step excluded neither towers nor pets. Now it does, and it takes another grown host of the visit when the
first has left. Which of the two it was is not in the log. "setup: ..." is no verdict. The counter
steps of both repros also read the check of another switch (`mushroomrevive`); they read their own now. Both have a control in each arm: after bad manners both guests are
sent out; a host who is awake is sent to the guest. `rudeasleep-force` sets the sleeping mark on the host, he does not lie in a bed: it proves
who is sent, not the waking itself. The path with your own two Sims (the yard, the greeting), toddlers and pets are not in the repro.

Game run of 2026-12-24: no verdict for `rudeasleep-force`: a guest had left the hosts' lot in the seconds between setup and trigger (why is not known).
The trigger now puts the guests and the host there again and does everything in the same step.
