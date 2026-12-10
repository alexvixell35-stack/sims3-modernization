# 711. NPC houseboat helm waits with no exit (`houseboatwait`, `houseboatwaitlog`)

2026-12-10, branch `post/houseboat-1210`. Built from code, default off, NOT RUN in game.

## 1. What the logs show

Isla Paradiso 38-min soaks s2781-s2784: 10 `npcstallend: <npc> Sims3.Gameplay.Objects.Island.Helm+ReturnToPort+Definition stuck 3.0-3.2 sim-h, ended`
(s2781 1, s2782 1, s2783 6, s2784 2). The same Sims hang again after the watchdog ends it (s2783: Tariq Scott twice, Linda Scott twice).
No boattrip, routefail or helm lines for them: the Sims are unseen and the hang is not in a route.

## 2. What EA does [verified, decompiled `Sims3.Gameplay.Objects.Island`]

- `Helm.ReturnToPort.Run` calls `Houseboat.ReturnToPort(Actor)`: `RouteToSlot` (which calls `LeavePort` and `WaitForSafeToRoute`), then
  `Gangway.EnableDockingFootprint(waitForPush: true)` (a bounded push), then `WaitForSafeToRoute` again, then the docking route.
  `LeavePort`, `RouteToSlot` and `RouteToRadialRange` all call `WaitForSafeToRoute` too.
- `WaitForSafeToRoute(driver)` loops with `Simulator.Sleep(10)` until the boat has no own route (`CurrentRoute == null`) and the
  safe-to-move time is unset or past. With a driver its only other exit is an `ExitReason.Default` bit on the driver.
- The safe-to-move time is set to now + 15 sim-min by `FreezeHouseboatMovement`, which the gangway's route handlers call for every
  Sim whose route comes within 5.5 m of the gangway, and `HouseboatJig` calls when it places a Sim on the boat.
- An NPC driver (NonCriticalNPCBehavior push from `PushSimToReturnHouseboatToPort` / autonomy) gets no cancel from the player and
  seldom a higher-priority push. On a boat with Sims coming and going, or with an own route that never clears, the loop has no exit
  for it [inferred from code; the diagnostic line below names which condition holds].

## 3. Fix (`HouseboatWait.cs`)

`WaitForSafeToRoute` is swapped (stub `WaitOrig`, which holds EA's body; the hook only times the call). Per driver an alarm fires
after `kHouseboatWaitMinutes` (60 sim-min = four of EA's 15-minute freezes). Then:
- `houseboatwaitlog`: one `houseboatwait:` line with the driver, the interaction, the wait, the boat's status, own route (yes/none),
  safe-to-move time ahead, autopilot;
- `houseboatwait`, NPC driver only (never a household or selected Sim; the player can cancel those): the driver gets
  `ExitReason.CanceledByScript`, the loop's own exit. `WaitForSafeToRoute` returns false and the caller takes EA's failure branch
  (`ReturnToPort` releases the docking footprint in its finally; no route runs). Nothing is moved.

The autopilot (no driver) keeps EA's exit (`mAutopilotStopRequested`). The hook is installed only when one of the two switches is on
at load (build proof packages with `build-fixes.ts --on houseboatwait --on houseboatwaitlog`). Counters 8752-8755.
`HouseboatWaitCheck run|result`, repro `houseboatwait-check`.

Propagation: every helm wait goes through this one method (ReturnToPort, LeavePort, RouteToSlot, RouteToRadialRange), so one hook
covers them. Open: why the same Sims are pushed again after the end (a re-push by the houseboat situation or autonomy); the
diagnostic line decides whether the freeze or the own route holds the wait.

## 4. Run plan

IP soak (s2781 save and steps), A/B: off arm npcstallend Helm+ReturnToPort lines as before; on arm (`houseboatwait`,
`houseboatwaitlog`): must `houseboatwait: .* npc, .*ReturnToPort.*ended`, and no `npcstallend .*Helm\+ReturnToPort` line.

## 5. Isla Paradiso soak 2026-12-10 (s2791-s2794): the hang is not in `WaitForSafeToRoute`

On arms s2792 and s2794 (`houseboatwait`, `houseboatwaitlog` on): 9 timed waits, 0 over 60 sim-min, no `houseboatwait:` line.
`npcstallend` still ended `Helm+ReturnToPort` after 3.0-3.2 sim-h: s2792 4 times (Lincoln Porter, Rubisel Ichtaca twice, Akoni
Kahale), s2794 3 times (Rubisel Ichtaca twice, Akoni Kahale). So the fix in §3 is sound but does not reach this hang.

What the stall must be, from npcstallend's own rule (`NpcStallEnd.cs`: same head instance, within 1 m, and not `IsRouting`,
not parented, no role) and the EA code [verified, decompiled]:
- **Not the boat route.** `Houseboat.DoRoute(Sim, Route)` hands a boat route with a driver to the driver's
  `RoutingComponent.DoRoute`, which pushes route actions on the driver for the whole trip. `IsRouting` is `mRouteActions.Count > 0`,
  so a Sim in a boat route would be skipped as busy. A moving boat would also carry the Sim more than 1 m.
- **Not the docking push.** `Gangway.EnableDockingFootprint(waitForPush: true)` -> `PushSimsStatic` with no actor sleeps 10 ticks per
  pass and stops after `kTotalSimMinutesToWaitForSimsToBePushed` (15 sim-min).
- **Not `WaitForSafeToRoute`** (above), **not `LeavePort`** (the Test refuses a docked boat, so `LeavePort` returns at once).
- **Left: before `ReturnToPort.Run`'s body.** `Run` itself never routes the Sim; the helm posture comes from `Helm.Enter`
  (`RouteToSlot(RoutingSlot_0)`, `StandardEntry()` adds the Sim to the helm's use list, `StandardExit(removeFromUseList: false)`
  leaves it there while the Sim mans the helm). An NPC pushed by `Houseboat.NpcMovePortCallback` ->
  `PushSimToReturnHouseboatToPort` (NonCriticalNPCBehavior, `AddNextIfPossible`) is anywhere on the boat lot, so it has to get
  into the helm posture first. A head interaction that never gets there (helm still listed as used by an earlier driver whose
  posture was cut by a cancel or reset, or the posture step failing without a route line) fits every observed fact, including
  the same Sims hanging again after npcstallend's cancel. [inferred: the posture requirement of `ReturnToPort` sits in the
  interaction tuning, which is not in our extracted data; nothing in the logs names the step.]

No fix is built: the hanging step is not proven, and a guess would risk cutting a working helm trip. Next step (a diagnostic, no
behaviour change): when npcstallend ends a `Helm+` interaction, log the Sim's posture, the helm's `ActorsUsingMe`, whether the
instance has started `Run` (a flag set by a `ReturnToPort.Run` timing hook) and the boat's status. Pass signal: the line names one
step for every `Helm+ReturnToPort` stall in an IP soak.
