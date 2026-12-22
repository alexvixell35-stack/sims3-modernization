# 3206: desire slope kept per commodity (desireslope)

2026-12-22. Decompiled code only. Built, NOT RUN in game. Default ON. Counters 32864-32868 (block `fixes-32864`,
32869-32871 spare). Code: `mods/ts3fixes/src/DesireSlope.cs`, check `DesireSlopeChecks.cs`, repro `desireslope-force`,
queue `tools/harness/queues/force-desireslope-1222.json`.

## Cause

`InteractionScorer.HowMuchCommodityChangeIsDesired(c, change)` runs for every output of every scored pair. Each call
does three things:
1. a desire-map lookup;
2. `Commodities.GetValue(actor, c)`;
3. the desire curve's `GetDYFromDX(value, 100 - value)`, which walks the curve points.

It then returns `slope * change * 0.005`, with one special case: slope 0 for Energy at bedtime returns
`kDesireToGoToSleepWhenSleepy` [verified]. The slope depends only on the commodity and the actor's current value, not
on the pair. Lead C7 puts the commodity part at about 22 samples inside the base scoring path [measured, docs/97 rows].

## Fix

The swap keeps the slope per (scorer, commodity) for the current sim tick (`SimClock.CurrentTicks`), on the sim thread
only. The game's Mono has no thread statics, so other threads, such as the AutShadow worker, take the chain unchanged.
The answer is EA's `slope * change * 0.005`. A commodity without a desire returns 0, as in EA.

**Chaining with AfxDesireHook.** AutonomyFix's `AfxDesireHook` (docs/2034, `bedtimeenergydesire`) is installed earlier on
the same method, so this swap wraps it. The one case it adjusts (Energy at slope 0, EA's bedtime constant) always goes
down the chain (`DesireOrig`: AfxDesireHook, then EA's body). Both swaps therefore keep working in either install order.

**Gain:** not measured. The sim-thread test is one icall per call, so the forced repro times both arms on the same
calls; if the on arm is not faster, the switch should be turned off. The switch is re-read every 256 calls.

## Switch and counters

| switch | tuning | default |
|---|---|---|
| `desireslope` | `kDesireSlope` | ON (performance beyond EA; same slope within a tick) |

| slot | counter |
|---|---|
| 32864 | memo answers |
| 32865 | computed |
| 32866 | chained (Energy at slope 0) |
| 32867 | would (switch off) |
| 32868 | errors (the chain runs) |

## Proof plan

The forced repro uses the active Sim's scorer: 500 rounds over six commodities, all within one tick, timed. Every
answer is compared with EA's formula over EA's own desire map.

| arm | expected |
|---|---|
| off | `same answer True ... verdict: BROKEN` (would +3000) |
| on | `same answer True ... verdict: FIXED` with lower us |

Not run in game yet.
