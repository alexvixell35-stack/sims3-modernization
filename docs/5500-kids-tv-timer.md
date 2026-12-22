# 5500. Pregnant Sim's kids-TV timer left open (kidstvtimer, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `kidstvtimer` (tuning `kKidsTvTimer`), default ON (EA bug fix). Source
`mods/ts3fixes/src/KidsTvTimer.cs`, check `Fixes.KidsTvTimerCheck run|result` (`KidsTvTimerChecks.cs`).

## EA's code

- [verified, decompiled `Pregnancy`] `StartWatchingKidsTv` sets `mTvStartTime` to now unless it is already set.
  `StopWatchingKidsTv` adds `kKidMultiplierPerHour` (2) per elapsed hour to `mMultipleBabiesMultiplier` (more while the
  kids-radio timer is also open) and clears the field. Birth clamps the multiplier to `kMaxBabyMultiplier` (30) and
  multiplies it into `kChanceOfTwins` and `kChanceOfTriplets`. `mTvStartTime` is a field of the saved `Pregnancy`.
- [verified, decompiled `TV.WatchTV`] `Run` starts the timer (kids channel, pregnant Sim) before the home-movie in-use
  early return (`StandardExit(); return false;`) and stops it only at the end of `Run`, and only when the TV still shows a
  kids channel. `Cleanup` never stops it.
- [verified] `TV.OnChannelChangeNotifyPregnantSims` stops and starts the timer only for Sims in `mSimsWatchingTv`. A Sim
  joins that list after the state machine is set up, so a channel change in that gap misses her.
- [verified] `InteractionQueue` calls `Cleanup` on every exit: normal end, cancel, reset (`OnReset`), and for queued
  instances that never ran.

So a home movie already in use, a reset or an exception mid-watch, or a channel change before she joins the list leaves
the timer open. Nothing pays it out until a later stop, which then adds the whole gap: an open gap of 14.5 h or more puts
the multiplier at the cap, a 75% twin chance instead of 2.5% and a 3% triplet chance instead of 0.1% (shipped values).

## Fix

Two method-body swaps with original stubs, installed only when the switch is on at load.

1. `TV.WatchTV.Cleanup` (after EA's body; chains with `tvwatchskill`'s swap of the same method): if the Sim is
   pregnant, her timer is open, and no other `WatchTV` of hers is running, the timer is closed.
   - If the timer was started while this watch was her running interaction, EA's own `StopWatchingKidsTv` pays out
     the time since that start. This is the same pay-out as EA's end-of-Run stop, bounded by this watch.
   - Otherwise it is cleared with no pay-out. This covers a timer from before the load (ownership is not saved) and a
     timer started outside any watch.
2. `Pregnancy.StartWatchingKidsTv` on a timer that is already open: no EA path starts an open timer except after such a
   leak, so the stale start is cleared first and the timer restarts now. This also heals timers already open in saves.

The odds never go above what EA's normal accrual gives for the time actually watched. No EA tuning value changes. The fix
applies to all Sims: it is a bug fix, not a teleport, a fake or a save-format change (docs/1024). Unbounded worlds: the
work is per watch, with one dictionary entry per pregnant Sim whose timer started.

Not changed: EA's start before the home-movie check. With the Cleanup close, that start pays out about zero.

Siblings (whole tree, Start/Stop pairs on Pregnancy, skill and career objects with no stop in Cleanup):
- `Stereo` kids radio: broadcaster-driven. The only gap is the destroyed-Sim exit callback, already covered by another
  lead.
- `InfluenceSkillNerd.StartOnlineGaming`: stopped in Cleanup.
- `TV.OnChannelChangeNotifyPregnantSims`: closed by the next channel change or by Run.

## Counters

| Slot | Meaning |
|------|---------|
| 46600 | would: an open timer found at a Cleanup or a start, switch off at runtime |
| 46601 | closed with EA's `StopWatchingKidsTv` (this watch started it) |
| 46602 | stale timer closed at Cleanup with no pay-out |
| 46603 | errors |
| 46604 | stale start dropped at a new start |

## Proof status

Forced repro `kidstvtimer-force`, queue `tools/harness/queues/force-kidstvtimer-1222.json`. The agent step `kidstvtimer_force`
sets up a pregnant NPC (it starts a pregnancy with EA's `Pregnancy.Start` if none exists). It opens her timer twice with
EA's `StartWatchingKidsTv`, then runs EA's `WatchTV.Cleanup` for her, first with the switch off, then on.
- Off arm: the timer stays open and `would` 46600 counts up.
- On arm: the timer is closed, the multiplier is unchanged, and `dropped` 46602 and `start dropped` 46604 count up.
- Errors 46603 must stay at 0.

Repro built, not yet run in game.
