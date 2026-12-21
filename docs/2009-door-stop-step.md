# 2009: a walk that stops in the doorway (`doorstopstep` / `doorstopstephh`)

2026-12-12. A player log + decompiled C#. Built from code, default off, **not yet run in game**. Switches `doorstopstep`,
`doorstopstephh`; counters 9680-9691 (9692-9699 spare); `DoorStopStep.cs`, `DoorStopStepCore.cs`; self-test
`tools/selftest/doorstopstep`; repro `doorstopstep-force`; ledger §959. Ported from the fork (`fix/doorstopstep-1212`,
where it was docs/704 §9).

## 1. Case [verified, player log]

A household Sim's walk (PutDownHeldObject) ended on the door spot itself, 16.9 m short of its goal. He then took a phone
call where he stood. Every plan through that door failed 18 (`FailedBecauseDestinationPortalLocked`) until the player's
Go Here moved him. A teleported holder does not close a door to a fresh plan (docs/686 §7a, measured 12-12), so the walk
that stopped inside the portal is the likely source [inferred, ledger §959].

## 2. What EA does [verified, decompiled]

- `PhoneCell.RouteToPhone` (cell and smart phones) is `return true`. `Phone.AnswerCall` and `PlaceCall` call it first.
- `Phone.Answer.Run` never asks whether the spot is fit to stand on.
- `Phone.Call.MoveToSafePositionBeforeCall` and the chat loop ask `Call.CanStayInCurrentLocation`. That reads the native
  `Route.IsOkToIdleAtCurrentLocation` (radius 0.5 m), which does not read portal lanes; when it answers no, EA wanders
  2-5 m in the room.
- `Sim.LoopIdle` stays put.

## 3. Existing fixes checked

None acts before the stationary use. The fork's lane fixes (laneidlenudge, laneholderpush, laneplanclip; not on main)
answer an 18 that another Sim's plan has already met; standwait* acts in a stand-and-wait; doorgenholdswap,
exitwaitclip / exitpushclip and the door-host fixes (doorshare, door memo) do not read a Sim standing in a portal.

## 4. Fix

- **Mark.** In `BuRouteHook.RouteEnded` (blockeduse's DoRoute hook), before its exit-reason test, a walk that answered
  false marks its Sim when both hold:
  - the Sim stands within 0.5 m of the segment between a door lane's two ends, on that floor;
  - the Sim is at least 0.5 m from its goal.
- **Step.** The step runs at the Sim's own `PhoneCell.RouteToPhone`, before the phone comes out (the one swap, made only
  when the switch is on at load), or at its next `Sim.LoopIdle`, not at an object's slot. The Sim must still be on that
  spot and in the portal. It then walks to the first free spot just beyond the lane's ends:
  - the nearer end first: 0.8 m, 1.0 m, 1.0 m ±0.45 m aside, then 1.25 m out;
  - 0.75 m from every lane end, no Sim within 0.5 m, no crib;
  - planned within the door's two rooms, a walk of 2 m at most.
- **Kept.** Moved, stale (60 sim-min), walking, privacy, synced to another Sim, not standing, 5 sim-min cooldown.
  Household and selected Sims step only with `doorstopstephh`.
- **A player's order** (the call) still runs, after the step. It is counted apart (9688).
- **Never** a teleport, a cancel or a redirect.
- **Switches.** Off at load: no swap and no mark. On at load and set off later: compare mode ("would step", 9683).

## 5. Where it differs from EA

A caller or idler stands about 1 m further from the door, out of its lane. In the player's case the call would have
started beside the door, and the door would have stayed open.

## 6. Checks

- Self-test `tools/selftest/doorstopstep`: 25 of 25 hand mutants caught.
- Forced repro `doorstopstep-force` (UNVERIFIED, not run): an inner door between two rooms; Ben's Go Here through it,
  cancelled by a TEST-ONLY polling task the moment he is inside the portal; then a player-directed CallChat.
  - Off arm: "would step", and Ben calls in the portal. On arm: stepped at a phone use (household, player's order), and
    Ben is out of the portal.
  - The run is HOLLOW when the cancel lets him finish the door (`where:` not marked).
  - Its switch steps also set the fork's lane switches (laneidlenudge, laneplanclip) off; on main those names are
    unknown and the steps change nothing.

## Forced repro, reworked (2026-12-21)

Run doorstopstep1212 was HOLLOW: a player's cancel never stops a walk inside a portal, because EA finishes the door first.
Repro `doorstopstep-force` now plants Ben on the middle of the staged door lane and runs the fix's own walk-ended mark rule
with the staged goal (`DoorStopStepCheck "plant"`), then queues the CallChat. `"verdict"` reads the counter deltas:
off = would 9683 (BROKEN), on = stepped 9681/9682 (FIXED). Queue `tools/harness/queues/force-pr1072-1221.json`.
`DoorStopStepCheck "result"` now starts with the standard line and writes it to ts3native.log. Built from code, not yet run in game.
