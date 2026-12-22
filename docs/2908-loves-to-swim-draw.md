# 2908: Loves to Swim (and Mermaid) trait commodities without motive tuning (`lovestoswimdraw`)

Status: decompiled, trait / Motives / ITUN XML read, built, NOT RUN in game. Branch `fix/lovestoswimdraw`. Counters 30630-30633
(block 30630-30649).

## Bug (verified in code and data)
- `Motives.CreateMotive(sim, scorer, commodity)` does nothing when `Sim.GetMotiveTuning(commodity)` is null. The per-Sim table
  (`Sim.UpdateMotiveTunings`) is built from `MotiveTuning`'s static table, which `MotiveTuning.LoadTuning` fills from the Motives XML.
- The LovesToSwim trait row names `TraitLovesToSwim`; the commodity is in `CommodityLists.AllMotives`; six ITUNs advertise it at 200
  locked (SwimAroundInOcean, ScubaDive, SwimHere SkinnyDip, SwimAround, GetInPool, Sim.GoSwimming). The Motives XML has no
  `TraitLovesToSwim` entry, so the motive is never created and the advertisers score nothing. Effect: Loves to Swim Sims do not swim
  more on their own; the trait only gives moodlets and the skill bonus.
- Same gap with an advertiser: `TraitMermaid` (MermaidHiddenTrait row; OccultMermaid.ShowHiddenCay, 200 locked).

## Fix
`lovestoswimdraw` (tuning `kLovesToSwimDraw`, default ON: EA's intent, the advertisers are EA's and tuned). At app startup (ApplyTuned)
and at every world load, for each commodity without a tuning, a tuning is registered in MotiveTuning's table: a runtime copy
(MemberwiseClone of every entry of the template's list) of an EA tuning of the same kind of trait with only the commodity changed. No number is ours and no EA tuning changes.
- TraitLovesToSwim <- TraitAngler: the "likes an activity" template that 76 EA trait tunings share (not universal, intensity 50,
  fixed decay 8, initial -100, desire curve (-100,0) (0,1) (100,1)).
- TraitMermaid <- TraitFairy: the occult hidden-trait template EA uses for TraitVampire, TraitFairy and TraitWitch.
- The commodity type is registered as EA's loader does (`Commodities.NewType(kind, 1, Min, Max, 0, true, -100, 100)`) when missing.
- Instantiated Sims with the trait get EA's motive (per-Sim tunings refreshed first). New traits and instantiations use EA's path.
- A switch turned off at runtime takes the tunings this fix added out again (forced repro). A saved motive whose tuning is gone is
  dropped by EA's `Motives.OnLoadFixup`, so removing the mod is safe. All Sims (EA bug fix).

Counters: 30630 tunings registered, 30631 Sims given the motive, 30632 would (tuning absent or taken out, switch off), 30633 errors.

## Not built
- `sailordraw` (I2, Sailor boat draw): TraitSailor has no ITUN advertiser at all, so a draw needs an invented advertiser value; skipped.
- SkillScubaDiving (UnderwaterCave.Explore), SkillFirewalking (FirewalkPit.Firewalk), SkillBugEating (3): EA's skill commodity tunings
  have intensity 0, so the skill template would draw nothing and a trait template would be a guess; left as leads.
- ServobotAbilityToLearn: no advertiser.

## Efficiency
No efficiency change: the work runs once per startup and world load (two table entries, one pass over Sims).

## Proof
- Self-check `Ts3Fixes.Fixes.LovesToSwimDrawCheck("run")`: decision rows, per commodity whose tuning is there, the template and Sims
  holding the trait without the motive.
- Forced repro `lovestoswimdraw-force` (queue `force-lovestoswimdraw-1222.json`): the table synced to the runtime switch, then EA's
  own AddElement(LovesToSwim) for an NPC; off = no motive (would 30632), on = EA's motive (fixed 30630), errors 0, switch read back.

## Pre-mortem
- A mod that adds its own TraitLovesToSwim tuning: the fix sees a tuning and does nothing.
- More swimming autonomy is EA's tuned behaviour (same 200 locked weight as other trait advertisers); it is not a tuning change.
- Overlap: lovestoswimscuba (docs/2027) is the scuba skill modifier only; no NRaas or other third-party code used.
