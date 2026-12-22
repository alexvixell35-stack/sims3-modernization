# 2690. Tired Sims refused the autonomous ocean swim (oceanswimtired, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oceanswimtired` (tuning `kOceanSwimTired`), default ON (water / boats /
swim rule of 2026-12-22: bugs and improvements here ship ON, each behind its own switch). Source
`mods/ts3fixes/src/OceanSwimTired.cs`, check `Fixes.OceanSwimTiredCheck run|result` (`OceanSwimTiredChecks.cs`).

## Cause

- [verified, decompiled `Sims3.Gameplay.Pools.GetInPool`] the pool's autonomous entry refuses a Sim with Fatigued,
  Exhausted or ExhaustedPet when the pick is autonomous (`GetInPool.Definition.Test(ref parameters, ...)`).
- [verified, extracted ITUN, not committed] `GetInPool+Definition` also carries `ExcludingBuff Fatigued`.
- [verified, decompiled `SwimAroundInOcean`, extracted ITUN] `SwimAroundInOcean` is added to every Sim
  (`Sim.AddSoloInteraction`) and its ITUN disallows user-directed use, so it is the ocean's autonomous entry. Its
  `Definition.Test` checks only the beach lot (`CommercialLotSubType.kBeach`), the nearest swimming point and its distance
  (`kMaxDistanceBeachFromOcean`), and pond state; the ITUN excludes only the Hydrophobic trait. No buff check.
- [verified, decompiled `SwimmingInPool.StartSwimmingUpdates`, `BuffFatigued`] in the water an Exhausted Sim's Fatigue is
  set to -100, which gives Fatigued; `BuffFatigued.OnAddition` adds Drowning while the posture is `SwimmingInPool`, and the
  Fatigued timeout set by `SetDrowningDeathTimerOnFatiguedBuff` kills the Sim by drowning in the water.
- Effect: an exhausted Sim on a beach lot can choose the ocean by itself and starts drowning at once; the same Sim is
  refused at a pool.

## Fix

A swap of `SwimAroundInOcean.Definition.Test(Sim, Sim, bool, ref GreyedOutTooltipCallback)` with an original stub. After
EA's test passed, an autonomous offer for a Sim that is not yet swimming (`Posture is SwimmingInPool` keeps EA's answer:
EA's pool `SwimAround` has no such check either) and has Fatigued, Exhausted or ExhaustedPet is refused, the buff list of
`GetInPool`. No EA tuning value changes.

- Player orders: never touched. They reach the ocean through Swim Here and other interactions; this test is only offered
  autonomously, and the hook acts only when `isAutonomous` is true.
- Scope: all Sims, household included. It is EA's own entry rule for pools (GetInPool refuses household Sims the same way),
  not a teleport, fake, skip or save change (AGENTS.md, docs/1024). Counters split NPC and household.
- Mermaids: a grown mermaid is left out while `mermaidnodrown` (docs/7003, own branch) is on. EA lets swimming not tire her, and with
  that switch a tired one does not drown, so the rule has no reason for her (corrected 2026-12-22). Without that switch she is
  refused like everybody, because then she does drown.
- Runtime: the hook goes in only when the switch is on at load. Flipped off later, it keeps EA's answer and counts "would".
- Cost: one buff lookup, only after EA's own test passed for an autonomous pick (beach lots only).
- Unbounded worlds: per-Sim work only, nothing tied to world size.

## Siblings checked (ocean / boat entries that put a Sim into `SwimmingInPool`)

- `SwimHere` (all definitions), `SwimHereWith`, `DoggySwimHere`: Terrain-hit or Sim-targeted, offered to the player or
  pushed by other code; autonomy does not score a terrain point for them. Not the same shape, not changed.
- `Boat.GetOutOfBoat.GetOutIntoWaterSingleton`: pushed by `SwimmingInPool`, `SittingInBoat` and `WindSurfboard` as a
  transition, not an autonomous pick. Not changed.
- `Terrain.PlayInOcean` / `GoAndPlayInOcean` / `JoinOcean`: wading in 0.2-1 m of water, not `SwimmingInPool`. Not changed.
- `Ocean.AutonomousSplash`: Sim already in the water. Not changed.
- Listed, not built: `DoggySwimAround` is pushed by `SwimmingInPool` for a dog already in a pool (pool, not ocean);
  `WindSurfboard.GoWindsurfing` is autonomous and drops a Sim into the sea on a fall (boat activity, other shape).
- Pool-side siblings (DivingBoard, WaterSlide, Snorkeling, PoolLadder) belong to another fix (lead A5) and are not touched.

## Overlap

No existing ts3fixes switch hooks `SwimAroundInOcean`. `boatstaleswimmer`, `safespotpool` and the lifeguard switches act
after a Sim is in the water; this fix acts before entry.

## Counters

| Slot | Meaning |
|------|---------|
| 28950 | refused, NPC |
| 28951 | refused, household or selected Sim |
| 28952 | would: refusal case seen with the runtime switch off (EA's answer kept) |
| 28953 | errors (EA's answer kept) |

## Proof status

Forced repro `oceanswimtired-force`, queue `tools/harness/queues/force-oceanswimtired-1222.json` (Baseline-IP-Spring). The
agent step `oceanswimtired_force` teleports an NPC to a beach community lot with EA's Teleport Me Here, makes it Exhausted
and calls EA's own SwimAroundInOcean definition test with autonomous true, off then on. Off must show `would` 28952 up and
the test passing (BROKEN), on `fixed` 28950 up and the test refused (FIXED), errors 28953 at 0. Built from code, not yet run
in game.
