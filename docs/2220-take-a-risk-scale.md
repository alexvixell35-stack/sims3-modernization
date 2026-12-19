# 2220. Political "Take a Risk" always fails (`takeariskscale`, `takeariskscalehh`)

2026-12-19, decompiled + shipped tuning XML, built from code, not run in game. Default off. Counters 12100-12102 (block
12100-12149, reservation `fixes-12100`). Code: `mods/ts3fixes/src/TakeARiskGuard.cs` (the existing `takeariskguard` hook),
rule `TakeARiskScaleCore.cs`, self-check `tools/selftest/takeariskscale`. Found by the `roll-scale-mismatch` check of
`tools/static/ea-shapes-1219.py`.

## 1. Bug [verified, decompiled + tuning XML]

`Political.PoliticalTakeARisk` is the result of the political career's "Take a Risk" work tone. It draws
`RandomUtil.GetFloat(1f, 100f)` and walks four outcomes:

| Outcome | Test | Effect |
|---|---|---|
| 1 Research | `n < kChanceRiskOutcome1` | notice, `ShouldPromote = true` |
| 2 Proposal | `n < o1 + o2` | notice, boss liking `+kRiskImproveBoss` |
| 3 Brown-nose | `n < o1 + o2 + o3` | notice, boss liking up, every co-worker's liking down |
| 4 Proposal fail | otherwise | notice, boss liking `kRiskHurtBoss`, every co-worker `kRiskHurtCoworkers` |

The shipped `Sims3.Gameplay.Careers.Political` tuning gives `kChanceRiskOutcome1..4` = 0.1 / 0.3 / 0.4 / 0.2, each with
the comment "Range:0-1f". The four values sum to 1, so they are probabilities. The code defaults are the same. The draw is
never below 1, so it is never below 0.8 either. Outcomes 1-3 never run, and every Take a Risk ends in "Proposal fail": the
boss and all co-workers like the Sim less, and the tone never gives the promotion flag that EA's tuning puts at 10 %. The
player sees the tone fail every time.

## 2. Fix

`takeariskguard` (docs/529 §4, default on in release) already replaces `PoliticalTakeARisk` with a hook that runs EA's
outcomes, using the same draw, notices and tunables. It only skips a liking update whose relationship is null. The hook
is installed at load whatever the switch says, and it reads its switches at run time.

The fix adds a new switch to that hook. When it is on for the career owner's scope, the hook compares the draw with the
chances times `TakeARiskScaleCore.Scale(o1..o4)`. The factor is 100 when every chance is between 0 and 1 and they sum to
at most 1, which is EA's shipped scale. For any other tuning it is 1, so EA's comparison stays unchanged, for example
when a mod has already retuned the chances to percents. With the fix, outcomes 1-4 come up about 9 / 30 / 40 / 20 % of
the time over EA's 1-100 draw. No tuning value changes. If a tunable is missing, or the hook errors, EA's own method
runs (`[12102]`).

Scope: the outcome changes saved relationship values and the career's promotion flag.
- `takeariskscale` covers careers owned by Sims outside the active household.
- `takeariskscalehh` covers the active household's Sims, and Sims of unknown scope (no household, or no active household).

Counters: `[12100]` draws scaled, `[12101]` of them for a household career, `[12102]` errors.

## 3. Proof status

Built, not run in game. The self-check (`node tools/selftest/takeariskscale/run.ts`) sweeps EA's draw. With EA's
comparison, 100 % of draws give outcome 4. With the scale, the split is 900 / 3000 / 4000 / 2001 of 9901 draws. The
self-check also covers the tuning guards and the scope, and it kills 6 of 6 hand mutants. No harness repro runs the tone
(see the fix-repro-check exemption). An in-game check would push the tone on a political career at a set seed and read
`[12100]` and the outcome notices.

## 4. Overlap

None known. The converted IL patch set (docs/521) does not touch `PoliticalTakeARisk`. No NRaas or other mod source here
changes it.
