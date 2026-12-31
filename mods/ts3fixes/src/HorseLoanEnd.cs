using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three small slips in situations (docs/12642), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // horseloanend: a horse loan (BorrowHorseSituation) ends only when the horse stands on the lot that was its home when the loan began. After the horse's
    //   family has moved, or rider and horse have become one family, it never ends: the rider loses liking all night and the horse does not age.
    //   Here: such a loan ends quietly after the move, and at load. A move of the rider alone changes nothing.
    // brawlboth: a brawl among friends ends well for everybody, but the Sim who was attacked is asked with "not a winner" and gets no moodlet.
    //   Here: he gets it. The liking is not given again: EA's call for the attacker has already given it to that pair.
    // protestsignagain: a full protest asks a protester who picks up the next sign whether there is still room, counts him too, and sends him away.
    //   Here: he stays at count == limit. Above the limit EA's own trimming decides, as before.
    public static partial class Fixes
    {
        const int kHleWould = 121170;  // loans that should have ended (off) / ended (on) / errors / ended at load
        const int kBboWould = 121174;  // attacked Sims without the moodlet (off) / given (on) / errors
        const int kPsaWould = 121178;  // protesters sent away (off) / kept (on) / errors
        static readonly Type sBboState = typeof(BarBrawlSituation).GetNestedType("BarBrawlStateCamaraderie", BindingFlags.NonPublic);

        // Each Apply stands right before its own methods: check-live-map.ts reads the switch of a hook from there.
        static void ApplyHorseLoanEnd()
        {
            Patch(typeof(Sim), "OnHomeLotChanged", new Type[] { typeof(Lot), typeof(Lot) }, typeof(HleSimHook), "MoveHook", "MoveOrig");
            Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(HleAddHook), "AddHook", "AddOrig");
            World.OnWorldLoadFinishedEventHandler -= HleLoaded;
            World.OnWorldLoadFinishedEventHandler += HleLoaded;
        }

        // The loan has no way to end any more: one family now, or the horse lives on another lot than the loan knows. No home (not set yet at load, or the
        // family is between two homes) says nothing about a move: the loan stays.
        static bool HleOver(BorrowHorseSituation loan)
        {
            if (loan.SituationExited || loan.Rider == null || loan.Horse == null) return false;
            Household own = loan.Horse.Household;
            if (own == null) return false;
            Lot home = loan.Horse.LotHome;
            return ReferenceEquals(own, loan.Rider.Household) || (home != null && !ReferenceEquals(home, loan.Lot));
        }

        // Called after EA's loops over the Sim's situations (EA walks a copy there).
        static void HleCheck(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.HasBeenDestroyed || s.Autonomy == null || s.Autonomy.SituationComponent == null) return;
                BorrowHorseSituation loan = BorrowHorseSituation.GetBorrowHorseSituation(s);
                if (loan == null || !HleOver(loan)) return;
                if (!ShortcutOn("horseloanend")) { c[kHleWould]++; return; }
                loan.Exit();
                c[kHleWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHleWould + 2]++; }
        }

        static void HleLoaded(object sender, EventArgs e)
        {
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("horseloanend")) return;
                foreach (BorrowHorseSituation loan in new List<BorrowHorseSituation>(Situation.GetSituations<BorrowHorseSituation>()))
                {
                    if (!HleOver(loan)) continue;
                    loan.Exit();
                    c[kHleWould + 3]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHleWould + 2]++; }
        }

        static void ApplyBrawlBoth()
        {
            if (sBboState == null) { AppliedLog().Add("brawlboth: not found: BarBrawlSituation.BarBrawlStateCamaraderie"); return; }
            Patch(sBboState, "RunExitBehavior", new Type[] { typeof(Sim), typeof(bool?) }, typeof(BboHook), "ExitHook", "ExitOrig");
        }

        static void BboGive(Sim sim, bool? forced)
        {
            if (sim == null || !forced.HasValue || forced.Value) return;  // everybody else gets it from EA
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("brawlboth")) { c[kBboWould]++; return; }
                sim.BuffManager.AddElement(BuffNames.GreatBrawl, Origin.None);
                c[kBboWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBboWould + 2]++; }
        }

        static void ApplyProtestSignAgain()
        {
            Patch(typeof(ImprovedProtestSituation), "CanStillProtest", new Type[] { typeof(Sim), typeof(bool) }, typeof(PsaHook), "StillHook", "StillOrig");
        }

        // EA said no. True when only its last line did, for a Sim who is one of the protesters of a protest that is exactly full.
        static bool PsaStays(ImprovedProtestSituation p, Sim s, bool isAutonomous)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || p.NumProtesters() != p.ProtesterLimit || !p.IsProtesting(s)) return false;
                if (s.IsSelectable && isAutonomous && AutonomyRestrictions.GetLevel() < AutonomyLevel.Max) return false;
                if (s.IsSimInSituationWhichRulesOutMetaAutonomy || s.Service != null) return false;
                if (!ShortcutOn("protestsignagain")) { c[kPsaWould]++; return false; }
                c[kPsaWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPsaWould + 2]++; return false; }
        }

        public abstract class HleSimHook : Sim
        {
            public void MoveHook(Lot oldLot, Lot newLot) { MoveOrig(oldLot, newLot); HleCheck(this); }
            public void MoveOrig(Lot oldLot, Lot newLot) { } // receives Sim.OnHomeLotChanged
        }
        public abstract class HleAddHook : Household
        {
            public void AddHook(SimDescription simDescription) { AddOrig(simDescription); if (simDescription != null) HleCheck(simDescription.CreatedSim); }
            public void AddOrig(SimDescription simDescription) { } // receives Household.Add
        }
        public class BboHook
        {
            public bool ExitHook(Sim sim, bool? forceOutcome) { bool r = ExitOrig(sim, forceOutcome); BboGive(sim, forceOutcome); return r; }
            public bool ExitOrig(Sim sim, bool? forceOutcome) { return false; } // receives BarBrawlStateCamaraderie.RunExitBehavior
        }
        public abstract class PsaHook : ImprovedProtestSituation
        {
            public bool StillHook(Sim s, bool isAutonomous) { return StillOrig(s, isAutonomous) || PsaStays(this, s, isAutonomous); }
            public bool StillOrig(Sim s, bool isAutonomous) { return false; } // receives ImprovedProtestSituation.CanStillProtest
        }
    }
}
