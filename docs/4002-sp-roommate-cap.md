# 4002. Story roommates and EA's household cap (sproommatecap, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `sproommatecap` (tuning `kSpRoommateCap`), default ON (EA bug fix).
Source `mods/ts3fixes/src/SpRoommateCap.cs`, check `Fixes.SpRoommateCapCheck run|result` (`SpRoommateCapChecks.cs`).

## The bug

- [verified, decompiled `Sims3.Gameplay.StoryProgression.AddRoommate`] The action takes the first empty dorm or
  apartment lot, else a random household living on one. `Execute` creates a young adult and adds it with
  `Household.Add`, which enforces no size cap.
- [verified] Neither the constructor nor `IsValid` (which only checks that a spec and a lot are set) asks EA's
  `Household.CanAddSpeciesToHousehold(Human)`, the 8-human / 10-member rule every other path that adds a Sim uses.
  `RoommateManager` itself stops at 8 humans. Repeated roommate actions can push an NPC apartment or dorm household past
  EA's caps.
- [verified] The household test reads `(University && dorm && not active) || apartment`. Because of operator
  precedence, the active household's apartment is a candidate. The siblings `KillRoommate` and `RemoveRoommate` exclude
  the active household on both branches, and every `StoryAction` selector excludes the active and travel households.
  `sprecheck` (docs/588 §11, ON) already stops such an action at Execute, but the candidate still takes a slot in the
  round's scoring.
- [verified] `TryOneAction` yields between building the actions and executing one, and `IsValid` is the test it
  repeats right before `Execute`, but `AddRoommate.IsValid` never checks that the household still lives on the lot,
  or that the empty lot is still empty.

## Fix

A swap of `AddRoommate.IsValid`. EA's answer comes first. When it is true, the action is still refused when:

1. its household is the active or travel household;
2. its household is at EA's cap for one more human (`CanAddSpeciesToHousehold(Human)`, EA's rule, unchanged);
3. its household no longer lives on the chosen lot, or (new-household path) someone moved onto the empty lot.

`TryOneAction` calls `IsValid` while scoring and again before `Execute`, so a refused action is neither scored nor run;
another action of the round takes its place. EA's caps are enforced, never raised. No EA tuning value changes.
The player's own household is never touched by this action any more. Same IL in simler90's core mod (only
decompiler noise differs), so the fix applies there too. Cost: two field reads and the cap count per roommate action.

## Counters

| Slot | Meaning |
|------|---------|
| 37620 | would: a refusal reason seen with the runtime switch off (EA's true kept) |
| 37621 | refused: active or travel household |
| 37622 | refused: household at EA's cap |
| 37623 | refused: lot changed |
| 37624 | errors (EA's answer kept) |

## Proof status

Forced repro `sproommatecap-force`, queue `tools/harness/queues/force-sproommatecap-1222.json`. The agent step
`sproommatecap_force` builds an `AddRoommate` with EA's constructor, points it at the active household and its home lot
(the state the precedence slip produces for a player in an apartment), and calls EA's `IsValid` once, off then on. Off
must show `IsValid = True` and `would` 37620 up, on `IsValid = False` and 37621 up, errors 37624 at 0. The cap and
lot-changed reasons are covered by `SpRoommateCapCheck run`'s rows. Built from code, not yet run in game.
