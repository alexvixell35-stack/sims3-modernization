# 12548. A parent who decides on his own to go for a stroll never goes (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StrollAlone.cs`, checks in `StrollAloneChecks.cs`.
Code claims are [verified, decompiled] (`Stroller.GoOnStroll`, `Stroller.GoOnStrollSocial`, `Stroller.GetValidFollowers`, `InteractionUtil.TryGetSelectedObject`). Mutation run: skipped (small fix).

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `strollalone` | on | would 120532, fixed 120533, errors 120534 | on his own a Sim takes a child of the household along for the stroll |

## Cause

- EA lets a Sim choose "Go On Stroll" with the stroller on his own: the tuning allows it, and the order advertises fun and social.
- `GoOnStroll.RunFromInventory` takes the child from the player's selection window. Autonomy has no window and fills nothing in, so the order ends at once and nothing follows. The Sim has spent his decision on nothing.

How often a Sim chooses the stroll on his own is not measured.

## Fix

- On his own and with nothing picked, he takes one of EA's own valid children (`GetValidFollowers`): awake, not in somebody else's arms (EA refuses such a walk), his own before the others of the household. EA's body then runs as for a player's order.
- On his own the test also says no when it is night now or at the end of the walk, in rain, snow or hail, in a heat or cold wave, when every child sleeps, and when his work or school runs now or starts within the walk's length (EA's 120 minutes) plus an hour.
- No tuning is changed.

## The player

An order of the player is EA's: same test, same window, also at night. But parents will now be out with the stroller more often, and that goes for the played household too when free will is on.

## Not covered

- A call to work in the middle of the walk was not traced to the end. The test avoids it by looking at the timetable first; a walk ordered by the player is as in EA.
- Hunger of the child does not end the walk (EA): it cries in the stroller.
- Weather that turns bad during the walk.

## Test

Repro `strollalone-force`, queue `tools/harness/queues/force-strollalone-1227.json` (Baseline-BP-Spring). For one command one or two housemates on the lot count as toddlers, a scratch stroller is made, and job, weather and the Sim's queue are set aside. With two, the one EA lists last is his own child. EA's test and EA's body of the order run; the walk that follows is read and cancelled. Everything is put back in the same command, and the queues of the parent and of the selected Sim are compared before and after.

- Off: the test passes, nothing follows: `verdict: BROKEN`. On: the walk with his own child follows: `verdict: FIXED`.
- Refusals: all children asleep, at work, heat wave (Seasons), and night (second part, 23:00): off the test passes, on it says no. Rain, snow and a cold wave are checked as pure rows only (`StrollaloneCheck run`).
- In both arms the player's order passes the test and goes with the child he picked; without a pick nothing follows.
