# 2562. Celebrity-lot gate: a pet vouches for the visitor (celebgatepet, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `celebgatepet` (tuning `kCelebGatePet`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/CelebGatePet.cs`, check `Fixes.CelebGatePetCheck run|result`
(`CelebGatePetChecks.cs`).

## The bug

- [verified, decompiled `Lot`] `CommonVisitTest` refuses a visit to a celebrity lot that has no NPC party unless
  `CanVisitCelebrityLot(visitor)` is true (tooltip "PrivateCelebrityLot").
- [verified] `CanVisitCelebrityLot` needs an electronic gate on the lot and then loops over `Household.AllActors`.
  A member that `IsAtHome` and is not `ChildOrBelow` vouches for the visitor:
  - at once when the visitor works at the lot during work hours;
  - otherwise when its `Liking` toward the visitor beats the gate's `MinVisitRelationship`.
- [verified, decompiled `Household`] `AllActors` is `Members.ActorList` = `AllAnimalsMask | HumanAgeMask`, so it holds
  pets. Adult and elder pets are not `ChildOrBelow`.
- [verified, decompiled `ElectronicGate`] EA's in-world gate ring applies the same rule over `household.Sims` (humans)
  with `TeenOrAbove`.
- Effects:
  - A Sim who is friends only with the celebrity's dog passes the gate test, both for autonomy and in the visit menu.
  - A Sim who works at the lot passes as soon as any adult pet is home, even with no human home.

## Fix

A swap of `Lot.CanVisitCelebrityLot`. When EA's answer is true, the hook asks the same question over `Household.Sims`
(EA's loop on the human list, EA's gate value read at use) and returns that answer. EA's false stays false, because the
human list is a subset of `AllActors`.

- Player orders: this is EA's availability test for the Visit interactions. A visit already ordered is never cancelled
  or redirected. With the switch on, the Visit option shows EA's "private celebrity lot" tooltip in the pet-only case,
  as EA's gate ring already does.
- Scope: all Sims (a test, not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
- Cost: the hook goes in only when the switch is on at load; the second loop runs only when EA's answer is true.

## Counters

| Slot | Meaning |
|------|---------|
| 13520 | pass refused (only a pet vouched) |
| 13521 | errors (EA's answer kept) |
| 14380 | would: only a pet vouched with the switch off (EA's pass kept) |

## Proof status

Forced repro `celebgatepet-force`, queue `tools/harness/queues/force-celebgatepet-1221.json` (Baseline-BP-Spring).
The agent step `celebgatepet_force` takes a gated home, gives its grown pet Liking above the gate minimum and keeps every
human at or below it, then calls `CanVisitCelebrityLot` for the active Sim. Off: pass, `celebgatepet_would` (14380) counts.
On: refused, `celebgatepet_fixed` (13520) counts; `celebgatepet_errors` (13521) stays 0. Built from code, not yet run in game.
