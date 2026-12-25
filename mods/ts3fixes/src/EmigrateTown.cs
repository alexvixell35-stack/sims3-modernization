using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // emigratemarriage (EA bug fix), emigratekin (widens an EA rule): tunings kEmigrateMarriage, kEmigrateKin, both ON by
    // default; docs/12397.
    //
    // emigratemarriage [verified, decompiled EmigrateHousehold.Execute, SimDescription.Dispose]: a household that moves out of
    // town is disposed one Sim at a time without keepPartnerGenealogy, so ClearPartner divorces a couple in the family tree
    // though both go. The travel records still name them partners. Fix: the link is put back with EA's own Marry, Engage or
    // Dating after EA's method. A partner who stays in town is not touched (gonepartner, docs/12001, hooks the same method).
    //
    // emigratekin [verified, decompiled EmigrateHousehold.Multiplier]: a household the played family knows gets EA's factor for
    // known households (0.1); blood relatives without a relationship count as strangers. Fix: they get the same factor, once.
    // Notifications.HasSignificantRelationship stays as it is: other story actions (deaths too) ask it.
    //
    // simler90's core replaces Execute with the same disposal and tidies only ties to Sims of other households: both apply.
    //
    // Counters: [119511] emigratemarriage would (switch off), [119512] couples kept, [119513] errors;
    // [119521] emigratekin would (switch off), [119522] households weighed as known, [119523] errors.
    public static partial class Fixes
    {
        const int kEmgWould = 119511, kEmgFixed = 119512, kEmgErrors = 119513, kEmkWould = 119521, kEmkFixed = 119522, kEmkErrors = 119523;
        const BindingFlags kEmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sEmgType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.EmigrateHousehold");  // not public
        static readonly Type sEmkNotes = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
        static readonly FieldInfo sEmgHouse = sEmgType == null ? null : sEmgType.GetField("mHouseholdId", kEmgAll);
        static readonly FieldInfo sEmkFactor = sEmgType == null ? null : sEmgType.GetField("kMultiplierForEmigratingKnownHousehold", kEmgAll);
        static readonly MethodInfo sEmkKnown = sEmkNotes == null ? null : sEmkNotes.GetMethod("HasSignificantRelationship", kEmgAll, null, new Type[] { typeof(Household), typeof(Household) }, null);
        static int sEmgSwaps, sEmkSwaps;

        static void ApplyEmigrateTown()
        {
            if (sEmgHouse == null) { AppliedLog().Add("emigratemarriage, emigratekin: EmigrateHousehold.mHouseholdId not found"); return; }
            if (Patch(sEmgType, "Execute", Type.EmptyTypes, typeof(EmgHook), "LeaveHook", "LeaveOrig")) sEmgSwaps++;
            if (sEmkFactor == null || sEmkKnown == null) AppliedLog().Add("emigratekin: members not found");
            else if (Patch(sEmgType, "Multiplier", Type.EmptyTypes, typeof(EmkHook), "WeighHook", "WeighOrig")) sEmkSwaps++;
        }

        // ---- emigratemarriage ----

        // Pure: is the link to be put back? Only when EA cut it on both sides and both are travel records now.
        internal static bool EmgRelink(bool oneHasSpouse, bool otherHasSpouse, bool oneAway, bool otherAway) { return !oneHasSpouse && !otherHasSpouse && oneAway && otherAway; }

        // Is this Sim only a travel record now? A Sim in the world must not get a spouse without a SimDescription from us.
        static bool EmgAway(Genealogy g)
        {
            MiniSimDescription m = g.SimDescription != null ? null : g.IMiniSimDescription as MiniSimDescription;
            return m != null && MiniSimDescription.Find(m.SimDescriptionId) == m;
        }

        public class EmgHook
        {
            public void LeaveHook()
            {
                List<Genealogy> couples = null;  // pairs: one, other
                List<PartnerType> kinds = null;
                try
                {
                    Household h = Household.Find((ulong)sEmgHouse.GetValue(this));
                    if (h != null)
                        foreach (SimDescription d in h.AllSimDescriptions)
                        {
                            Genealogy g = d.Genealogy, s = g == null ? null : g.Spouse;
                            SimDescription other = s == null ? null : s.SimDescription;
                            if (other == null || other.Household != h || s.Spouse != g || couples != null && couples.Contains(g)) continue;
                            if (couples == null) { couples = new List<Genealogy>(); kinds = new List<PartnerType>(); }
                            couples.Add(g); couples.Add(s); kinds.Add(g.PartnerType);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEmgErrors]++; }
                LeaveOrig();
                if (couples == null) return;
                try
                {
                    bool on = ShortcutOn("emigratemarriage");
                    for (int i = 0; i < kinds.Count; i++)
                    {
                        Genealogy a = couples[2 * i], b = couples[2 * i + 1];
                        if (!EmgRelink(a.Spouse != null, b.Spouse != null, EmgAway(a), EmgAway(b))) continue;
                        if (!on) { PatchCounters()[kEmgWould]++; continue; }
                        if (kinds[i] == PartnerType.Fiance) a.Engage(b);
                        else if (kinds[i] == PartnerType.BGFriend) a.Dating(b);
                        else a.Marry(b);
                        PatchCounters()[a.Spouse == b && b.Spouse == a ? kEmgFixed : kEmgErrors]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEmgErrors]++; }
            }
            public void LeaveOrig() { }
        }

        // ---- emigratekin ----

        // Pure: the weight of the household. EA's factor goes in once: not when EA has applied it already.
        internal static float EmkWeight(float ea, bool kin, bool known, float factor) { return kin && !known ? ea * factor : ea; }

        // Is a human member a blood relative (EA's test) of a human in the played family? Stops at the first one.
        static bool EmkKin(Household played, Household h)
        {
            foreach (SimDescription d in h.SimDescriptions)
            {
                if (d.Genealogy == null) continue;
                foreach (SimDescription p in played.SimDescriptions)
                    if (p.Genealogy != null && p.Genealogy.IsBloodRelated(d.Genealogy)) return true;
            }
            return false;
        }

        public class EmkHook
        {
            public float WeighHook()
            {
                float ea = WeighOrig();
                if (ea <= 0f) return ea;  // protected: stays in any case
                try
                {
                    Household h = Household.Find((ulong)sEmgHouse.GetValue(this)), played = Sim.ActiveActor == null ? null : Sim.ActiveActor.Household;
                    if (h == null || played == null || h == played || !EmkKin(played, h) || (bool)sEmkKnown.Invoke(null, new object[] { played, h })) return ea;
                    if (!ShortcutOn("emigratekin")) { PatchCounters()[kEmkWould]++; return ea; }
                    float now = EmkWeight(ea, true, false, (float)sEmkFactor.GetValue(null));
                    PatchCounters()[kEmkFixed]++;
                    return now;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEmkErrors]++; return ea; }
            }
            public float WeighOrig() { return 0f; }
        }
    }
}
