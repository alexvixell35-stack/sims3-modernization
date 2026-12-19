# 2102. Tomb trap Disarm ignores Handiness (trapdisarmskill)

2026-12-19. Static (ilspycmd IL + decompiled C#), built, default off, **not yet run in game**. Native code untouched.

## 1. The bug [verified, IL]

`TombTrap+Disarm.Run` (World Adventures tomb traps, floor and wall) picks the outcome of a disarm before the progress loop:

- `Skill.GetSkillLevel(Actor, SkillNames.Handiness)` is called and its result dropped (IL `call GetSkillLevel` then `pop`);
- the fail chance is `MathHelpers.LinearInterpolate(0, maxHandiness, kChanceToFailDisarmingForHandinessLevel0, kChanceToFailDisarmingForHandinessLevel10, 2)`: a constant `ldc.r4 2` is the input, not the level.

With the code defaults (0.5 at level 0, 0.01 at level 10, max 10) every Sim fails about 40% of disarms (20% with Sands of Understanding), so Handiness never helps, while the two tunables are named for the level and the same file's inspect time and `DiveWell.Dive` feed the read level into the same call. A failed disarm flares the trap at the Sim (fear moodlet, trap stays armed).

## 2. The fix

`trapdisarmskill` (`kTrapDisarmSkill`, off; `TombTrapDisarm.cs`, hook `TdsHook` on `Disarm.Run`): a copy of `Run` with EA's steps in EA's order and the same yields; changed only: the input of the interpolation is the Handiness level. Tunables are read live, so tuning mods still apply. No teleport, fake or save change, so it applies to every Sim (no `hh` twin; CLAUDE.md household rule).

Counters 10100-10103: disarms rolled with the level / left to EA (switch off) / errors / rolls where the level moved the chance by more than 0.05.

Check: `Ts3Fixes.Fixes.TrapDisarmSkillCheck` (`run`: EA's chance against level 0 and level 10 with the live tunables, the switch decision and the live members; `result`: counters). Repro: Egypt/China/France tomb, a visible armed trap, Handiness 10 Sim, Disarm 10 times: off ~4 flares, on ~0.

## 3. Leads in the same method (not built)

- Hazmat lifetime reward: `if (TombStats.IsHazmatSim) mTimeBeforeStoppingDisarm *= kHazmatSimSetOffTrapMultiplier` runs before `mTimeBeforeStoppingDisarm` is set on every path, so the 0.8 multiplier never applies. Intent (fail chance or disarm time) is not settled by the code; the copy keeps EA's no-op.
