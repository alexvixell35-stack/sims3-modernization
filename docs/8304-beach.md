# 8304. Beach: lifeguards, water slide toy, fire walk (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BeachFixes.cs`, checks in `BeachFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lifeguardteencount` | on | 70120 / 70121 / 70122 | an injured teen the beach survey put there counts as a rescue |
| `slidequeueempty` | on | 70123 / 70124 / 70125 | the line of the water slide toy survives an empty or dead entry |
| `firewalkshoes` | on | 70126 / 70127 / 70128 | an interrupted fire walk gives the shoes back |

70129-70149 are spare.

## lifeguardteencount

- Cause: only the branch for pretended injuries calls IncrementNumRescues, and an injured teen never pretends.
- When: A lifeguard gives first aid to a teen on the beach: the career goes on, but the count that opens Cay to the City (35 rescues) does not move. Half of these teens also thank a lifeguard who has done nothing yet.
- Fix: first aid for a teen the survey picked is counted with EA's own method. Such a teen no longer thanks a lifeguard before anybody has helped. Sims rescued from the sea are counted by EA elsewhere and stay as they are.

## slidequeueempty

- Cause: SliderQueuePeek takes dead entries out until it finds a live one and never asks whether the line is empty; at an entry that is null it stops and never removes it.
- When: The last Sim in line is reset or gone: the next Sim who looks gets a script error and is reset. An entry that is null after a load keeps everybody waiting for good.
- Fix: dead entries at the head are taken out, also when they are null, and an empty line gives nobody; EA's callers then let the Sim wait and line up again.

## firewalkshoes

- Cause: only the last animation of the walk takes the barefoot outfit off; Cleanup does not.
- When: The Sim is reset or catches fire in the middle: he goes on barefoot in the copied outfit until he changes clothes.
- Fix: after EA's Cleanup the barefoot outfit is taken off with EA's own method when the Sim still wears it.

## Overlap

- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod. It changes `Lifeguard.ShouldUseRescueSwimWade` and `GiveCPR.Cleanup`, which are not touched.
- `lifeguardsurvey`, `lifeguardquit` and `lifeguardrelist` deal with the survey and the staff list, `firewalkskill` with the outcome of the walk, the SimBot water fixes with who may slide.

## Looked at and left alone

- The line at the surf machine: `surfline` has it. The exits of the skating rink: `RinkExit.cs` has it.
- Hopscotch and horseshoes read the head of their line in the same way, but the line is emptied only by a reset that resets the players too; no way to an empty line was found.
- `JungleGymLookOutTower`: the waiting Sim is in the line himself.
- After a rescue from the sea the same thank-you notice can show twice (once from the Sim, once from the waiting first aid order). A notice only; it would need a copy of EA's method.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
