# 9202. The clients of stylists and architects (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/JobClients.cs`, checks in `JobClientsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stylistoffer` | on | 79120 / 79121 / 79122 | a makeover offer is announced once its client is free, and goes at the end of the shift |
| `stylistnoparent` | on | 79123 / 79124 / 79125 | a noted makeover without a client no longer ends all stylist jobs |
| `stylistsolicit` | on | 79126 / 79127 / 79128 | a stylist can ask only those for a job for whom the game can make one |
| `makeoveragain` | on | 79129 / 79130 / 79131 | the client of an accepted makeover comes again the next day |
| `clienthold` | on | 79132 / 79133 / 79134 | the client of a makeover is asked to wait again within a minute, not five |
| `renotraits` | on | 79135 / 79136 / 79137 | the traits you learned about the second client are in the renovation panel |
| `renodark` | on | 79138 / 79139 / 79140 | the client says so when new rooms without a lamp cost points |
| `renoreview` | on | 79141 / 79142 / 79143 | a client who is called away still gives the review of the renovation |
| `selfemployedwish` | on | 79144 / 79145 / 79146 | the wish and memory of self-employment come only when the Sim really took it up |

79147-79179 are spare.

## stylistoffer

- Cause: the tag of a makeover also asks whether the client could come this very minute; EA stores the result of the shift start and end only when this answer changes.
- When: The client is at school, in a towel, pregnant or a werewolf tonight when the shift begins: no message, not then and not later; hours after, a map tag is there without a word. At the end of the shift such an offer is not taken off, and comes back in the evening.
- Fix: an offer whose client was not free is looked at every 15 minutes and announced the first time the client can come. At the end of the shift it goes like all others.

## stylistnoparent

- Cause: an event of a small child notes a job for a parent, also when there is none, and the next look at the list reads this parent.
- When: A family with a baby but no parent in the family tree moves in: from then on no stylist gets an offer any more. The list is saved. Architects had the same fault (renonoclient, docs/8803).
- Fix: entries without a client are dropped before EA reads the list, also from old saves.

## stylistsolicit

- Cause: the stylist has a test of his own that leaves out what the base class and the architect ask: does the client have a home that is not the home of the stylist? The step that makes the job after the client has agreed asks it, and gives up in silence.
- When: Tourists, homeless townies and housemates say "yes, I would like a makeover", the message comes, and no job.
- Fix: the missing tests are added to the stylist's own, so the option is not there for these Sims.

## makeoveragain

- Cause: the client is called to the place once, when the job is set up; after the end of the shift the client goes home, and a job that is set up is never set up again.
- When: The makeover was not finished before 18:00. The next day the stylist waits at the salon for a client who never comes, and the job does not run out as long as the stylist waits.
- Fix: on the way to a makeover that is set up, but whose meeting is over, the client is called again with EA's own code, if she is still a valid client.
- Test: read in EA's code, not forced in game. The set-up of the forced repro failed in four runs: the job had no kind of destination, and in two of them the stylist hired for the test had no Sim in the game any more when EA asked about the client (why is not known; in r41-big01, 2026-12-24, everything was one command). In r41-big01 the off arm did show the bug with prepared values (the meeting is over, EA's trip runs, the client is not called: `verdict: BROKEN`); the on arm never got as far as the fix. In EA's code: the waiting client leaves when the job's map tag goes off, only `SetupTasks` makes the meeting, and `GoToOccupationJobLocation.Run` returns before `SetupTasks` when the job is set up.

## clienthold

- Cause: whether the client still waits is looked at every five minutes, and between two actions of the stylist the client is free.
- When: After a chat the client wanders off; leaving the lot ends the job with "something came up".
- Fix: the same look once a minute while the meeting lasts.

## renotraits

- Cause: for the second client the list asks what the client knows about the architect.
- When: The architect talks to both clients and learns what they like. The panel shows it for the first one only, although both count for the review.
- Fix: EA's own rule for the first client is used for the second one, too.

## renodark

- Cause: each additional room without a lamp costs 100 points, and only bare walls and floors have a line in the report.
- When: A new room without a lamp turns a good renovation into a "terrible job", and the client gives no reason.
- Fix: one line before the last words of the client. The score stays. The line is English, because the game has no text for it.

## renoreview

- Cause: the report and the pay come only when nothing has interrupted the client, although the score is made before the walk through the house.
- When: The client has to go to work, or gets hungry, in the middle of the walk: no review, no pay, no word. The job stays open and its 36 hours go on.
- Fix: when the client was interrupted, but the player did not cancel and the architect is still there, EA's report and pay follow. Otherwise a message says that the renovation must be turned in again (English, for the same reason).
- Whose cancel it was (corrected 2026-12-23): the first version took the exit reason `UserCanceled` for the player's cancel, but EA's own `CancelAllInteractions` (lightning, a meteor, an answered phone) leaves the same reason. Now `PlayerClick.cs` notes which orders were clicked away in the queue on screen, and the fix asks for the visit, the architect's order to go along, and what the architect does now. In doubt it was the player: also when free will is switched off for the architect, because EA then ends his order to go along (it is one of EA's own) with the same reason.

## selfemployedwish

- Cause: the event is sent when the first question is answered, before the second one ("leave the old job?").
- When: A Sim with a job registers as self-employed and then keeps the old job: the wish is fulfilled and the memory is written.
- Fix: EA's own steps, with the event after the career is taken.

## Overlap

- The overwritten odds of makeover reactions are fixed by `stylistweights` (docs/8802), the missing architect jobs by `renojobs` and architect notes without a client by `renonoclient` (docs/8803). Nothing of that is built again here.
- docs/9200 swaps `Job.FinishDayAtWork` and `GoToOccupationJobLocation.Run`, too; the hooks stack in any order. With `jobshiftend` the client of a makeover in progress stays after 18:00, so `makeoveragain` is needed only when the stylist left.
- #1572, #1586 and #1593 touch other methods of a renovation.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- A new job ends a pension without a question: EA's rule, kept (see docs/9200).
- The stylist's list of noted jobs is walked for each event in town. Small, and noted earlier.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. There is no forced repro for `makeoveragain`, `clienthold`, `renodark`,
`renoreview` and `selfemployedwish`: their agent steps say so. For `renoreview` nothing but the pure rules and the hooks is checked.
