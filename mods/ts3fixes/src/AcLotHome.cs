using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // aclothome (tuning kAcLotHome, ON by default, a logic improvement and crash guard; docs/4815). An active career's work
    // lot (nearest salon, fire station...) is measured from the career owner's home, not the active household's home, and a
    // missing home no longer throws.
    //
    // [verified, decompiled ActiveCareer.GetNearestLotForActiveCareer] The lot behind ActiveCareerLotID and OfficeLocation is
    // the commercial lot of RequiredLotType nearest to Household.ActiveHousehold.LotHome, for every owner. So NPC Stylists and
    // Firefighters (and the Firefighter MaintenanceComponent test ownerLot.LotId == ActiveCareerLotID, VisitCommunityLot's
    // work name, the work map tag) get the station or salon nearest the player's home. It also calls
    // lotHome.GetDistanceToObject with no null check: a NullReferenceException whenever the active household has no home lot
    // (travel, a homeless active household) and the world has a lot of that type.
    // Fix: the owner's own home (OwnerDescription.LotHome), else the active household's home (EA's), with EA's nearest rule
    // (first lot wins ties); with no home at all, the first lot of the type instead of a throw. When the home used is the
    // active household's home, EA's own body runs, so the household's own Sims get EA's exact answer.
    //
    // Counters: [42550] would: switch off, a read for an owner whose home is not the active home, or with no active home (and
    // the pure probe, off), [42551] fixed: reads answered from the owner's home or past a missing home (and the pure probe,
    // on), [42552] errors.
    // Check: AcLotHomeChecks.cs.
    public static partial class Fixes
    {
        const int kAlhWould = 42550, kAlhFixed = 42551, kAlhErrors = 42552;

        static void ApplyAcLotHome()
        {
            if (!ShortcutOn("aclothome")) return;
            bool a = Patch(typeof(ActiveCareer), "GetNearestLotForActiveCareer", Type.EmptyTypes, typeof(AlhHook), "NearestHook", "NearestOrig");
            AppliedLog().Add("tuned: kAcLotHome on: ActiveCareer.GetNearestLotForActiveCareer " + (a ? "patched" : "MISSING"));
        }

        // Pure (hook and probe): EA's nearest rule (strictly nearer replaces, so the first lot wins ties). No home: the first lot.
        internal static Lot AlhNearest(List<Lot> lots, Lot home)
        {
            if (lots == null || lots.Count == 0) return null;
            if (home == null) return lots[0];
            Lot best = null;
            float bestD = float.MaxValue;
            foreach (Lot l in lots)
            {
                float d = home.GetDistanceToObject(l);
                if (best == null || d < bestD) { best = l; bestD = d; }
            }
            return best;
        }

        static Lot AlhOwnerHome(ActiveCareer ac)
        {
            SimDescription sd = ac.OwnerDescription;
            return sd == null ? null : sd.LotHome;
        }

        public class AlhHook
        {
            public Lot NearestHook()
            {
                ActiveCareer ac = (ActiveCareer)(object)this;
                int[] c = PatchCounters();
                Household act = Household.ActiveHousehold;
                if (!ShortcutOn("aclothome"))
                {
                    try
                    {
                        if (act != null && ac.RequiredLotType != CommercialLotSubType.kCommercialUndefined)
                        {
                            Lot own = AlhOwnerHome(ac);
                            if (act.LotHome == null || (own != null && own != act.LotHome)) c[kAlhWould]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kAlhErrors]++; }
                    return NearestOrig();
                }
                Lot home;
                try
                {
                    if (ac.RequiredLotType == CommercialLotSubType.kCommercialUndefined || act == null) return null;  // EA's gate
                    home = AlhOwnerHome(ac) ?? act.LotHome;
                    if (home != null && home == act.LotHome) return NearestOrig();  // EA's own answer
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAlhErrors]++; return NearestOrig(); }
                c[kAlhFixed]++;
                return AlhNearest(LotManager.GetCommercialLots(ac.RequiredLotType), home);
            }
            public Lot NearestOrig() { return null; } // the original
        }
    }
}
