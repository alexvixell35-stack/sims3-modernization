using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // celebgatepet (tuning kCelebGatePet, ON by default, restores EA intent; docs/2562).
    //
    // [verified, decompiled Lot] CanVisitCelebrityLot(sim) (called by Lot.CommonVisitTest for a gated celebrity lot without an
    // NPC party) loops over Household.AllActors, which holds pets as well as humans (Members.ActorList = AllAnimalsMask |
    // HumanAgeMask). A member that IsAtHome and is not ChildOrBelow vouches: at once for a Sim working at the lot, else when
    // its Liking toward the visitor beats the gate's MinVisitRelationship. Adult pets are not ChildOrBelow, so a Sim who is
    // friends only with the celebrity's dog passes, and a worker passes when only a pet is home. EA's gate ring
    // (ElectronicGate, the in-world version of the same rule) uses household.Sims (humans) and TeenOrAbove.
    // Fix: when EA's answer is true, the hook asks the same question over Household.Sims (EA's loop on the human list) and
    // returns that. A false from EA stays false (the human list is a subset). EA's values are read at use.
    // This is an availability test; an order already given is never touched. All Sims (not a teleport, a fake or a save
    // change; CLAUDE.md, docs/1024).
    //
    // Counters: [13520] pass refused (only a pet vouched), [13521] errors (EA's answer kept), [14380] would (only a pet vouched,
    // switch off: EA's pass kept).
    // Check: CelebGatePetChecks.cs.
    public static partial class Fixes
    {
        const int kCgpRefused = 13520, kCgpErrors = 13521, kCgpWould = 14380;

        static void ApplyCelebGatePet()
        {
            if (!ShortcutOn("celebgatepet")) return;
            Patch(typeof(Lot), "CanVisitCelebrityLot", typeof(CgpHook), "CanVisitCelebrityLotHook", "CanVisitCelebrityLotOrig");
        }

        // Pure (also used by the check): does one at-home member vouch? worker: the visitor works at the lot now.
        internal static bool CgpVouches(bool human, bool atHome, bool childOrBelow, bool worker, bool hasRel, float liking, float min)
        {
            if (!human || !atHome || childOrBelow) return false;
            return worker || (hasRel && liking > min);
        }

        // EA's CanVisitCelebrityLot loop over the human members only
        static bool CgpHumanVouches(Lot lot, Sim sim)
        {
            IElectronicGate[] gates = lot.GetObjects<IElectronicGate>();
            Household h = lot.Household;
            if (gates == null || gates.Length == 0 || h == null || sim == null) return false;
            float min = gates[0].MinVisitRelationship;
            SimDescription vd = sim.SimDescription;
            Occupation occ = sim.Occupation;
            bool worker = occ != null && occ.HasJobAtLot(lot) && occ.IsWorkHour(SimClock.CurrentTime());
            foreach (Sim m in h.Sims)
            {
                if (m == null || m.SimDescription == null) continue;
                Relationship r = worker ? null : m.GetRelationship(vd, false);
                if (CgpVouches(m.IsHuman, m.IsAtHome, m.SimDescription.ChildOrBelow, worker, r != null, r == null ? 0f : r.LTR.Liking, min)) return true;
            }
            return false;
        }

        public class CgpHook
        {
            public bool CanVisitCelebrityLotHook(Sim sim)
            {
                bool ea = CanVisitCelebrityLotOrig(sim);
                if (!ea) return false;
                try
                {
                    // read-only detection first (the same cost as the on path), so the off arm counts the case too
                    object self = this;
                    if (CgpHumanVouches((Lot)self, sim)) return true;
                    if (!ShortcutOn("celebgatepet")) { PatchCounters()[kCgpWould]++; return true; }
                    PatchCounters()[kCgpRefused]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCgpErrors]++; }
                return true;
            }
            public bool CanVisitCelebrityLotOrig(Sim sim) { return false; } // receives Lot.CanVisitCelebrityLot's original body
        }
    }
}
