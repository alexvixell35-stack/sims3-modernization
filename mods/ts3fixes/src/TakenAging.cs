using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // takenaging (tuning kTakenAging, on by default; docs/2514). EA bug fix.
    //
    // [verified, decompiled] SocialWorkerChildAbuseSituation.WaitToRoute.Init calls AgingState.DeathTransitionStarted on
    // every Sim in mSimsToCollect: CancelAgingAlarmsForSim + AgingManager.RemoveSimDescription, so nobody ages during the
    // visit. Nothing puts them back. The taken children live on in a new household (MoveSimDescriptionToNewHousehold,
    // household.Add) and the pets go back to the adoption pool (PetAdoption.PutPetBackToPool), but none of them is in
    // AgingManager.AgingStates any more (saved, so it lasts). Re-adding needs SimDescription.PushAgingEnabledToAgingManager
    // with mbAgingEnabledPushedToAgingManager false, which stays true for the session. Children who were not taken in the
    // end (the visit cut short, a child who aged up) stay home frozen the same way. Result: a taken child stays a child,
    // a neglected pet stays a puppy or kitten, even after someone adopts it.
    //
    // Fix: EA's freeze during the visit stays. A hook on WaitToRoute.Init records the Sims EA freezes. A hook on the
    // situation's CleanUp (EA's body runs first) gives every one of them, plus the Sims still in the situation's lists
    // (for visits that were under way when the game was saved), back to EA's AgingManager.AddSimDescription. EA's method
    // returns at once for a Sim already listed. Only valid, living descriptions with AgingEnabled set are added, so a
    // household with aging off stays as it is.
    // Overlap: simler90's core mod patches AgingState.DeathTransitionStarted itself (drops the RemoveSimDescription call).
    // With it installed nobody is removed and this hook adds nothing. Different method, no stacking.
    //
    // Counters: [13280] descriptions given back to AgingManager, [13281] visits that ended with Sims given back,
    // [13282] errors, [14280] would: descriptions EA leaves out of AgingManager at the end of a visit with the switch off
    // (same read-only candidate search and filter as the on path; nothing is added).
    // Check: TakenAgingChecks.cs.
    public static partial class Fixes
    {
        const int kTaAdded = 13280, kTaVisits = 13281, kTaErrors = 13282, kTaWould = 14280;

        static readonly string[] kTaSimLists = { "mSimsToCollect", "mChildAndBelowSims", "mPetSims", "mKidsToBeDestroyed" };
        static readonly FieldInfo sTaMoved = typeof(SocialWorkerChildAbuseSituation).GetField("mKidsWhoWereMoved", kInstAll);
        static readonly FieldInfo sTaStates = typeof(AgingManager).GetField("AgingStates", kInstAll);
        static readonly Dictionary<SocialWorkerChildAbuseSituation, List<SimDescription>> sTaFrozen = new Dictionary<SocialWorkerChildAbuseSituation, List<SimDescription>>();

        static void ApplyTakenAging()
        {
            if (!ShortcutOn("takenaging")) return;
            if (sTaMoved == null || sTaStates == null) { PatchCounters()[kTaErrors]++; return; }
            Patch(typeof(SocialWorkerChildAbuseSituation.WaitToRoute), "Init", new Type[] { typeof(SocialWorkerChildAbuseSituation) }, typeof(TaWaitHook), "InitHook", "InitOrig");
            Patch(typeof(SocialWorkerChildAbuseSituation), "CleanUp", Type.EmptyTypes, typeof(TaSituationHook), "CleanUpHook", "CleanUpOrig");
        }

        // Pure (also used by the check): give this description back to AgingManager?
        internal static bool TaShouldAdd(bool valid, bool dead, bool agingEnabled, bool hasState)
        {
            return valid && !dead && agingEnabled && hasState;
        }

        static void TaAddSims(object list, List<SimDescription> to)
        {
            IEnumerable e = list as IEnumerable;
            if (e == null) return;
            foreach (object o in e)
            {
                try
                {
                    Sim s = o as Sim;
                    SimDescription d = s != null ? s.SimDescription : o as SimDescription;
                    if (d != null && !to.Contains(d)) to.Add(d);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTaErrors]++; }  // a destroyed Sim: skip it, keep the others
            }
        }

        // Every Sim the visit froze or may have frozen: the record from WaitToRoute, then the situation's own lists.
        static List<SimDescription> TaCandidates(SocialWorkerChildAbuseSituation sw)
        {
            List<SimDescription> l = new List<SimDescription>();
            List<SimDescription> rec;
            if (sTaFrozen.TryGetValue(sw, out rec)) TaAddSims(rec, l);
            foreach (string f in kTaSimLists)
            {
                FieldInfo fi = typeof(SocialWorkerChildAbuseSituation).GetField(f, kInstAll);
                if (fi != null) TaAddSims(fi.GetValue(sw), l);
            }
            TaAddSims(sTaMoved.GetValue(sw), l);
            return l;
        }

        // act false: only count who would be given back (the switch-off path; read-only).
        static int TaGiveBack(List<SimDescription> l, bool act)
        {
            AgingManager am = AgingManager.Singleton;
            IList states = am != null && sTaStates != null ? sTaStates.GetValue(am) as IList : null;
            if (states == null) return 0;
            int n = 0;
            foreach (SimDescription d in l)
            {
                if (!TaShouldAdd(d.IsValidDescription, d.IsDead, d.AgingEnabled, d.AgingState != null)) continue;
                if (states.Contains(d.AgingState)) continue;
                if (act) am.AddSimDescription(d);
                n++;
            }
            return n;
        }

        public class TaWaitHook
        {
            public void InitHook(SocialWorkerChildAbuseSituation parent)
            {
                try
                {
                    if (parent != null)  // recorded with the switch off too (our own table), so the off path can count would
                    {
                        List<SimDescription> l = new List<SimDescription>();
                        FieldInfo fi = typeof(SocialWorkerChildAbuseSituation).GetField("mSimsToCollect", kInstAll);
                        if (fi != null) TaAddSims(fi.GetValue(parent), l);
                        sTaFrozen[parent] = l;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTaErrors]++; }
                InitOrig(parent);
            }
            public void InitOrig(SocialWorkerChildAbuseSituation parent) { } // receives WaitToRoute.Init's original body
        }

        public class TaSituationHook
        {
            public void CleanUpHook()
            {
                SocialWorkerChildAbuseSituation sw = (SocialWorkerChildAbuseSituation)(object)this;
                List<SimDescription> l = null;
                try { l = TaCandidates(sw); }  // read-only; also with the switch off, to count would
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTaErrors]++; }
                sTaFrozen.Remove(sw);
                CleanUpOrig();
                if (l == null || l.Count == 0) return;
                try
                {
                    if (!ShortcutOn("takenaging")) { PatchCounters()[kTaWould] += TaGiveBack(l, false); return; }
                    int n = TaGiveBack(l, true);
                    if (n > 0) { PatchCounters()[kTaAdded] += n; PatchCounters()[kTaVisits]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTaErrors]++; }
            }
            public void CleanUpOrig() { } // receives SocialWorkerChildAbuseSituation.CleanUp's original body
        }
    }
}
