# 935: Idle gaps: where the household stands between actions, and three default-off cuts

2026-12-04, branch `post/idlegap-1204`. Goal (user): "the household acts fast". Find the time a household Sim stands with no
running action, split it by cause, and cut the dead waits without changing what the Sim picks or how it animates. A player's
direct order is never redirected.

Proof status: **built from code + earlier log evidence (docs/686 §23, §38), not yet run in game.** The in-game A/B (run
s1610, below) was queued but not waited for (user: "build now, test later"). Native code is not touched.

## 1. What already exists (checked first)

| Cause | Existing fix | State on upstream/main |
|---|---|---|
| 10/20-tick idle-loop sleep before a new entry is seen | `queuewake` (docs/686 §23) | ON |
| "queue empty -> autonomous pick" (manager queue, EA's 5 sim-min delay after a player's action) | `nextplan`, `nextplanhh` (docs/686 §38): EA's pass on the Sim's own task at the queue-empty moment | ON; s664 8-Sim house: pick gap p50 6.4 -> 0.8 sim-min, p90 25.6 -> 12.8 |
| partner busy with an autonomous action (paired social, bed story) | `partnerpull` (docs/686 §21) | ON, `partnerpullhh` off (#785 household exemption) |
| social stand-and-wait for an unreachable spot | `standwaitsocial` (§30) | ON |
| line at a twin object; toilet / shower planning | `lineswitch` (§25), `facilityplan` (§36) | lineswitch off, facilityplan ON |
| queued -> first step split (wake, posture, plan) | `actdelay` probe (docs/684) | test builds only |

Not covered before this doc: (a) a census of dead time per Sim-hour by cause (actdelay and nextplan measure single
gaps, not the share of the day); (b) the hand-off delay of every EA `SimQueue` line; (c) the nextplan pass that finds nothing.

## 2. The census: `idlegaplog` (IdleGap.cs, IdleGapCore.cs; counters 6020-6024; default off, changes nothing)

Every 0.2 sim-minutes (alarm) each Sim of the active household is put in one bucket:

| bucket | meaning (read from EA state) |
|---|---|
| busy / walk | a head runs (walk = `Sim.IsRouting`) |
| empty-autooff / -manager / -ready / -delay | empty queue: autonomy off; in `AutonomyManager`'s queue; EA adds it at its next loop; in EA's delay (split "active window" vs "EA delay" by nextplan's own rule) |
| head-start | an entry, none active yet (wake, child put-down) |
| posture | `InteractionQueue.TransitionInteraction` runs |
| wait-social / wait-line / wait-other | inside the running action, a wait loop that calls `Sim.LoopIdle` (306 EA call sites; caller read from the stack in our existing `LoopIdleHook`, no new swap): `Socializing` callers, `SimQueue.WaitForTurn`, anything else |
| wait-partner | the running action's linked half is not running on the partner (StartSync's `Sleep(0)` poll, no LoopIdle) |

Report (`IdleGapCheck("result")`): dead sim-seconds per Sim-hour per bucket, actions started per Sim-hour (distinct active
heads), active Sim and the others apart, top wait-loop callers, top dead heads, dead spells >= 60 sim-min ("stuck", one
`idlegap: stuck` log line each). A wait-loop mark is live while the next sample comes within 1.5x the gap between the
Sim's last two LoopIdle calls (min 8 ticks) [inferred bound]. Self-test `tools/selftest/idlegap` (28 checks).

## 3. `linewake` / `linewakehh` (LineWake.cs; step in LineSwitch.cs's existing `SimQueue.WaitForExitReasonOnSim` hook; counters 6030-6035; default off)

[verified, decompiled `SimQueue.WaitForTurn`, `Sim.WaitForExitReason`, `InteractionInstance.Cleanup` / `RemoveFromLine`]
A waiter loops `LoopIdle(); WaitForExitReasonOnSim(sim, kCheckPeriodInMinutes = 1 sim-min)`, then reads its place; place 0 is
its turn. The wait ends early only on an exit reason. The user of the object leaves the line in its interaction's
`Cleanup`, after its exit animation, so the next Sim stands up to 1 sim-minute (0.5 on average, uniform) more at every
hand-off. That hits toilets, sinks, showers, baths, dressers, computers, bookshelves and the other 37 EA `SimQueue` users.
In an 8-Sim, one-bath house (docs/686 §38.5) every bathroom hand-off pays it.

Fix: EA's own wait runs in 2-tick slices. After each slice the Sim's place is read (`mQueue`, reflection, at most the line
length). When the place moved up, or the Sim left the line or was evicted, the wait returns false, as EA's does at the end
of the minute, so EA's loop reads the new place at once (route up, or its turn). Exit reasons end it as before. The minute is
never longer. Same order, same object, same animations. The hand-off just comes sooner. NPCs with `linewake`, household and
selected Sims with `linewakehh`. With `idlegaplog` on and the switches off, the slices run in compare mode (no early end)
and count the ticks the fix would save (`LineWakeCheck("result")`). `HauntedHouse` overrides the method and keeps EA's wait.

## 4. Siblings of the line hand-off (rule `tools/static/idlegap-siblings.semgrep.yml`)

Shape: a wait loop whose only sleep is a fixed exit-reason poll, so the loop's own condition is read again only when the
period ends. Run over the decompiled gameplay code (Systems, Objects, Store) and `mods/`: 43 hits, 0 in `mods/`. Most are
activity loops (stirring, computer, career, rabbit-hole time), where the poll is the activity's tick, not a wait. The
hand-off shaped ones (another Sim must leave or start something), as **leads, not fixed here** (each needs its own hook
and a repro):

| EA site | waits for | poll |
|---|---|---|
| `SimQueue.WaitForTurn` | the Sim before it in line | 1 min (fixed here: linewake) |
| `Fireplace.WaitToPutOut` | users of the fire to leave | 2 min |
| `PicnicBasket` (blanket pack-up), `FirePit` | Sims using the blanket / fire pit to leave | `kWaitForExitReasonDefaultTime` |
| `HotTubBase` seat swap | the moved Sim's old seat to free | 1 min |
| `MurphyBed` | Sims in the footprint to move off (shoo) | `kSimMinutesBeforeShooingAgain` |
| `Seesaw`, `DeliverInteraction.Run`, `InteriorDesigner` | the target to take its linked action | 1 / 1 / 5 min |
| `GenericPrivacySituation` | shoo targets to leave (see `privacyshoo`, docs/686 §51) | `kWaitBetweenShooAttempts` |

## 5. `repickhh` (NextPlan.cs, `NextPlanCore.RepickNow`; counters 6040-6041; default off)

[verified, decompiled `Sim.DoInteraction`, `AutonomyManager.Add`; measured docs/686 §38.4: 226-339 of 1030-1310 nextplan
passes per arm found nothing] When nextplan's single pass finds nothing for a household Sim whose last action was the
player's (EA's delay class), EA's loop leaves it standing for the rest of `AutonomyDelayNormal` (5 sim-min) before it even
joins `AutonomyManager`'s queue. This is the p90 tail of the household pick gap (12.8 sim-min with nextplan on). With
`repickhh` the Sim joins the manager's queue at once (`AutonomyManager.Add`, what EA does when the delay ends): EA's own
search, EA's one-a-frame throttle, no extra pass of ours, no retry loop. It never applies in the active Sim's window (the
active Sim, a talk with it, a player's cancel, mounted: nextplan's `keepWindow`), never to NPCs, never when the Sim is already
queued. Off = compare mode (`would`, in `NextPlanCheck("result")`). Self-test: nextplan selftest +2 cases (51/51).

