# 12618. Orders before complaints (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2314b). Source `mods/ts3fixes/src/OrderNoWhine.cs`, checks in `OrderNoWhineChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `ordernowhine` | on | 120992-120994 |

## What happens

`Sim.DoInteraction` calls `IdleManager.DistressIdle` and `PlayNonDistressIdleIfNecessary` before it starts the head of the queue. It skips them only for actions that are `MustRun`, `Prioritized` or pushed as a continuation. An ordinary order of the player is none of these.

`DistressIdle` plays the animation of a strong bad moodlet to its end when its timer has run out: every 45, 60 or 90 sim minutes, by priority. The moodlets with such a priority are the strong needs (very hungry, starving, tired, exhausted, needs the toilet badly, the needs of supernaturals and robots), heartbroken, mourning and negligent, and four very bad moods. It also plays one right after such a moodlet has appeared. The order waits for that time. EA leaves the animation out only when the order itself helps the need.

## The fix

Both callers play through `IdleAnimationTrack.PlayRandomAnimation`, which does something only when an animation is due. When the head of the queue is an order (priority `UserDirected`, not autonomous, not cancelled), the animation is not started. A timed complaint is tried again after 3 sim minutes, so it comes when the orders are done, if the moodlet is still there. A complaint that was only due because the moodlet had just appeared is left to the timer.

A complaint that is already playing when the order is given is not cut short. Autonomous actions are unchanged.

## Result (2026-12-31, run solo-2314b)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error of the fix.

| | Off | On |
|---|---|---|
| The complaint plays before the order | yes, 170 ticks | no |
| Game ticks until the order begins | 180 | 4 |
| Complaint put off | no | yes |

Real: the Sim's own loop, EA's animation and the Go Here order. Simulated: the very hungry moodlet, and the timers of the complaints set to "due" in the moment of the order. Not tested: that the complaint comes later. An earlier run (solo-2314a) used the plain hungry moodlet, which never complains this way, and showed nothing.
