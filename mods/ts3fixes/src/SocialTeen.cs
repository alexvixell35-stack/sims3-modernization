using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialteen (tuning kSocialTeen; docs/2516). EA bug fix.
    //
    // [verified, decompiled SocialWorkerChildAbuseSituation] The visit lists the household's children when it starts
    // (mChildAndBelowSims, copied into mSimsToCollect). On arrival VerifyChildren drops every Sim that is no longer
    // ChildOrBelow, but only from mChildAndBelowSims; mSimsToCollect keeps them. ScoldAdultAndStartGrabbingKids then
    // moves everyone in mSimsToCollect to a new household (ShiftKidsToNewHouseholds), and GrabKidsRegularRouting puts a
    // Sim that is not a dependent (IsADependent: ChildOrBelow) in mKidsToBeDestroyed. So a child who had a birthday
    // before the social worker arrived is taken as a teen whenever another child or the pets are still taken.
    // EA's evident intent is the test VerifyChildren already makes: only children and below are collected.
    //
    // Fix: after EA's VerifyChildren, every human it dropped (no longer ChildOrBelow) also leaves mSimsToCollect. Such a
    // teen is no longer being collected, so EA's freeze for the visit (WaitToRoute: AgingState.DeathTransitionStarted)
    // no longer applies: he goes back to EA's AgingManager.AddSimDescription (valid, living, AgingEnabled only). If that
    // empties the list while EA still means to take kids or pets, VerifyChildren answers false, EA's own "nothing to
    // collect" path (Leave), instead of grabbing from an empty list. Applies to every household (EA bug fix); no Sim is
    // moved by us and no player order is touched.
    //
    // Counters: [13300] aged-up Sims kept home, [13301] given back to AgingManager, [13302] visits turned to Leave because
    // nobody was left to collect, [13303] errors, [14300] would: with the switch off, Sims EA keeps on the collect list
    // though they are no longer children (read-only count; EA's answer and lists stay).
    // Check: SocialTeenChecks.cs.
    public static partial class Fixes
    {
        const int kStKept = 13300, kStAging = 13301, kStNone = 13302, kStErrors = 13303, kStWould = 14300;

        static readonly FieldInfo sStCollect = typeof(SocialWorkerChildAbuseSituation).GetField("mSimsToCollect", kInstAll);
        static readonly FieldInfo sStKids = typeof(SocialWorkerChildAbuseSituation).GetField("mTakeHousholdKids", kInstAll);
        static readonly FieldInfo sStPets = typeof(SocialWorkerChildAbuseSituation).GetField("mTakeHouseholdPets", kInstAll);
        static readonly FieldInfo sStStates = typeof(AgingManager).GetField("AgingStates", kInstAll);

        static void ApplySocialTeen()
        {
            if (!ShortcutOn("socialteen")) return;
            if (sStCollect == null || sStKids == null || sStPets == null) { PatchCounters()[kStErrors]++; return; }
            Patch(typeof(SocialWorkerChildAbuseSituation), "VerifyChildren", Type.EmptyTypes, typeof(StHook), "VerifyHook", "VerifyOrig");
        }

        // Pure (also used by the check): leave this Sim out of the collection? A human who is no longer a child or below.
        internal static bool StDrop(bool human, bool childOrBelow)
        {
            return human && !childOrBelow;
        }

        // Pure: VerifyChildren's answer after the drop. False when EA would grab from a list we emptied.
        internal static bool StAnswer(bool ea, bool removedAny, int left, bool takeKids, bool takePets)
        {
            return ea && !(removedAny && left == 0 && (takeKids || takePets));
        }

        static void StGiveAgingBack(SimDescription d)
        {
            if (d == null || !d.IsValidDescription || d.IsDead || !d.AgingEnabled || d.AgingState == null) return;
            AgingManager am = AgingManager.Singleton;
            System.Collections.IList states = am != null && sStStates != null ? sStStates.GetValue(am) as System.Collections.IList : null;
            if (states == null || states.Contains(d.AgingState)) return;
            am.AddSimDescription(d);
            PatchCounters()[kStAging]++;
        }

        public class StHook
        {
            public bool VerifyHook()
            {
                bool ea = VerifyOrig();
                try
                {
                    SocialWorkerChildAbuseSituation sw = (SocialWorkerChildAbuseSituation)(object)this;
                    List<Sim> l = sStCollect.GetValue(sw) as List<Sim>;
                    if (l == null) return ea;
                    if (!ShortcutOn("socialteen"))
                    {
                        // read-only: count the Sims EA keeps on the collect list though they are no longer children (would)
                        foreach (Sim s in l)
                        {
                            SimDescription d = s != null ? s.SimDescription : null;
                            if (d != null && StDrop(d.IsHuman, d.ChildOrBelow)) PatchCounters()[kStWould]++;
                        }
                        return ea;
                    }
                    bool removed = false;
                    for (int i = l.Count - 1; i >= 0; i--)
                    {
                        Sim s = l[i];
                        SimDescription d = s != null ? s.SimDescription : null;
                        if (d == null || !StDrop(d.IsHuman, d.ChildOrBelow)) continue;
                        l.RemoveAt(i);
                        removed = true;
                        PatchCounters()[kStKept]++;
                        StGiveAgingBack(d);
                    }
                    bool r = StAnswer(ea, removed, l.Count, (bool)sStKids.GetValue(sw), (bool)sStPets.GetValue(sw));
                    if (r != ea) PatchCounters()[kStNone]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStErrors]++; }
                return ea;
            }
            public bool VerifyOrig() { return false; } // receives SocialWorkerChildAbuseSituation.VerifyChildren's original body
        }
    }
}
