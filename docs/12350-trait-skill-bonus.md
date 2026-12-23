# Learning bonuses of traits: Artistic and Virtuoso on every band instrument, Avant Garde (2026-12-23, built, NOT RUN)

`TraitSkill1223.cs`, slots 117991-117997. Hooks on `TraitManager.AddTraitSkillGainModifiers`, `RemoveTraitSkillGainModifiers`, `BandSkill.OnSkillAddition` and `SkillManager.GetSkillGainModifier`; the switches are read per call. EA's methods checked in IL.

How EA counts: practice points are multiplied by 1 + mood and moodlets + the Sim's stored sum for the skill + some traits (`Skill.ComputeSkillGainMod`). A trait's share in the stored sum is its tuned factor less 1.

## `bandtraitskill` (ON: EA bug fix)

- **Player sees:** a Sim who already plays piano, bass, drums or laser harp and becomes Artistic (+10 %) or a Virtuoso (+25 %) learns no faster there. One who loses the trait keeps the bonus for good. Guitar and xylophone follow the trait.
- **Cause:** `BandSkill.OnSkillAddition` gives the share to whichever of the five instruments is learned. The code for a trait gained or lost in play names guitar and xylophone only (Virtuoso's tuning comment still says "currently only Guitar").
- **Fix:** after EA's own step, the same share (EA's Guitar values, as in `BandSkill`) is given or taken for the other four, only on instruments he has learned. For the rest EA gives it when he learns them.
- **Once each:** nothing is added when the share is in the sum already, nothing is taken when it was never given. That can be told when the rest of the sum is known: moodlets and a vampire's nights change every musical skill alike, learned or not, so an instrument he has not learned shows them. Every level of Logic leaves +0.033 (shipped) on each skill he has at that moment, for good; that is counted too, at most as many steps as he has levels. If it can't be told, or two answers fit, the share is given or taken plainly, as EA does for the guitar.
- **Sums built anew:** NRaas's reset of a Sim empties the sums, runs the traits' step (now with ours) and then EA's learning step again for every skill he has. The share that is in already is then taken off again, so each instrument has it once. For guitar and the other skills with both steps NRaas still ends with it twice, as before (not ours, not changed).
- **Old saves:** after a load, once for every Sim in the world: a sum that holds the wrong ones of the two shares is set right. Left alone: sums with anything else in them, Sims who play all four instruments with something on each (nothing to compare with), Sims with a reward that swaps a trait or boosts a skill for a while (EA leaves the sums alone during a swap), and Sims who are not in the world. Guitar and xylophone are not repaired.
- **Downside:** a Sim who has lost the trait loses the bonus he kept.
- **#1471 (`traitskilldouble`):** no shared method. It handles a share given by the trait first and by the skill later: guitar and xylophone. This fix never gives a share for an instrument not learned, so that can't happen for the other four; the guitar is not touched here.

## `avantgardeskill` (OFF: our reading of a tuning value, and it takes speed from the player)

- **What the player gets today:** the shipped factor is 15, so +14: 15 points where another Sim gets 1; in the best mood 15.5 against 1.5. It applies to Sims who got the trait in play. EA's code gives the bonus to a trait chosen in Create a Sim only if the Sim's table of bonuses is still empty at a load.
- **Why we read it as 15 %:** the code default is 1.15, the comment says "above 1.0", the twin for Bot Fan ships 1.15, and the two neighbours in the file (5 and 15) are percent. Against: 15 is what EA shipped, and no text gives a number.
- **Switched on:** a value above 10 (**a limit of ours**) counts as percent, 15 as 1.15. Only what is read changes; the sum in the save stays EA's. So it works at once for every Sim who has the bonus, and switching off or removing the mod gives EA's value back. The skill meter's glow follows. No tuning file changes.

## Tests

Queue `traitskill-1223`: `bandtraitskill-force`, `avantgardeskill-force`, `traitskill1223-saveload` (`verdict: HEALED`). Off = BROKEN, on = FIXED; "setup:" is no verdict. The first also builds the sums anew in NRaas's order; the save test also has sums that must stay: 0.7 of something else, three levels of Logic (0.099, close to Artistic's 0.1) and a right laser harp. Not covered: Artistic, drums with the trait, both traits at once, a swapped trait during a load, NRaas itself, vampires and moodlets, elixirs and the midlife crisis themselves (they call the same `AddTrait` / `RemoveTrait`).
