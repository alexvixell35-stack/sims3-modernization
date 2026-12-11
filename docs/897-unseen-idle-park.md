# 897: idle NPCs nobody can see wait 30-60 sim-minutes before their next autonomy decision (`unseenparkidle`)

2026-12-11, branch `fix/unseenpark-1211`. Default off, NPCs only, **built from code, not yet run in game**. A rule
change the player approved on 2026-12-11: an NPC nobody can see, on a lot nobody can see, has its autonomy parked until
it is seen or for 30-60 sim-minutes, with coarse motive and moodlet decay alongside. Household, selected and
unknown-scope Sims are never included.

## 1. Evidence, and what the older switch already showed

- The per-tick throttles gained about zero because the cost is per decision (docs/243 §2, docs/245): an unseen low-LOD
  Sim costs a meta-autonomy search (0.85-1.8 ms, docs/222 §6.1) plus the motive refresh EA runs before it (~6.4 ms/s in
  total, docs/245). Searches run at 9-14 a second (docs/222 §6.1), about 73% end with no pick (docs/222 §6.2).
- `unseenpark` (docs/243 §9, on upstream/main, off) is the older gate at the same site: it holds a Sim while the gap
  since its **last search** is under 30 sim-minutes. Measured 2026-11-18 (docs/243 §10, ABBA, 10 min a job): -2.6 /
  +1.0 / -2.1 ms/s on BP / IP / SV, all inside the noise. Its own counters say why [measured,
  `docs/data/results/2026-11-17-queue-mono-park-timing-1117.md`, ip-upark-abba-on-1]: with the gate on, 3,363 unseen
  low-LOD searches still ran in 10 minutes (5.6/s) next to 1,396 exempt ones, and the gate was asked 243,139 times
  (405/s), each with a reflection read of `Autonomy.mLastTime` (a boxed float) and one `UfWhy`.
- So a min-gap of 30 from the last search binds only for Sims that search again and again with no pick. A Sim that
  picks something is free again the moment the pick ends. **The 10-12 ms/s of `eff-rank-1211` row 1 is an upper bound
  [inferred]; the measured gain of the older gate was about zero.** This build changes the rule in the direction the
  player approved and measures it; it is not known to be a gain.

## 2. The rule

A park starts when an idle unseen low-LOD NPC asks for a search, whatever it did before, and lasts 30-60 sim-minutes
from that moment (`kUnseenParkIdleMinMinutes`, `kUnseenParkIdleMaxMinutes`; the length is fixed per Sim and park by a
hash of the Sim id and the start minute, no game RNG; capped at 60). The request that ends a park is always let
through. One park is one search that did not run when EA would have run it.

| | `unseenpark` (older) | `unseenparkidle` (this) |
|---|---|---|
| clock | gap since the Sim's last search (`mLastTime`, reflection) | minutes since the Sim went idle and asked (own record) |
| Sim that picked a 40-minute activity | asks and searches at once | waits 30-60 more |
| seen while held | passes in a stagger slot, up to 16 ticks | passes on its next request, within 2 ticks |
| pushed interaction | runs at once | runs at once; the request after it goes through |
| motive / moodlet guard | none | not parked under the motive floor or with a negative moodlet |
| installed | always | only when the tuning is True at load |

### Where

`AutonomyManager.Add(Autonomy)`: the idle path's request for a search, two call sites in `Sim.DoInteraction`, each
followed by the Sim's own `Simulator.Sleep(kSimLoopSleepTicksWhenNotInQueue)` (2 ticks) [verified, decompiled; docs/243
§9.1]. No new swap: `UnseenParkHook.AddHook` (UnseenThrottle.cs, already on that method) asks `UpiGate` first, behind
`sUpiArmed`, which `ApplyUnseenParkIdle` (called from `ApplyTuned`) sets only when `kUnseenParkIdle` is True at load.
The switch is read again on every request, so an A/B arm can turn it off; that ends every park. While it is on the
older `unseenpark` logic is not asked.

### Unseen

