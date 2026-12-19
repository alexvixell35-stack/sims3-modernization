namespace Ts3Fixes
{
    // Game-independent rule of LtrTraitMult.cs (docs/2184). Self-check: tools/selftest/ltrtraitmult.
    public static class LtrTraitMultCore
    {
        // Who gets the fix: relationships with an active-household Sim under the hh switch, all others under the base switch.
        public static bool Want(bool player, bool on, bool hhOn)
        {
            return player ? hhOn : on;
        }

        // The factor the hook puts on the change before EA's LongTermRelationship.UpdateLiking runs, so that EA's own
        // multipliers land on the product EA's tuning describes. Every multiplier EA applies is a plain product, so a
        // positive factor keeps EA's sign test (change > 0) and everything else EA does.
        //   aHero / bHero: Sim A / Sim B has Office Hero and the other is on its coworker list; EA tests A only.
        //   heroMult: OfficeHeroRelationshipMultiplier on a gain, ...MultiplierLoss on a loss (EA picks the same way).
        //   nurture / nanny: EA's Nurturing / Super Nanny test (either Sim with the trait, the other a teen or younger);
        //     their tunings are gain multipliers ("LTR value increase", "Gains LTR faster"), EA applies them to losses too.
        //   aBot / bBot: Sim A / Sim B is a Bot Fan and the other a Plumbot; EA tests A only and on losses too
        //     ("relationship gain for bot fan sims").
        // Any multiplier that is not a positive finite number: 1 (EA's result).
        public static float Factor(bool gain, bool aHero, bool bHero, float heroMult, bool nurture, float nurtureMult, bool nanny, float nannyMult, bool aBot, bool bBot, float botMult)
        {
            float ea = 1f, fix = 1f;
            if (aHero || bHero)
            {
                if (!Ok(heroMult)) return 1f;
                if (aHero) ea *= heroMult;
                fix *= heroMult;
            }
            if (nurture)
            {
                if (!Ok(nurtureMult)) return 1f;
                ea *= nurtureMult;
                if (gain) fix *= nurtureMult;
            }
            if (nanny)
            {
                if (!Ok(nannyMult)) return 1f;
                ea *= nannyMult;
                if (gain) fix *= nannyMult;
            }
            if (aBot || bBot)
            {
                if (!Ok(botMult)) return 1f;
                if (aBot) ea *= botMult;
                if (gain) fix *= botMult;
            }
            if (!Ok(ea) || !Ok(fix)) return 1f;
            return fix / ea;
        }

        // True when EA's result needs a correction at all (cheap test before the nanny tuning is read).
        public static bool Needed(bool gain, bool aHero, bool bHero, bool nurture, bool nanny, bool aBot, bool bBot)
        {
            if (bHero && !aHero) return true;
            if (!gain) return nurture || nanny || aBot;
            return bBot && !aBot;
        }

        // EA's result, kept as the mutant: no correction.
        public static float EaFactor(bool gain, bool aHero, bool bHero, float heroMult, bool nurture, float nurtureMult, bool nanny, float nannyMult, bool aBot, bool bBot, float botMult)
        {
            return 1f;
        }

        static bool Ok(float m)
        {
            return m > 0f && !float.IsInfinity(m) && !float.IsNaN(m);
        }
    }
}
