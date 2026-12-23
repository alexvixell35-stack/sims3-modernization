namespace Ts3Fixes
{
    // Game-independent rules of ShowerShare.cs (showertogether / showertogetherhh, showerpee / showerpeehh,
    // docs/686 §15), checked offline by tools/selftest/showershare.
    public static class ShowerShareCore
    {
        public const int kNone = 0, kGo = 1, kWould = 2, kExempt = 3, kKeepRomance = 4, kKeepAge = 5, kKeepOther = 6, kNoShower = 7;
        public const int kJoined = 0, kLeaving = 1, kExiting = 2;  // a Sim of a pair: in the shower, asked to leave, playing its exit
        public const float kExitCapMinutes = 10f;    // a partner's exit that takes longer no longer holds the other Sim
        public const float kPeeGiveUpMinutes = 30f;  // a pushed shower that has not begun by then: the game's own failure
        public const float kPeeFillMinutes = 5f;     // the all-in-one bathroom's own time to fill the bladder
        // showerdirty (docs/686 §36.6): a shower that also filled the bladder, or one shared with a partner, leaves the Sim
        // a bit less clean. Hygiene is capped at the shower's end (Motives.SetValue, EA's API); -100..100 bar.
        public const float kPeeHygieneCap = 76f;     // 88 % of the bar: no SqueakyClean (EA's buff from 81), far from Grungy (-61)
        public const float kShareHygieneCap = 80f;   // 90 % of the bar: a shared shower is a little less thorough
        public const float kPeeSoonMinutes = 120f;   // showerpeeplan: the bladder reaches EA's urgent level (-60) within 2 sim-hours

        // ---- showertogether ----

        // A Sim starts a shower (or an all-in-one bathroom use) at an object other Sims have (using it or in its line).
        //   others          how many other Sims; otherShowering: the one other Sim runs the same interaction there
        //                   (not a bath, a repair, a WooHoo)
        //   simPlain        a human that is no robot
        //   bothAdult       both are young adults or older (teens and children never share)
        //   romantic        the game's own test for "may ignore this Sim's privacy": a romantic relationship
        //   willing         the two do not dislike each other
        //   kGo = the Sim skips the line and the in-use refusal and showers in the same place.
        public static int Join(bool on, int others, bool otherShowering, bool simPlain, bool bothAdult, bool romantic, bool willing, bool simScope, bool otherScope)
        {
            if (others <= 0) return kNone;
            if (others > 1 || !otherShowering || !simPlain) return kKeepOther;
            if (!bothAdult) return kKeepAge;
            if (!romantic || !willing) return kKeepRomance;
            if (!on) return kWould;
            return simScope && otherScope ? kGo : kExempt;
        }

        public static bool Willing(float liking) { return liking >= 0f; }

        // A Sim of a pair is about to play its exit. It waits while the other one plays its own and is still using the
        // shower, up to the cap.
        public static bool ExitWait(int otherState, bool otherStillUsing, float minutesOtherExiting)
        {
            return otherState == kExiting && otherStillUsing && minutesOtherExiting < kExitCapMinutes;
        }

        // The in-use test after the walk to the shower: every Sim using it must be of the pair.
        public static bool UseOk(int users, int usersOfPair) { return users == usersOfPair; }

        // ---- showerpee ----

        // A toilet, urinal or all-in-one bathroom this Sim could use now.
        public static bool ToiletUsable(bool broken, bool usedByOther, int othersInLine, bool sexOk)
        {
            return !broken && !usedByOther && othersInLine <= 0 && sexOk;
        }

        // A shower this Sim could use now: free, or held by a partner showertogether lets it join.
        public static bool ShowerUsable(bool broken, int others, int joinDecision)
        {
            if (broken) return false;
            return others <= 0 || joinDecision == kGo;
        }

        // A Sim whose bladder is about to fail (or has failed) on a lot.
        //   simOk   a human, child or older, no robot, not swimming
        //   kGo = it takes a shower and its bladder fills there; kNoShower = no shower either, the game's own way.
        // Scope of showerpee / showerpeeplan: they fill the bladder motive (a faked result), so household, selected and unknown-scope
        // Sims (isPlayerSim = Fixes.IsPlayerSim) are in scope only with the hh switch (docs/1024). ShlScope is always true: not for this.
        public static bool PeeScope(bool hhSwitchOn, bool isPlayerSim) { return hhSwitchOn || !isPlayerSim; }

        public static int Pee(bool on, bool simOk, bool toiletUsable, bool showerUsable, bool simScope)
        {
            if (!simOk || toiletUsable) return kNone;
            if (!showerUsable) return kNoShower;
            if (!on) return kWould;
            return simScope ? kGo : kExempt;
        }

        // Does a shower that starts now fill the bladder?
        //   showerpee (base): the Sim has to pee (HasToPee / ReallyHasToPee) and no toilet is usable now;
        //   showerpeeplan: the Sim has to pee or will within kPeeSoonMinutes, whatever the toilets (it needs both: it is
        //   in the shower already, the facility planner's preferred way when the toilets are busy or far).
        //   kGo = base path, kWould = plan path off but it would fill (soon, any toilets, the base did not fill; counter 4761,
        //   the plan's off-arm proof; any scope, as Join / Pee count would), kExempt = out of scope; plan = the plan path fired.
        //   With the base off the answer never reads toiletUsable, so a caller with both switches off may skip the toilet walk.
        public static int PeeAtShower(bool baseOn, bool baseScope, bool planOn, bool planScope, bool simOk, bool low, float minutesToUrgent, bool toiletUsable, out bool plan)
        {
            plan = false;
            if (!simOk) return kNone;
            if (baseOn && baseScope && low && !toiletUsable) return kGo;
            bool soon = low || minutesToUrgent <= kPeeSoonMinutes;
            if (!soon) return kNone;
            // (before 2026-12-19: would only when low with a usable toilet, so a Sim that will have to pee soon, the plan's own
            // case, counted nothing in the off arm)
            if (!planOn) return kWould;
            if (!planScope) return kExempt;
            plan = true;
            return kGo;
        }

        // showerdirty: the Hygiene value a shower ends with (cap = kPeeHygieneCap or kShareHygieneCap).
        public static float DirtyCap(bool on, float hygiene, float cap)
        {
            return on && hygiene > cap ? cap : hygiene;
        }

        // The shower we pushed still stands for the failure while it is queued or running and young enough, or once the
        // bladder is filling there.
        public static bool PeeHolds(bool queuedOrRunning, bool filling, float minutesSincePush)
        {
            if (!queuedOrRunning) return false;
            return filling || minutesSincePush < kPeeGiveUpMinutes;
        }
    }
}
// mutant: ["off arm counts only low with a toilet (the old would)", "if (!planOn) return kWould;", "if (!planOn) return low && toiletUsable ? kWould : kNone;"]
// mutant: ["would counted when not soon", "if (!soon) return kNone;", "if (!soon && planOn) return kNone;"]
// mutant: ["would only in the plan's scope", "if (!planOn) return kWould;", "if (!planOn) return planScope ? kWould : kExempt;"]
// mutant: ["base fills with its switch off", "if (baseOn && baseScope && low && !toiletUsable) return kGo;", "if (baseScope && low && !toiletUsable) return kGo;"]
// mutant: ["base fills out of scope", "if (baseOn && baseScope && low && !toiletUsable) return kGo;", "if (baseOn && low && !toiletUsable) return kGo;"]
// mutant: ["plan fills out of scope", "if (!planScope) return kExempt;", "if (false) return kExempt;"]
// mutant: ["soon window ignored", "bool soon = low || minutesToUrgent <= kPeeSoonMinutes;", "bool soon = true;"]
// mutant: ["pee scope open to player Sims", "return hhSwitchOn || !isPlayerSim;", "return true;"]
