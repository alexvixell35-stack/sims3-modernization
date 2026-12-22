# 11204. Weather asked in the right place (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PoolWarm.cs`, checks in `PoolWarmChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, action tuning]: `WinterAppropriateness` advertised -200 for "get in the pool", "dive", "slide" and "play in the waterfall". The need exists only in winter.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `poolwarm` | on | 99070 / 99071 / 99072 | in winter Sims swim by own choice in a pool that is inside |
| `umbrellasky` | on | 99073 / 99074 / 99075 | the umbrella test looks at the sky before it searches the inventory |

99076-99089 are spare.

## poolwarm

- Cause: in winter EA takes 200 points from swimming, diving, the slide and the pool waterfall, wherever the pool is.
- When: An indoor pool in winter: nobody swims in it unless the player says so, at home and at the gym.
- Fix: for a pool, diving board, slide or pool waterfall that is not outside, winter counts for nothing. Everything else in EA's score stays: fun, skill, Loves to Swim, the cold water, parties. A pool outside keeps the full penalty. Orders of the player are not scored and do not change.

  The number itself is not changed: EA keeps one entry for all pools, so the fix sets it to EA's value or to zero right before EA scores that one pool.

## umbrellasky

- Cause: for every standing or walking Sim outside EA searches his inventory for umbrellas first and asks for the weather afterwards.
- When: Every walk outside, all year with Seasons. At night, in snow and under clouds the answer is always no.
- Fix: when it is night, snowing, foggy or cloudy the answer is no before the inventory is searched. In rain, hail and sunshine by day, for vampires, and when an umbrella was already promised to the Sim, EA's whole test runs. The result is the same. One difference: Sims with certain traits do not draw a random number in weather in which the answer is no anyway, so the order of later random numbers shifts.

## Overlap

- `simbotwater`, `poolnolane`, `poolfailmemo` hook the same pool tests; all call the original.
- `vampumbrella` (#1658) hooks the second half of the umbrella test. Vampires never take the short way here, so it works as before.
- docs/data/mod-method-diff.csv: simler90's core mod changes none of these methods. Its players see the same.

## Looked at and left alone

- Cold nights in spring and fall: EA has no penalty then, because the need "winter" does not exist outside winter. A new one would need a weight EA never gave, so it stays as it is. Sims who get cold still leave by EA's own rules.
- The slippery slide on the lawn (-500 in winter): it is always outside.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
