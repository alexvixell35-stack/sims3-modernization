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
