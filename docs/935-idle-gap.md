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
hand-off shaped ones (another Sim must leave or start something); seven of them are built in §4.1 with one shared helper:

| EA site | waits for | poll |
|---|---|---|
| `SimQueue.WaitForTurn` | the Sim before it in line | 1 min (fixed here: linewake) |
| `Fireplace.WaitToPutOut` | users of the fire to leave | 2 min |
| `PicnicBasket` (blanket pack-up), `FirePit` | Sims using the blanket / fire pit to leave | `kWaitForExitReasonDefaultTime` |
| `HotTubBase` seat swap | the moved Sim's old seat to free | 1 min |
| `MurphyBed` | Sims in the footprint to move off (shoo) | `kSimMinutesBeforeShooingAgain` |
| `Seesaw`, `DeliverInteraction.Run`, `InteriorDesigner` | the target to take its linked action | 1 / 1 / 5 min |
| `GenericPrivacySituation` | shoo targets to leave (see `privacyshoo`, docs/686 §51) | `kWaitBetweenShooAttempts` |

### 4.1 `handoffwake` / `handoffwakehh` (HandoffWake.cs, HandoffWakeCore.cs; counters 6042-6054; default off; built, not yet run in game)

The hand-off leads above share one helper. The hook is on `Sim.WaitForExitReason`, and it is installed only when the
package has `kHandoffWake`, `kHandoffWakeHh` or `kIdleGapLog` True, so the default build carries no extra frame. It acts
only when the Sim's running interaction is one of the sites, the asked period is that site's poll, and the site's exit
condition is false when the wait begins. EA's own wait then runs in 2-tick slices. The first slice after which the condition
holds returns false (no exit reason), as EA's wait does at the end of the period, so EA's loop reads its condition at once.
Edge-triggered (`HandoffWakeCore.Step`): a condition already true at the start never ends a wait, so a wrong site entry
cannot spin a loop. Exit reasons, timeouts, shoo retries, the period cap and the order of Sims are EA's. Each condition is
EA's loop condition, or the part of it that implies the loop ends, read with EA's own members:

| id | site (interaction) | poll | ends when |
|---|---|---|---|
| 0 | `Fireplace+PutOutFireInteraction`, `FirePit+PutOutFire` (`WaitToPutOut`) | 2 min | `ActorsUsingMe.Count == 0` |
| 1 | `PicnicBasket+CleanUp` | `kWaitForExitReasonDefaultTime` | no one on the blanket (`GetReferrersUsersAndContainedActors(Actor)`) |
| 2 | `FirePit+PutAway` | `kWaitForExitReasonDefaultTime` | no one at the fire pit (same call) |
| 3 | `HotTubBase+GetOut` (seat swap) | 1 min | every pending `ChangeSeat` on this tub has a free `OldSeat` |
| 4 | `MurphyBed+PullDown` (shoo) | `kSimMinutesBeforeShooingAgain` (3) | footprint `bedMurphyDouble_ftp_pathingToggleShape` holds no Sim but the actor |
| 5 | `Seesaw+Join` | 1 min | `Participant1` is gone or runs a `Teeter` |
| 6 | `DeliverInteraction` (and subclasses) | 1 min | the loop's break condition: the recipient is on the delivery lot, greeted or reachable, not swimming |

Not built: the privacy shoo (`privacyshoo`, docs/686 §51, already ends that wait), and the interior designer's evaluation
wait (the instance it waits on lives only in its base class's frame, so no exact condition can be read: lead). NPCs use
`handoffwake`; household and selected Sims use `handoffwakehh`. With `idlegaplog` on and both switches off, compare mode
counts the would-be early ends (`HandoffWakeCheck("result")`). Self-test: `tools/selftest/idlegap` (+8 checks, incl. 100,000
random polls: early ends never outnumber real false-to-true changes). A test package needs `--on kHandoffWakeHh` (or
`kIdleGapLog`) so the hook goes in at load.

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

## 8. First in-game A/B: s1610 (2026-12-04, Deck, Sunset Valley new game, 8-Sim s664 household in "Shotgun Style - 2br, 1ba", ultra speed, 12 real min after a 90 s settle, one run per arm) [measured]

Arm `ig` = `idlegaplog`; arm `fx` = `idlegaplog linewake linewakehh repickhh` (package idlegap-1204c, no handoffwake).
About 560 Sim-hours per arm. Values are sim-seconds per Sim-hour.

| | ig | fx |
|---|---|---|
| dead time, all household Sims | 614 (17.1 %) | 658 (18.3 %) |
| actions started per Sim-hour | 2.47 | 2.66 |
| posture transitions | 246 | 229 |
| empty, in AutonomyManager's queue | 97 | 165 |
| empty, EA delay / about to join the manager | 55 / 66 | 46 / 52 |
| wait-social (mostly `ReceiveSocialInteraction`, the B side) | 56 | 54 |
| wait-line | 17 | 13 |
| linewake | would 9 (mean 15.4 ticks) | 14 hand-offs sooner, mean 17.4 ticks (0.46 sim-min) |
| repickhh | would 109 | 75 joined the manager early |
| stuck spells >= 60 sim-min | 5 | 6 |
| errors of ours / script error files / exception lines | 0 / 0 / 18 | 0 / 0 / 18 |

- The census works. About 17 % of household time is dead. The biggest causes are posture transitions (PickUpChild,
  EnterSleeping, Sit, Stand, PutDownChild: animations), the wait in AutonomyManager's queue, the B side of socials, and the
  EA delay.
- linewake does what it says, but line waits are only ~2-3 % of the dead time in this house.
- repickhh moves Sims from "EA delay" (383 -> 301 sim-min) into "in the manager's queue" (908 -> 1541 sim-min). The manager's
  one-search-a-frame queue, shared with every NPC, is now the largest single wait. Next lead: a household Sim's manager
  search should not wait behind NPCs (order only, EA's search). Not built.
- Dead time overall is within noise (one run per arm); actions per Sim-hour rose 8 %. The stuck spells are the toddler (Nora)
  idling in the manager queue in both arms, and one Bunch Sim in the ig arm: EA behaviour, not ours.
- Proof status: linewake / linewakehh, repickhh: ran in game once, 0 errors, small effect, not proven. handoffwake: not yet
  run in game.
