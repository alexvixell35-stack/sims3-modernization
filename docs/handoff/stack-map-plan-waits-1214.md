# Handoff: savestackmap and our plan waits (gaps 3 and 6, design only, 2026-12-14)

Branch `duet/stack-map-hooks`. Nothing here is built. Facts [read in the code] unless marked; docs/1016 §12-13, docs/1019 (on `duet/own-waits-6`).

## Gap 3: a Sim asleep in our plan wait

`RouteBackoffHook` hooks `Route.Plan`, `Replan`, `PlanFromPoint`, `ReplanFromPoint` (RouteBackoff.cs). EA's bodies never yield, but ours do: `AsyncWait` polls ts3native's job with `Simulator.Sleep(0)` (asyncroute, default on; cap 1000 polls, then `StepAside` and the old native wait), and `StepAside` sleeps while another job runs (jobyield, on; cap 10 s, then the old native wait). A save that meets any Sim there, household included, finds our code as the sleeper: `Reason.Asleep`, the stack is written as today and a load without the mod resets the Sim. `docs/data/swap-stack-audit.csv` now says "yes" for the four rows. The usual case: a Sim that replans mid-walk; plans take milliseconds to some hundred ms [guess, no per-plan timing at saves].

| | (A) own-waits way | (B) save waits for running plans | (C) household plans synchronous (our first proposal) |
|---|---|---|---|
| What | `OwnWaitEnter` before each `Sleep(0)` of `AsyncWait` and `StepAside`; exit = the cap exit that exists (stop polling, EA's `Plan` waits natively for the job), way `kHand` | `AsyncWait`'s sleeps register as `kJob`, as `StepAside` already does in docs/1019 §11; the save's frame loop waits until no `kJob` sleeper is left, at most 8 frames or 250 ms | `AsyncEligible` and `StepAside` answer "no" for `HhExempt` Sims: their plans run on the sim thread, as in the unmodded game |
| Who is covered | every Sim, at every save | every Sim whose job ends within the maximum | household and selected Sims only, at all times |
| Result equal to the unmodded game | yes: the plan's answer is the job's, read by EA's `Plan` | yes: nothing changes, the Sim only finishes its plan before the write | yes |
| Cost outside saves | none | none | every household plan on the sim thread again (the stutter asyncroute removed); not measured |
| Cost at a save | the sim thread waits natively for each pending job; no upper bound of ours (a job is one plan, the unmodded game pays the same sync), several Sims add up | at most 250 ms more save time; a longer job leaves that Sim as today (counted `Left`) | none |
| Risk | medium: a native wait inside the save frames; docs/1019 kept jobyield as `kJob` for exactly this reason ("the native wait has no limit") | low: no new behaviour, only a later write; relies on own-waits core (`OwnWaitEnter`, `kJob` list, core gap fix: a plan that starts while the save is pending joins the list) | medium to high: brings sim-thread waits back for the Sims the player watches, cost unknown until an A/B timing run; NPCs stay uncovered |
| After the wait | EA's `Plan` returns, the caller goes on to `DoRoute` and sleeps in EA's walk, under `UfFinishActionHook` / `SflRouteHook`, now mappable (docs/1016 §13.1) | same | same |
| Build cost | about 30 min agent build + selftest cases, on own-waits core | about 20 min agent build (one `kJob` registration in `AsyncWait`, try/finally `OwnWaitOut`) + cases | about 15 min build, plus a timing A/B (one clean night) before it can ship |

**Recommendation: (B), with (A) as the fallback for household Sims at the maximum.** (B) changes nothing outside saves and matches own-waits' existing rule for jobyield. Where the 250 ms run out, household and selected Sims (`IsPlayerSim`) still in a plan wait take (A)'s exit (one native wait, the unmodded game's own sync plan cost, paid once inside the save), NPCs stay `Left` and are counted. (C) is not recommended: it moves work back onto the sim thread for every household plan, while (B) costs nothing outside a save. Order: after own-waits core is merged; one forced repro (a household Sim replanning in a long plan while saving) and the save matrix with `savestackmap` and `ownwaitsave` on, `Left` read on 9426.

Open: whether `Wake` reaches a `Sleep(0)` poller in the same frame while paused [inferred yes, docs/1019 §11]; whether ts3native answers READY within the frame after a job ends [guess]; how long plans run at save time (count `FramesMax` / `WaitMsMax` in the first matrix).

## Gap 6: `BuRouteHook` with woohoosnaphh / pairsnaphh

Both are ON (Rodney 2026-11-29: an explicit household-rule exception, a backup after EA's route failed). After a failed plan, `RouteSnap` (BlockedUse.cs) walks the Sim up to the object's room with `RouteOrig(w.Near)`, a helper calling DoRoute's body on a route of its own, then places it (`WhsArrive` / `PrsArrive`). A save during that walk up is refused ("our helper calls the body"), and must be: mapped, DoRoute's caller would get the walk-up's answer as if the Sim had reached its WooHoo or pair spot, and the placement would be skipped.

Proposal: keep it as it is, and measure. The window is short and rare (a failed WooHoo or pair plan, then a walk to the room); the Sim is reset only at a load without the mod; with the mod the frame resumes (savedstacks). The savestackmap log line already counts "our helper calls the body"; the save matrix reads it per arm. Only if it shows up in household runs: give `RouteSnap` an own-waits exit before the walk up (a save pending: `kFail`, EA's failed route, no walk; the snap is skipped once, the unmodded result). Switching woohoosnaphh / pairsnaphh off is not proposed: it would drop a fix the player asked for to cover a rare save moment. Cost now: 0; the exit, if needed: about 20 min agent build on own-waits core.
