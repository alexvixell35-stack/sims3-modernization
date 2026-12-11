# 903. Overwatch resets (`owreset`) by caller, and the plate clean-up lock lead

2026-12-04. Leads 1, 2 and 4 of the lead queue (docs/901 §8.1): `reset/ts3fixes: owreset: Perform`,
`reset/ts3fixes: owreset: InstantiateAtHome` and `reserved/DestinationPortalLocked: ServingContainer_CleanUp target Plate`.
Sources: the run logs (`phase-*/ts3native.log`, player logs), NRaas source (`NRaasOverwatch/OverwatchSpace/Alarms/StuckCheck.cs`,
`CleanupElevators.cs`, `RecoverMissingSims.cs`, `ResetCheck.cs`; `NRaas/Tasks/ResetSimTask.cs`), decompiled EA
(`ServingContainer_CleanUp`, `Sink.CanRouteToSink`, `GlobalFunctions.GetClosestObject`, `Autonomy`), and four Bridgeport runs
s1300-s1303 (13-16 min each, no active household, NRaas ErrorTrap + Overwatch). Fix: `owidlehome` (ts3fixes `OwIdleHome.cs`,
default off, proven). Slots 5400-5405.

## 1. Lead 1: what the `owreset` numbers are [measured]

- The `owreset:` lines exist only with the test switch `owresettime` (HitchCause.cs, test package with `kHitchCauseHooks`).
  Before this pass they were in 36 logs (35 runs of 2026-11-13..17 and one player log): 862 `Perform` and 790
  `InstantiateAtHome` lines. `InstantiateAtHome` is a step inside the same reset (`ResetSimTask.Perform` re-makes the Sim with
  `FixInvisibleTask.InstantiateAtHome`), so both leads are one bucket.
- The lead queue's "500 / 127 / 4 runs" is a counting error in `tools/harness/lead-queue.ts` `leads()`: it adds the run count of
  every raw key before canonicalising, and the raw key holds the Sim's name, so one run counts once per Sim. Real: 36 logs.
- Not caused by our switches: per run 0.91 with fixes on vs 1.14 at defaults.
- Not a script error and not ~1 s each: p50 67 ms, p90 103 ms, max 608 ms of sim thread with sleeps (59 s in all 36 logs).
  848 of 862 at Overwatch's alarm hour (05:00 in Bridgeport, a Downtown world; 03:00 elsewhere).

## 2. Who resets [measured, s1300-s1302]

| run | arm | nights | resets | caller (s1301: caller stack on the line) |
|---|---|---|---|---|
| s1300 | current defaults (`owelevidle`, `elevatorridertimeout`, `elevatorresetriders` on) | 4 | 25 | `owelevidle` saw 1 elevator entry |
| s1300 | those three off | 4 | 21 | `owelevidle` saw 2 entries |
| s1301 | current defaults | 2 | 20 | 20 of 20 `StuckCheck.ResetTask` (`ResetTask.PerformOrig < Function.Invoke < FunctionTask.Simulate`) |
| s1302 | current defaults | 2 | 22 | Sim state on the line (below) |

- **Every** reset Sim in s1302 was an NPC on its own home lot with no interaction, an empty queue, a standing posture
  (`StandingPosture`, `PetStandingPosture`, `PetSittingOnGroundPosture`), no parent and a safely routable, visible spot.
- The same Sims (Vampire ClanHead, Opera Singer, Carrie Purser, Distinguished Vampire, Boy Clubber) were reset on day 2 and
  again on day 4 **on the same coordinates**: the reset changed nothing.
- docs/655 attributed the Bridgeport 05:00 resets to `CleanupElevators` (inferred from tower addresses, no stack). Measured, that
  path is 0-2 resets a run; the tower addresses are where those NPCs live, not where they ride. `owelevidle` stays as is.

## 3. Cause [verified, NRaas source + decompiled EA]

`StuckCheck.PrivatePerformAction` (the alarm) queues `ResetTask(sim, Invalid, "Stationary")` when a Sim's position did not
change for a sim-day and `ReferenceEquals(lastInteraction, currentInteraction)`; with no interaction both are null, so an idle
Sim matches. EA runs no local autonomy for low-LOD Sims off the active lot (docs/659 §1:
`IsSufficientlyOnScreenForHighLODSimulation`, `ShouldRunLocalAutonomy`), so an NPC at home stands idle for days by design.
`ResetTask.OnPerform` then runs `AttemptToPutInSafeLocation` and, when that fails, `ResetSimTask.Perform(sim, true)`: destroy,
re-make at home (new object id), fade out and in. The "Stationary" notice is debug-only in Overwatch, so the player sees no
notice, only the fade if on screen.