## 6. Not built, and why

- The active Sim's EA delay (5 sim-min after a player's action): it is the player's window to give the next order. Kept.
- Posture transitions between queued actions (stand up, sit down): animations. Cutting them changes how the Sim animates.
- Social partner waits beyond `partnerpull`: the partner's own action is the cause. `partnerpullhh` stays the household's
  opt-in (#785).
- Route-plan time before the first step: actdelay `plan-job` p50 18-44 ms (docs/686 §38.1). Small.

## 7. Run plan (queued: s1610, not waited for)

`s1610-run.sh` (clone of s1590, `DRIVE=s1610-drive.sh`): Sunset Valley new game, the 8-Sim household of s664
(`s664-household.json`, funds 32000) made at idle start and switched to, ultra speed, census reset after 90 s, results every
4 real minutes for 12. Arms: `ig` = `idlegaplog`; `fx` = `idlegaplog linewake linewakehh repickhh`. Package
`ts3fixes.idlegap-1204c`. Read: `s1610-<arm>-ig-12.txt` (dead s/sim-h by bucket, started/sim-h, stuck spells),
`-np-12.txt` (nextplan + repick counters), `-lw-12.txt` (linewake counters), `-health.json`, script errors in the phase dir.
Pass: fewer dead s/sim-h in wait-line and empty-delay, same or more started/sim-h, no new stuck spells, 0 errors of ours.
One run per arm is noise for needs. A second ABAB pair before any default-on proposal.
