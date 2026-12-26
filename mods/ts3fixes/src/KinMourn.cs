using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Close relatives who live elsewhere mourn (docs/12224). OFF by default: our choice, not a clear EA bug. No tuning value changes.
    // [verified, decompiled].
    //
    //   kinmourn  [114206-114208] OFF: parents, children, siblings and the spouse mourn when they live in another household
    //
    // EA gives grief to romantic partners, to the household, and above a liking of kMinLikingAddMourning. The shipped value is 101 and
    // liking ends at 100, so friends are left out on purpose, but a daughter who has moved out is left out with them.
    // Applied before SecondGrief.cs: that hook has to lie around this one, so that a grief from here is merged with an older one too.
    public static partial class Fixes
    {
        const int kKmnMourn = 114206;
        const BindingFlags kKmnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). KmnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool KmnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void KmnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool KmnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyKinMourn()
        {
            if (!ShortcutOn("kinmourn")) return;
            Patch(typeof(Urnstone), "FinalizeSimDeath", new Type[] { typeof(SimDescription), typeof(Household), typeof(bool) }, typeof(KmnDeathHook), "DeathHook", "DeathOrig");
        }

        // ---- pure rule (also used by the check) ----------------------------------------------------------------------------

        // A close relative whom EA's own rule for the household does not reach.
        internal static bool KmnMourns(bool closeKin, bool sameHousehold, bool canGrieve) { return closeKin && !sameHousehold && canGrieve; }

        // Parent, child, brother or sister (half ones too), or married to the dead Sim. Asked before EA's step, which ends the marriage.
        static bool KmnClose(SimDescription dead, SimDescription o, Relationship r)
        {
            if (dead.Partner == o && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry)) return true;
            Genealogy a = dead.Genealogy, b = o.Genealogy;
            return a != null && b != null && (Genealogy.IsParent(a, b) || Genealogy.IsParent(b, a) || Genealogy.IsSibling(a, b));
        }

        // A human Sim in the world, child or older, alive or a ghost who lives in a household.
        static bool KmnCan(SimDescription o)
        {
            Sim s = o.CreatedSim;
            return s != null && !s.HasBeenDestroyed && s.BuffManager != null && o.IsHuman && !o.ToddlerOrBelow && (!o.IsDead || o.IsPlayableGhost);
        }

        static List<Sim> KmnKin(SimDescription dead)
        {
            List<Sim> kin = new List<Sim>();
            if (dead == null || !dead.IsHuman) return kin;
            // A descendant from the future who is taken back out of the timeline is no death in the family.
            if (dead.DeathStyle == SimDescription.DeathType.Causality && GameUtils.IsFutureWorld()) return kin;
            foreach (Relationship r in Relationship.Get(dead))
            {
                SimDescription o = r == null ? null : r.GetOtherSimDescription(dead);
                if (o != null && KmnMourns(KmnClose(dead, o, r), dead.Household != null && o.Household == dead.Household, KmnCan(o))) kin.Add(o.CreatedSim);
            }
            return kin;
        }

        static bool KmnGrieves(Sim s, SimDescription dead)
        {
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            BuffHeartBroken.BuffInstanceHeartBroken h = s.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
            return m != null && m.MissedSim != null && m.MissedSim.SimDescriptionId == dead.SimDescriptionId
                || h != null && h.MissedSim != null && h.MissedSim.SimDescriptionId == dead.SimDescriptionId;
        }

        static void KmnGive(Sim s, SimDescription dead)
        {
            if (s.HasBeenDestroyed || s.BuffManager == null || KmnGrieves(s, dead)) return;  // EA gave it, or he stood by
            if (!KmnTry("kinmourn", kKmnMourn)) return;
            s.BuffManager.AddElement(BuffNames.Mourning, Urnstone.CalculateMourningMoodStrength(s, dead), Origin.FromWitnessingDeath);
            BuffMourning.BuffInstanceMourning m = s.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            if (m == null) return;  // EA refuses the moodlet to this Sim
            m.MissedSim = dead;
            KmnDone(KmnGrieves(s, dead), kKmnMourn);
        }

        public class KmnDeathHook
        {
            public static void DeathHook(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded)
            {
                List<Sim> kin = null;
                try { kin = KmnKin(deadSim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKmnMourn + 2]++; }
                DeathOrig(deadSim, originalHousehold, requestSocialWorkerIfNeeded);
                if (kin == null) return;
                for (int i = 0; i < kin.Count; i++)  // no enumerator: the moodlet's order can wait, and a save cannot write one
                {
                    try { KmnGive(kin[i], deadSim); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kKmnMourn + 2]++; }
                }
            }
            public static void DeathOrig(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded) { }
        }
    }
}
