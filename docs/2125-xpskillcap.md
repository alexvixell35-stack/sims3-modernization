# 2125: `xpskillcap` / `xpskillcaphh`: skilled active-career Sims get less job XP, not more

**Status:** built from code, not yet run in game. Default off. Counters 10450-10453 (`kCounterSlots` 10500).

## Bug [verified, decompiled + ilspycmd]
`XpBasedCareer.ApplyXpBasedCareerModifiers` runs on every active-career XP gain (`UpdateXp`). It starts a multiplier at 1, adds
each contributing skill's `XP_Gain_Multiplier_Contribution` for the Sim's level in that skill, then:

```
if (num > 1f + XpGainMultiplierFromSkillContributionMax) num = XpGainMultiplierFromSkillContributionMax;
```

The test caps the bonus at 1 + Max, but the assignment drops the 1. EA's ActiveCareers data: Max is 0.3 (default row), and each
skill adds 0 to 0.25 (0.15 at level 8, 0.2 at 9, 0.25 at 10). Only a career with two contributing skills can pass 1.3:
Firefighter (Athletic + Handiness). A firefighter with both skills at 9 (sum 1.4) gets job XP x0.3; with both at 7 (1.25),
x1.25. Raising the skills slows promotions by about 77%. Single-skill careers (Private Eye, Ghost Hunter, Interior Designer,
Stylist, Performance Artist) top out at 1.25 and never reach the branch.

## Fix (`XpSkillCap.cs`, rules in `XpSkillCapCore.cs`)
Swapped only when `xpskillcap` or `xpskillcaphh` is on at load (ApplyTuned). The hook recomputes EA's sum. When the cap branch
would fire, the result is xp x (1 + Max), times EA's Entrepreneurial Mind factor. Every other call runs the game's body
unchanged. The calls EA skips (`fromSkillGain` with `kApplyXpBonusFromSkillLevelToXpEarnedFromSkillGain` false) go straight
to the game. `xpskillcap` covers Sims outside the player's household, and `xpskillcaphh` covers the household, because career
XP is save data. No EA value is changed.

Counters: [10450] calls that hit the cap branch, [10451] fixed, [10452] household exempt (hh off), [10453] errors.

## Checks
- Offline: `node tools/selftest/xpskillcap/run.ts` (the rule truth table).
- In game: repro `xpskillcap-rules` (`XpSkillCapCheck run`, off/on). To prove it, give a firefighter Athletic 10 and Handiness 10
  and finish one call. Off: XP gain is x0.3 and 10450 stays at 0 (not swapped). On: 10450 and 10451 each go up by 1, and the
  gain is x1.3.

## Mod overlap
None found in NRaas or simler90 (grep for the method and the Max field).
