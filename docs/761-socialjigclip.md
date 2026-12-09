# 761: socialjigclip: walk through another pair's social jig after the grace

Status: built 2026-12-09, default off (`socialjigclip`, `socialjigcliphh`), self-check 31/31, **not yet run in game**.
Code: `mods/ts3fixes/src/SocialJigClip.cs`, `SocialJigClipCore.cs`; rule `RouteJig` in blockeduse's DoRoute hook
(`BlockedUse.cs`, no new hook). Counters 8300-8309. Repro `socialjigclip-force`, agent step `social_jig`.

## 1. Case (user log, 2026-12-09)

A household toddler's autonomous `UsePottyChair` failed 9 times in about 3.3 min. Every failure was
`FailedBecauseNoPathToDestination`, and every one named the same blocker, `Jig` (one object id). The potty chair's goal was
about 1 m from the jig. The jig appeared when the parent's player-ordered `TeachToWalk` started (`gohere start`), and the
toddler's failures stopped when that lesson's tracker ended (`gohere end`, 211.7 s later). Her next plans succeeded.

## 2. Root cause (decompiled)

- `TeachToWalk.Run` creates `TeachToWalkJig` (a `SocialJigTwoPerson`), puts it 0.7 m in front of the lesson's toddler
  (`FindGoodLocationInSameRoom`, at most 4 m from that spot) and calls `AddToWorld`. The jig stays for the whole lesson.
- `SocialInteraction.Cleanup` destroys the jig, and the queue calls it on every exit (`RemoveInteraction` ->
  `CleanupInteraction` -> `Cleanup`). That includes TeachToWalk's re-push as a carry continuation. **No leak.**
- The toddler in the log was not the lesson's toddler. She was 11.7 m from the jig when the lesson started, and a lesson
  toddler stays in its `SocialInteractionB` animation loop, so it cannot start a potty route.
- EA routes only the jig's own Sims into it (`SocialJigTwoPerson.RouteToJigA/B`). For every other Sim, the jig's footprint
  is an obstacle as long as the social lasts, and EA gives those Sims no fallback.

EA means the footprint to keep others out of the two Sims' space. A goal inside the jig stays refused. EA has no rule that
an object next to a social becomes unusable for minutes, though. The user's rule (movement rules: clipping outside portals
only after a 2-3 s grace, never ending on a Sim or in a crib) allows a short pass through the footprint. So this is a
ReachAssist-style clip policy, not a change to EA's jig.

## 3. Fix

In `BuRouteHook.RouteBlocked`, the first rule (`RouteJig`) checks a failed plan:

1. **Case:** the result is no destination, no path, or obstructed slots or points (10, 14, 15, 16). The planner's blocker
   is a `SocialJig` in the world. The Sim is not in that social: not its SimA or SimB (read by reflection), and no running
   or queued `SocialInteraction` of the Sim uses that jig. This covers every `SocialJig`: TeachToWalk, talk and dance
   jigs, and so on. Humans only. Scope is `HhSharedCore`: `socialjigclip` for NPCs, `socialjigcliphh` (needs
   `socialjigclip`) for household and selected Sims. Off = compare mode: `would` is counted and nothing is done.
2. **Goal inside the jig:** the goal is within 0.4 m of the jig's centre or of the line from the centre to any of its
   routing slots. The game's answer stays, and the Sim does not clip.
3. **Grace:** the Sim stands `HhGraceMs` (`kClipGraceMinutes` 2.5 = 2.5 s, shared with simpass, clipwait and ReachAssist)
   and plans again as the game planned. If the plan is open, the Sim walks it normally.
4. **Jig walk:** the same route with only the blocking jig ignored (`Route.AddObjectToIgnoreForRoute`). There is no
   `PassThroughObjects`, so Sims, every other object, walls and locked doors still block. If the replan names another
   social jig the Sim is not in, that jig is ignored too, up to 3 jigs. The walk runs only when its end is outside every
   ignored jig, no Sim stands there, no crib is within 0.9 m, and it is at most 8 m long. The ignores are removed when
   the walk ends, also on an error or a reset.
5. Otherwise the game's answer stays, and that Sim + jig pair cools down for the jig's life (a new social makes a new jig).

The ReachAssist core (`ReachAssist.cs`) has no obstacle filter. Its clip walk is `PassThroughObjects` over all objects,
which is too wide here. This fix reuses its grace (`RaGraceWait`), its scope (`HhSharedCore`) and blockeduse's
Sim-at-end test (`BuSimAt`). The only new mechanism is the per-object ignore, the same one petrelax (`PetRelax.cs`) and
the stair-entry fix (`RhEntry627.cs`) use for their jigs and footprints.

Log lines go out under `reachuse2log` (`socialjigclip: ...`). `Ts3Fixes.Fixes.SocialJigClipCheck("run" | "result")`
gives the rules check and the counters.

| Counter | Meaning |
|---|---|
| 8300 | cases (blocked by another pair's social jig) |
| 8301 | off: would |
| 8302 | exempt (scope) |
| 8303 | walked after the grace |
| 8304 | jig walks |
| 8305 | kept (no plan with the jig ignored, or a bad end) |
| 8306 | goal inside the jig (EA's answer) |
| 8307 | walk stopped |
| 8308 | cooling |
| 8309 | errors |

## 4. Proof status

- Offline: `node tools/selftest/socialjigclip/run.ts` passes 31/31. Both packages build, and refs-resolve-check finds
  0 unresolved references.
- Game: **not yet run.** `socialjigclip-force` boxes Bo in with unstuck-force's fridge ring. It then takes the north
  fridge away and puts EA's own `TeachToWalkJig` on that tile the way TeachToWalk does, registered to two other Sims.
  Off: Bo's Go Here fails with the jig as blocker (`would` goes up). On: Bo walks out through the jig after the grace.
- Run s2631 (2026-12-09): VOID at a set-up gate before any arm. box_in boxed Bo, and social_jig put EA's
  `TeachToWalk.Jig` in the world on the cleared tile, but the gate's regex expected the answer's keys in another order.
  The regex is fixed.
- Run s2632 (2026-12-09): VOID at the same gate. `social_jig` took its height and lot from the jig's first Sim, who
  had not reached the lot yet, so the jig landed 6 m below Bo's tile and no fridge was cleared. The step now takes them
  from Bo (`on`).
- Run s2633 (2026-12-09): VOID at the new blocker gate. The ring and the jig were in place (north fridge cleared, jig on
  Bo's tile level) and Bo's plan out failed, but the planner named another object (likely a ring fridge), not the jig, as
  the blocker. The rule acts only on a jig blocker, so this ring cannot show the case. A layout where the jig is the
  nearest blocker on the only way out (walls, not a fridge ring) is still to be found. **NOT PROVEN; runs stopped.**
- Not covered by the repro: a running lesson. The harness cannot set the toddler's facing, so it cannot place the lesson's
  own jig. Whether the parent and toddler carry on while a Sim passes through their footprint is still open. During the
  walk, the Sims in the jig stay obstacles: the walk passes the jig's footprint, not its Sims.

## 5. Leads

- The other jig owners in the user's logs (pillow fight, catch, tag: docs/624 leads) use `SocialJig` too and are covered.
  A plain `Jig` that is not a `SocialJig` (pet beds, put-down jigs) is out of scope on purpose.
