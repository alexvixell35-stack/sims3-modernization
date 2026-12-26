# 2203. Two EA copies miss the Plumbot rule of their original (botcopyrules, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `botcopyrules` (tuning `kBotCopyRules`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/BotCopyRules.cs`, check `Fixes.BotCopyRulesCheck run|result`
(`BotCopyRulesChecks.cs`). Counters 29664-29671.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Objects.Seating.StartSeatedCuddleA`] the sofa / hot tub cuddle test
  `Definition.CanCuddle` refuses a target that is a Plumbot (`IsEP11Bot`) without the Capacity To Love chip. The clause
  came with Into the Future.
- [verified, decompiled `Sims3.Store.Objects.SaunaClassic`] the store sauna's `StartSaunaSeatedCuddleA.Definition.CanCuddle`
  is a copy of that method (plus a pregnancy test) without the Plumbot clause. `Sim.CanGetRomantic`, which the sauna's
  `Test` also calls, only refuses when both Sims are chipless Plumbots. So a human can cuddle a chipless Plumbot in the
  sauna, but on no sofa and in no hot tub.
- [verified, decompiled `Phone.CallLeaveUniversity`, `Computer.LeaveUniversity`] the two Leave University pickers read
  the active household. The phone lists a Sim who is not an NPC roommate and has an academic career or is a Plumbot who
  is not graduating (`CollegeGraduation.IsSimGraduating`). The computer lists only the academic career. Both `Run`
  bodies do the same with the picked Sims (`AcademicDegreeManager.DropOut`, `TravelUtil.TriggerTravelHomeFromUniversity`).
  So a Plumbot at university can be sent home by phone but not from the computer. Nothing in the computer's code says
  the difference is meant: the phone's clause is the later pack's addition to the same code.

## Fix

Two method-body swaps with original stubs, installed only when the switch is on at load:

- `SaunaClassic.StartSaunaSeatedCuddleA.Definition.CanCuddle`: after EA's copy, a target that is a Plumbot without the
  Capacity To Love chip answers false, EA's own clause. EA's original returns before it can set a tooltip, so a tooltip
  EA's copy set in that call is put back.
- `Computer.LeaveUniversity.Definition.PopulatePieMenuPicker`: after EA's picker, when the phone's rule lists a Plumbot
  the computer's left out, the picker is rebuilt from the phone's list with EA's own `PopulateSimPicker` (it is protected,
  so it is called through a bound delegate), only when that list has two or more Sims, as EA does. Nobody else is added.
  Not `MethodInfo.Invoke`: the game's old Mono passes an `out List<...>` argument as its value (null) instead of its
  address, so EA's `headers = new List<...>()` writes to address 0. That is what crashed the first in-game run (twice at
  `0x00E559B6`, the interpreter's `stind.ref` handler, docs/data/satb-handlers.csv; same limit as the docs/537 `TryGetValue` note).

- No EA tuning value changes. No player order is blocked: the sauna cuddle of a chipless Plumbot is greyed out as the
  sofa one is; the computer picker only gains a row.
- Applies to every Sim: a cuddle test and a picker list are not a route, teleport, fake or save change.
- With the runtime switch off after load the hooks only count the case and keep EA's answer.

## Counters

| slot | meaning |
|---|---|
| 29664 | sauna would: a chipless Plumbot target, runtime switch off (EA's copy answered) |
| 29665 | sauna refused (switch on) |
| 29666 | of 29664 / 29665, EA's copy had answered yes (the result changed or would) |
| 29667 | picker would: Plumbots the phone lists that the computer left out, runtime switch off |
| 29668 | computer pickers rebuilt |
| 29669 | Plumbots added to them |
| 29670 | errors |
| 29671 | spare |

## Forced repro

`botcopyrules-force` (tools/harness/repros.json), queue `tools/harness/queues/force-botcopyrules-1222.json`, agent step
`botcopyrules_force` (`ForceBotCopyRulesHandlers.cs`). The step needs no sauna, computer or university world: it takes
the active Sim (A) and one more human of the household (B), sets the Robot bit of both OccultManagers (what `IsEP11Bot`
reads) for one synchronous call, calls EA's sauna `CanCuddle(A, B)` and EA's computer picker for A, and puts the bits back
in `finally`.

- off arm: `verdict: BROKEN`, the picker lists no Plumbot, sauna would 29664 and picker would 29667 go up.
- on arm: `verdict: FIXED`, the sauna answers false (refused 29665), the picker lists both Plumbots (rebuilt 29668).
- errors 29670 stay 0. The queue also requires the `settings on` line to name `kBotCopyRules`.

Not covered: A is not seated, so EA's sauna copy answers false through its posture test either way; the repro proves the
decision and its counters, not a visible cuddle. 29666 counts the visible changes in normal play.

## Overlap

- No other ts3fixes switch swaps either method. docs/data/mod-method-diff.csv lists no SaunaClassic or Computer.LeaveUniversity
  method (simler90's core mod does not patch them as far as that list shows).

## Larger worlds

One household scan per picker opening; the sauna hook reads two flags per call.
