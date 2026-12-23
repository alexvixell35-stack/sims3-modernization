# 12249. Repairs of our own released fixes: paparazzi, "no way there" memories, the Grim Reaper (2026-12-23)

Decompiled and built, NOT RUN in game. No new switch, no new counter, no tuning value changed. Repros at the end.

## 1. `paparazzicooldown` (docs/648, ON): the player's own celebrity gets EA's paparazzi back

- Before: after a follow, the same paparazzo did not follow the same celebrity again for two sim-hours (our own number). That
  also held for celebrities of the active household, against the file header and the switch text.
- What was lost: each follow that starts in sight gives the celebrity points and In The Limelight
  (`RolePaparazzi.FollowCelebrity.Run`). A refused follow gave neither, and nobody could tell that a mod was the reason.
- **Changed decision:** docs/1024 widened all throttles to every Sim on purpose, this one included. It is taken back for this one
  switch, because here the throttle takes a reward away and not only a repeated route plan. The other throttles stay as docs/1024
  set them.
- Now: `PpcExempt` is true for a celebrity of the active household (or a selected Sim). Counter 4096 counts these follows.
- A follow whose first route failed also started the two hours, for every celebrity, although EA gave nothing for it. Now only a
  follow that began counts: EA draws `mLoopTime` when the paparazzo has reached the celebrity. A follow that began and lost its way
  later still counts, as before.
- simler90's core: `FollowCelebrity.Run` is not among the methods it changes (docs/data/mod-method-diff.csv lists only
  `RolePaparazzi.EndRole`).

## 2. How long a "no way there" is remembered

| Memory | Kept for | Build/buy | Door locked or unlocked | World quit |
|---|---|---|---|---|
| `reachmemodish`, `windowreachmemo`, `reachmemofire`, `reachmemopuddle` | 30 sim-min | was right | was right | repaired |
| `backoff` (unseen townies, any route) | 30 sim-min | repaired | repaired for the destination's lot | repaired |
| `poolfailmemo` | 1 sim-hour | repaired | repaired | repaired |
| `objfailmemo` | 1 sim-hour | repaired | repaired | repaired |

- The question was whether `reachmemodish` goes on answering "no way" after the blocking object was moved. In build/buy: no.
  `LotManager.ExitBuildBuyMode` calls `Lot.RefreshObjectCaches` for the lot, whatever was moved, and that raises the version the
  memory compares. A door lock raises it too (`CommonDoor.OnPortalRestrictionChanged`).
- **Still open:** a loose object that is picked up, or removed by the game, in live mode raises no version. Such an answer can
  stay for up to 30 sim-minutes (an hour for the last two). Whether a loose object can close a way completely was not tested.
- `backoff`, `poolfailmemo` and `objfailmemo` ran out by time only. Repair (`RouteMemoForget.cs`): entering build/buy or leaving the
  world clears all of them; the pool and object memories also compare the version of the target's lot, and `backoff` has the
  version of the destination's lot in its key. A locked door on the lot where the Sim starts is not seen by `backoff`.
- Looked at and right: `spawnfix` (a new world has a new singleton; a change of the Sim or the search type runs EA's full round),
  `simdescindex` (OFF; checks every answer against the list and is emptied at load and quit).
- Not changed, all OFF: `iafailmemo` (120 real seconds), `carpetfailmemo` (10 sim-min), `reachcache` (compares the version).

## 3. `insideoutsidespam` (OFF): a warning in its text

EA's repeated inside/outside event also tells a new cold (Germy) or allergy moodlet that the Sim is indoors. With the switch on, a
Sim who falls ill inside keeps it for the full, longer time until he has gone out and come in again. The switch text says so now.

## 4. `servicefadewalk` (docs/783, ON) and workers who are meant to vanish

- Before: a service worker about to fade in view walks to the road first. The Grim Reaper fades in place (`LeaveLot.Run`) before
  `CleanUp` runs. Nothing in our test looks at that, so an invisible Reaper could walk for up to 30 sim-minutes instead of
  being removed.
- Now: `GrimReaperSituation`, `TimeTravelerSituation` and `FakeMetaAutonomySituation` keep EA's `CleanUp`. These are the three
  whose normal way out ends in that fade; the last one goes to a lot or resort tower to disappear there.
- EA has no way to read an object's opacity, so a general "is already faded" test is not possible.
- A Reaper who has not faded (`FadeDeathIn`, after a death in water) gets EA's own fade from `CleanUp`.
- The test for a worker already out of the world (#1047) is in main; nothing here depends on that PR.

## Repros

| Repro | Good result |
|---|---|
| `paparazziown-check` | own celebrity False, other celebrity True, after a failed route False, FIXED |
| `routememo-check` | `door` and `build`: four lines each, all FIXED |
| `servicefadewalk-reaper` | the Reaper's object is gone within two sim-minutes, walked +0, FIXED. Do not save afterwards |

There is no switch for a repair, so there is no "off" half. `routememo-check` shows the released behaviour in its first line (the
memories alone still refuse); the other two print BROKEN only when run on the old code's behaviour.
The two minutes and the test ids are our own numbers.
