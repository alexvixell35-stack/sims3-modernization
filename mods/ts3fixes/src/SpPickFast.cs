using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sppickfast (tuning kSpPickFast, ON by default, performance; docs/4007).
    //
    // [verified, decompiled StoryAction.SelectRandomHousehold / SelectRandomSimDescription / IsFullProtected] Every story
    // action picks its households and Sims with these two methods: a pass over every household (and every member) that
    // builds a new List of all that pass, then takes one at random. A story round builds several actions per bad
    // demographic, each one or two picks, so each round allocates lists as long as the town and throws them away. The
    // filters also run in an order that does the dear work first: for a major action IsFullProtected walks every member
    // and fetches (and, when missing, creates) a MiniSimDescription before the cheap bucket test can rule the item out.
    // Fix: the same filters in one pass without the list (reservoir sampling: the n-th item that passes replaces the pick
    // with chance 1/n, so every passing item is still equally likely), bucket test first, EA's predicate next, the
    // protection test last (same rule: ProtectionFlags has FullFromOccupationJob). The result set and its odds are EA's;
    // which item a given random draw returns differs. No EA tuning value changes. The 2-argument SelectRandomSimDescription
    // calls the 3-argument one, so it is covered; upstream's spoccultpick hook (BSpOccultHook) picks through
    // SelectRandomSimDescription and so runs through this one too (no second swap on FindOccultSimDescription).
    //
    // A hook that was on the method before ours lies under it, in HhOrig / SimOrig, and a pick of our own would skip it. Two such
    // hooks are known: homelesskin (TownFamilies.cs, pull request 2085) on the household pick of MoveInHousehold, and
    // occultreason (TownRoles.cs, pull request 2086) on the Sim pick of the five "Increase ... Population" actions. When a hook
    // lies under ours, those actions go through it, whatever its switch says (its off arm counts too). Hooks put on later lie
    // above ours and call it. Neither is in this build: then nothing is handed over.
    //
    // Counters: [37670] would (picks EA made with the switch flipped off after load), [37671] household picks,
    // [37672] Sim picks, [37673] errors (EA's pick). Check: SpPickFastChecks.cs.
    public static partial class Fixes
    {
        const int kPqWould = 37670, kPqHh = 37671, kPqSim = 37672, kPqErrors = 37673;
        static bool sPqSwapped;
        static bool sPqHhUnder, sPqSimUnder;  // another fix was on the method before ours

        static void ApplySpPickFast()
        {
            if (!ShortcutOn("sppickfast")) return;
            Type simPred = typeof(StoryAction).GetNestedType("SimDescriptionPredicate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (simPred == null) { AppliedLog().Add("sppickfast: not found: StoryAction+SimDescriptionPredicate"); return; }
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type[] simArgs = new Type[] { simPred, typeof(StoryProgressionService.StoryActionCreationParams), typeof(bool) };
            sPqHhUnder = PqHooked(typeof(StoryAction).GetMethod("SelectRandomHousehold", all));
            sPqSimUnder = PqHooked(typeof(StoryAction).GetMethod("SelectRandomSimDescription", all, null, simArgs, null));
            Patch(typeof(StoryAction), "SelectRandomHousehold", null, typeof(PqHook), "HhHook", "HhOrig");
            Patch(typeof(StoryAction), "SelectRandomSimDescription", simArgs, typeof(PqHook), "SimHook", "SimOrig");
            sPqSwapped = true;
        }

        static bool PqHooked(System.Reflection.MethodInfo m)
        {
            List<Type> on;
            return m != null && sHooksOn.TryGetValue(m.MethodHandle.Value, out on) && on.Count > 0;
        }

        // The actions whose picks another fix steers (see the top of this file).
        static bool PqSteeredHousehold(object action) { return action is MoveInHousehold; }

        internal static bool PqSteeredSim(string action)
        {
            return action == "AddVampires" || action == "AddWerewolves" || action == "AddWitches" || action == "AddFairies" || action == "AddMermaids";
        }

        // EA's IsFullProtected(SimDescription) rule (major actions only).
        internal static bool PqProtected(SimDescription sd)
        {
            MiniSimDescription m = sd.GetMiniSimForProtection();
            return m != null && (m.ProtectionFlags & MiniSimDescription.ProtectionFlag.FullFromOccupationJob) != 0;
        }

        internal static bool PqProtected(Household h)
        {
            foreach (SimDescription sd in h.AllSimDescriptions) if (PqProtected(sd)) return true;
            return false;
        }

        // Pure: does the n-th passing item (n >= 1) take the pick, for a draw r in [0, n-1]?
        internal static bool PqTakes(int n, int r) { return n == 1 || r == 0; }

        static bool PqSkipHousehold(Household h) { return h == null || h.IsSpecialHousehold || h.IsActive || h == GameStates.TravelHousehold; }

        // Derives from StoryAction for its protected delegate types and IsInBucket; `this` is the real action at run time.
        public class PqHook : StoryAction
        {
            public PqHook() : base(null) { }
            protected override bool IsMajorAction { get { return false; } }
            public override void UpdateDemographics(IEnumerable<Demographics.Demographic> demographics) { }
            public override void Execute() { }

            protected Household HhHook(HouseholdPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams)
            {
                if (!ShortcutOn("sppickfast")) { PatchCounters()[kPqWould]++; return HhOrig(predicate, actionParams); }
                if (sPqHhUnder && PqSteeredHousehold(this)) return HhOrig(predicate, actionParams);  // homelesskin picks
                Household pick = null;
                try
                {
                    bool bucket = actionParams.ForcedBucketNumber != -1, major = IsMajorAction;
                    int n = 0;
                    List<Household> all = new List<Household>(Household.sHouseholdList);  // index loop: a hook may not hold an enumerator across a game call
                    for (int i = 0; i < all.Count; i++)
                    {
                        Household h = all[i];
                        if (PqSkipHousehold(h) || (bucket && !IsInBucket(h, actionParams)) || (predicate != null && !predicate(h)) || (major && PqProtected(h))) continue;
                        n++;
                        if (PqTakes(n, n == 1 ? 0 : RandomUtil.GetInt(n - 1))) pick = h;
                    }
                    PatchCounters()[kPqHh]++;
                    return pick;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPqErrors]++; }
                return HhOrig(predicate, actionParams);
            }
            protected Household HhOrig(HouseholdPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original

            protected SimDescription SimHook(SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams, bool useAllSimDescriptions)
            {
                if (!ShortcutOn("sppickfast")) { PatchCounters()[kPqWould]++; return SimOrig(predicate, actionParams, useAllSimDescriptions); }
                if (sPqSimUnder && PqSteeredSim(GetType().Name)) return SimOrig(predicate, actionParams, useAllSimDescriptions);  // occultreason picks
                SimDescription pick = null;
                try
                {
                    bool bucket = actionParams.ForcedBucketNumber != -1, major = IsMajorAction;
                    int n = 0;
                    List<Household> all = new List<Household>(Household.sHouseholdList);
                    for (int i = 0; i < all.Count; i++)
                    {
                        Household h = all[i];
                        if (PqSkipHousehold(h)) continue;
                        List<SimDescription> sims = useAllSimDescriptions ? h.AllSimDescriptions : h.SimDescriptions;
                        for (int k = 0; k < sims.Count; k++)
                        {
                            SimDescription sd = sims[k];
                            if ((bucket && !IsInBucket(sd, actionParams)) || (predicate != null && !predicate(sd)) || (major && PqProtected(sd))) continue;
                            n++;
                            if (PqTakes(n, n == 1 ? 0 : RandomUtil.GetInt(n - 1))) pick = sd;
                        }
                    }
                    PatchCounters()[kPqSim]++;
                    return pick;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPqErrors]++; }
                return SimOrig(predicate, actionParams, useAllSimDescriptions);
            }
            protected SimDescription SimOrig(SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams, bool useAllSimDescriptions) { return null; } // the original
        }
    }
}
