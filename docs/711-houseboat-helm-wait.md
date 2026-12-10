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

## 6. Helm step diagnostic (`houseboatwaitlog`, log only; built 2026-12-10, not yet run in game)

The next step named in §5, built into `houseboatwaitlog` (no new switch, no behaviour change). npcstallend's 10 sim-min pass
(`NpcStallEnd.cs`) now also runs while only `houseboatwaitlog` is on; then it tracks heads and cancels nothing. For a Sim whose head
instance kept still (same instance, within 1 m) and is `Helm.ReturnToPort`, `HbhStall` (`HouseboatWait.cs`) writes one
`houseboathelm:` line after `kHouseboatWaitMinutes` (60) and one more when npcstallend is about to cut it (before the cancel). The
line names:
- the step: `in Run` (`InteractionInstance.StandardEntryCalled`: `Run`'s first call; no hook needed), with an open
  `WaitForSafeToRoute` and its age, else "boat route or docking"; or `before Run`, with the queue's posture transition
  (`InteractionQueue.TransitionInteraction`, e.g. `Helm+Enter`) and its running interaction;
- the Sim's posture (`HelmPosture` of this helm or another), routing, parent, distance to the helm;
- the helm's use list (`ActorsUsingMe`): each user, `self` or a name, manning this helm or not (a stale user from a cut posture shows
  as "not manning"), and whether the helm is broken;
- the boat: status, driver, own route, autopilot, port gangway, safe-to-move time, owner household, whether the Sim lives there and
  is on board.

Counters 8810-8814 (`kCounterSlots` 8820): lines past `kHouseboatWaitMinutes`, lines at npcstallend's cut, of those before `Run`,
in `Run`, errors. `HouseboatWaitCheck result` prints them. Lines capped at 200 per session.

Pass signal (IP soak, `npcstallend` and `houseboatwaitlog` on, `houseboatwait` either way): every `npcstallend: .*Helm\+ReturnToPort`
line has a `houseboathelm: .*npcstallend cuts it; step: ` line just before it, and the step part is the same for the stalls (one
named step: e.g. `before Run, transition Enter ...` with the helm used by another Sim "not manning"). Mixed steps mean more than one
cause; 8814 must stay 0.

