# 9401. Butler, babysitter, maid, deliveries and the services list (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ServiceWork.cs`, checks in `ServiceWorkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `svcbirthdayjob` | on | 81030 / 81031 / 81032 | a worker whose birthday is near finishes his job first; the butler has his birthday in the house |
| `sitterbutler` | on | 81033 / 81034 / 81035 | no babysitter comes by herself while the butler or Bonehilda looks after the children |
| `servicereorder` | on | 81036 / 81037 / 81038 | a maid or paper cancelled by mistake can be ordered again at once |
| `deliveryretry` | on | 81039 / 81040 / 81041 | a worker who never got to the house is sent once more on the same day |
| `servicesenter` | on | 81042 / 81043 / 81044 | Enter in the services list respects the greyed-out button |
| `mailreachnote` | on | 81045 / 81046 / 81047 | the note that the mailbox cannot be reached is shown to the player |
| `maidchecklazy` | on | 81048 / 81049 / 81050 | the maid is not checked against the whole house while she is cleaning something |

81051-81059 are spare.

## svcbirthdayjob

- Cause: a worker is taken out of service one day before he grows older, so that he does not do so on the way to work; nobody asks whether he is at work at that moment.
- When: Ages go up shortly after midnight, so it hits whoever works then: always the butler who lives in, once per life stage, and at times a babysitter, burglar, officer, firefighter or a hired bartender. He fades out on the spot, without a word, pay or replacement.
- Fix: when the birthday is the only reason, the worker finishes the job first; he is paid and leaves as always, and is taken out of service at the next turn, so he grows older afterwards. Who is still at work a day after the birthday is handled as before. The butler lives in, so his birthday comes while he works: he has it in the house, with EA's own action for guests, at EA's own hour, and stays, because adults may be butlers. A butler who would become an elder may not stay (EA's data): once he is awake he is paid for the days since the last pay day, EA's message is shown, he frees his bed and walks out, and a new butler is ordered. All other reasons to leave the service (married, moved in, dead) work at once as before.

## sitterbutler

- Cause: four places call a babysitter by themselves and count only the members of the family; the part of EA's code that watches over babies also counts the butler and Bonehilda.
- When: Children at home, the parents out, the butler there: loading or switching to the family, a death, or an adoption brings a babysitter as well, who is paid.
- Fix: at these four places EA's own count is asked first: a butler who is there or ordered, or Bonehilda on the lot. Then no babysitter is called, and the note about her in edit town is left out. The player can call one at any time, by phone or in the question the game asks when the last grown-up leaves.

## servicereorder

- Cause: the services list shows a service as ordered while a worker is still on the lot, also after it was cancelled.
- When: Cancel the maid or the paper while she is there and choose it again: the game says "cancelled" once more and nothing changes until she has left.
- Fix: a service that comes by itself every day is shown as ordered only when it is. Ordering it again while a worker is there opens the request with EA's own call for more than one worker, because the normal one is ignored until he has left.

## deliveryretry

- Cause: the day counts as done from the moment the worker is sent, and a single call is closed then, whether he arrives or not.
- When: The drive fails (four tries, the pizza only one), or the mail and the paper find no way: no maid, mail or paper until tomorrow, and the pizza or the repairman never comes at all.
- Fix: when a maid, mail carrier, paper carrier, pizza courier or repairman gives up before the work began, the day (or the call) is opened again, once per service and lot a day. EA's own hours and tests decide whether somebody still comes. All of them are paid at the end, so nothing is charged twice. Nothing happens when another worker of the same service is on the lot. EA drops the state of a job before it tells the service, so the fix reads at the start of `Situation.Exit` whether the worker was still on his way.
- Repair (1 Jan 2027, proven in game, run solo-1774s): the note "sent a second time today" outlived the world. In the same save loaded again, or an earlier one, the second try of that day was refused. The notes go now when a world ends.

## servicesenter

- Cause: Enter closes the list as "OK" without a look at the button, which is grey when the family cannot pay, something is missing, or the service is on its way.
- When: Enter orders a butler or pizza the family cannot pay for, a DJ without a turntable, or cancels a call.
- Fix: Enter does nothing while the button is off. Escape and the mouse work as before.

## mailreachnote

- Cause: the text is shown only when the mail carrier is one of the player's own Sims, which never happens.
- When: The mailbox is blocked: the player is never told. The mail still arrives.
- Fix: when the carrier's walk to the mailbox on the lot of the played family failed, EA's own text is shown as a note.
- Repair (1 Jan 2027, proven in game, run solo-1774s): the note also came when somebody was just using the mailbox or the carrier was called away, as EA answers all of these the same way. Now the walk must have failed, without any other reason, and nobody else may be using the mailbox. When the slot is blocked EA walks a carrier who is not near up to 5 m, and the start of that second walk takes the exit reason `RouteFailed` away. So the fix reads it just before that walk (hook on `Sim.RouteToObjectRadius`, only for a mailbox and this order) and once more at the end.

## maidchecklazy

- Cause: every two minutes the game searches the whole house for dirt, puddles, burnt tiles and unmade beds, and only then looks whether the maid is cleaning, which alone gives the same answer.
- When: All day while a maid is in the house; the search grows with the number of objects.
- Fix: the test for her current action comes first. Its answer, and the counter it resets, are the same as those of the search. With Bonehilda on the lot EA's order stays, because she scares the maid away.

## Overlap

- `babysitpets` (#1286) swaps `Lot.CheckIfLotNeedsBabysitter` too, and `emergencyfirst` (docs/9400) swaps `Service.MakeServiceRequest`; the hooks stack in either order.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `AgeUp.Execute` and `GrimReaperSituation.ScheduleSocialWorkerOrSitterIfNecessary`; `svcbirthdayjob` and `sitterbutler` run around whichever body is installed.

## Looked at and left alone

- `RepairmanSituation.CheckIfEverythingRepaired` searches first as well (lead C1, sibling): asking for his action first would change the answer slightly, and `repairdone` (#1282) works on the same method. Left to that branch.
- The service for off-duty visitors walks over every community lot before it knows that a worker is free (lead C2): not worth a swap. It picks from the workers of all services, so somebody is free nearly always, and the walk happens once in a round (about 8 sim-minutes).
- To check in a run: whether the butler wears his uniform again after his birthday in the house. EA makes a missing uniform by itself at the next turn, but he may keep his own clothes until he changes.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
`deliveryretry-force` also runs these checks on the on arm: `DeliveryretryCheck quit` and, for `mailreachnote`, which has no repro of its own,
`MailreachnoteCheck reasons` (the exit reasons one by one; no carrier walks) and `MailreachnoteCheck blocked`, `blockedgo`, `blockedread`, `blockedend` (with our `blockeduse` off for that part: it puts the carrier on the blocked slot, and then no delivery fails)
(a real delivery by a Sim of our own: a copy of the family's fridge stands on the mailbox's slot, the ground at 5 m is free; one note must come. The answer says whether the carrier came close on his first walk or needed the second one: in run solo-1774r it was one walk, so the second walk has not been seen in the game yet).
