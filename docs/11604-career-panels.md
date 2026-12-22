# 11604. The career panels (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerPanelMinutes.cs`, checks in `CareerPanelMinutesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The cost was not measured. The counters say how often the pile was there; `CareerPanel`, the panel for ordinary jobs, takes itself off first and has no such pile.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `careerminutestack` | on | 103120 / 103121 / 103122 | the panel of a profession listens to the game minute once, and not at all when it is closed |
| `careerarrows` | on | 103123 / 103124 / 103125 | the arrow that points down is hidden together with the other three |

103126-103139 are spare.

## careerminutestack

- Cause: each time the panel is filled in it asks again to be called every game minute, and closing it takes back one of these requests.
- When: Self-employed Sims, professions, singers and students: every change of Sim and every career update while the panel is open adds one. The work per game minute grows until the game is closed, also with the panel closed; each call searches the window tree about ten times.
- Fix: all earlier requests of this panel are taken off before EA adds the new one, and all of them when the panel is closed or thrown away. While it is open it is updated every game minute as before.

## careerarrows

- Cause: the reset hides the arrow that points up twice and never the one that points down.
- When: A Sim whose performance went down: the arrow can stay on the panel of the next Sim.
- Fix: the fourth arrow is hidden too, in both panels.

## Overlap

- The lead "listener left after dispose" of the interface pass (`ui-1219` no. 2) is part of `careerminutestack`.
- Tiny UI Fix changes `CreateTooltip` and `UpdateDaysofWeek` of the same class; neither is hooked here. simler90's core mod does not change these classes.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
