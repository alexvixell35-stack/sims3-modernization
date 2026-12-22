# 2109. A teen's snub never ends (snubend, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `snubend` (tuning `kSnubEnd`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/SnubEnd.cs`, check `Fixes.SnubEndCheck run|result` (`SnubEndChecks.cs`).

**Gameplay change, as EA intended:** a snub now ends at EA's NPC timeout, at Stop Snub or a successful apology, at EA's
`kSnubDurationHours`, and when the snubber ages up. Before, the snubbed Sim stayed snubbed for good.

## What EA's code does

[verified, decompiled `Sims3.Gameplay.ChildAndTeenUpdates.SnubManager`, `Sim.OnStartup`]

A snub is four things: the target's id in `mListOfSnubTargets`, the `IsSnubbing` topic, `Relationship.mSnubStartTime[own slot]`
and the broadcaster that gives the Being Ignored buff. `IsSnubbing`, `InterruptSocial` (every friendly social toward the
snubber becomes "Snub Response") and the autonomy multiplier read only the list.

- `OnSnubTimeout` (the NPC "Snub - Timeout" alarm) calls only `StopSnubBroadcaster`. The list, the topic and the start
  time stay.
- `StopSnubbing` returns at `mSnubEffectBroadcaster == null` before `mListOfSnubTargets.Remove`. After the timeout,
  Stop Snub and the apology (`SocialCallback.OnSnubApologize`) cannot end the snub. It also removes one entry only.
- `EnterSnubBuffCallback` zeroes the start time after `kSnubDurationHours`, but on a local copy (`DateAndTime` is a struct).
  The expiry is never stored.
- `OnSimAgeTransition`, snubber branch: zeroes the start times and stops the broadcaster. The list and topic stay.
- `Sim.OnStartup` (teens) rebuilds the list from every relationship where either slot of `mSnubStartTime` is set. The
  snubbed Sim gets the snubber in its own list, expired snubs come back, and an entry already in a saved list is added
  again (so one `Remove` no longer empties it).

In play: a random NPC snub of the player's teen (`OnDailyAlarm`, `kChanceOfSnub` every `kSnubAlarmFrequencyInHours`)
becomes permanent after the timeout, and Apologize does nothing.

## Fix

Four method-body swaps on `SnubManager`, installed only when the switch is on at load, plus a pass over started Sims.

| Path | With the switch on |
|------|--------------------|
| `OnSnubTimeout` | before EA's body, each listed target is ended through EA's `StopSnubbing` |
| `StopSnubbing` | after EA's body, a target still listed is removed; an empty list drops the list, broadcaster and topic as EA's last-target branch does; returns true |
| `EnterSnubBuffCallback` | after EA's body, a snub past `kSnubDurationHours` is ended through `StopSnubbing` (from a one-shot task, not inside the broadcaster's callback) |
| `OnSimAgeTransition` | after EA's snubber branch, the list and topic are dropped |
| Sim started (world load pass and `kSimInstantiated`) | list entries that are not a running snub of the Sim's own (own start time unset or past `kSnubDurationHours`, or doubled) are ended the same way |

- No EA tuning value changes. `kSnubDurationHours` is read at use.
- Scope: all Sims, household included. This is EA's own state cleanup: no teleport, fake or save change. A player's own
  snub also ends after `kSnubDurationHours` (EA's tuning comment: "Number of hours a sim will be snubbed for"); the player
  can snub again at once.
- No player order is blocked or redirected.
- An NPC snub rebuilt by `Sim.OnStartup` has no timeout alarm. It ends at the next broadcaster contact after
  `kSnubDurationHours`, or at the next start of that Sim.
- Unbounded worlds: per-call work on one Sim's list; the load pass touches only Sims that have a `SnubManager`.

## Overlap

- `snublistener` (docs/582 B4 §7) removes the leaked age-up listener at `Sim.Destroy`. It does not touch the list. The
  two stand alone.
- simler90's core mod is reported to change `OnSimAgeTransition`'s body (docs/582). This fix swaps that method too: with
  both installed, whichever swaps last wins for that one path. The other three paths are not affected.

## Counters

| Slot | Meaning |
|------|---------|
| 28400 | timeouts that ended their snubs |
| 28401 | targets EA's `StopSnubbing` had left listed, removed |
| 28402 | snubs ended at `kSnubDurationHours` |
| 28403 | lists dropped at the snubber's age-up |
| 28404 | Sims whose list was put right after they started |
| 28405 | would: any of the above seen with the runtime switch off (EA's state kept) |
| 28406 | errors |

## Proof status

Forced repro `snubend-force`, queue `tools/harness/queues/force-snubend-1222.json`. The agent step `snubend_force` runs
EA's `StartSnubbing` for an NPC, then EA's `OnSnubTimeout`, `IsSnubbing`, `StopSnubbing`, `IsSnubbing`, off then on.
Off must show `verdict: BROKEN` and `would` 28405 counting up; on `verdict: FIXED` and `fixed` 28400; errors 28406 at 0.
The repro covers the timeout and `StopSnubbing` paths. The expiry, age-up and start paths are judged by their counters
in normal play. Built from code, not yet run in game.