On every request: `UfWhy(sim) == 0` (not household, lot not the camera's lot (`UfLotSeen`), not on screen, not within
reach of the viewers (`FarFromViewers`), not held, not talking to a seen Sim), and `Autonomy.IsRunningLocalAutonomy`
false (EA's own low-LOD verdict, refreshed by `DoInteraction` just before). When a park starts also `TownieUnseen`
(standing, on foot, not riding, out of tombs and hidden rooms).

### Wake

| Event | How it is noticed | Delay |
|---|---|---|
| the Sim is seen (on screen, near viewers, talking to a seen Sim) | `UfWhy != 0` on the next request | <= 2 ticks |
| its lot is seen | `UfWhy == 4` (`UfLotSeen`) on the next request | <= 2 ticks |
| it turns high-LOD | `IsRunningLocalAutonomy` | <= 2 ticks |
| an interaction is pushed (situation, social, service, role, player order, alarm) | `DoInteraction` serves the queue before the idle path, so the interaction runs with no gate at all; the first request after it finds the record stale (no request for over 40 ticks) and goes through | none |
| it joins a situation, gets a role or a service, starts a conversation | the exemption test runs on every request | <= 2 ticks |
| 30-60 sim-minutes passed | the record's end minute | - |
| switch turned off, world quit, table full | all records dropped | - |

No stagger: `AutonomyManager.Simulate` runs one search per iteration and yields between them [verified], so Sims woken
together by a camera jump are served one per tick by EA's own queue.

## 3. Exemptions

Never parked, never held (let through on any doubt):

- household, selected and unknown-scope Sims: `IsPlayerSim` first, then every `UfWhy` code up to "household" (not live,
  gone, household) and a failed check (-1). A record found on such a Sim is dropped and counted in 6998 (must stay 0);
- high-LOD Sims (the visible path: no test, no counter);
- Sims with a `Service`, an active role (EA skips its own idle delay for both) or any assigned role;
- Sims in **any** situation (`SituationComponent.Situations.Count > 0`: parties, visits, dates, groups, weddings,
  service jobs, daycare), or with no situation component;
- Sims in a conversation;
- babies and toddlers, pets and other non-humans, ghosts and dead Sims, bots, pregnant Sims;
- Sims of a special household (service NPCs, tourists, the pet pool, aliens, mermaids, descendants, servobots,
  previous travellers) or with no household;
- Sims not standing on foot, or in a tomb or hidden room;
- Sims with a failure motive (hunger, energy, bladder, hygiene, vampire thirst, alien brain power, mermaid hydration)
  under -50, or with any negative moodlet.

Not exempt because nothing in them waits for autonomy [verified, decompiled]: work and school (alarm pushes,
`Career.RegularWorkDayGoToWorkHandle`, docs/243 §9.2); births (alarm plus queue pushes); NPC age-ups
(`AgingState.AgeTransitionWithoutCakeCallback` is an alarm and calls `AgeTransitionWithoutCake(..., false)` directly);
ghosts returning to the grave (`InteractionQueue.Add` at MaxDeath priority; ghosts are exempt anyway). Death by old age
runs through the same aging alarms [inferred, not traced to the end].

## 4. Motives and moodlets

- EA updates a low-LOD Sim only in `RunAutonomy`'s refresh, right before a search: `Autonomy.Update` with the whole gap
  since the last one, and `Motive.Update` takes the `AutoSatisfyMotive` time-of-day curve for a low-LOD Sim [verified].
  `SimUpdate` calls `Autonomy.Update` only on the high-LOD path. So this **is** EA's coarse step: one update for the
  whole gap, at wake, with EA's own code and rates. Nothing new was built for it and nothing is written by us.
- While a Sim is parked no update runs at all, so no motive decays, no moodlet times out and nothing can fail or kill.
  The search that ends the park applies the gap in one step (moodlets, mood, skills, careers and relationships take the
  gap as a parameter). EA's own gap already averages 68-135 sim-minutes (docs/243 §9.2); a park adds at most 60.
- A Sim seen inside its park is high-LOD at its next update. EA then decays for real when the gap is under one sim-hour
  and takes the curve above it (`kMaxUpdateHoursBeforeAutoSatisfy`). That one real step of under 60 minutes is why a
  Sim with a failure motive under -50 is not parked: no EA base decay rate crosses 50 points in an hour [inferred from
  the tuning ranges, not measured per trait and age]. A Sim with a negative moodlet is not parked either, which covers
  every timed moodlet that ends in a failure or a death (starving, freezing, heatstroke, the mummy's curse).
- High-LOD unseen Sims are 1.7-3.5% of the updates (docs/245) and keep `unseenmotives` (docs/144); not touched here.

## 5. Where the result differs from EA

- Unseen NPCs do fewer things: after each activity they stand idle 30-60 sim-minutes (EA: 5) before choosing the next.
  They stay longer on community lots, go home later, and start visits to other lots later. Arrivals on a seen lot may
  drop; `unseen_park_arrivals` (823, counted on both arms) is the number.
- Their motives after a park are the auto-satisfy curve's value for the time of day, as after any EA low-LOD refresh.
- A Sim that comes into view wakes on its next request; its first decision is EA's own.
- Careers, school, births, aging, services, roles and situations are not changed.

## 6. Pre-mortem

| What could go wrong | Guard | How the run shows it |
|---|---|---|
| a household Sim is held | `IsPlayerSim` and the scope test come before everything; selftest mutants | 6998 > 0 |
| a Sim is never released | every park ends at its end minute; a stale record lets the request through; an error lets it through; a slow asker passes every second request (selftest) | 6990 + 6991-6994 far under 6988; sim_health stuck counts |
| a guest, a service Sim or a role Sim idles | exempt on every request, also inside a park | stuck services in sim_health, script errors, 6994 |
| a pushed interaction is delayed | not gated at all (queue before idle path) | - |
| a wake burst after a camera jump | EA's queue serves one search per iteration | hitch_watch p99 / max on arm vs off |
| a Sim fails a motive right after being seen | motive floor and moodlet test at park start | `unseen_motive_critical` (154) with `unseenmotives`; sim_health |
| the gate costs more than it saves | one dictionary lookup, one `IsPlayerSim`, one `UfWhy` and six field reads a request; no reflection, no allocation while holding | hitch_watch avg ms a tick, 6989 x cost |
| fewer visitors the player can notice | none (the approved trade) | 823 on vs off |
| the stuck watchdog's idle rule resets a parked Sim | it needs a day in one spot; a park is at most 60 minutes | watchdog counters in `patches` |
| NRaas Overwatch StuckCheck | about a sim day (docs/243 §9.3) | - |
| saved game | nothing is saved; after a load no Sim is parked | - |

## 7. Static review

- Yield: `UpiGate`, `UpiExempt`, `UpiPlain`, `UpiNeedsOk`, `SafeUfWhy`, `TownieUnseen` and `IsPlayerSim` only read; the
  selftest refuses `Simulator.Sleep`, `Update(`, queue and state writes in UnseenParkIdle.cs by source text. `Add` and
  the hook stay off saved stacks as before (swap-stack-audit row of `UnseenParkHook.AddHook` unchanged).
- Fail open: `ResetException` passes; any other exception is counted (6999) and the request goes through.
- Switch off at load: `sUpiArmed` false, one static bool read per `Add`. Switch off at runtime: the table is cleared and
  the older logic decides.
- State: one record per parked Sim (start, end, last request tick) keyed by SimDescriptionId, at most 1,024, cleared on
  world quit. Not saved.
- Loop check: no loop in the gate but the motive list (7) and the Sim's moodlets, both at park start only.
- Siblings: the only other request for a search is `AutonomyManager.AddWhileInteracting`, which has no callers
  (docs/243 §9.1); reactions use their own queue and are not touched.

## 8. Counters 6988-6999

6988 parks started (searches not run at EA's time), 6989 requests held, woken: 6990 timed, 6991 Sim seen, 6992 lot
seen, 6993 busy (a pushed interaction ran), 6994 high-LOD or newly exempt; not parked: 6995 exempt, 6996 needs; 6997
sim-minutes held, 6998 household Sims found parked (must stay 0), 6999 errors or table restarts (must stay 0).

**Decisions saved** is the difference between the arms of the unseen low-LOD searches, which `unseenprobe` counts on
both arms without changing anything: `unseen_refresh_gap_*` (780-784, their sum = searches), `unseen_refresh_run` and
`unseen_refresh_us` (778, 779). 6988 says how many searches were put off; it cannot say how many never happened.

## 9. Proof status and jobs

- Offline: `node tools/selftest/unseenparkidle/run.ts`: 78 checks, 40 hand mutants of the rules, 20 of the wiring, 4
  of the tuning XML, all killed.
- Not run in game. Held Isla Paradiso A/B (38-minute natural soak, one package built `--on kUnseenParkIdle`, arms by
  earlyfix, `unseenprobe` on in both): `unseenpark1211off`, `unseenpark1211on`. Read: unseen searches (780-784) on vs
  off, `unseen_refresh_us`, hitch_watch avg / p99 / max ms a tick and ticks a second, hitches >= 300 ms, script
  errors, sim_health stuck counts, arrivals (823), 6998 = 6999 = 0.
- Stop rule: leave it off unless the on arm runs at least 30% fewer unseen searches with hitches and stuck counts not
  worse and arrivals not under 70% of off. The ms/s table (arm-ms.ts) needs the profile harness, which the spool soak
  does not run: a follow-up if the counters pass.
- `fix-repro-check`: EXEMPT (acts only out of view).
