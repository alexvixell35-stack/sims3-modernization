# 988. Basement stairs directly under the ground-to-first-floor stairs (2026-12-04, repro not built yet)

Player report (2026-12-04): basement stairs do not work when placed directly under another staircase to the first
floor, depending on the lot's orientation. Status: **not reproduced, no fix built**. This doc records what is known
and the repro that decides it.

## What earlier work found (docs/871 on `post/stairstack-1128`, sessions s713-s715, not on main)

- Placement: EA's stair tool refuses a true same-footprint stack (the upper flight's steps fill the headroom over the
  lower flight's high end). That is EA's placement strictness and stays.
- What can be built: a basement flight whose run lies under the upper flight, 8 positions, both flights ascending the
  same way. On the one lot tried every plan succeeded, down both flights and back, with no down-and-up.
- The agent's stair tool always places a flight ascending toward lot -x and no step rotates it, so only one
  orientation was ever tested. That matches "depends on the lot orientation": the untested orientations are the report.
- Open lead [inferred]: when the basement flight's top end lands on level 0 inside the upper flight's level-0
  footprint (the space under its high end), a Sim arriving there can only go back down. Suspects to read with
  `StairStackCheck plan`: a lane-end slot of one flight inside the other's footprint, the room id of the lane ends
  (`Stairs.GetRoomIdOfSlot` for `Stairs_Bottom0` / `Stairs_Top0`), and our native route hooks.

## Repro still to build (needs the game; one solo run or a spool job with the stairstack agent package)

1. A world with empty lots at four rotations (0, 90, 180, 270 degrees): the same lot-relative layout then gives four
   world orientations without a stair-rotate step.
2. Per lot, the docs/871 basement steps (dig, upper flight on level 0, basement flight on level -1 under it), then
   `StairStackCheck plan` to both ends of both flights and `stair_trial` walks level 1 -> basement -> level 1.
3. Arms: every ts3fixes switch and `[RouteSnap]` / RO native switch off (EA) against the defaults. A failure only
   with ours on is ours and comes first.
4. If only placement is refused at some rotation: EA strictness, report it, change nothing.

A fix, if the cause is confirmed, goes behind a default-off switch with an `hh` variant; no teleport.
