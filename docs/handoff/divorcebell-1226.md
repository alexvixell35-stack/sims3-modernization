# Handoff: divorcebell (docs/12537), 2026-12-26

Branch `fix/divorcebell1226` from upstream/main 790682275a, worktree `s3m-divorcebell`. Pattern for everything left: branch `fix/workpeople1226` (docs/12535).

## Done
- 171897282b: `mods/ts3fixes/src/DivorceBell.cs` with both fixes, `DivorceBellCheck` (`run` | switch name), switches (default ON), CheckLiveMap, counters 120479-120484 (`kCounterSlots` 120485), tuning XML rows, agent `patches` names. `build-fixes.ts` builds, 0 unresolved references. Not run in game; the other checks have NOT been run.
- `askdivorcewitness`: hook on `BreakUpRequestSucceded` remembers a Spouse couple before EA's body; hook on `BreakUpDescriptions` turns `isMarriage` to true for that couple once. One body missing: EA's break-up reaction stays, nothing counted. EA's body takes one reaction or the other, so never both.
- With PR 1810: it hooks `BreakUpRequestSucceded` (acts only when `target.Partner == null`, where this fix does nothing) and `ReactToDivorce` (not touched here). Different hook classes stack, so the order does not matter [read in code, not run].
- `descendantbell`: hook on `AskToStayOverDescendantHome.Run`, `finally` sets `bRingDoorbell` back to true when it is false. Known limit: if two such visits overlap, the one that ends first turns the bell on for the other too, which then rings.

## Left
1. `mods/ts3agent/src/plugin/Handlers/ForceDivorceBellHandlers.cs` + register line in `SystemHandlers.cs`; commands `askdivorcewitness_force`, `descendantbell_force`.
2. repros `askdivorcewitness-force`, `descendantbell-force` in `tools/harness/repros.json` before the sweep block (hooks check: `divorcebell check: hooks 3 of 3; verdict: OK`).
3. `docs/12537-divorce-bell.md`, `docs/index.md`, `docs/registry.md`, `registry-reservations.json` (doc-12537, fixes-120479 to 120484), `gameplay-preconditions.csv` (2 rows), `swap-stack-audit.csv` (own 3 rows by hand: DvbAskHook, DvbTellHook, DvbVisitHook = EA's Run yields, stub remap), `sets/proven-fixes.txt` note.
4. chk-rep18 (12 times rc=0), `fixes-require.ts --self-check`, PR text, delete this file, push. No mutation run (skipped).

## Test plan
- Helpers: `FfkHome`, `FfkSim`, `FfkUndo` (ForceFamilyKeepHandlers.cs: household before `Instantiate`, all removed in undo), `CasRelationship(a, b, Spouse)`, `FtmqFn` / `FtmqMake` / `FtmqGet`.
- `askdivorcewitness`: asker A, leaver B, partner C, B's child D (`Genealogy.AddChild`), all within 10 m, outside. Call `SocialCallback.BreakUpRequestSucceded(A, B, null, null, null)`; read `BuffNames.WitnessedDivorce` on D: off no (would 1, fixed 0), on yes (1, 1). Controls in both arms: B and C only `Partner`: no moodlet, would 0; married, C without a body: no exception, would 0.
- `descendantbell`, no future world needed: `Run` itself does not check the world. NPC lot with household, front door, no callbox, no virtual slots, no party, none of its people at home and outside. Host = test Sim added to that household, visitor = test Sim with an own household, both at `lot.EntryPoint()` (check `LotCurrent` and `IsOutside`, else `setup:`).
- Call `Run` through a delegate. After EA's own write it goes on to a route, which would yield. Idea, NOT tried: `visitor.RemoveComponent<RoutingComponent>()` first, so `SimRoutingComponent` is null and `Run` stops with a NullReferenceException right after the write; catch only that. Check that `VisitSituation` set-up and `Destroy()` stand it. Fallback: set the field to false by hand, `Run` with a null target; then say that EA's write was simulated.
- Read `Definition.bRingDoorbell` on `Singleton` after the visit: off false, on true. Control: a visit with `IgnoreOutdoorHosts = true` leaves it true, would 0. Undo: field back to its old value, exit the `VisitSituation`, `FfkUndo`.
