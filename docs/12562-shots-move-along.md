# 12562. Flu and allergy shots are lost on a move (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds.cs`, check in `SmallFindsChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`HealthManager`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `shotmove` | on | 120547 / 120548 / 120549 | flu shot, allergy shot, last sickness and last allergy haze go along to another town and the library |

## Cause

- `HealthManager.ExportContent` writes the allergy type only, and `ImportContent` reads only that. The dates of the flu shot, the allergy shot, the last sickness and the last allergy haze stay behind.
- After a move to another town, or out of the library, all four read "never": the shot is gone, and the pause EA keeps after a sickness or a haze is over at once.

## Fix

- Two hooks, after EA's export and import. One key of ours, `ts3fixes.ShotMove.TicksAgo`, holds four numbers: how many ticks ago each was, -1 = never. The clock of the new town may start anywhere, so no dates are written.
- Written only when at least one of the four is set. Key missing (exported without the fix): EA's behaviour. EA's reader looks keys up by name, so the data loads without the fix too.
- Ordinary saves of a town are not touched; EA stores the dates there itself.

## Not covered

- A real move between towns and a real library copy: NOT tested, also not by the repro below.
- Shots lost in an earlier move do not come back.

## Test

Repro `shotmove-force`, queue `tools/harness/queues/force-shotmove-1227.json`. A scratch `HealthManager` gets three dates, the fourth stays "never". EA's own export and import run through EA's property stream into an empty one, all in one command; the Sim's own data is not touched.

- off: 0 of 3 dates kept: `verdict: BROKEN`
- on: 3 of 3 kept, the fourth stays "never": `verdict: FIXED`
