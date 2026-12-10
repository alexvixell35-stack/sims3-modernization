# 699. Route level pin: why a Sim keeps a level that is not the floor under him (2026-12-10, offline; no game run)

Player logs 1209c / 1210c (one lot with raised Platform floors, 0.2 m step-stairs, a house on a short foundation and a
direct basement -1 > level 1 stair). Two strands of household Sims: (A) the Sim stands in a level 1 bedroom while the engine
record says level -1 room 14, every plan `FailedBecauseNoDestinationSpecified`; (B) the Sim stands inside a live object's
Sim-blocking footprint, every plan `FailedBecauseNoPathToDestination` (docs/660 §5-§7). This doc is the root of (A) and
what is known of the root of (B). Addresses are Steam 1.67 (TS3W.exe in our Ghidra project).

## 1. Where an object's level comes from [verified decompile]

- Location record (component bit `[0x11ECF08]`, read by `Objects_GetLocation 0x7451D0`): `+4` owner, `+8` lot id, `+0x10/+0x14`
  lot-local x/z, `+0x18` level, `+0x20` room, `+0x24`/`+0x28` heights, `+0x2C` flags.
- Update from the transform: `0xC8AD90` / `0xC8B240` (read the transform, `0x959000`) -> `0xC8AC70` -> parent case `0xC8A5E0`
  else `0xC8A8A0`. `0xC8A8A0` takes x, z and level from the position (`0xB123F0`) **only while flag `0x80` is clear**; with
  `0x80` set it keeps the stored x, z and level. Either way the room is looked up at the stored level (`0xB499D0`), and the
  changes are reported through `0xC89AB0` (lot / room callbacks into script, `LotManager.UpdateObjectLot`).
- `0xC8A0E0(rec, ?, x, z, level, h24, h28)` writes x, z, level and sets `0x80`. Its callers: `0xB0B300` (place an object at a
  route location {x, z, level} + height, then set its transform `0xB077B0`), and three boat-lot paths (`0xD02260`, `0xD02C70`,
  `0xD03160`; all gated by `0xB04C50`, which tests lot flags `+0xA4` bits 14 / 17 / 18 and the boat tilt `0xB09D20`).
- `0xB0B300` is called by the route follower's per-step location update `0xD06120` (vtable `0x1083394`; from `0xCE20B0` /
  `0xCE1470`, the follow state machine `0x107FF2C` / `0x107FF24`) with the path location of the step, by its snap branch
  through `0xD26040`, and by portal / slot placements (`0xA8FDD0`, `0xAECB20`, `0xAB5FC0`, `0xB9B9F0`, `0xCFB360`, `0xD02560`).
  So while a route runs, the **path's** level wins over the position. That is on purpose: on stairs and Platform steps the
  position alone is ambiguous.
- Who clears `0x80`: `Objects_SetPosition 0x744E30` when the position changed, the parent case `0xC8A5E0`, and the invalid
  lot branch of `0xC8A8A0`. **Nothing at a route's end.** The stair body (`0x8555E0`, docs/686 §8.1) sets the transform itself
  through the Sim's interface (vtable `+0x30`) and leaves the flag alone; Platform steps (`Platform.GetUp/GetDown`) are
  animation moves after `SnapToSlot`.

## 2. Root of strand (A)

EA [verified mechanism, inferred trigger]: the level the follower pinned last is the level of the last path location it
placed the Sim at. It stays pinned after the route, while the Sim stands; the room is looked up at that level under his
position, so the planner starts him in that room. In 1210c the pin was -1 and the room 14 (the basement room under the
bedroom); the Sim's previous lines are in the basement (level -1 room 13), so his last route started in the basement and
took the -1 > 1 stair. Which path location carried -1 after the stair is not proven: either the post-stair segment of a
-1 > 1 stair (one stair spanning two levels, the foundation level 0 in between) is labelled with the stair's start level, or
the route ended (interrupted, `HigherPriorityNext`) at the stair top before a post-stair step was placed. Both leave the same
state, and both are the same EA gap: the pin outlives the route. Confidence: high on the mechanism (decompile), medium on
the stair as trigger (log order, one case).