Other `owreset` buckets, small: `CleanupElevators` (real riders, 1 in s1303), `ResetCheck` (NPC stuck in `AgeUpNpcSituation`
two nights), and the 72 historic `home False result False` lines (not reproduced in s1300-s1303).

## 4. Fix: `owidlehome` (tuning `kOwIdleHome`, default off in the PR, ON since the 2026-12-10 import: proven s1302/s1303) [proven]

- `StuckCheck.ResetTask.OnPerform` is already hooked (`OwResetHook`, or `HcOnPerformHook` in the test package;
  OverwatchNotice.cs). Both now ask `OwIdleHomeSkip` first.
- Skip only when the suffix is "Stationary" and the Sim is on its own home lot, has no interaction and an empty queue, stands
  (standing or sitting-on-ground posture, no parent object), is in the world, and its spot is safely routable and not in a
  hidden room (`OwIdleHomeCore.Decide`). Household, selected and unknown-scope Sims (`IsPlayerSim`) keep Overwatch's reset.
  "Unroutable" resets, Sims away from home, in beds, chairs, cars or elevators keep it too.
- Nothing EA does changes; the Sim simply is not destroyed and re-made. Overwatch's code is not copied.
- Switch off: counted only (`owidlehome: <Sim>, idle at home ...: switch off, Overwatch resets it`).
- Counters [5400] skipped, [5401] would skip, [5402] exempt left, [5403] Stationary left (not idle at home), [5404] errors.
  Agent read-back `owidlehome_*`. Self-check `node tools/selftest/owidlehome/run.ts`. Repro `owidlehome-natural`.

Proof (Bridgeport, same package and session length): off (s1302) 20 StuckCheck resets of idle-at-home NPCs in two nights;
on (s1303) 19 "Stationary reset skipped", 0 StuckCheck resets, 1 reset left (`CleanupElevators`, an NPC with `GoHome` queued),
0 ts3fixes exceptions, 0 hitch frames in either. Saves ~50-85 ms of sim thread per skipped Sim (~1 s a Bridgeport night) and
one destroy / re-make (new object id, fade) each. Works with: `owelevidle` (other caller), `owresethidden` (runs after the skip
check; nothing to move when skipped), `overwatchstucknotice` (no notice for a skipped Stationary task, as before).

Also in this pass (test package only): the `owreset: Perform` line now ends with `from <callers>, <Sim state>`.

## 5. Lead 4: `DestinationPortalLocked: ServingContainer_CleanUp target Plate` [measured + decompiled]

- 1,160 route-fail lines in 232 logs, all household (`active`) Sims, all on screen. 1,017 (88%) are `Plan async`: the
  reachability probe, not a walk. `ServingContainer_CleanUp.DoCleanUp` calls `GetBestObjectToWashDishes`, which asks
  `GlobalFunctions.GetClosestObject<Sink|Dishwasher|FutureFoodSynthesizer>` with the test `CheckInUseAndRoutable`;
  that runs `Sink.CanRouteToSink` = a full `PlanToSlot` for **every** candidate on the lot (first in the Sim's room, then all
  rooms) before comparing distances. A sink behind a locked door fails its plan and is skipped; the Sim takes another sink or
  dishwasher, or, with none, plays the route-failure reaction and puts the plate down (EA).
- The failing goals are bathroom pedestal sinks (the same goals fail for BrushTeeth, SpongeBath, CleanSink), behind the doors
  named in `first locked portal ... rooms a>b`. Whether a lock is EA's privacy lock or the player's cannot be read from the log;
  either way the lock is respected and no fix may bypass it.
- 41 lines (3 routes, 12-15 replans each) are `Replan sync`: a Sim carrying a plate to a sink whose bathroom locked on the way.
- No retry loop on the plate and nothing to fix behaviourally: verdict **by design**. Cost: the failed probes took 70 s in all
  232 logs (~0.3 s a run); the succeeding probes are not logged.
- Shared infra checked: `autonomyfailcooldown` never records household Sims or failures after a locked door (by design);
  `reachcache` / `reachcachehh` would answer rooms behind locked portals without a plan, but are held off (docs/688).
- Candidate, not built: a closest-first `GetBestObjectToWashDishes` (test candidates in distance order, stop when the next base
  distance cannot win) removes the plans that cannot change the pick. Needs a lot with several sinks to measure.
- Log gap: `routecause:` prints "privacy in target room" for the plate's room, not the goal's (RouteCauseLog.cs `RclDetail`).
