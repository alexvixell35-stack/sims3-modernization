# 12307: the end of a university term: cheating in the last exam, scholarship after the term, a failed way to the moving van (uniend)

**Status:** built 2026-12-23 from code, NOT RUN in game. Three switches, all default ON: `examcheatfreeze`, `termdonefee`, `dropoutfail`.
Source `mods/ts3fixes/src/UniEnd.cs` (checks `UniEndChecks.cs`), agent steps `mods/ts3agent/src/plugin/Handlers/ForceUniEndHandlers.cs` and
`ForceUniEndVanHandlers.cs`. Counters 116603-116629 (block `fixes-116603`): would / fixed / errors for each switch, in that order:
116603-116605 examcheatfreeze, 116606-116608 termdonefee, 116609-116611 dropoutfail, 116612-116629 spare; 116630-116632 are `classtoolate` on #1735 (block `fixes-116630`)
(that one is on PR #1735's branch, docs/8500). No tuning value changes. The hooks always go in from `Fixes.Apply()`, the switch is read per call.
All code claims are [verified, decompiled].

## examcheatfreeze

- Plain: on the day of the exams the grade stands still once the last exam is over. A Sim who was caught cheating in the last exam and thrown out
  went on losing grade for the rest of the day. Now the grade stands still for this Sim too; with another exam still to come it changes as before.
- Hook: `AcademicCareer.RemoveJob(Job, bool)`.

## termdonefee

- Plain: a Sim with a scholarship who left university after the term was already counted had to pay the money back, as if the term had been
  broken off. Now it costs nothing then; leaving in a running term still costs the money, as EA wants it.
- Hook: `AcademicDegreeManager.DropOut(Sim)`.

## dropoutfail

- Plain: a Sim who drops out walks to a moving van. When the way fails, EA gives up and the Sim stays in the university town for good, shown as
  leaving. Now the departure is tried again from where the Sim stands, and if that fails too the Sim is taken home without the walk. It waits for
  orders of the player and for a death in the household.
- Hook: `TravelUtil.SitInMovingVanToTriggerTravelHome.Run`. EA's own `HandleEarlySingleDeparture` and `TriggerTravelToHomeWorld` are called by delegate.
- One departure for each Sim: a second order for the same Sims (player, end of term) joins it and counts as a try. Before, two orders could run
  and the second took the whole family home after the Sim had left.
- Only real tries count. An order that left the queue before it ran is repeated. Failed once: EA's order from where the Sim stands; twice: the
  same order with no ways; three times: give up, the marks and the portrait come back.
- It waits while a van order is queued for one of the Sims, while anybody in the household is dying, and while one of them has an order from the
  player (the van order has a higher priority and would cancel the player's). A dying Sim at the moment the order runs: it ends without effect
  and does not count.
- The mark "leaving" goes when a Sim has left, also after a reset in the middle. At every world load a mark on a Sim who is at home, or who studies
  in a running term, is taken back (EA never does; he would have been sent away 10 minutes into his next term). A mark in the university world
  without a career starts the look.
- Saving is off during the order that leaves, as in EA's order. `fixed` = the Sims have LEFT (before: order queued). `would` = the failure seen with the switch off.
- Own numbers (EA gives none): one look every 10 Sim minutes, at most 72 looks = 12 Sim hours after the failure, waiting included; then the Sim
  stays and can be sent home again. The list of departures is cleared at every world load.

## Limits (said openly)

- An EA order that is thrown out of the queue before its first run is noticed only at the next world load.
- A Sim who leaves another building keeps EA's way (classtoolate in docs/8500 has the same limit).
- examcheatfreeze, termdonefee: read against EA's code, no further fault found.

## Overlap with open PRs (looked up 2026-12-23 by method name over the branches of the open PRs; the search was tested first on our own branch)

- No open PR hooks `AcademicCareer.RemoveJob`, `AcademicDegreeManager.DropOut` or `TravelUtil.SitInMovingVanToTriggerTravelHome.Run`.
- #1829 (`triphome1222`, `dropoutclean`) and #1831 (`tripquest1222`, same file) hook `HandleEarlySingleDeparture` and `Cleanup` of the same van order.
  Different methods, no clash when installed. Our retry calls `HandleEarlySingleDeparture` by delegate, so with both merged it goes through their
  hook too; that mix is not tested.
- #1215 (`studentleave`) hooks `AcademicCareer.RemoveStudent`, the leave of a Sim from the career, a neighbour of `DropOut`, not the same method.
- `AcademicCourse.OnJobTimeout` (classtoolate, docs/8500): #1765 (`Job.OnJobTimeout`), #1756 (`Job.OnJobTimeout`), #1822 and #1152 (`Gig.OnJobTimeout`)
  hook other classes' methods of the same name. The method of the university course is hooked only by #1735.
- simler90's core mod (`docs/data/mod-method-diff.csv`) changes none of the four methods (`RemoveJob`, `DropOut`, `SitInMovingVanToTriggerTravelHome.Run`, `AcademicCourse.OnJobTimeout`).

## Test

- Forced repros, ON by default, off then on with a runtime switch, queue `force-<switch>-1223`. Good: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.
  `setup:` or `not reached:` or `not finished` = no verdict.
  - `examcheatfreeze-force` (about 9 min, estimate) and `termdonefee-force` (about 9 min): a new Sunset Valley game, University Life. The term is EA's own
    enrolment, but made in the home world. Forced: the hour of the exam, the day of the exams, the course's days and the kind of aid are set for
    the call and put back after it; the household's money is put back. A test Sim of our own joins the family and leaves afterwards. Controls: another exam
    still to come, a day without exams; for termdonefee leaving in a running term, which must still cost the money.
  - `dropoutfail-force` (about 25 min, estimate; ALONE and LAST, rewind off): a real trip to the university town. Two test Sims join the family and enrol.
    One drops out while the other's term runs, so only she leaves and the game stays in town. Forced: EA's order to walk to the moving van is made by
    hand with a meeting point outside the world, so the way must fail. The game is saved as `Repro-h1223-dropoutfail` first and the trip starts only
    when that file is the current one (a trip writes into the current file); the scratch save is deleted at the end and after a failed step.
    The off arm is first: after the on arm she is gone. `dialog_expect` takes at most 900 s, so it is set again before the trip, on arrival and before each arm.
- Not tried (say so in any result): that EA's order comes back as failed for a meeting point outside the world; that a single early departure
  works for a test Sim of ours; that both Sims arrive with bodies; that a save-as makes the scratch save the current file (`load_file`, the same open point as
  `departguard-trip`); `uni_move_in` inside a repro.
- Not covered by the repros: the last resort without the walk, the wait for a player's order or a death, taking nobody home twice, the load case
  (a mark taken back at a world load).
- A second case, a consignment or relic of an early leaver (`earlyconsign`, `earlyrelic`, PR #1191) needs both branches in one build and a
  new agent step; NOT built.
- Test tool changed: `tools/harness/repro.ts` (`delete_scratch` now also works in "cleanup", same lines as `fix/departguard1223`).