Ours: none. `[RouteSnap]` is observe only (counts and runs the game's code, docs/94); `UnseenFallback` moves townies only;
no ts3fixes line moved Diego in 1210c (log review 1210c). A move by `Objects_SetPosition` clears the pin, so it cannot leave one.

## 3. The fix: levelpin / levelpinhh + native [LevelPin] (default off, built from code, not run)

- ts3native `[LevelPin] Enabled=0` (`levelpin.cpp`): registers `LevelPinNative.Refresh(id)` at the first sim pump. Sim thread
  only: object -> location record; when `0x80` is set it clears it (as `Objects_SetPosition` does) and calls EA's own refresh
  `0xC8AD90` (prologue bytes checked at install; SKIP on other exes: the EA 1.69 / retail 1.67 rows are unresolved). The
  engine recomputes level and room from the position the Sim already has and fires its own callbacks. Nothing moves.
- ts3fixes `levelpin` (NPCs) / `levelpinhh` (household, selected, unknown scope; needs `levelpin`): at the start of every
  `Route.Plan` (RouteBackoff.cs `PlanHook`), for a Sim standing free (no parent, not routing, standing posture), when its
  engine level differs from the level of the floor under it on the same lot (`World.GetLotLocation`), ask the native refresh,
  once per Sim per 10 s. A record that is not pinned is left alone. Zero work while `levelpin` is off.
- Why at plan start and not inside the follower: the pin is right while the route runs, and a plan is the first reader that
  fails on it; the managed DoRoute end would need an IL change of `RouteHook`, which resets Sims saved mid-route (docs/242
  §2). The script copy (`GameObject.mLevel / mRoomId`) is refreshed by the engine's own callbacks in the same call.
- Relation to `stalelevel` (post/hudreset-1210): that one acts after a failed NoDestinationSpecified plan with a 1 mm
  `SetPosition` nudge. post/hudreset-1210 merges this branch and calls `LpRefresh` first (the shared helper in LevelPin.cs,
  also used by footprintescape); the nudge stays as the fallback when the native refresh is missing or left the level wrong.
- Counters 8870-8877 (registry), log `levelpin: <Sim> at <pos>: engine level L room R, floor level L room R; native <code>,
  now level L room R` (10 a minute), native log `levelpin: object 0x...: route level pin cleared, level -> level` (16 lines).
- Rule self-check: tools/selftest/levelpin (16 checks). EXEMPT from a forced repro: no script call sets a wrong path level.

## 4. Strand (B): what is known of the end point

- Platforms are portal objects (`Platform : IPortalConnectionObject`, `PlatformPortalComponent`): crossing an edge snaps the
  Sim to the lane's start slot, plays the step animation to the other slot, and enables that lane's footprint only during
  the crossing (`EnableFootprint` / `DisableFootprint` in `OnPortalStart`) [verified IL].
- The four player blocker keys complement to live objects in the save's id space (docs/660 §1), not the Platform seen in
  1209c. Which objects and whether the Sim's spot is a lane exit slot, a route goal or a cut route is not in the logs.
- 1210c strand B (Diego, 396.4,15.5,262.5): his last route (MaintainObject FireEngine, slot RoutingSlot_4) ended where it was
  planned, at ground height, and the same blocker key also blocked a spot 9 m away inside room 7: a lot-wide floor piece. His
  engine level (0) matched the floor; what did not match is the height: the lot's Platforms top out at 15.7 (EA's
  `World.SnapToFloor` adds 0.1875 m on a Platform) and he stood at 15.5. So he is "inside" the Platform by height, not by
  level. Whether the route's pin also kept a stale height (`+0x24` / `+0x28`, written by `0xC8A0E0` with the level) is not
  shown: no line logs the record's heights. levelpin's refresh recomputes them too, so footprintescape asks it first.
- footprintescape (post/footprintescape-1210, which merges this branch; docs/660 §7.1-§7.3): asks `LpRefresh` first and
  re-plans when a pin was cleared; then may ignore a floor piece (PlatformPortalComponent; never doors, gates, stairs,
  ladders, elevators) for a short step to the nearest spot on its top or beside it at EA's floor height on the Sim's level;
  and counts planned path ends below a Platform's top (the end-point lead). Its log names how far the Sim stands from his
  last planned destination (ended there = the goal / slot pick; far = a cut route or a portal exit).

## 5. Proof

Not run in game. Strand (B): see docs/660 §7 (repro `footprintescape-platform-check`). Signal that proves (A): on the player's lot (or any foundation house with a -1 > 1 stair, Sims walking
basement -> ground floor) with `levelpin`, `levelpinhh` and `[LevelPin] Enabled=1`: `levelpin:` lines with engine level -1
and floor level 1, counter 8873 > 0, 8874 = 0, and no `routefail strand` line with `cached level -1 ... live level 1` after
them. Off arm: the same walk gives `stalelevellog` / `routefail strand` lines with the stale level.
