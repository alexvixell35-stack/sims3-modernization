# 2167: tired Sims dive, slide, snorkel and climb into pools on their own (poolswimtired)

Status: built from code, default **ON** (user rule 2026-12-22 for water / swim / dive fixes), **not yet run in game**. Switch `poolswimtired`, tuning `kPoolSwimTired`. Counters 98070-98075 (block 98070-98077, `fixes-98070`, `kCounterSlots` 98078). Lead A5 of the 2026-12-22 water / boats code read. Sibling: `oceanswimtired` (docs/2690, branch `fix/oceanswimtired`), the same guard for the ocean swim under its own switch.

## 1. EA code [verified, decompiled + ITUN]

- `GetInPool.Definition.Test` refuses an autonomous Sim that has `Fatigued`, `Exhausted` or `ExhaustedPet`.
- The reason is in `SwimmingInPool.StartSwimmingUpdates`: an Exhausted swimmer is set Fatigued, and a Fatigued swimmer gets the drowning timer.
- `DivingBoard.Dive.Definition.Test` and `WaterSlide.Slide.Definition.Test` test only Hydrophobic (autonomous) and the stolen-clothes outfit. Their ITUN has no ExcludingBuff. Both interactions end in `SwimmingInPool` and push `SwimAround`.
- `PoolLadder.GetInPool.Definition.Test` is the same code; its ITUN excludes `Fatigued` but not `Exhausted`.
- `Snorkeling.Definition.Test` returns true; its ITUN has no exclusions.

Effect: a tired Sim that EA keeps out of the pool by the edge walks in over the board, the slide or the ladder, or starts snorkeling, then goes Fatigued in the water.

EA's evident intent: tired Sims do not choose to swim.

## 2. Fix

After EA's pass, an **autonomous** test of those four is refused for a Sim with one of EA's three buffs (`FgpRefuse`).

- Dive, Slide and the ladder: the call is added to `simbotwatergate`'s existing hooks on the same `Test` methods (SimbotWater.cs), so each method keeps one swap.
- Snorkeling: its `Definition.Test` is swapped here.

A player order is never touched. All Sims, household included, as EA's own `GetInPool` test: the fix only removes an autonomous choice.

A grown mermaid is left out while `mermaidnodrown` (docs/7003, own branch) is on: EA lets swimming not tire her, and with that switch a tired one does not drown (corrected 2026-12-22). Without it she is refused like everybody, because then she does drown.

Counters:

- 98070 Dive refused;
- 98071 Slide refused;
- 98072 Snorkeling refused;
- 98073 pool ladder GetInPool refused;
- 98074 would refuse with the switch off;
- 98075 errors.

Check: `PoolSwimTiredCheck run|result`. `result` logs one line to ts3native.log.

## 3. Forced repro

`poolswimtired-force`, queue `tools/harness/queues/force-poolswimtired-1222.json`. Agent step `poolswimtired_force`, per arm: the active Sim gets EA's Exhausted buff, then each `Definition.Test(sim, target, autonomous: true)` is called once. Objects the world lacks come from the Buy catalogue and stay out of the world (the tests never read the target).

- Off: all tests pass, 98074 up once per test: BROKEN.
- On: all refused, 98070-98073 up: FIXED.

Built, passes the offline checks, not yet run in game.

## 4. Where results differ from EA

A Fatigued or Exhausted Sim no longer picks Dive, Slide, Snorkeling or the pool ladder on its own. Nothing else changes.

## 5. Works with, overlap

- `simbotwatergate` / `hydrophobicwaterplay` (docs/2025) share the three hooks; both rules are "refuse after EA's pass", in any order.
- `poolsafelatch` (docs/2148) and `slideloungerwait` (docs/2147) hook other methods of the slide and board.
- No NRaas, zoezoe or other third-party code was used.

## 6. Larger worlds

No table, no scan: one buff lookup per passing autonomous test.
