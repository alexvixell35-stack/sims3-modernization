# 2502. Welcome Wagon stuck in Prepare (wagonprepare, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `wagonprepare` (tuning `kWagonPrepare`), ON by default because it restores EA's intended behavior. Source
`mods/ts3fixes/src/WagonPrepare.cs`, check `Fixes.WagonPrepareCheck run|result` (`WagonPrepareChecks.cs`).

## Bug

- [verified, decompiled `WelcomeWagonSituation.Prepare`] `Prepare.Init` picks 2-3 neighbours (Sims of non-active,
  non-player households within `kMaximumNeighborRadius`). For each one it sets
  `Autonomy.AllowedToRunMetaAutonomy = false` and forces `WelcomeWagonVisitLot` with two callbacks: `OnSimRoutedToLot`
  (sets `Wait`) and `OnRouteFailure`.
- `OnRouteFailure` is empty and `Prepare` arms no alarm. The flag is set back only in the root's `CleanUp`, on `Exit()`.
- [verified, decompiled `InteractionQueue`, `WelcomeWagonVisitLot.Run`] the failure callback runs when the visit fails its
  test, when it is cancelled (a job, an emergency, a reset), or when `Run` ends off the lot (`Run` returns
  `Actor.LotCurrent == Target`).
- Effect: when every wagoner's visit fails, the situation stays in `Prepare` for good, also in the save. The neighbours
  never run meta-autonomy again, so they never go to community lots on their own, until the next move-in replaces the
  situation (`Create` exits the old one). [inferred, leads-logs-1221] The shared test save holds such a `Prepare`: 618 runs
  have an etderef `Door <- WelcomeWagonSituation+Prepare.mFrontDoor`.

## Fix

A poll (one `NeverPersisted` global alarm, every 5 sim-minutes) is armed at world load, only when the switch is on. For each
`WelcomeWagonSituation` whose child is `Prepare`:

1. Pending wagoners are those with a `WelcomeWagonVisitLot` queued or running, or already on the lot. When none is
   pending, every visit failed: EA's root `Exit()` runs. Its `CleanUp` sets `AllowedToRunMetaAutonomy` back on every
   wagoner.
2. When `Prepare` has lasted EA's own `kMaximumWaitTime` (the Welcome Wagon's give-up time, shipped 3 h, read at use), the visits
   still pending are cancelled with EA's `RemoveAllInteractionsFromThisSituation()`, and the root exits the same way.
   `Wait.OnWaitTimeOver` gives up after the same time.

- Saves already stuck: the first poll after load sees the `Prepare`. Usually no visit is pending in it, so it exits within
  5 min. If one is pending, it exits by the timeout, which counts from load.
- Why a poll and not a hook: EA's empty `OnRouteFailure` cannot be swapped. The game inlines an empty body at its call
  sites, so `Patch` refuses it (docs/293). A poll also covers saves.
- Before `Exit()`, wagoners that were deleted are dropped from `Wagon`, because EA's `CleanUp` touches each one's
  `Autonomy`.
- Only Welcome Wagon neighbours are touched. They are NPCs by EA's own pick (never the active or a player household). No
  EA tuning value changes, and no player order is touched.
- Not changed (sibling, left as a lead): each later arrival calls `OnSimRoutedToLot` again, which sets a new `Wait` and
  restarts its 3 h timer.
- Cost: one walk over `Situation.sAllSituations` every 5 sim-minutes. Unbounded worlds: proportional to live situations.

## Counters

| Slot | Meaning |
|------|---------|
| 13200 | exited: every visit failed |
| 13201 | exited: Prepare timed out (kMaximumWaitTime) |
| 13202 | Prepare situations found at the first poll after a world load (stuck in the save) |
| 13203 | polls |
| 13204 | errors |
| 14030 | would: every visit failed, runtime switch off (once per situation) |
| 14031 | would: Prepare timed out, runtime switch off (once per situation) |

## Proof status

Forced repro `wagonprepare-force`, queue `tools/harness/queues/force-wagonprepare-1221.json`. The agent step
`wagonprepare_force` starts EA's Welcome Wagon on the home lot, fires its Prepare state, cancels every visit with EA's own
call and runs one poll, off then on. Off must show `would` 14030, Prepare kept and meta-autonomy off; on `fixed` 13200, the
situation gone and the flag back; errors 13204 at 0. The timeout and saved cases count in normal play. Built from code,
not yet run in game.
