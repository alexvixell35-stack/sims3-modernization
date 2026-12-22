# 4803: Coworker pick loops end on rejected candidates (`coworkerfill`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `coworkerfill` (tuning `kCoworkerFill`), default ON: a hang guard that keeps EA's own pick. Counters 42430-42433 (42434-42439 spare). Code: `mods/ts3fixes/src/CoworkerFill.cs`, check `CoworkerFillChecks.cs`.

## Cause

- [verified, decompiled `Occupation`] `ChooseCoworkerFromSet` loops `while (candidateCoworkers.Count > 0)`. On each pass it draws a random candidate from a new list of every key. It removes the candidate only when `ShouldConsiderAsCoworker` is true and `AcquireOccupation` fails. The loop exits only on an empty set or a hire.
- So a candidate the career rejects is never removed. A set where no candidate is both accepted and hired spins forever on the main thread: the game hangs.
- [verified, `Career.AddCoworker`] The other-locations stage fills the set from the workers of the career's other locations, without calling `ShouldConsiderAsCoworker`.
- [verified, `LawEnforcement`] `ShouldConsiderAsCoworker` rejects an officer who has a valid partner. With two police stations, a set made only of partnered officers hangs the game.
- [verified, `PrivateEye`] `AddNCoworkersToLocation` has the same shape. It is safe today, because its candidates are unemployed Sims.

## Fix

- `ChooseCoworkerFromSet`: the candidates that `ShouldConsiderAsCoworker` rejects leave the set first. Then the installed method runs on the rest. Every draw now hires or removes a candidate, so the loop ends. The draw stays uniform over the Sims who could be hired.
- `AddNCoworkersToLocation`: EA's loop, but the drawn candidate leaves the list whether accepted or not.
- EA's own methods still decide and hire.
- Applies to all Sims. This is an EA bug fix with no teleport, fake or save change. The hooks go in only when the switch is on at load.

## Proof status

Forced repro `coworkerfill-force`, queue `tools/harness/queues/force-coworkerfill-1222.json` (Baseline-BP-Spring). Built 2026-12-22 from code; not yet run in game.

The agent step `coworkerfill_force` makes two NPC adults officers at the nearest police station and each other's partner.
- On: EA's `ChooseCoworkerFromSet` runs on officer A's career with the set {B}, through the hook. It returns, the fixed counter (42431) goes up by 1, and the verdict is `FIXED`.
- Off: EA's loop would hang the game on that set. So the step calls `Fixes.CwfProbe`, the off-path test, instead. That test proves the set can only spin: the would counter (42430) goes up by 1, and the verdict is `BROKEN`.

`CoworkerFillCheck run` covers the pick rule offline.

## Overlap

A widely used gameplay core mod (simler90's Gameplay Core Mod) replaces `Occupation.ChooseCoworkerFromSet`: it also takes the hired Sim out of the role he has. Its loop can hang like EA's. The first version of this fix ran its own loop and lost that step, so a merchant or bartender could hold a job and a role at once. Since 2026-12-22 (second version) the fix only cleans the set and calls the installed method, so the step stays. No code of the mod is used.
