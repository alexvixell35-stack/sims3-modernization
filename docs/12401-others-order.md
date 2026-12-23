# 12401. An order that breaks off what another Sim is doing (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OthersOrder.cs`, checks in `OthersOrderChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `telescopequeued` | on | 111010 / 111011 / 111012 | somebody else's cancelled order no longer stops the search or the star gazing of the Sim at the telescope |
| `photoboothstay` | on | 111013 / 111014 / 111015 | a cancelled WooHoo order no longer sends the Sims in the photo booth away |
| `dominoqueued` | on | 111016 / 111017 / 111018 | the order of a Sim who is not in the domino game no longer ends the game |
| `portaluselist` | on | 111019 / 111020 / 111021 | a traveller takes only himself off the use list of the portal he arrives at |
| `pethouseline` | on | 111022 / 111023 / 111024 | pet WooHoo takes only its own two pets out of the line at the pet house |
| `queuedwork` | on | 111025 / 111026 / 111027 | the same rule for the bowling lane upgrade, putting out a fire pit and the miner |

111028-111029 are spare.

## telescopequeued

- Cause: the Cleanup of both telescope orders removes all three alarms of the telescope and its footprint, also when the order never got to it. The search hangs on one alarm that is set again only after a find.
- When: One Sim searches the galaxy, a second one is sent there, finds it taken or is called off. The first looks on for hours and finds nothing; a star gazer gets no thought balloons and no meteor.
- Fix: when an order never began and another Sim is at work at the same telescope, only the base class cleans up. Both kinds of telescope order count.

## photoboothstay

- Cause: `Cleanup` calls `RemoveSims` when `WooHooer` is null. `Run` sets it first of all, so null means only that this order never ran, not that the booth has to be emptied.
- When: A couple is in the booth. The queued WooHoo of somebody else is cancelled, and the couple must leave.
- Fix: EA's own body runs with `WooHooer` filled in for the moment, so it leaves out `RemoveSims` and nothing else. The order still gives up its place in the line.

## dominoqueued

- Cause: `Cleanup` empties all four seats and ends the game whoever the order belongs to. A Sim who is not seated in time is taken off the list of players and the others begin; his order is still there and fails when he arrives.
- When: Four Sims are called to dominoes and one comes late. The three others start, and when he gets there their game ends. The same when his order is cancelled.
- Fix: an order that never began, of a Sim who is neither on the list of expected players nor in a seat, only gets the cleanup of the base class while others play. Whoever is on the list or in the game ends it as before.

## portaluselist

- Cause: `CatchABeam.Cleanup` calls `ClearUseList` on the arrival portal. After a trip that is broken off the footprint of that portal stays on as well.
- When: Two Sims use the same portal. When the first has walked away, the second counts as gone and a third can start in the middle of him.
- Fix: the traveller is taken off the list and the others stay. After a broken-off trip the footprint of the arrival portal is switched off, unless somebody else is on his way there.

## pethouseline

- Cause: `WoohooPetHouse.Cleanup` calls `SimLine.DoReset`, which empties the whole line, also for an order that never ran.
- When: A pet waits at the pet house while two others are in it. When they are done, or a queued order for it is cancelled, the waiting one loses its place and gives up.
- Fix: the others get their places back, in their order. An order that never ran holds no place, so then the whole line stays.

## queuedwork

- Cause: the Cleanups of `BowlingLane.UpgradeCosmicBowling`, `FirePit.PutOutFire` and `Miner.Drill` clear the mark "being upgraded" or "being put out", or stop the noise of the drill, also for an order that never got to work.
- When: Two Sims are sent to do the same job and one is called off. The lane or fire then counts as free while the other still works at it, and the miner drills without disturbing anybody.
- Fix: the rule of `telescopequeued`. The lane and the fire pit are marked before the Sim walks there, so at those two a Sim who is still walking counts as at work.

## Overlap

- #1724 (`queuedcleanup1222`) has the same rule for fifteen other classes; no class is in both.
- #1748 (`photoboothother`) hooks the same `PhotoBooth.WooHoo.Cleanup` and guards the lock of the door. Both call the body that was there before, so they stack in any order.
- `portalbeamgone` (docs/982, in main) hooks the same `AncientPortal.CatchABeam.Cleanup` for the list of Sims on their way. It works on the other portal and stacks.
- `simbroadcastreset` (docs/12400) hooks `InteractionQueue.OnReset`. Nothing here hooks the queue, and the Cleanups run before that hook's own work, so the two do not meet.
- docs/data/mod-method-diff.csv lists no change of simler90's core mod in these Cleanups.

## Looked at and left alone

- `GraffitiSurface.Start` and `Continue`: `graffitiqueue` on `fix/snfollowups` covers both already.
- `SpellBook.ReviewSpells` is a Store object and belongs to the Store branch.
- `AncientPortal.CatchABeam.Run`: when a booby trap sends the traveller to another portal, the footprint of the first one is never switched off. Seen in the code, not fixed here.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
