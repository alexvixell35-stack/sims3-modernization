namespace Ts3Fixes
{
    // Game-independent rules of the wish engine fixes (WishEngine.cs, docs/924). Offline self-check:
    // tools/selftest/wishengine (node tools/selftest/wishengine/run.ts).
    public static class WishEngineCore
    {
        // WishTraitShare: a trait tree's root primitive is named "Have <X> Trait", with " (EP<n>)" after it in a pack.
        // shortcut: the same test as WishContentCore.IsTraitRootName (docs/923 §9, PR #1013); keep one when both are merged.
        public static bool IsTraitRootName(string n)
        {
            if (n == null) return false;
            int k = n.LastIndexOf(" (EP");
            if (k > 0 && n.EndsWith(")")) n = n.Substring(0, k);
            return n.Length > "Have  Trait".Length && n.StartsWith("Have ") && n.EndsWith(" Trait");
        }

        // wishweightscalehh (docs/924 §5.1): ActiveDreamNode.CalculateWeight returns 1 for a node whose six weights are all 0
        // and that has no gate, but for one with a gate (a zero-check flag, a required or excluded trait) the same base 1 goes
        // through the gates and is divided by 100 with the rest: 0.01. A gate should only exclude. With the switch on, a node
        // whose weights are all 0 and that passed its gates gets 1, as the plain path. An exclusion (-1, or 0) and every node
        // with a weight stay EA's.
        public static float Weight(bool on, float weightSum, float eaWeight)
        {
            return on && weightSum == 0f && eaWeight > 0f ? 1f : eaWeight;
        }

        // wishtraitgatehh (docs/924 §5.4): DreamNodeInstance.TraitsScore counts only plain trait entries (a required trait the
        // Sim has is not a match), so a node whose list holds only required or excluded entries and whose MinTraitsMatch is
        // above 0 scores 0 for every Sim who passes them: with TraitsZeroCheck the wish is never offered, and its
        // TraitsWeight is never earned. With the switch on, such a node scores 1 for a Sim who passes its gates; EA's -1
        // (a gate failed) and every node with a plain entry stay EA's.
        public static bool GateOnlyZero(float eaScore, int plain, int gates, int minMatch)
        {
            return eaScore == 0f && plain == 0 && gates > 0 && minMatch > 0;
        }

        public static float TraitScore(bool on, float eaScore, int plain, int gates, int minMatch)
        {
            return on && GateOnlyZero(eaScore, plain, gates, minMatch) ? 1f : eaScore;
        }

        // wishlifetimehh (docs/924 §5.4): ActiveDreamNode.CalculateAdvertisement scales a child's chance by how much of the
        // parent's time is left. EA picks the timer by the CHILD's Repeatable flag but reads the parent's timers, and a
        // repeatable parent never resets its active time (Reset clears only the repeat timer), so a one-off child of a
        // repeatable parent with a SatisfactionTime loses its chance as the parent ages, past 0 to below the minimum.
        // LifeFactor is EA's formula for a given flag; FixedLifeFactor uses the parent's flag and keeps the result in 0..1.
        // wishtraitexcludehh (docs/924 §5.7): a trait EA excludes from a wish in at least half of the wish's nodes, and requires
        // in none, is taken as EA's rule for that wish (the nodes that leave it open are the oversight).
        // wishstalebranchhh (docs/924 §5.8-5.9): a branch's gates. IsStateCheck: a check EA's code makes return kAutoSatisfy
        // exactly while a state of the wish's owner holds [verified, decompiled 12-08]: the 85 kTraitGained checks named
        // Have... (all HaveTraitHelperFunction; the other two kTraitGained checks watch another Sim), the four season starts
        // (kSeasonStarted, IsSeasonCheckFunctionHelper) and seven owner checks below. Checks that read the wish's subject
        // (Be married, $sim is a child) and event checks (Kiss $sim for the first time) are not states.
        public static bool IsStateCheck(string checkFunction, string triggerEvent)
        {
            if (checkFunction == null) return false;
            if (triggerEvent == "kTraitGained") return checkFunction.StartsWith("Have");
            if (triggerEvent == "kSeasonStarted") return true;
            switch (checkFunction)
            {
                case "BecomeAChildCheckFunction": case "BecomeATeenCheckFunction": case "BeAnEdlerCheckFunction":
                case "IsTeenOrOlderCheckFunction": case "IsYoungAdultOrOlderCheckFunction":
                case "HaveNoJobCheckFunction": case "HavingMidlifeCrisisCheckFunction":
                    return true;
                default:
                    return false;
            }
        }

        // The season gates with no state check: SeasonOfPrimitive gives the season-start wish primitives (EA ids; season bits
        // as Sims3.SimIFace.Enums.Season: Summer 1, Fall 2, Winter 4, Spring 8): <Season> Begins (also a state check),
        // <Season> Holiday Announced, First Snow Day, <Season> Festival Begins, Visit <Season> Festival. 0: none.
        public static int SeasonOfPrimitive(uint id)
        {
            switch (id)
            {
                case 202590141u: case 202590091u: case 202590021u: case 202590025u: return 1;  // summer
                case 202590142u: case 202590094u: case 202590022u: case 202590026u: return 2;  // fall
                case 202590143u: case 202590092u: case 202590111u: case 202590023u: case 202590027u: return 4;  // winter
                case 202590144u: case 202590093u: case 202590024u: case 202590028u: return 8;  // spring
                default: return 0;
            }
        }

        public static bool OutOfSeason(int wishSeason, int current)
        {
            return wishSeason != 0 && current != 0 && (wishSeason & current) == 0;
        }

        public static bool MajorityExcluded(int excluded, int nodes, bool requiredSomewhere)
        {
            return !requiredSomewhere && nodes >= 2 && excluded < nodes && excluded * 2 >= nodes;
        }

        public static float LifeFactor(bool repeats, float repeatTime, float repeatTimer, float satTime, float timeActive, bool promised)
        {
            float limit = repeats ? repeatTime : satTime, t = repeats ? repeatTimer : timeActive;
            if (limit == 0f || promised) return 1f;
            return (limit - t) / limit;
        }

        public static float FixedLifeFactor(bool parentRepeats, float repeatTime, float repeatTimer, float satTime, float timeActive, bool promised)
        {
            return System.Math.Max(0f, System.Math.Min(1f, LifeFactor(parentRepeats, repeatTime, repeatTimer, satTime, timeActive, promised)));
        }

        // The case the switch changes: zero weights, passed the gates, EA's gated answer (below the plain path's 1).
        public static bool GatedZeroWeight(float weightSum, float eaWeight)
        {
            return weightSum == 0f && eaWeight > 0f && eaWeight < 1f;
        }

        // wishretirehh (docs/924 M2): what happens to a wish that left the offered list (mDreamNodes) during one manager
        // Update. NotLeft: still offered, promised, completed, no longer active, or hidden (not a wish). KeepChain: an
        // unseen completion would still roll children (non-promise-link ones), a chain EA meant. KeepRepeat: EA puts a
        // repeatable wish to sleep and brings it back. Retire: nothing would follow it; its listener goes, and the node stays
        // a sim-day, still blocking its own tree from offering it again (IsNodeAlreadyActive: node and subject).
        public const int NotLeft = 0, KeepChain = 1, KeepRepeat = 2, Retire = 3;

        public static int LeftPanel(bool visible, bool stillOffered, bool stillActive, bool complete, bool promised,
            int nonPromiseChildren, bool repeatable)
        {
            if (!visible || stillOffered || !stillActive || complete || promised) return NotLeft;
            if (nonPromiseChildren > 0) return KeepChain;
            if (repeatable) return KeepRepeat;
            return Retire;
        }
    }
}
