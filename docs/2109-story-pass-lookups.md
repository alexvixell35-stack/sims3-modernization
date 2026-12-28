# 2109: story progression's look-ups in our own fixes

2026-12-28. Three of our own fixes made the daily story progression pass slow. No switch and no answer changes.

**How it was found:** the script thread was sampled for 25 minutes in Bridgeport (70,977 samples, all fixes on). Story
progression's pass took 35 ms of every second on average, and in bursts the whole thread for several seconds. Time that this
task takes is time every other Sim waits for its next step. Three functions of ours stood out:

| Function | Fix | Time in 25 minutes | Busiest second |
|---|---|---|---|
| `SpnHumans` | `occultpopdenom` (docs/2043) | 17.3 s | 595 ms |
| `TjbSkillsElsewhere` | `townjobs` (docs/12385) | 12.2 s | 595 ms |
| `TwmNraasOn` | `townmatch`, `townjobs` (docs/12385) | 3.6 s | 191 ms |

## 1. `TjbSkillsElsewhere`: a search of the `Fixes` class for every career

`TjbFit` asks for each career of a draw whether `spcareerskill` is in the build. It did so with
`typeof(Fixes).GetField("sCzSwapped")`. That class has thousands of fields and Mono's `GetField` walks them, so one draw
spent 11 ms on one question whose answer never changes. The field is now looked up once.

## 2. `TwmNraasOn`: every loaded assembly for every pick

Each pick of a second Sim and each job draw walked all loaded assemblies and built an `AssemblyName` for each, to see if
NRaas StoryProgression is there. Script mods only load with the game, so the answer is kept after the first question.

## 3. `SpnHumans`: every Sim of the town, 24 times for every action

EA scores a story action with `Demographics.CalculateNewError`. Each occult share is read four times there (value and error,
before and after), so the six shares cost 24 reads. For each read EA's getter lists every human of the town only to divide by
their number, and our fix then walked every household again.

- The walk is kept for one game tick (and while the number of households is the same). All reads of one scored action are in
  the same tick. Until the next tick the number can miss a Sim that the same pass has just made; it only weights a random choice.
- The occult count is read from the demographic's own field (`mVampiresInWorld` and its five siblings), so EA's getter and its
  list are not needed any more. The six getters are the same in EA's dll and in simler90's core. If a field is missing, or
  anything throws, EA's getter runs. The share is the same number as before.

## 4. Test

Run spl-1228a, 2026-12-28, Bridgeport (`Baseline-BP-Spring`), game paused, the "+fixes" build of simler90's core loaded; the
same build with and without this change:

| | before | after |
|---|---|---|
| one job draw (`GetJob.ChooseRandomCareer`, 10 Sims, twice) | 11.2 to 11.7 ms | 0.6 to 0.9 ms |
| one read of an occult share | 54 to 62 us | 1 us |
| one read of all 31 demographics | 360 us | 73 to 80 us |
| occult shares (werewolf, fairy, witch, mermaid) | 0.327272654, 0.545454502, 0.763636351, 0.763636351 | the same |

Repros passed with this change: `townjobs-force`, `townmatch-force` (run spl-1228b) and `spawnpop-check` (9 of 9 hooks, 0 errors).

## 5. Not covered

`ElderDensityDemographic` builds the same list four times for each scored action. The other parts of the pass (cloning the
demographics, looking for a second Sim) are EA's and are not changed here.
