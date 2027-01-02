# 2317. The Liquid Job Booster makes a good worker slower

Switch `jobboost`, on by default. Code: `mods/ts3fixes/src/JobBoost.cs`.

## What the player sees

A Sim with a good mood and high skills drinks the Liquid Job Booster before work. The performance bar then rises slower than without it.

## Cause

`Career.UpdatePerformance` adds up the rate for an hour: up to 14 for mood and skills, then the bonuses for the work tone, the trait Multi-Tasker, a
degree and meditation. With the moodlet of the elixir it throws the sum away and takes `MaxPerfFlowPerHourMaxLevel`. That is the full rate of a level
10 job, 8 in most careers and 6 in the Military. At level 1 to 9 the full rate is 14.

## Fix

After EA's code, the rate becomes the full rate of the Sim's own level plus the bonuses, as if the Sim did everything right. It is never
lowered. A Sim who works badly gets the full rate too, as EA meant it. A Plumbot with the efficiency chip keeps EA's value.

At level 10 the full rate is still 8 or 6, and only the bonuses are added back.

## Test

`jobboost-force`, Steam 1.67, simler90's core loaded (it does not change this method). EA's own hourly update for a household Sim at level 1, with the tone bonus of 5.

| career | works well, no elixir | with the elixir, off | with the elixir, on |
|---|---|---|---|
| Medicine | 18 | 8 | 18 |
| Business | 19 | 8 | 19 |
| Military | 19 | 6 | 19 |

The test sets the Sim as at work and the mood and skill average by hand. A full work day was not played, and level 10 was not tested.
